"""Replay PerfMega's 133 miners offline with the managed libraries used by Tools/Tests/Logic."""
import os
from pathlib import Path
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
sys.path.insert(0, str(HERE.parent / 'Logic'))
from run import libraries, sdk_folder

temp = ROOT / 'Temp'
temp.mkdir(exist_ok=True)
with tempfile.TemporaryDirectory(dir=temp) as folder:
    work = Path(folder)
    os.environ['TMPDIR'] = folder
    sdk = sdk_folder(work)
    lib = libraries(work)
    compiler = max(sdk.glob('sdk/8.*/Roslyn/bincore/csc.dll'))
    runtime = max(sdk.glob('shared/Microsoft.NETCore.App/8.*'))
    refs = [*runtime.glob('*.dll'), *lib.glob('Unity*.dll'), lib / 'Newtonsoft.Json.dll']
    if lib != work:
        for ref in refs:
            if ref.parent == lib:
                (work / ref.name).symlink_to(ref)
    # In the private copy expose the queue and replace native terrain work
    # with a deterministic clock. Leave wire decoding, order and replay intact.
    changes = {
        'CrewTerrain.cs': [('void Replay()', 'internal void Replay()'),
                           ('readonly Queue<GroundRecord> arrived', 'internal readonly Queue<GroundRecord> arrived'),
                           ('System.Diagnostics.Stopwatch replay', 'ReplayCheck replay')],
        'GroundLog.cs': [('Apply(record,settled);', 'ReplayCheck.Apply(record);')],
        'DugGround.cs': [('Shader.PropertyToID("_TubeOpening")', '0'),
                         ('Shader.PropertyToID("_TubeThickness")', '0')],
    }
    files = [HERE / 'ReplayCheck.cs.in']
    for path in (ROOT / 'Assets/Heliopause').rglob('*.cs'):
        if 'Editor' in path.parts:
            continue
        if path.name in changes:
            source = path.read_text()
            for old, new in changes[path.name]:
                assert source.count(old) == 1, old
                source = source.replace(old, new)
            path = work / path.name
            path.write_text(source)
        files.append(path)
    args = work / 'replay.rsp'
    args.write_text(''.join(f'-r:"{p}"\n' for p in refs) + ''.join(f'"{p}"\n' for p in files))
    dotnet = sdk / 'dotnet'
    subprocess.run([dotnet, compiler, '-noconfig', '-nostdlib', '-nologo', '-unsafe', '-warn:0',
                    '-main:Heliopause.ReplayCheck', '-out:replay.dll', f'@{args}'], cwd=work, check=True)
    subprocess.run([dotnet, 'exec', '--runtimeconfig', compiler.with_name('csc.runtimeconfig.json'),
                    'replay.dll'], cwd=work, check=True)
