"""Plain .NET, no Unity: two servers share a planet and hand over walkers, ships
with crews and a hole on the border, while one of them is stopped again and again.

    run.py <.NET 8 SDK folder> [crossings, default 1000] [seed, default 1]

CrewHost, its lists and snapshots are the game's. Book, judges and handover
follow hp-68sdw and exist only in Border.cs.in. The last runs leave out one
check of the book each and have to fail. Builds go to Temp/border.
"""
import re
import subprocess
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
WORK = ROOT / 'Temp/border'
sys.path.insert(0, str(HERE.parent / 'Listeners'))
from compare import method  # noqa: E402


def build(sdk):
    def read(path):
        return (ROOT / path).read_text()

    WORK.mkdir(parents=True, exist_ok=True)
    files = [HERE.parent / 'Listeners/Stubs.cs.in', HERE / 'Border.cs.in']
    for part in 'Snapshot Interest Host Facts Wire Change Meter Place State Coordinates'.split():
        source = read(f'Assets/Heliopause/Runtime/Crew{part}.cs')
        if part == 'Place':
            source = source[:source.index('    public sealed partial class CrewSession')] + '}\n'
        if part == 'Coordinates':
            source = source[:source.index('    public readonly partial struct LandingSite')] + '}\n'
            source = re.sub(r'public static LandingSite Landing[^;]*;', '', source)
        files.append(WORK / f'Crew{part}.cs')
        files[-1].write_text(source)
    parked = method(read('Tools/Tests/Crew/NetChecks.cs'), 'internal static CrewFrame Parked', 'Parked')
    files.append(WORK / 'Poses.cs')
    files[-1].write_text('using System; using UnityEngine; namespace Heliopause { static class NetChecks {' + parked + '}}\n')
    refs = next((sdk / 'packs/Microsoft.NETCore.App.Ref').iterdir()) / 'ref/net8.0'
    done = subprocess.run([sdk / 'dotnet', 'exec', next((sdk / 'sdk').iterdir()) / 'Roslyn/bincore/csc.dll', '-nologo',
                    '-optimize+', '-langversion:10', '-nowarn:CS0649,CS0169,CS0414', '-d:NEW',
                    f'-out:{WORK}/border.dll', *(f'-r:{dll}' for dll in refs.glob('*.dll')), *files])
    if done.returncode:
        sys.exit('The trial does not compile')
    (WORK / 'border.runtimeconfig.json').write_text(
        '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}')
    return WORK / 'border.dll'


def main():
    sdk = Path(sys.argv[1]).resolve()
    crossings = sys.argv[2] if len(sys.argv) > 2 else '1000'
    seed = sys.argv[3] if len(sys.argv) > 3 else '1'
    program = build(sdk)
    runs = [(broken, subprocess.Popen([sdk / 'dotnet', program, crossings, seed, slack, stop, *([broken] if broken else [])],
                                      stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True))
            for slack, stop, broken in [('0', 'run', ''), ('0', 'stop', ''), ('64', 'stop', ''), ('0', 'stop', 'epoch'), ('0', 'stop', 'number')]]
    bad = 0
    for broken, run in runs:
        print(run.communicate()[0], end='')
        good = run.returncode == (2 if broken else 0)
        bad += not good
        print('as it should be' if good else 'NOT AS IT SHOULD BE', end='\n\n', flush=True)
    sys.exit(bad != 0)


if __name__ == '__main__':
    main()
