"""Run the Mac player pair outside the working project."""
import os
from pathlib import Path
import plistlib
import re
import shutil
import signal
import socket
import subprocess
import sys
import tempfile
import time

TEST = Path(__file__).resolve().parent
ROOT = TEST.parents[2]
sys.dont_write_bytecode = True
sys.path.insert(0, str(TEST.parent))
import verify


def build(work, logs):
    project = work / 'Project'
    for name in ('Assets', 'Packages', 'ProjectSettings'):
        shutil.copytree(ROOT / name, project / name)
    audio = project / 'ProjectSettings/AudioManager.asset'
    # Disabling the audio module makes the listener getter return 1 even after a mute.
    settings, count = re.subn(r'm_Volume: [0-9.]+', 'm_Volume: 0', audio.read_text())
    if count != 1:
        raise RuntimeError('Cannot mute sound in the temporary player')
    audio.write_text(settings)
    runtime = project / 'Assets/Heliopause/Runtime'
    for source in [TEST / 'TwoPilots.cs', *sorted(TEST.glob('*Checks.cs'))]:
        destination = runtime / source.name
        if destination.exists():
            raise RuntimeError(f'Crew fixture would replace production script {source.name}')
        shutil.copyfile(source, destination)

    # Never bind the regular game port from an automated test.
    with socket.socket() as probe:
        probe.bind(('127.0.0.1', 0))
        port = probe.getsockname()[1]
    session = runtime / 'CrewSession.cs'
    source, count = re.subn(r'public int Port => [0-9]+;', f'public int Port => {port};', session.read_text())
    if count != 1:
        raise RuntimeError('Cannot isolate the crew port in the temporary copy')
    # Make the natural landing and freight apron reproducible in this copy.
    source, count = re.subn(r'unchecked\(\(uint\)Guid\.NewGuid\(\)\.GetHashCode\(\)\)', '151023u', source)
    if count != 1:
        raise RuntimeError('Cannot fix the test session seed')
    session.write_text(source)

    version = (project / 'ProjectSettings/ProjectVersion.txt').read_text().split()[1]
    editor = os.environ.get('UNITY_EDITOR', f'/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity')
    app = work / 'Pilots.app'
    with verify.unity_slot():
        subprocess.run([editor, '-batchmode', '-nographics', '-disable-audio', '-quit', '-job-worker-count', '3', '-projectPath', project,
                        '-logFile', logs / 'build.log', '-executeMethod', 'Heliopause.TwoPilots.Build'],
                       env=dict(os.environ, TMPDIR=str(work), CREW_APP=str(app)), check=True, timeout=1200)
    # Unity can emit a working executable even when a Metal pass fails.
    _, _, failure, _ = verify.evidence(logs / 'build.log')
    if failure:
        raise RuntimeError(f'Crew fixture compile failed. {failure}')
    info = plistlib.loads((app / 'Contents/Info.plist').read_bytes())
    return app / 'Contents/MacOS' / info['CFBundleExecutable']


def pair(player, work, logs):
    deadline = time.monotonic() + 300

    def stage(role):
        path = logs / (role + '.log')
        if path.exists():
            for line in reversed(path.read_text(errors='replace').splitlines()):
                if 'CREW ' in line:
                    return line
        return f'No crew stage recorded for {role}'

    def start(role):
        temp = work / role
        temp.mkdir()
        env = dict(os.environ, TMPDIR=str(temp), CREW_RUN=str(work), CREW_ROLE=role,
                   HELIOPAUSE_SHIP='Sounder' if role == 'host' or os.getenv('CREW_MATCHED') == '1' else 'Kestrel',
                   HELIOPAUSE_SAVE_ROOT=str(temp / 'saves'))
        return subprocess.Popen([player, '-batchmode', '-nographics', '-job-worker-count', '2', '-screen-width', '1024',
                                 '-screen-height', '640', '-screen-fullscreen', '0', '-logFile', logs / (role+'.log')],
                                env=env, cwd=work, stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT)

    host = start('host')
    guest = None
    dropped = False
    try:
        while time.monotonic() < deadline:
            if host.poll() is not None and not dropped:
                raise RuntimeError(f'Host exited before the disconnect test ({host.returncode}). {stage("host")}')
            if guest is None and (work / 'listening').exists():
                guest = start('guest')
            if guest is not None and guest.poll() is not None:
                if dropped and guest.returncode == 0 and 'CREW DONE' in (logs / 'guest.log').read_text(errors='replace'):
                    return
                raise RuntimeError(f'Guest exited with status {guest.returncode}, host dropped={dropped}. {stage("guest")}')
            if not dropped and (work / 'guest.drop').exists() and (work / 'host.drop').exists():
                host.kill()
                if host.wait(timeout=10) != -signal.SIGKILL:
                    raise RuntimeError('Host exited before the simulated failure')
                dropped = True
            time.sleep(.1)
        raise TimeoutError(f'Crew test exceeded 300 seconds. {stage("host")} / {stage("guest")}')
    finally:
        for child in (host, guest):
            if child is not None and child.poll() is None:
                child.kill()
                child.wait()


if __name__ == '__main__':
    logs = Path(tempfile.mkdtemp(prefix='HeliopauseLogs.', dir='/tmp'))
    print(f'Build and player logs in {logs}', flush=True)
    # Short paths keep Unity compiler sockets within the macOS length limit.
    with tempfile.TemporaryDirectory(prefix='Crew.', dir='/tmp') as scratch:
        work = Path(scratch)
        player = build(work, logs)
        with verify.unity_slot():
            pair(player, work, logs)
    print('PASS Crew world sync, equipment, ship systems, flight, freight, rejoin and host loss')
