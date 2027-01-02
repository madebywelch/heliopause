"""Ship contacts of two builds in plain .NET: the same blows, and what they cost.

python3 -B Tools/Tests/Crew/Contacts/compare.py <old commit> --dotnet <dotnet> --unity <folder with UnityEngine.CoreModule.dll>

Times come from .NET on this computer, not from the game. Counts hold anywhere.
"""
import argparse
import pathlib
import subprocess
import tempfile

ROOT = pathlib.Path(__file__).resolve().parents[4]
RUNTIME = 'Assets/Heliopause/Runtime/'
# Counter, then the line it goes in front of, in both builds.
MARKS = {
    'Visit(a.Pilot,b.Pilot);': 'if(!b.Ready || b.World!=a.World || b.Low>a.High) break;',
    'Stepped++;': 'bool struck=pair.Step(',
    'Swept++;': 'var inv=Inverse(rotation);',
    'Boxes++;': 'var gap=Abs(mid-a.center)-reach-a.extents;',
    'Axes++;': 'var offset=origin-a.center;',
}


def cut(text, start, end):
    at = text.index(start)
    return text[at:text.index(end, at)]


def contacts(text, name, build):
    """Everything up to the sending of a blow, which Crowd.cs records instead."""
    for counter, line in MARKS.items():
        if build == 0 and counter.startswith('Visit(') and line not in text:
            # Older builds compared every roster pair before there was a sweep.
            counter, line = 'Looked++;', 'var a=pilots[i];'
        if text.count(line) != 1:
            raise SystemExit(f'Check {name} {line}')
        text = text.replace(line, f'Count.{counter} {line}')
    text = text[:text.index('        void Deliver(')] + '    }\n}\n'
    return text.replace('namespace Heliopause', f'namespace Heliopause.{name}')


def main():
    options = argparse.ArgumentParser()
    options.add_argument('old')
    options.add_argument('--dotnet', required=True)
    options.add_argument('--unity', required=True)
    options.add_argument('--swift', action='store_true', help='Swift only, counts without timings')
    options.add_argument('--passes', type=int, default=8000)
    options = options.parse_args()
    sdk = pathlib.Path(options.dotnet).resolve().parent
    compiler = sorted(sdk.glob('sdk/*/Roslyn/bincore/csc.dll'))[-1]
    runtime = sorted(sdk.glob('shared/Microsoft.NETCore.App/*'))[-1]
    unity = pathlib.Path(options.unity).resolve() / 'UnityEngine.CoreModule.dll'
    old = subprocess.check_output(['git', 'show', f'{options.old}:{RUNTIME}CrewContacts.cs'], cwd=ROOT, text=True)
    places = (ROOT / RUNTIME / 'CrewCoordinates.cs').read_text()
    hull = (ROOT / RUNTIME / 'KestrelHull.cs').read_text()
    with tempfile.TemporaryDirectory() as folder:
        folder = pathlib.Path(folder)
        (folder / 'Before.cs').write_text(contacts(old, 'Before', 0))
        (folder / 'After.cs').write_text(contacts((ROOT / RUNTIME / 'CrewContacts.cs').read_text(), 'After', 1))
        landing = cut(places, '        public static LandingSite Landing', '        public static float Distance')
        start = places[:places.index('        // The same frame, looking at something')].replace(landing, '')
        (folder / 'Places.cs').write_text(
            start + cut(places, '        static bool Translate(in CrewFrame', '    public readonly partial struct LandingSite') + '}\n')
        (folder / 'Hull.cs').write_text(hull)
        (folder / 'run.runtimeconfig.json').write_text(
            '{"runtimeOptions":{"framework":{"name":"Microsoft.NETCore.App","version":"%s"}}}' % runtime.name)
        (folder / unity.name).symlink_to(unity)
        libraries = [dll for dll in runtime.glob('*.dll') if dll.name.startswith(('System.', 'netstandard', 'mscorlib.')) and 'Native' not in dll.name]
        sources = [ROOT / 'Tools/Tests/Crew/Contacts/Crowd.cs', *(folder / f'{name}.cs' for name in ('Before', 'After', 'Places', 'Hull'))]
        (folder / 'run.rsp').write_text('\n'.join([
            '-nologo', '-nostdlib', '-optimize+', '-langversion:latest', '-nowarn:0649,0169,0414,0219,1701,1702',
            *(f'-r:"{dll}"' for dll in [*libraries, unity]), f'-out:"{folder / "run.dll"}"', *(f'"{path}"' for path in sources)]))
        if subprocess.run([options.dotnet, compiler, '-noconfig', f'@{folder / "run.rsp"}']).returncode:
            raise SystemExit('The comparison does not compile')
        runs = [subprocess.Popen([options.dotnet, 'exec', '--runtimeconfig', folder / 'run.runtimeconfig.json', folder / 'run.dll',
                                  ROOT / 'Assets/Heliopause/Models/Resources/SwiftPlan.json', part, str(options.passes)],
                                 stdout=subprocess.PIPE, text=True) for part in (('swift',) if options.swift else ('passes', 'square', 'spread'))]
        for run in runs:
            print(run.communicate()[0], end='')
        if any(run.returncode for run in runs):
            raise SystemExit('Old and new differ')


if __name__ == '__main__':
    main()
