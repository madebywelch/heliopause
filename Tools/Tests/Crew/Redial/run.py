"""python3 Tools/Tests/Crew/Redial/run.py with .NET 8. Virtual time, no network."""
from pathlib import Path
import subprocess
import tempfile

here = Path(__file__).resolve().parent
root = here.parents[3]
runtime = root / 'Assets/Heliopause/Runtime'
source = (runtime/'CrewReturn.cs').read_text()


def section(start, end):
    a = source.index(start)
    return source[a:source.index(end, a)]


with tempfile.TemporaryDirectory(dir=root) as work:
    folder = Path(work)
    (folder/'NuGet.Config').write_text('<configuration><packageSources><clear/></packageSources></configuration>')
    (folder/'Redial.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><TargetFramework>net8.0</TargetFramework><OutputType>Exe</OutputType>
<ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>''')
    (folder/'Run.cs').write_text((here/'Run.cs').read_text())
    (folder/'Transport.cs').write_text((runtime/'CrewTransport.cs').read_text())
    (folder/'Policy.cs').write_text('static partial class Run {\n' +
        section('const double SeatKept', 'internal bool Absent') +
        section('const double Patience', '// Guest.') + '}')
    subprocess.run(['dotnet','run','-c','Release','--project',work],check=True)
