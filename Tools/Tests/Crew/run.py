"""Run the Mac player pair outside the working project."""
import bisect
from concurrent.futures import ThreadPoolExecutor, as_completed
from contextlib import ExitStack
import math
import os
from pathlib import Path
import plistlib
import random
import re
import shutil
import signal
import socket
import subprocess
import sys
import tempfile
import time

TWO_GUESTS = ('serverpair', 'sedge', 'keepers')
LISTENERS = ('server', 'orerestart', *TWO_GUESTS)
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


def build(work, logs, instrument=None):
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

    verify.player_terrain(runtime, 'System.Environment.GetEnvironmentVariable("CREW_PART") is "wick" or "keepers" ? 1 : DefaultTerrain')
    # Never bind the regular game port from an automated test.
    with socket.socket() as probe:
        probe.bind(('127.0.0.1', 0))
        port = probe.getsockname()[1]
    if 'cases' in sys.argv[1:]:
        # Step only the case clock by hand for exact pack and reserve deltas.
        expedition = runtime / 'Expedition.cs'
        tick = 'weather.GetComponent<FloraField>()?.TickCases(calm);'
        expedition.write_text(expedition.read_text().replace(tick,
            'if(System.Environment.GetEnvironmentVariable("CREW_PART")!="cases") ' + tick))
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
    ore_restart = 'orerestart' in sys.argv[1:]
    if ore_restart:
        journal = runtime / 'GroundJournal.cs'
        if not (runtime / 'CrewGroundBook.cs').exists() or 'Entry.Award' not in (runtime / 'CrewGroundBook.cs').read_text():
            raise RuntimeError('orerestart requires the persistent award journal from hp-l8uba')
        # Time the actual durable flush on the same file as the two decisions.
        flush = '            stream.Flush(true);'
        book = runtime / 'CrewGroundBook.cs'
        after = 'if(CrewTerrain.Pays(slip))'
        if book.read_text().count(after) != 1:
            raise RuntimeError('CrewGroundBook.Decide moved')
        book.write_text(book.read_text().replace(after,
            'UnityEngine.Debug.Log($"CREW ORE award {id} Flush(true) {GroundLog.Order.File.LastFlushMs:F4} ms");\n            ' + after))
        source = journal.read_text()
        if flush not in source:
            raise RuntimeError('GroundJournal.Append flush moved')
        journal.write_text(source.replace(flush, """
            var watch=System.Diagnostics.Stopwatch.StartNew();
            stream.Flush(true);
            watch.Stop();
            LastFlushMs=watch.Elapsed.TotalMilliseconds;""", 1).replace(
            'void Append(MemoryStream bytes)', 'internal double LastFlushMs;\n        void Append(MemoryStream bytes)'))
    if instrument:
        instrument(runtime)

    version = (project / 'ProjectSettings/ProjectVersion.txt').read_text().split()[1]
    editor = os.environ.get('UNITY_EDITOR', f'/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity')
    app = work / 'Pilots.app'
    subprocess.run([editor, '-batchmode', '-nographics', '-disable-audio', '-quit', '-job-worker-count', '3', '-projectPath', project,
                    '-logFile', logs / 'build.log', '-executeMethod', 'Heliopause.TwoPilots.Build'],
                   env=dict(os.environ, TMPDIR=str(work), CREW_APP=str(app), CREW_ORE_RESTART=str(int(ore_restart))), check=True,
                   timeout=float(os.environ.get('UNITY_TIMEOUT', 1200)))
    # Unity can emit a working executable even when a Metal pass fails.
    _, _, failure, _ = verify.evidence(logs / 'build.log')
    if failure:
        raise RuntimeError(f'Crew fixture compile failed. {failure}')
    info = plistlib.loads((app / 'Contents/Info.plist').read_bytes())
    return app / 'Contents/MacOS' / info['CFBundleExecutable'], port


def launch(player, work, logs, role, port, name=None, seen=True, saves=None, workers=2, **extra):
    name = name or role
    temp = work / name
    temp.mkdir()
    env = dict(os.environ, TMPDIR=str(temp), CREW_RUN=str(work), CREW_ROLE=role, CREW_PORT=str(port),
               HELIOPAUSE_SAVE_ROOT=str(saves or temp / 'saves'), **extra)
    if extra.get("CREW_PART") == "regional":
        env["HELIOPAUSE_VARIED_LANDINGS"] = "1"
    # Pictures need a window on this Mac's desktop. Nothing else does.
    unseen = [] if os.environ.get('CREW_SEE') and seen else ['-batchmode', '-nographics']
    if role == 'load' or extra.get('CREW_PART') in LISTENERS and role == 'host':
        unseen = ['-batchmode', '-nographics', '-crew-server']
        if extra.get('CREW_PART') == 'orerestart':
            unseen.extend(['-crew-ground', work / 'ground.bin'])
    if extra.get('CREW_EARLYBOARD') or extra.get('CREW_FREIGHT'):
        unseen.append('-noaudio')
    # A small window of the guest leaves most of the captain's in sight, so neither stalls.
    wide, high = ('480', '300') if extra.get('CREW_HOSE') and role == 'guest' else ('1024', '640')
    return subprocess.Popen([player, *unseen, '-job-worker-count', str(workers), '-screen-width', wide,
                             '-screen-height', high, '-screen-fullscreen', '0', '-logFile', logs / (name+'.log')],
                            env=env, cwd=work, stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT)


