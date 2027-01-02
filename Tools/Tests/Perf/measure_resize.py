"""Replay the real Measure.Tick with scripted display and frame inputs, without Unity."""
from pathlib import Path
import subprocess
import sys
import tempfile

here = Path(__file__).resolve().parent
root = here.parents[2]
sys.path.insert(0, str(here.parent / "Logic"))
from run import sdk_folder, TEMP

TEMP.mkdir(parents=True, exist_ok=True)
with tempfile.TemporaryDirectory(dir=TEMP) as folder:
    sdk = sdk_folder(Path(folder))
    compiler = max(sdk.glob("sdk/8.*/Roslyn/bincore/csc.dll"))
    runtime = max(sdk.glob("shared/Microsoft.NETCore.App/8.*"))
    dotnet = sdk / "dotnet"
    subprocess.run([dotnet, compiler, "-noconfig", "-nostdlib", "-nologo", "-out:resize.dll",
                    *(f"-r:{dll}" for dll in runtime.glob("*.dll")),
                    root / "Assets/Heliopause/Runtime/Measure.cs", here / "MeasureResize.cs.in"],
                   cwd=folder, check=True)
    subprocess.run([dotnet, "exec", "--runtimeconfig", compiler.with_name("csc.runtimeconfig.json"),
                    "resize.dll"], cwd=folder, check=True)
