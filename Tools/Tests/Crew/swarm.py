"""Drive a private Crew listener from one headless Crew test build on a Studio."""
import argparse
import os
from pathlib import Path
import subprocess
import tempfile

import run


def launch(player, work, address, port, count, mix, layout, seconds, first=0, total=None):
    # Pilots first to first+count-1 of a crowd of total. The rest run in other processes.
    name = f'swarm-{first}' if first else 'swarm'
    env = dict(os.environ, CREW_ROLE='swarm', CREW_PORT=str(port), SWARM_ADDRESS=address,
               SWARM_TRAFFIC=str(work / ('traffic' + name[5:] + '.csv')),
               SWARM_COUNT=str(count), SWARM_FIRST=str(first), SWARM_TOTAL=str(total or count), SWARM_MIX=mix, SWARM_LAYOUT=layout, SWARM_SECONDS=str(seconds),
               HELIOPAUSE_SAVE_ROOT=str(work / (name + '-saves')))
    return subprocess.Popen([player, '-batchmode', '-nographics', '-crew-server', '-job-worker-count', '2',
                             '-logFile', work / (name + '.log')], env=env, cwd=work, stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('count', type=int)
    parser.add_argument('--address', default='127.0.0.1')
    parser.add_argument('--port', type=int, default=47835)
    parser.add_argument('--mix', default='1,1,1', help='relative counts of runners, miners, Swift pilots')
    parser.add_argument('--layout', choices=['square', 'spread'], default='square')
    parser.add_argument('--seconds', type=int, default=120)
    args = parser.parse_args()
    mix = list(map(int, args.mix.split(',')))
    if len(mix) != 3 or min(mix) < 0 or sum(mix) == 0 or not 1 <= args.count <= 800 or args.seconds < 1:
        parser.error('expected 1..800 pilots, positive duration and three nonnegative weights with positive sum')
    with run.verify.unity_slot(), tempfile.TemporaryDirectory(prefix='Bots.', dir=run.TEMP) as scratch:
        work = Path(scratch)
        player, _ = run.build(work, work)
        bots = launch(player, work, **vars(args))
        try:
            bots.wait(timeout=args.seconds+150)
        finally:
            if bots.poll() is None:
                bots.kill()
                bots.wait()
        lines = (work / 'swarm.log').read_text(errors='replace').splitlines()
        for line in lines:
            if line.startswith('SWARM ') or 'Exception' in line:
                print(line)
        if bots.returncode or not any(line.startswith('SWARM ') and 'lost' not in line for line in lines):
            raise RuntimeError('swarm did not finish')


if __name__ == '__main__':
    main()