PARTS = sorted(path.stem.removesuffix('Part').lower() for path in TEST.glob('*Part.cs'))


def hulls(part):
    """The ships of host and guest. Only two of one plan can board each other."""
    # CREW_LEGACY=1 python3 Tools/Tests/Crew/run.py pair restores the mixed fleet.
    if part in PARTS and os.getenv('CREW_LEGACY') != '1':
        return 'Swift', 'Swift'
    if part == 'wells':
        return 'Turnstone', 'Kestrel'
    if part in ('parked', 'first', 'pump', 'regional', 'steps'):
        return 'Swift', 'Swift'
    if os.getenv('CREW_MATCHED') == '1' or part in ('hold', 'freight', 'transit', *LISTENERS):
        return 'Dray', 'Dray'
    if part == 'homes' or os.getenv('CREW_LANDED') == '1' or os.getenv('CREW_PLANTS'):
        return 'Dray', 'Kestrel'
    return 'Kestrel', 'Kestrel'


def failure_logs(logs, part):
    # The release report outlives the Studio's temporary logs.
    for role in (('host', 'first', 'guest') if part in TWO_GUESTS else ('host', 'guest')):
        path = logs / (role + '.log')
        try:
            lines = path.read_text(errors='replace').splitlines()
            stages = [line for line in lines if line.startswith(('CREW PASS ', 'CREW FAIL '))]
            links = [line for line in lines if line.startswith(('CREW LINK ', 'Crew link closed.', 'Crew line restored'))]
            print(f'{role} last steps', *stages[-6:], *links[-3:], sep='\n', flush=True)
            if os.getenv('OUT'):
                shutil.copyfile(path, Path(os.environ['OUT']) / f'{part}-{role}.log')
        except OSError as error:
            print(f'Could not retain {role} log: {error}', flush=True)


def parallel_pair(player, work, logs, parts):
    # Reserve all ports together so no two parts draw the same one.
    with ExitStack() as stack:
        ports = {}
        for part in parts:
            probe = stack.enter_context(socket.socket())
            probe.bind(('127.0.0.1', 0))
            ports[part] = probe.getsockname()[1]
            (work / part).mkdir()
            (logs / part).mkdir()

    started = time.monotonic()
    failures = []
    with ThreadPoolExecutor(max_workers=len(parts)) as pool:
        runs = {pool.submit(pair, player, port, work / part, logs / part, part): part
                for part, port in ports.items()}
        for run in as_completed(runs):
            part = runs[run]
            elapsed = time.monotonic() - started
            try:
                run.result()
            except Exception as error:
                failures.append(part)
                print(f'FAIL {part} ({elapsed:.1f}s) {error}', flush=True)
                failure_logs(logs / part, part)
            else:
                print(f'PASS {part} ({elapsed:.1f}s)', flush=True)
    if failures:
        raise RuntimeError(f'Crew pair failed in {", ".join(failures)}. See {logs}')


def ore_restart(player, port, work, logs):
    deadline = time.monotonic() + float(os.environ.get('CREW_LIMIT', 720))
    for case in ('before', 'after', 'live', 'boxed', 'legacy'):
        guest_only = case in ('live', 'boxed')
        root = work / case
        root.mkdir()
        if case == 'legacy':
            shutil.copyfile(TEST / 'ground-69e287a2b.bin', root / 'ground.bin')
        running = {}

        def start(role, visit):
            name = f'{case}-{visit}-{role}'
            running[name] = launch(player, root, logs, role, port, name=name, seen=False,
                                   saves=root / (role + '-saves'), CREW_PART='orerestart',
                                   CREW_HULLS='Swift,Swift', HELIOPAUSE_SHIP='Swift',
                                   ORE_CASE=case, ORE_VISIT=str(visit))
            return name

        def wait(marker):
            while time.monotonic() < deadline:
                for name, child in running.items():
                    if child.poll() is not None:
                        raise RuntimeError(f'{name} exited before {marker} ({child.returncode})')
                if (root / marker).exists():
                    return
                time.sleep(.05)
            raise TimeoutError(f'{case} waiting for {marker}')

        def crash(name):
            child = running[name]
            child.kill()
            if child.wait(timeout=10) != -signal.SIGKILL:
                raise RuntimeError(f'{name} exited before the crash')
            del running[name]

        try:
            for visit in range(3):
                if not guest_only or visit == 0:
                    host = start('host', visit)
                    wait(f'listening-{visit}')
                guest = start('guest', visit)
                wait(f'checked-{visit}')
                if case != 'legacy' and (visit or case == 'after'):
                    wait('settled-0' if guest_only else f'settled-{visit}')
                crash(guest)
                if not guest_only or visit == 2:
                    crash(host)
            print(f'PASS ore restart {case}, two rejoins', flush=True)
        finally:
            for child in running.values():
                if child.poll() is None:
                    child.kill()
                child.wait(timeout=10)
            for path in sorted(logs.glob(case + '-*.log')):
                lines = path.read_text(errors='replace').splitlines()
                print(path.name, *[line for line in lines if line.startswith(('CREW ORE ', 'CREW FAIL '))],
                      *[line for line in lines if line.startswith('CREW PASS ')][-1:], sep='\n', flush=True)
                if os.getenv('OUT'):
                    shutil.copyfile(path, Path(os.environ['OUT']) / path.name)


