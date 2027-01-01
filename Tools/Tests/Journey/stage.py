"""Install Journey checks only in a disposable test player project."""
from pathlib import Path
import shutil
import sys

here = Path(__file__).resolve().parent
runtime = Path(sys.argv[1]) / "Assets/Heliopause/Runtime"
for source in [*here.glob("*Checks.cs"), here / "JourneyRunner.cs"]:
    shutil.copy(source, runtime)

# Start as the editor does, unpaused on the deck. Continue must still run
# ShowDeparture on the second scene, where preview is true.
path = runtime / "Expedition.cs"
source = path.read_text()
guard = "Application.isEditor && Application.isBatchMode && !preview"
if source.count(guard) != 1:
    sys.exit("Cannot locate the editor batch start for Journey checks")
path.write_text(source.replace(guard, "(Application.isEditor || JourneyRunner.Active) && Application.isBatchMode && !preview"))
