"""python3 Tools/Tests/Crew/Join/run.py with .NET 8 SDK. No Unity or sockets."""
from pathlib import Path
import subprocess
import tempfile

here = Path(__file__).resolve().parent
root = here.parents[3]
runtime = root / 'Assets/Heliopause/Runtime'


def part(file, start, end):
    source = (runtime / (file+'.cs')).read_text()
    a = source.index(start)
    return source[a:source.index(end, a)]


# Keep the actual scheduler, budget and compression loops in the test.
with tempfile.TemporaryDirectory(dir=root) as work:
    folder = Path(work)
    (folder/"NuGet.Config").write_text("<configuration><packageSources><clear/></packageSources></configuration>")
    (folder/'Join.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><TargetFramework>net8.0</TargetFramework><OutputType>Exe</OutputType>
<ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>''')
    (folder/'Run.cs').write_text((here/'Run.cs').read_text())
    (folder/'Runtime.cs').write_text('\n'.join([
        'using System.IO.Compression;',
        part('CrewFacts', 'internal sealed class CrewBudget', '// The newest record'),
        'static partial class Run {',
        part('CrewHost', 'const double SnapshotInterval', 'internal const float JoinTimeout'),
        part('CrewHost', 'internal sealed class History', '\n    }'),
        '}',
        'static class OceanWorld { internal const int Ochre=1; }',
        part('FloraTread', 'internal sealed partial class FloraTread', 'bool shared;'),
        part('FloraTread', 'static ushort Span', '// Independent'),
        part('FloraTread', 'static int Lifetime', '// Drop'),
        part('FloraTread', 'internal void Write(List<byte[]>', '// Every length'),
        '}']))
    subprocess.run(['dotnet','run','-c','Release','--project',work],check=True)
