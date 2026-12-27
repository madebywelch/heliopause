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
import badlink
import verify

# Unity's compiler sockets need a short path. The farm keeps its own.
TEMP = os.environ.get('CREW_TMP', '/tmp')


def slot():
    """Hold one Unity slot, waiting CREW_WAIT seconds for a busy machine."""
    end = time.monotonic() + float(os.environ.get('CREW_WAIT', 0))
    while True:
        held = verify.unity_slot()
        try:
            held.__enter__()
            return held
        except RuntimeError:
            if time.monotonic() > end:
                raise
            time.sleep(1)


def build(work, logs):
    # A kept project saves compiling every shader again. Sources are always fresh.
    project = Path(os.environ['CREW_CACHE']) / 'Project' if os.environ.get('CREW_CACHE') else work / 'Project'
    for name in ('Assets', 'Packages', 'ProjectSettings'):
        shutil.rmtree(project / name, ignore_errors=True)
        shutil.copytree(ROOT / name, project / name)
    audio = project / 'ProjectSettings/AudioManager.asset'
    # Disabling the audio module makes the listener getter return 1 even after a mute.
    settings, count = re.subn(r'm_Volume: [0-9.]+', 'm_Volume: 0', audio.read_text())
    if count != 1:
        raise RuntimeError('Cannot mute sound in the temporary player')
    audio.write_text(settings)
    runtime = project / 'Assets/Heliopause/Runtime'
    for source in sorted(TEST.glob('*.cs')):
        destination = runtime / source.name
        if destination.exists():
            raise RuntimeError(f'Crew fixture would replace production script {source.name}')
        shutil.copyfile(source, destination)

    # Never bind the regular game port from an automated test.
    with socket.socket() as probe:
        probe.bind(('127.0.0.1', 0))
        port = probe.getsockname()[1]
    session = runtime / 'CrewSession.cs'
    # A player can be pointed at a proxy instead of at the host.
    source, count = re.subn(r'public int Port => [0-9]+;',
                            f'public int Port => int.TryParse(Environment.GetEnvironmentVariable("CREW_PORT"),out int p)?p:{port};',
                            session.read_text())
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
    subprocess.run([editor, '-batchmode', '-nographics', '-disable-audio', '-quit', '-job-worker-count', '3', '-projectPath', project,
                    '-logFile', logs / 'build.log', '-executeMethod', 'Heliopause.TwoPilots.Build'],
                   env=dict(os.environ, TMPDIR=str(work), CREW_APP=str(app)), check=True,
                   timeout=float(os.environ.get('UNITY_TIMEOUT', 1200)))
    # Unity can emit a working executable even when a Metal pass fails.
    _, _, failure, _ = verify.evidence(logs / 'build.log')
    if failure:
        raise RuntimeError(f'Crew fixture compile failed. {failure}')
    info = plistlib.loads((app / 'Contents/Info.plist').read_bytes())
    return app / 'Contents/MacOS' / info['CFBundleExecutable'], port


def launch(player, work, logs, role, port, name=None, **extra):
    name = name or role
    temp = work / name
    temp.mkdir()
    env = dict(os.environ, TMPDIR=str(temp), CREW_RUN=str(work), CREW_ROLE=role, CREW_PORT=str(port),
               HELIOPAUSE_SAVE_ROOT=str(temp / 'saves'), **extra)
    # Pictures need a window on this Mac's desktop. Nothing else does.
    unseen = [] if os.environ.get('CREW_SEE') else ['-batchmode', '-nographics']
    return subprocess.Popen([player, *unseen, '-job-worker-count', '2', '-screen-width', '1024',
                             '-screen-height', '640', '-screen-fullscreen', '0', '-logFile', logs / (name+'.log')],
                            env=env, cwd=work, stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT)


def pair(player, port, work, logs):
    deadline = time.monotonic() + float(os.environ.get('CREW_LIMIT', 300))
    spoilt = os.environ.get('CREW_LINK')
    link = badlink.BadLink(('127.0.0.1', port), **badlink.settings(spoilt)) if spoilt else None

    def stage(role):
        path = logs / (role + '.log')
        if path.exists():
            for line in reversed(path.read_text(errors='replace').splitlines()):
                if 'CREW ' in line:
                    return line
        return f'No crew stage recorded for {role}'

    def start(role):
        matched = role == 'host' or os.getenv('CREW_MATCHED') == '1'
        return launch(player, work, logs, role, link.port if link and role == 'guest' else port,
                      HELIOPAUSE_SHIP='Sounder' if matched else 'Kestrel')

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
        if link:
            link.close()


def lines(path, word):
    """Every report of one kind from one player, as (time, fields)."""
    if not path.exists():
        return []
    found = []
    for line in path.read_text(errors='replace').splitlines():
        part = line.split()
        if len(part) > 4 and part[0] == 'CROWD' and part[3] == word:
            found.append((float(part[2]), part[4:]))
    return found