def pair(player, port, work, logs, part=''):
    deadline = time.monotonic() + float(os.environ.get('CREW_LIMIT', 720))
    host_saves = None
    if os.getenv('CREW_PLANTS') == 'resume':
        # The first process exits before the host starts. Only its game saves
        # cross that boundary. The guest always gets a different directory.
        writer = launch(player, work, logs, 'host', port, name='writer', HELIOPAUSE_SHIP=hulls(part)[0], CREW_PLANTS='save')
        try:
            if writer.wait(timeout=deadline-time.monotonic()) != 0 or 'CREW DONE host' not in (logs / 'writer.log').read_text(errors='replace'):
                raise RuntimeError('The first host failed to save plant damage. See writer.log')
        finally:
            if writer.poll() is None:
                writer.kill()
                writer.wait()
        host_saves = work / 'writer' / 'saves'
    server_pair = part in TWO_GUESTS
    spoilt = 'delay=.001' if part == 'serverpair' else os.environ.get('CREW_LINK')
    link = badlink.BadLink(('127.0.0.1', port), **badlink.settings(spoilt)) if spoilt else None

    def stage(role):
        path = logs / (role + '.log')
        if path.exists():
            for line in reversed(path.read_text(errors='replace').splitlines()):
                if 'CREW ' in line:
                    return line
        return f'No crew stage recorded for {role}'

    def start(role):
        ships = hulls(part)
        return launch(player, work, logs, role, link.port if link and role == 'guest' else port,
                      saves=host_saves if role == 'host' else None,
                      CREW_PART=part, CREW_HULLS=','.join(ships), HELIOPAUSE_SHIP=ships[role == 'guest'])

    host = start('host')
    first = guest = second = None
    dropped = False
    interrupt = part == 'serverpair' or os.getenv('CREW_PLANTS') == 'resume'
    try:
        while time.monotonic() < deadline:
            if server_pair and first is None and (work / 'listening').exists():
                first = start('first')
            if guest is None and (work / ('first.joined' if server_pair else 'listening')).exists():
                guest = start('guest')
            if part == 'server' and second is None and (work / 'host.second').exists():
                second = launch(player, work, logs, 'guest', port, name='second', CREW_PART='server2',
                                CREW_HULLS='Dray,Dray', HELIOPAUSE_SHIP='Dray')
            if second and second.poll() is not None and (second.returncode or 'CREW DONE guest' not in
                    (logs / 'second.log').read_text(errors='replace')):
                raise RuntimeError(f'Second Dray failed. {stage("second")}')
            for role, child in (('host', host), ('first', first), ('guest', guest)):
                if child is None or child.poll() is None or (role == 'host' and dropped):
                    continue
                if part in ('', 'transit') and not dropped:
                    raise RuntimeError(f'{role} exited before host loss ({child.returncode}). {stage(role)}')
                if child.returncode or f'CREW DONE {role}' not in (logs / (role+'.log')).read_text(errors='replace'):
                    other = "guest" if role == "host" else "host"
                    raise RuntimeError(f'{role} exited with status {child.returncode}. {stage(role)} / {stage(other)}')
            if guest and all(child is None or child.returncode is not None for child in (host, first, guest, second)):
                return
            if interrupt and (work / 'guest.interrupt').exists() and (work / ('first.interrupt' if server_pair else 'host.interrupt')).exists():
                link.away(5 if server_pair else 1.5)
                interrupt = False
            if not dropped and (work / 'guest.drop').exists() and (work / 'host.drop').exists():
                host.kill()
                # Reaping a killed host can also stall with the Studio. Keep the pair deadline.
                if host.wait(timeout=max(0, deadline-time.monotonic())) != -signal.SIGKILL:
                    raise RuntimeError('Host exited before the simulated failure')
                dropped = True
            time.sleep(.1)
        raise TimeoutError(f'Crew test took too long. {stage("host")} / {stage("guest")}')
    finally:
        for child in (host, first, guest, second):
            if child is not None and child.poll() is None:
                child.kill()
                child.wait()
        if link:
            link.close()


