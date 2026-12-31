"""Stage PerfRoute in build.sh's disposable Windows project only."""
from pathlib import Path
import shutil
import sys

tools = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(tools / "Tests"))
import verify


def replace(path, old, new):
    text = path.read_text()
    if text.count(old) != 1:
        raise RuntimeError(f"Expected one {old!r} in {path}")
    path.write_text(text.replace(old, new))


project = Path(sys.argv[1])
runtime = project / "Assets/Heliopause/Runtime"
route = runtime / "PerfRoute.cs"
shutil.copy(tools / "Tests/Perf/PerfRoute.cs", route)
verify.player_terrain(runtime, "PerfRoute.Terrain(DefaultTerrain)")
replace(runtime / "Furrow.cs", "ImpactField.Lay(", "PerfRoute.Cut(")
settings = project / "ProjectSettings/ProjectSettings.asset"
name = "HeliopauseWin" + sys.argv[2]
replace(settings, "productName: Heliopause\n", f"productName: {name}\n")
replace(settings, "Standalone: com.madebywelch.heliopause\n", f"Standalone: com.madebywelch.{name.lower()}\n")
if "enableFrameTimingStats: 0" in settings.read_text():
    replace(settings, "enableFrameTimingStats: 0", "enableFrameTimingStats: 1")
if sys.argv[2] == "Record":
    # Keep PipelineRecorder as the sole trace owner. Look around the cabin
    # before lift and finish normally after landing, before the digging tests.
    replace(route, '\n            Leg("lift");', '''
            Leg("cabin");
            Sit(Expedition.Station.Walking);
            Stand(new Vector3(0,.05f,3),0);
            yield return For(7,t=>Face(t/7*360,4+14*Mathf.Sin(t)));
            Leg("lift");''')
    replace(route, 'Snapshot("landing");', 'Snapshot("landing");\n            if(Wants("settle")) yield break;')
