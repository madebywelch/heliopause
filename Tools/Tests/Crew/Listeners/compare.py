"""Plain .NET, no Unity: every listener must get the same bytes from CrewHost as
from an older commit, on 1, 4 and 8 threads.

    compare.py <.NET 8 SDK folder> [commit, default 77739acad] [seconds, default 16]

Append --cadence after seconds to measure real 60 Hz updates against a
pre-staggering commit with CrewHost.PublishFrames and PublishFacts.

Unity and the rest of the game are stood in for by Stubs.cs.in. Times are printed
too, but only compare them on a quiet machine. Builds go to Temp/listeners.
"""
import re
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
WORK = ROOT / 'Temp/listeners'
# The moment of each list was changed on purpose, and with it the bytes. An older
# commit gets today's moments, so that only the work itself is compared.
OLD_MOMENT = 'list.Due=now+Rebuild*(.8+(reader&7)*.05);'
MOMENT = 'double moment=reader*.6180339887498949%1; list.Due=Rebuild*(Math.Floor(now/Rebuild-moment)+1+moment);'


def method(source, signature, name):
    at = source.index(signature)
    end = source.index('\n        }', at)
    return f'internal static CrewFrame {name}' + source[at+len(signature):end] + '\n        };\n'


def build(sdk, name, commit, cadence=False):
    def read(path):
        if commit is None:
            return (ROOT / path).read_text()
        return subprocess.check_output(['git', 'show', f'{commit}:{path}'], cwd=ROOT, text=True)

    out = WORK / name
    out.mkdir(parents=True, exist_ok=True)
    files = [HERE / 'Stubs.cs.in', HERE / 'Soak.cs.in']
    for part in 'Snapshot Interest Host Facts Wire Change Meter Place State Coordinates'.split():
        source = read(f'Assets/Heliopause/Runtime/Crew{part}.cs')
        if part == 'Interest':
            source = source.replace(OLD_MOMENT, MOMENT)
        if part == 'Host' and commit is None and not cadence:
            # Threads at 100 too, where the game keeps to one.
            source, found = re.subn(r'Crowd=\d+', 'Crowd=2', source)
            if found != 1:
                raise RuntimeError('Check Crowd in CrewHost')
        if part == 'Place':
            source = source[:source.index('    public sealed partial class CrewSession')] + '}\n'
        if part == 'Coordinates':
            source = source[:source.index('    public readonly partial struct LandingSite')] + '}\n'
            source = re.sub(r'public static LandingSite Landing[^;]*;', '', source)
        files.append(out / f'Crew{part}.cs')
        files[-1].write_text(source)
    soak, checks = read('Tools/Tests/Crew/NetSoak.cs'), read('Tools/Tests/Crew/NetChecks.cs')
    poses = (method(soak, 'static CrewFrame Truth', 'Spread') + method(soak, 'static CrewFrame Square', 'Square')
             + method(checks, 'internal static CrewFrame Parked', 'Parked')).replace('\n        };\ninternal', '\n        }\ninternal')
    files.append(out / 'Poses.cs')
    files[-1].write_text('using System; using UnityEngine; namespace Heliopause {\n'
                         'static class NetChecks { internal static CrewFrame Parked(int p,double e,double n) => Soak.Parked(p,e,n); }\n'
                         'static partial class Soak {' + poses + '}}\n')
    refs = next((sdk / 'packs/Microsoft.NETCore.App.Ref').iterdir()) / 'ref/net8.0'
    subprocess.run([sdk / 'dotnet', 'exec', next((sdk / 'sdk').iterdir()) / 'Roslyn/bincore/csc.dll', '-nologo',
                    '-optimize+', '-langversion:10', '-nowarn:CS0649,CS0169,CS0414', '-d:' + ('OLD' if commit else 'NEW'),
                    f'-out:{out}/soak.dll', *(f'-r:{dll}' for dll in refs.glob('*.dll')), *files], check=True)
    (out / 'soak.runtimeconfig.json').write_text(
        '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}')
    return out / 'soak.dll'


def main():
    sdk = Path(sys.argv[1]).resolve()
    commit = sys.argv[2] if len(sys.argv) > 2 else '77739acad'
    seconds = sys.argv[3] if len(sys.argv) > 3 else '16'
    if '--cadence' in sys.argv:
        for name, revision in [('old', commit), ('new', None)]:
            program = build(sdk, name, revision, cadence=True)
            for count in ('100', '300', '400'):
                print(name, count, flush=True)
                subprocess.run([sdk / 'dotnet', program, 'square', count, '1', seconds, 'cadence'], check=True)
        return
    old, new = build(sdk, 'old', commit), build(sdk, 'new', None)

    def run(program, *args):
        return subprocess.check_output([sdk / 'dotnet', program, *args, seconds], text=True)

    bad = 0
    for layout, count in [('square', '100'), ('square', '300'), ('mixed', '300'), ('passing', '100'), ('passing', '300')]:
        want = run(old, layout, count, '1')
        for threads in '148':
            same = run(new, layout, count, threads) == want
            bad += not same
            print(layout, count, 'on', threads, 'threads:', 'same bytes' if same else 'DIFFERENT BYTES', flush=True)
    sys.exit(bad != 0)


if __name__ == '__main__':
    main()
