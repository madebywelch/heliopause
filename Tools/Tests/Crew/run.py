"""Run the Mac player pair outside the working project."""
import os
from pathlib import Path
import plistlib
import re
import shutil
import signal
import socket
import subprocess
import tempfile
import time

TEST = Path(__file__).resolve().parent
ROOT = TEST.parents[2]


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
    shutil.copyfile(TEST / 'TwoPilots.cs', runtime / 'TwoPilots.cs')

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
    subprocess.run([editor, '-batchmode', '-quit', '-job-worker-count', '3', '-projectPath', project,
                    '-logFile', logs / 'build.log', '-executeMethod', 'Heliopause.TwoPilots.Build'],
                   env=dict(os.environ, TMPDIR=str(work), CREW_APP=str(app)), check=True, timeout=1200)
    info = plistlib.loads((app / 'Contents/Info.plist').read_bytes())
    return app / 'Contents/MacOS' / info['CFBundleExecutable']


def pair(player, work, logs):
    deadline = time.monotonic() + 300

    def start(role):
        temp = work / role
        temp.mkdir()
        env = dict(os.environ, TMPDIR=str(temp), CREW_RUN=str(work), CREW_ROLE=role,
                   HELIOPAUSE_SHIP='Sounder' if role == 'host' else 'Kestrel',
                   HELIOPAUSE_SAVE_ROOT=str(temp / 'saves'))
        return subprocess.Popen([player, '-batchmode', '-job-worker-count', '2', '-screen-width', '1024',
                                 '-screen-height', '640', '-screen-fullscreen', '0', '-logFile', logs / (role+'.log')],
                                env=env, cwd=work, stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT)

    host = start('host')
    guest = None
    dropped = False
    try:
        while time.monotonic() < deadline:
            if host.poll() is not None and not dropped:
                raise RuntimeError('Host stopped before the disconnect test')
            if guest is None and (work / 'listening').exists():
                guest = start('guest')
            if guest is not None and guest.poll() is not None:
                if dropped and guest.returncode == 0 and 'CREW DONE' in (logs / 'guest.log').read_text(errors='replace'):
                    return
                raise RuntimeError(f'Guest exited with status {guest.returncode}, host dropped={dropped}. See guest.log')
            if not dropped and (work / 'guest.drop').exists() and (work / 'host.drop').exists():
                host.kill()
                if host.wait(timeout=10) != -signal.SIGKILL:
                    raise RuntimeError('Host exited before the simulated failure')
                dropped = True
            time.sleep(.1)
        raise TimeoutError('Crew test exceeded 300 seconds')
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
        pair(build(work, logs), work, logs)
    print('PASS Crew flight, freight handoff, payout, rejoin and host loss')