def crowd(player, port, work, logs, count):
    """Several pilots, one bad link each. The game reports, this judges."""
    trip = float(os.environ.get('CREW_TRIP', 200)) / 1000
    links = [badlink.BadLink(('127.0.0.1', port), delay=trip/2, jitter=.015, loss=.005, seed=i) for i in range(1, count)]
    names = [f'crowd{i}' for i in range(count)]
    players = {}

    def start(i, name=None):
        players[i] = launch(player, work, logs, names[i], links[i-1].port if i else port, name,
                            # The last pilot brings a trike to the meeting.
                            HELIOPAUSE_SHIP='Sounder' if i == 3 else 'Kestrel', CREW_COUNT=str(count))

    def until(what, ready, limit=120):
        end = time.monotonic() + limit
        while not ready():
            if time.monotonic() > end:
                raise TimeoutError(f'Crowd waited for {what}. Logs in {logs}')
            for i, child in players.items():
                if child.poll() is not None:
                    raise RuntimeError(f'{names[i]} exited with {child.returncode} before {what}. Logs in {logs}')
            time.sleep(.05)
        print(f'PASS crowd {what}', flush=True)

    def pilots(i, name=None):
        clocks = lines(logs / ((name or names[i]) + '.log'), 'CLOCK')
        return int(clocks[-1][1][4]) if clocks else 0

    def number(i, name=None):
        return int(lines(logs / ((name or names[i]) + '.log'), 'CLOCK')[-1][1][6])

    def total(i, peer, way):
        """Bytes so far on one link by message, seen from player i."""
        for _, part in reversed(lines(logs / (names[i]+'.log'), 'TRAFFIC')):
            if part[0] == str(peer):
                values = (item.split('=') for item in part[1:])
                return {key: tuple(int(n) for n in value.split('/'))[way:way+2] for key, value in values}
        return {}

    def measure(label, seconds):
        def sample():
            return time.monotonic(), [total(0, peer, 2) for peer in range(1, count)], [total(0, peer, 0) for peer in range(1, count)]
        begun, down, up = sample()
        time.sleep(seconds)
        ended, down2, up2 = sample()
        spent = ended - begun
        for name, before, after in (('down', down, down2), ('up', up, up2)):
            for peer in range(1, count):
                now, then = after[peer-1], before[peer-1]
                parts = {key: (now[key][0]-then.get(key, (0, 0))[0])/spent for key in now}
                text = ' '.join(f'{key} {value:.0f}' for key, value in sorted(parts.items(), key=lambda p: -p[1]) if value > .5)
                print(f'CROWD {label} pilot {peer} {name} {sum(parts.values())/1000:.2f} KB/s, snapshots {parts.get("Snapshot", 0)/1000:.2f} KB/s. Bytes/s {text}', flush=True)
                if parts.get('Snapshot', 0) > 6000:
                    raise RuntimeError('Snapshots exceed 6 KB/s for one guest')

    try:
        start(0)
        until('host is listening', lambda: (work / 'listening').exists())
        for i in range(1, count):
            start(i)
        until('everyone aboard one session', lambda: all(pilots(i) == count for i in range(count)))
        numbers = [number(i) for i in range(count)]
        if numbers[0] != 0 or len(set(numbers)) != count:
            raise RuntimeError(f'Pilot numbers {numbers}')
        time.sleep(12)
        measure('parked', 10)
        (work / 'go.fly').touch()
        until('two ships aloft', lambda: all('REACHED aloft' in (logs / f'{names[i]}.log').read_text(errors='replace') for i in (0, 1)))
        time.sleep(3)
        measure('flying', 15)

        if os.environ.get('CREW_SEE'):
            (work / 'go.look').touch()
            until('pictures taken', lambda: all('LOOKED' in (logs / f'{name}.log').read_text(errors='replace') for name in names))

        # Ships drop out of view with distance. Their pilots must not.
        (work / 'go.meet').touch()
        until('two pilots meet 2.5 km from their ships', lambda: all('REACHED home from 2500' in (logs / f'{names[i]}.log').read_text(errors='replace') for i in (2, 3)), 240)
        # A player started again later must not wait there alone.
        (work / 'go.meet').unlink()

        # Agreement of the shared clock, against this Mac's own.
        host = dict((round(t), t-float(p[0])) for t, p in lines(logs / 'crowd0.log', 'CLOCK'))
        settled = max(host) - 24
        for i in range(1, count):
            gaps = [abs(t-float(p[0])-host[round(t)]) for t, p in lines(logs / f'{names[i]}.log', 'CLOCK')
                    if round(t) in host and t > settled]
            gaps.sort()
            print(f'CROWD clock of pilot {i} is within {gaps[len(gaps)//2]*1000:.1f} ms of the host (worst {gaps[-1]*1000:.1f}) at {trip*1000:.0f} ms round trip', flush=True)
            if gaps[len(gaps)*9//10] > .02:
                raise RuntimeError('Clocks disagree by more than 20 ms')

        # Pilots are numbered as they arrive, not as they were started.
        before = total(0, numbers[1], 2)['Snapshot'][1]
        links[0].stall(5)
        time.sleep(7.5)
        sent = total(0, numbers[1], 2)['Snapshot'][1] - before
        age = float(lines(logs / 'crowd1.log', 'CLOCK')[-1][1][8])
        print(f'CROWD a 5 s stall cost {sent} snapshots over 7.5 s, not {7.5*15:.0f}, and the view is {age:.0f} ms old afterwards', flush=True)
        if sent > 60 or age > 1000*trip+250:
            raise RuntimeError('A stalled link did not recover with current state')

        links[2].damage('up')
        until('a corrupted link is closed', lambda: 'DROPPED' in (logs / 'crowd3.log').read_text(errors='replace'), 20)
        until('its pilot rejoins', lambda: all(pilots(i) == count for i in range(count)))
        if number(3) != numbers[3]:
            raise RuntimeError(f'Pilot {numbers[3]} came back as {number(3)}')
        # The old socket stays open at the host. The new one must win anyway.
        links[1].stall(60)
        players[2].kill()
        players[2].wait()
        links[1] = badlink.BadLink(('127.0.0.1', port), delay=trip/2)
        start(2, 'crowd2-again')
        begun = time.monotonic()
        until('a killed pilot is back', lambda: pilots(2, 'crowd2-again') == count)
        if number(2, 'crowd2-again') != numbers[2]:
            raise RuntimeError(f'Pilot {numbers[2]} came back as {number(2, "crowd2-again")}')
        print(f'CROWD a killed pilot kept number {numbers[2]} and was back {time.monotonic()-begun:.1f} s after its restart', flush=True)
        (work / 'go.end').touch()
        for i, child in players.items():
            if child.wait(timeout=30) != 0:
                raise RuntimeError(f'{names[i]} failed at the end')
        for line in (logs / 'crowd0.log').read_text(errors='replace').splitlines():
            if line.startswith('Crew link closed'):
                print(line, flush=True)
    finally:
        for child in players.values():
            if child.poll() is None:
                child.kill()
                child.wait()
        for link in links:
            link.close()


def soak(player, port, work, logs):
    """Everything that needs the shipped runtime but no second player."""
    child = launch(player, work, logs, 'soak', port)
    try:
        code = child.wait(timeout=600)
    finally:
        if child.poll() is None:
            child.kill()
            child.wait()
    text = (logs / 'soak.log').read_text(errors='replace')
    print('\n'.join(line for line in text.splitlines() if line.startswith('CREW ')))
    if code or 'CREW DONE soak' not in text:
        raise RuntimeError(f'Soak failed with {code}. Log in {logs}')


if __name__ == '__main__':
    # The two-player variants are the whole game. crowd is four players on bad
    # links. soak is fuzzing, sockets and many simulated pilots.
    pairs = {'pair': {}, 'matched': {'CREW_MATCHED': '1'}, 'reverse': {'CREW_REVERSE': '1'},
             'far': {'CREW_LINK': 'delay=.1,jitter=.02,loss=.005'}}
    wanted = sys.argv[1:] or ['pair']
    if set(wanted) - {*pairs, 'crowd', 'soak'}:
        sys.exit('usage: run.py [pair] [matched] [reverse] [far] [crowd] [soak]')
    # One slot covers the build and the players, so a busy machine cannot
    # throw a finished build away.
    held = slot()
    logs = Path(tempfile.mkdtemp(prefix='HeliopauseLogs.', dir=TEMP))
    print(f'Build and player logs in {logs}', flush=True)
    # Short paths keep Unity compiler sockets within the macOS length limit.
    try:
        with tempfile.TemporaryDirectory(prefix='Crew.', dir=TEMP) as scratch:
            work = Path(scratch)
            player, port = build(work, logs)
            for kind in wanted:
                run = work / kind
                run.mkdir()
                # Each check keeps its own player logs.
                (logs / kind).mkdir()
                if kind in pairs:
                    before = dict(os.environ)
                    os.environ.update(pairs[kind])
                    try:
                        pair(player, port, run, logs / kind)
                    finally:
                        os.environ.clear()
                        os.environ.update(before)
                    print(f'PASS Crew world sync, equipment, ship systems, flight, freight, rejoin and host loss, {kind}')
                elif kind == 'crowd':
                    crowd(player, port, run, logs / kind, 4)
                    print('PASS Four pilots on bad links')
                else:
                    soak(player, port, run, logs / kind)
                    print('PASS Soak, sockets and fuzzing')
    finally:
        held.__exit__(None, None, None)
