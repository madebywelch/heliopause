"""Film and connection check on a shared Studio. No server benchmark."""
import os
from pathlib import Path
import platform
import shutil
import subprocess
import tempfile
import time

import run
from serverload import read, stop
import swarm


def install(runtime):
    shutil.copyfile(run.TEST/'JointFilm.cs.in', runtime/'JointFilm.cs')
    fixture = runtime/'TwoPilots.cs'
    source = fixture.read_text()
    marker = '            SpoilAir();\n            InputSystem.settings.updateMode'
    if source.count(marker) != 1:
        raise RuntimeError('TwoPilots startup changed')
    fixture.write_text(source.replace(marker, '''            if(Part=="joint") { yield return JointFilm(); yield break; }
''' + marker))


def wait_for(test, processes, seconds):
    deadline = time.monotonic()+seconds
    while not test():
        if time.monotonic()>deadline or any(p.poll() is not None for p in processes):
            raise RuntimeError('joint run timed out or a player exited')
        time.sleep(.5)


def main():
    out = Path(os.environ['OUT'])/'joint'
    out.mkdir()
    (out/'shots').mkdir()
    os.environ['CREW_SEE'] = str(out)
    print(platform.node(), platform.platform(), subprocess.check_output(
        ['sysctl','-n','machdep.cpu.brand_string'], text=True).strip(), flush=True)
    with run.verify.unity_slot(), tempfile.TemporaryDirectory(prefix='Joint.',dir=run.TEMP) as tmp:
        work = Path(tmp)
        server = observer = bots = None
        try:
            player, port = run.build(work,out,install)
            server = run.launch(player,out,out,'load',port,name='server')
            wait_for(lambda: 'Crew server listening' in read(out/'server.log'),[server],90)
            observer = run.launch(player,out,out,'guest',port,CREW_PART='joint',
                                  CREW_HULLS='Swift,Swift',HELIOPAUSE_SHIP='Swift')
            wait_for(lambda: (out/'ready').exists(),[server,observer],210)
            bots = swarm.launch(player,out,'127.0.0.1',port,9,'1,1,1','film',600)
            wait_for(lambda: bots.poll() is not None,[server,observer],700)
            (out/'finished').touch()
            observer.wait(timeout=30)
            if bots.returncode or observer.returncode or 'JOINT final' not in read(out/'guest.log'):
                raise RuntimeError('incomplete film run')
        finally:
            for p in (bots,observer,server):
                stop(p)
            for name in ['build','server','guest','swarm']:
                for line in read(out/(name+'.log')).splitlines():
                    if line.startswith(('JOINT ','SWARM ','CREW ')) or 'error CS' in line or 'Exception' in line:
                        print(line[:500], flush=True)


if __name__ == '__main__':
    main()