def restart(player, port, work, logs, mode, hull='Dray', rig=False, load=''):
    """Keep only each pilot's saves across a graceful restart of both players."""
    deadline = time.monotonic() + float(os.environ.get('CREW_LIMIT', 480))
    phases = [('save', 'writer-'), ('resume', '')]
    if mode == 'CREW_FREIGHT' and not rig:
        phases.append(('paid', 'paid-'))
    for phase, prefix in phases:
        run = work / phase
        run.mkdir()
        if rig:
            prefix = hull + '-' + prefix

        def start(role):
            return launch(player, run, logs, role, port, name=prefix+role, seen=False, saves=work / role,
                          CREW_LOAD=load, HELIOPAUSE_SHIP=hull, CREW_HULLS=f'{hull},{hull}', CREW_MATCHED='1', CREW_RIG='1' if rig else '0', **{mode: phase})

        waiting = {'host': start('host')}
        joined = False
        try:
            while waiting:
                if time.monotonic() >= deadline:
                    raise TimeoutError(f'{mode} {phase} timed out waiting for {", ".join(waiting)}')
                if not joined and (run / 'listening').exists():
                    waiting['guest'] = start('guest')
                    joined = True
                for role, child in list(waiting.items()):
                    if child.poll() is None:
                        continue
                    path = logs / (prefix+role+'.log')
                    text = path.read_text(errors='replace') if path.exists() else ''
                    if not joined or child.returncode != 0 or 'CREW DONE '+role not in text:
                        detail = next((line for line in reversed(text.splitlines()) if line.startswith('CREW FAIL')), '')
                        raise RuntimeError(f'{phase} {role} exited before completing ({child.returncode}). {detail} See {path}')
                    del waiting[role]
                if waiting:
                    time.sleep(.1)
        finally:
            # Only failure or timeout leaves a child here. Normal host departure
            # is deliberate and the guest must finish its own return to title.
            for child in waiting.values():
                if child.poll() is None:
                    child.terminate()
            for child in waiting.values():
                child.wait(timeout=10)


def aboard(player, port, work, logs, flag, hull, seen=True):
    """Two players on one ship. CREW_HULL names another ship. A window that
    another one covers stalls, so seen=False leaves only the captain's."""
    hull = os.environ.get('CREW_HULL', hull)
    deadline = time.monotonic() + 300
    crew = [launch(player, work, logs, 'host', port, HELIOPAUSE_SHIP=hull, **{flag: '1'})]
    try:
        while time.monotonic() < deadline:
            if len(crew) == 1 and (work / 'listening').exists():
                crew.append(launch(player, work, logs, 'guest', port, seen=seen, HELIOPAUSE_SHIP=hull, **{flag: '1'}))
            if len(crew) == 2 and all(child.poll() is not None for child in crew) or any(child.poll() for child in crew):
                break
            time.sleep(.2)
        for role in ('host', 'guest'):
            text = (logs / (role + '.log')).read_text(errors='replace') if (logs / (role + '.log')).exists() else ''
            print('\n'.join(line for line in text.splitlines() if line.startswith('CREW ')))
            if 'CREW DONE ' + role not in text:
                raise RuntimeError(f'{role} did not finish')
    finally:
        for child in crew:
            if child.poll() is None:
                child.kill()
                child.wait()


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
                            HELIOPAUSE_SHIP='Dray' if i == 3 else 'Kestrel', CREW_COUNT=str(count))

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
        (work / 'go.talk').touch()
        said = lambda what, who: lambda: all(what in (logs / f'{name}.log').read_text(errors='replace') for name in who)
        until('four people hear only what is meant for them', said('all four at chat done', names))
        (work / 'go.fly').touch()
        until('two ships aloft', lambda: all('REACHED aloft' in (logs / f'{names[i]}.log').read_text(errors='replace') for i in (0, 1)))
        until('their pilots write in flight', said('REACHED the friend on the ground heard it', names[:2]))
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
        (work / 'go.stall').touch()
        time.sleep(7.5)
        sent = total(0, numbers[1], 2)['Snapshot'][1] - before
        age = float(lines(logs / 'crowd1.log', 'CLOCK')[-1][1][8])
        print(f'CROWD a 5 s stall cost {sent} snapshots over 7.5 s, not {7.5*15:.0f}, and the view is {age:.0f} ms old afterwards', flush=True)
        if sent > 60 or age > 1000*trip+250:
            raise RuntimeError('A stalled link did not recover with current state')

        until('no line is lost in a stall', said('CHAT nothing was left out', names))
        (work / 'go.stall').unlink()

        links[2].damage('up')
        # Broken framing costs the line and nothing else. A whole message that
        # breaks the format costs the visit. Either way the pilot gets back in.
        until('a corrupted link is closed', lambda: any(word in (logs / 'crowd3.log').read_text(errors='replace') for word in ('DROPPED', 'Crew line restored')), 20)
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
        (work / 'go.late').touch()
        until('a late friend reads the last lines of the party', said('CHAT DONE', names[:2] + ['crowd2-again', names[3]]))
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


def between(track, at):
    """Where someone was at a moment, from their own notes in order of time."""
    i = bisect.bisect_left(track, (at,))
    if i == 0 or i == len(track) or track[i][0]-track[i-1][0] > 1:
        return None
    a, b = track[i-1], track[i]
    u = (at-a[0]) / (b[0]-a[0])
    return tuple(p+u*(q-p) for p, q in zip(a[1:], b[1:]))


def truth(work, begun):
    """How far everybody was drawn from the way they really went, and how late.

    One player's picture against another player's own notes, on the clock they share.
    """
    ways, drawn = {}, []
    for path in sorted(work.glob('crowd*.notes')):
        for line in path.read_text().splitlines():
            what, *part = line.split()
            if len(part) != 6:
                continue
            row = tuple(float(p) for p in part[2:])
            if what == 'TRUTH':
                ways.setdefault((part[0], part[1]), []).append(row)
            elif row[0] >= begun:
                drawn.append((path.stem, part[0], part[1], row))
    for way in ways.values():
        way.sort()
    found = {}
    for viewer, peer, kind, (clock, *at) in drawn:
        way = ways.get((peer, kind))
        if not way:
            continue
        best = None
        # The nearest they came to the drawn place in the last three seconds.
        for n in range(-4, 61):
            real = between(way, clock-n*.05)
            if real and (best is None or math.dist(real, at) < best[0]):
                best = (math.dist(real, at), n*.05, viewer, peer, clock)
        if best:
            found.setdefault(kind, []).append(best)
    return found


