"""Measure rendered home walks with a headless guest on a dedicated machine."""
import os
from pathlib import Path
import shutil
import sys
import tempfile

here = Path(__file__).resolve().parent
sys.path.insert(0, str(here.parents[1] / 'Crew'))
import run

# Stage the probe beside TwoPilots in the disposable project only.
with run.verify.unity_slot(), tempfile.TemporaryDirectory(prefix='Lit.', dir=run.TEMP) as scratch:
    work = Path(scratch)
    logs = Path(os.environ['OUT'])
    run.TEST = shutil.copytree(run.TEST, work / 'Crew')
    shutil.copyfile(here / 'LitWalk.cs', run.TEST / 'LitWalk.cs')
    runner = run.TEST / 'TwoPilots.cs'
    entry = 'if(Part=="openings")'
    source = runner.read_text()
    if source.count(entry) != 1:
        raise RuntimeError('Crew entry changed')
    runner.write_text(source.replace(entry, 'if(Part=="lit") { yield return LitWalk(); yield break; }\n            '+entry))
    # BlindBuild strips all shaders unless the editor also sees CREW_SEE.
    os.environ["CREW_SEE"] = str(logs)
    player, port = run.build(work, logs)
    launch = run.launch

    def single_window(player, work, logs, role, port, **kwargs):
        return launch(player, work, logs, role, port, seen=role == 'host', **kwargs)

    run.launch = single_window
    for size in ('512', '2000'):
        (work / size).mkdir()
        (logs / size).mkdir()
        os.environ['LIT_PARTS'] = size
        run.pair(player, port, work / size, logs / size, 'lit')
        for line in (logs / size / 'host.log').read_text(errors='replace').splitlines():
            if line.startswith('LIT '):
                print(line, flush=True)