def gathering(player, port, work, logs, count):
    """Many pilots at once, moving in every way there is, on home lines."""
    # Fibre, cable and a poor wireless corner. Round trip, jitter each way and
    # the share of pieces that have to be sent again.
    scale = float(os.environ.get('CREW_TRIP', 60)) / 60
    homes = [(.02, .004, .001), (.06, .01, .003), (.12, .03, .01)]
    links = [badlink.BadLink(('127.0.0.1', port), delay=scale*trip/2, jitter=scale*jitter, loss=loss, seed=i)
             for i in range(1, count) for trip, jitter, loss in [homes[i % 3]]]
    names = [f'crowd{i}' for i in range(count)]
    players = {}
    chance = random.Random(7)

    def text(i):
        path = logs / f'{names[i]}.log'
        return path.read_text(errors='replace') if path.exists() else ''

    def until(what, ready, limit):
        end = time.monotonic() + limit
        while not ready():
            if time.monotonic() > end:
                raise TimeoutError(f'Gathering waited for {what}. Logs in {logs}')
            for i, child in players.items():
                if child.poll() is not None:
                    failure = [line for line in text(i).splitlines() if 'FAIL' in line][-1:]
                    raise RuntimeError(f'{names[i]} exited with {child.returncode} before {what}. {failure} Logs in {logs}')
            time.sleep(.25)
        print(f'PASS gathering {what}', flush=True)

    def pilots(i):
        clocks = lines(logs / f'{names[i]}.log', 'CLOCK')
        return int(clocks[-1][1][4]) if clocks else 0

    def number(i):
        return int(lines(logs / f'{names[i]}.log', 'CLOCK')[-1][1][6])

    def start(i):
        # With CREW_SEE the host and two walkers get a window.
        players[i] = launch(player, work, logs, names[i], links[i-1].port if i else port, seen=i in (0, 2, 3), CREW_COUNT=str(count),
                            HELIOPAUSE_SHIP='Dray' if i in (3, 5, 6) else 'Kestrel')

    def again(i):
        """The same player starts the game anew."""
        old = logs / f'{names[i]}.log'
        old.rename(logs / f'{names[i]}-before.log')
        shutil.rmtree(work / names[i])
        start(i)

    def traffic():
        found = {}
        for at, part in lines(logs / 'crowd0.log', 'TRAFFIC'):
            found[int(part[0])] = (at, {key: [int(n) for n in value.split('/')] for key, value in (item.split('=') for item in part[1:])})
        return found

    def measure(label, seconds):
        before = traffic()
        time.sleep(seconds)
        after = traffic()
        everything = 0
        for i in range(1, count):
            peer = number(i)
            (t0, a), (t1, b) = before[peer], after[peer]
            parts = {key: (b[key][2]-a.get(key, [0]*4)[2])/(t1-t0) for key in b}
            up = sum((b[key][0]-a.get(key, [0]*4)[0])/(t1-t0) for key in b)
            total = sum(parts.values())
            everything += total
            print(f'GATHERING {label} {names[i]} down {total/1000:.2f} KB/s, up {up/1000:.2f}. Bytes/s '
                  + ' '.join(f'{key} {value:.0f}' for key, value in sorted(parts.items(), key=lambda p: -p[1]) if value > 20), flush=True)
        clocks = [p for _, p in lines(logs / 'crowd0.log', 'CLOCK')[-int(seconds):]]
        spent = sorted(float(p[12]) for p in clocks)
        frames = sorted(float(p[10]) for p in clocks)
        slowest = sorted(float(p[16]) for p in clocks)
        print(f'GATHERING {label} host sends {everything*8/1e6:.2f} Mbit/s in all and spends {sum(spent)/len(spent):.3f} ms a frame on the network, '
              f'{spent[-1]:.3f} at most, with frames of {frames[len(frames)//2]:.0f} ms. The slowest frame of a second is {slowest[len(slowest)//2]:.0f} ms, at worst {slowest[-1]:.0f}', flush=True)

    def tell(what, word, limit=60):
        """Ask everybody for the same report and wait for it."""
        had = {i: text(i).count(word) for i in range(count)}
        (work / ('go.'+what)).touch()
        end = time.monotonic() + limit
        while any(text(i).count(word) == had[i] for i in range(count)):
            if time.monotonic() > end:
                raise TimeoutError(f'No {what} from ' + ', '.join(names[i] for i in range(count) if text(i).count(word) == had[i]))
            time.sleep(.1)
        (work / ('go.'+what)).unlink()
        time.sleep(1)

    def watch():
        """Forget what was seen so far. Returns the time in the session."""
        tell('report', 'REPORTED')
        return float(lines(logs / 'crowd0.log', 'CLOCK')[-1][1][0])

    def smooth(label, begun, most=.02, kinds=()):
        """What everybody saw since then. A trike may have run into something by now, so name the kinds that must move."""
        marks = {i: len(lines(logs / f'{names[i]}.log', 'SMOOTH')) for i in range(count)}
        tell('report', 'REPORTED')
        rows = {}
        for i in range(count):
            for _, p in lines(logs / f'{names[i]}.log', 'SMOOTH')[marks[i]:]:
                kind, seen, still, jumps, worst, gone = p[1], int(p[3]), int(p[5]), int(p[7]), float(p[9]), int(p[15])
                row = rows.setdefault(kind, [0, 0, 0, 0.0, 0])
                row[0] += seen; row[1] += still; row[2] += jumps; row[3] = max(row[3], worst); row[4] += gone
                if still > .01*seen or jumps > .01*seen or gone:
                    print(f'GATHERING {label} {names[i]} sees pilot {" ".join(p)}', flush=True)
        for kind, (seen, still, jumps, worst, gone) in sorted(rows.items()):
            print(f'GATHERING {label} {kind}s in {seen} pictures: stood still in {100*still/max(1,seen):.2f}%, jumped in {100*jumps/max(1,seen):.2f}% by at most {worst:.2f} m, missing in {gone}', flush=True)
        for kind, off in sorted(truth(work, begun).items()):
            metres, late = sorted(p[0] for p in off), sorted(p[1] for p in off)
            print(f'GATHERING {label} {kind}s drawn {len(off)} times beside their own notes: {metres[len(off)//2]:.2f} m off their way, 99% within {metres[len(off)*99//100]:.2f}, '
                  f'worst {max(off)[0]:.2f} ({max(off)[2]} of pilot {max(off)[3]}). Behind by {late[len(off)//2]:.2f} s, 99% within {late[len(off)*99//100]:.2f}', flush=True)
        for kind, (seen, still, jumps, worst, gone) in rows.items():
            if still > most*seen or jumps > most*seen or gone > .001*seen+3*count:
                raise RuntimeError(f'{kind}s are not drawn smoothly, {label}')
        if set(kinds) - set(rows):
            raise RuntimeError(f'Only saw {sorted(rows)}')

    def agree(label, limit=30):
        """Everybody has the same world, or says what differs."""
        end = time.monotonic() + limit
        while True:
            marks = {i: len(lines(logs / f'{names[i]}.log', 'WORLD')) for i in range(count)}
            tell('world', 'COMPARED')
            facts = {}
            for i in range(count):
                for _, (key, value, *_) in lines(logs / f'{names[i]}.log', 'WORLD')[marks[i]:]:
                    facts.setdefault(key, {}).setdefault(value, []).append(names[i])
            differ = {key: values for key, values in facts.items() if len(values) > 1}
            if not differ:
                break
            if time.monotonic() > end:
                raise RuntimeError(f'Not the same world {label}: {differ}')
        print(f'PASS gathering everybody has the same world {label}: ' + ', '.join(f'{key} {next(iter(values))}' for key, values in facts.items() if not key.startswith('hull')), flush=True)

    def together(label, mark, but=()):
        """Nobody counted fewer pilots since the mark."""
        for k in range(count):
            fewest = min((int(p[4]) for _, p in lines(logs / f'{names[k]}.log', 'CLOCK')[mark[k]:]), default=count)
            if k not in but and fewest != count:
                raise RuntimeError(f'{names[k]} saw only {fewest} pilots {label}')

    def clocks():
        return {k: len(lines(logs / f'{names[k]}.log', 'CLOCK')) for k in range(count)}

    try:
        start(0)
        until('host is listening', lambda: (work / 'listening').exists(), 300)
        # Friends do not queue up to press Join.
        for i in range(1, count):
            start(i)
        until(f'all {count} in one session after joining together', lambda: all(pilots(i) == count for i in range(count)), 600)
        time.sleep(10)
        measure('parked', 10)
        (work / 'go.play').touch()
        until('everyone moving', lambda: all('REACHED moving' in text(i) for i in range(count)), 300)
        time.sleep(15)
        begun = watch()
        (work / 'go.mark').touch()
        measure('playing', 30)
        time.sleep(15)
        smooth('on home lines', begun, kinds=('walker', 'trike', 'ship'))
        agree('after craters, homes, a felled tree, a vehicle left behind, a shared place and a dent')

        if os.environ.get('CREW_SEE'):
            (work / 'go.look').touch()
            until('pictures taken', lambda: all('LOOKED' in text(i) for i in (0, 2, 3)), 120)

        # Every line goes silent now and then, for up to four seconds, and
        # nobody is cut off for that. Half of them may be silent at once.
        begun, mark = watch(), clocks()
        for _ in range(8):
            for link in chance.sample(links, len(links)//2):
                link.stall(chance.choice((.5, 1, 1.5, 2, 4)))
            time.sleep(6)
        smooth('with short dropouts', begun, .2)
        together('during short dropouts', mark)
        if any('Crew line restored' in text(i) for i in range(count)):
            raise RuntimeError('A short dropout broke a line')
        agree('after short dropouts')

        # Cut three lines, one after the other. Nobody may notice a departure.
        for i in (2, 5, 1):
            before, mark, restored = number(i), clocks(), text(i).count('Crew line restored')
            links[i-1].cut()
            until(f'{names[i]} is back after a cut line', lambda: text(i).count('Crew line restored') > restored, 30)
            print(f'GATHERING {names[i]}: ' + [line for line in text(i).splitlines() if 'Crew line restored' in line][-1], flush=True)
            time.sleep(3)
            if number(i) != before or pilots(i) != count:
                raise RuntimeError(f'{names[i]} came back as {number(i)} with {pilots(i)} pilots')
            together(f'while {names[i]} was away', mark)

        # The host's own router starts again. Everybody is away for eight
        # seconds and knocks at the same moment afterwards.
        mark, restored = clocks(), {i: text(i).count('Crew line restored') for i in range(count)}
        for link in links:
            link.away(8)
        # A home is taken down while nobody hears of it.
        (work / 'go.raze').touch()
        until('everybody is back after the host was away', lambda: all(text(i).count('Crew line restored') > restored[i] for i in range(1, count)), 45)
        waits = sorted(float(line.split('after ')[1].split()[0]) for i in range(1, count) for line in text(i).splitlines()[-4000:] if 'Crew line restored' in line)[-count+1:]
        print(f'GATHERING an outage of 8 s at the host cost {waits[0]:.1f} to {waits[-1]:.1f} s', flush=True)
        time.sleep(3)
        together('while the host was away', mark)
        agree('after every line was cut')

        # A rider leaves on purpose, in the middle of the others.
        (work / 'go.quit').touch()
        gone = players.pop(6)
        if gone.wait(timeout=60) != 0:
            raise RuntimeError('The rider failed to leave')
        rest = [i for i in range(count) if i != 6]
        until('a rider left and everybody else stayed', lambda: all(pilots(i) == count-1 for i in rest), 30)
        time.sleep(5)
        if any(pilots(i) != count-1 for i in rest):
            raise RuntimeError('Someone else went with the rider')
        (work / 'go.quit').unlink()

        # One player is killed. Both start again, as new visits.
        players[4].kill()
        players[4].wait()
        again(4)
        again(6)
        until('a killed player and the rider are back', lambda: all(pilots(i) == count for i in range(count)), 300)
        until('both moving', lambda: all('REACHED moving' in text(i) for i in (4, 6)), 300)
        time.sleep(15)
        agree('for those who came late')
        begun = watch()
        measure('after the rejoin', 20)
        time.sleep(float(os.environ.get('CREW_LONG', 30)))
        smooth('after the rejoin', begun)
        (work / 'go.end').touch()
        for i, child in players.items():
            if child.wait(timeout=60) != 0:
                raise RuntimeError(f'{names[i]} failed at the end')
        for line in text(0).splitlines():
            if line.startswith('Crew link closed'):
                print(line[:220], flush=True)
    finally:
        for child in players.values():
            if child.poll() is None:
                child.kill()
                child.wait()
        for link in links:
            link.close()


def soak(player, port, work, logs, role):
    """Everything that needs the shipped runtime but no second player."""
    child = launch(player, work, logs, role, port)
    try:
        code = child.wait(timeout=600)
    finally:
        if child.poll() is None:
            child.kill()
            child.wait()
    text = (logs / f'{role}.log').read_text(errors='replace')
    print('\n'.join(line for line in text.splitlines() if line.startswith('CREW ')))
    if code or f'CREW DONE {role}' not in text:
        raise RuntimeError(f'{role} failed with {code}. Log in {logs}')


if __name__ == '__main__':
    # The two-player variants are the whole game. crowd is four players on bad
    # links. soak is fuzzing, sockets and many simulated pilots.
    pairs = {'landed': {'CREW_LANDED': '1'}, 'matched': {'CREW_MATCHED': '1'}, 'reverse': {'CREW_REVERSE': '1'},
             'far': {'CREW_LINK': 'delay=.1,jitter=.02,loss=.005'}, 'plants': {'CREW_PLANTS': 'resume', 'CREW_LINK': 'delay=.001'}}
    wanted = sys.argv[1:] or ['pair']
    modes = (*LISTENERS, 'pair', 'wells', 'pump', *PARTS, *pairs,
             'earlyboard', 'heron', 'freightkeep', 'crowd', 'ten', 'slings', 'parked',
             'wick', 'cases', 'satellites', 'openings', 'touch', 'ladder', 'ladderkeep', 'cave', 'bread',
             'hose', 'seep', 'soak', 'movement')
    if set(wanted) - set(modes):
        sys.exit('usage: run.py ' + ' '.join(f'[{mode}]' for mode in modes))
    if 'wick' in wanted and not os.environ.get('CREW_SEE'):
        sys.exit('Wickwing drawing needs two windows. Set CREW_SEE')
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
                if kind in ('pair', 'wells', 'pump') or kind in PARTS:
                    parallel_pair(player, run, logs / kind, PARTS if kind == 'pair' else [kind])
                elif kind in pairs:
                    before = dict(os.environ)
                    os.environ.update(pairs[kind])
                    try:
                        pair(player, port, run, logs / kind)
                    finally:
                        os.environ.clear()
                        os.environ.update(before)
                    if kind == 'landed':
                        print('PASS Guest joins a host who continued on the ground')
                        continue
                    if kind == 'plants':
                        print('PASS Tree damage, plume loss and Panewort pressure after restart, late join, live play and rejoin')
                        continue
                    print(f'PASS Crew world sync, equipment, ship systems, flight, freight, rejoin and host loss, {kind}')
                elif kind == 'heron':
                    restart(player, port, run, logs / kind, 'CREW_HERON', 'Heron')
                    print('PASS Heron crew and restart')
                elif kind == 'freightkeep':
                    # Cases on the deck, then below Swift and on the crane of the Dray.
                    for hull, rig in (('Dray', False), ('Swift', True), ('Dray', True)):
                        hold = run / f'{hull}-{"rig" if rig else "deck"}'
                        hold.mkdir()
                        restart(player, port, hold, logs / kind, 'CREW_FREIGHT', hull, rig)
                        print(f'PASS Crew {hull} freight {"in its rig" if rig else "on deck"} and restart')
                elif kind == 'earlyboard':
                    restart(player, port, run, logs / kind, 'CREW_EARLYBOARD')
                    print('PASS Host boarded early and resumed the crew flight after both players restarted')
                elif kind == 'crowd':
                    crowd(player, port, run, logs / kind, 4)
                    print('PASS Four pilots on bad links')
                elif kind == 'slings':
                    aboard(player, port, run, logs / kind, 'CREW_SLINGS', 'Swift')
                    print('PASS Two players at the slings')
                elif kind == 'orerestart':
                    ore_restart(player, port, run, logs / kind)
                elif kind in LISTENERS:
                    try:
                        pair(player, port, run, logs / kind, kind)
                    finally:
                        failure_logs(logs / kind, kind)
                    if kind == 'keepers':
                        print('PASS Two guests race for one pair, claim a Reedhart and return')
                    if kind == 'serverpair':
                        print('PASS Two guests on a pilotless server, shared cells and reconnect')
                elif kind in ('cases', 'satellites'):
                    pair(player, port, run, logs / kind, kind)
                    for role in ('host', 'guest'):
                        lines = (logs / kind / (role + '.log')).read_text(errors='replace').splitlines()
                        print('\n'.join(line for line in lines if line.startswith('CREW PASS')))
                elif kind == 'parked':
                    pair(player, port, run, logs / kind, kind)
                    print('PASS Parked Dray on late join and reconnect, Swift and Dray swap for both pilots through Continue')
                elif kind in ('openings', 'wick'):
                    try:
                        pair(player, port, run, logs / kind, kind)
                    except Exception:
                        failure_logs(logs / kind, kind)
                        raise
                    for role in ('host', 'guest'):
                        text = (logs / kind / (role + '.log')).read_text(errors='replace')
                        print('\n'.join(line for line in text.splitlines() if line.startswith('CREW READ')))
                    print('PASS Wickwing late join' if kind == 'wick' else 'PASS Two players at a mat lid and a burrow')
                elif kind == 'touch':
                    aboard(player, port, run, logs / kind, 'CREW_TOUCH', 'Kestrel', seen=False)
                    print('PASS Each sees the hand of the other on the hatch plate, and the guest\'s on a drawer')
                elif kind == 'ladder':
                    aboard(player, port, run, logs / kind, 'CREW_LADDER', 'Dray', seen=False)
                    print('PASS The captain sees what his guest carries up the ladder')
                elif kind == 'bread':
                    restart(player, port, run, logs / kind, 'CREW_BREAD')
                    print('PASS One Cellarbread per crop and the same animals and packs after rejoin and restart')
                elif kind == 'cave':
                    restart(player, port, run, logs / kind, 'CREW_CAVE')
                    print('PASS Both pilots resume under the lava tube roof and agree on the floor')
                elif kind == 'ladderkeep':
                    for load in ('box', 'cell', 'kit'):
                        (run / load).mkdir()
                        (logs / kind / load).mkdir()
                        restart(player, port, run / load, logs / kind / load, 'CREW_LADDER_KEEP', load=load)
                        if load == 'cell':
                            for role in ('host', 'guest'):
                                log = (logs / kind / load / (role + '.log')).read_text(errors='replace')
                                for line in log.splitlines():
                                    if line.startswith('CREW READ returned cell'):
                                        print(role, line)
                        print(f'PASS Dray ladder restart with one {load}')
                elif kind == 'hose':
                    if not os.environ.get('CREW_SEE'):
                        raise RuntimeError('Both players of the hose check need a window. Set CREW_SEE')
                    aboard(player, port, run, logs / kind, 'CREW_HOSE', 'Kestrel')
                    print('PASS The captain sees and hears the hose of his guest')
                elif kind == 'seep':
                    aboard(player, port, run, logs / kind, 'CREW_SEEP', 'Kestrel', seen=False)
                    print('PASS A guest fills a canister and no gram is lost or paid twice')
                elif kind == 'ten':
                    count = int(os.environ.get('CREW_MANY', 10))
                    gathering(player, port, run, logs / kind, count)
                    print(f'PASS {count} pilots together')
                else:
                    soak(player, port, run, logs / kind, kind)
                    print(f'PASS {kind}')
    finally:
        held.__exit__(None, None, None)
