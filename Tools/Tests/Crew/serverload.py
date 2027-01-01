"""Studio only. A fresh unpiloted server and one swarm per population."""
import argparse
import math
import os
from pathlib import Path
import platform
import socket
import statistics
import subprocess
import tempfile
import time

import run
import swarm
import tickprofile


def instrument(runtime, profile=False):
    # Only in run.build's disposable copy. Time the work inside CrewServer.Update,
    # excluding frame pacing, logging and the independent transport worker.
    server = runtime / 'CrewServer.cs'
    source = server.read_text()
    for old, new in [
        ('        void Update()', '''        System.IO.StreamWriter samples;
        void Update()'''),
        ('            session.Tick();', '''            if(samples==null)
            {
                samples=new System.IO.StreamWriter(Environment.GetEnvironmentVariable("SWARM_TICKS"));
                Debug.Log($"LOAD build={Instruments.BuildNumber} upload={CrewLimits.Upload} terrain={ReliefMap.Revision}");
            }
            double began=CrewTransport.Now;
            session.Tick();'''),
        ('            session.Present(Time.unscaledDeltaTime);', '''            session.Present(Time.unscaledDeltaTime);
            double ms=1000*(CrewTransport.Now-began);
            samples.WriteLine(FormattableString.Invariant($"{began:F6} {ms:F6} {session.Pilots.Length} {GroundLog.Order.Count} {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}"));
            if(Time.frameCount%30==0) samples.Flush();''')]:
        if source.count(old) != 1:
            raise RuntimeError('CrewServer changed')
        source = source.replace(old, new)
    server.write_text(source)
    if profile:
        tickprofile.instrument(runtime)


def read(path):
    return path.read_text(errors='replace') if path.exists() else ''


def stop(proc):
    if proc is None or proc.poll() is not None:
        return
    proc.terminate()
    try:
        proc.wait(timeout=5)
    except subprocess.TimeoutExpired:
        proc.kill()
        proc.wait()


def step(player, work, port, count, layout, seconds, shares_only=False):
    directory = work / f'{layout}-{count}'
    directory.mkdir()
    log = directory / 'server.log'
    ticks = directory / 'ticks.txt'
    botlog = directory / 'swarm.log'
    server = bots = None
    memory = []
    try:
        server = run.launch(player, directory, directory, 'load', port, name='server',
                            SWARM_TICKS=str(ticks))
        deadline = time.monotonic()+90
        while 'Crew server listening' not in read(log):
            if server.poll() is not None or time.monotonic()>deadline:
                raise RuntimeError('listener failed')
            time.sleep(.25)
        bots = swarm.launch(player, directory, '127.0.0.1', port, count, '1,1,1', layout, seconds)
        deadline = time.monotonic()+seconds+150
        while bots.poll() is None:
            if time.monotonic()>deadline or server.poll() is not None:
                raise RuntimeError('server stopped or bots timed out')
            memory.append((time.time()*1000, int(subprocess.check_output(['ps','-o','rss=','-p',str(server.pid)]))))
            time.sleep(1)
        time.sleep(1)
    finally:
        stop(bots)
        stop(server)
        for path in [log, botlog]:
            for line in read(path).splitlines():
                if line.startswith(('LOAD ', 'SWARM ', 'Crew join refused')) or 'Exception' in line:
                    print(line, flush=True)
    result = next(line for line in read(botlog).splitlines() if line.startswith('SWARM ') and 'lost' not in line)
    start,end,down,up,near,far,asked,receipts,moved,lost,gap = map(float,result.split()[1:])
    rows = [list(map(float,line.split())) for line in read(ticks).splitlines()]
    window = [row for row in rows if start<=row[0]<end]
    elapsed = end-start
    if not window or window[-1][0]-window[0][0]<elapsed-.5:
        raise RuntimeError('incomplete tick window')
    if len(window[0]) > 5:
        if shares_only:
            print('PROFILE shared', layout, count, 'pilots, requests', asked, 'receipts', receipts,
                  'new records', window[-1][3]-window[0][3], 'lost', max(lost,count-min(row[2] for row in window)))
        tickprofile.report(window, shares_only)
        if shares_only:
            return True
    values = sorted(row[1] for row in window)
    p99 = values[math.ceil(len(values)*.99)-1]
    lost = max(lost,count-min(row[2] for row in window))
    records = window[-1][3]-window[0][3]
    rss = max(kb for t,kb in memory if window[0][4]<=t<=window[-1][4])/1024
    scale = 1000*elapsed*count
    passed = p99<16.7 and not lost and max(near,far)<=.5
    print(f'RESULT {layout} {count} {len(values)/elapsed:.2f} {statistics.mean(values):.3f} {p99:.3f} '
          f'{values[-1]:.3f} {rss:.1f} {down/scale:.2f} {up/scale:.2f} {near:.4f} {far:.4f} '
          f'{asked:g} {receipts:g} {moved:g} {records:g} {lost:g} {gap:.4f} {passed}', flush=True)
    return passed


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--smoke', action='store_true')
    mode.add_argument('--profile', action='store_true', help='profile only 25 mixed pilots per layout')
    args = parser.parse_args()
    shared = os.getenv('HELIOPAUSE_SHARED')!='0'
    shares_only = shared and args.profile
    if shared and not (args.smoke or args.profile):
        parser.error('timing needs HELIOPAUSE_SHARED=0')
    print(platform.node(),platform.platform(),subprocess.check_output(['sysctl','-n','machdep.cpu.brand_string']).decode().strip(),
          'seed=151023, 60 Hz, 2 job workers each, loopback, 1:1:1, warmup 15s, sample', 5 if args.smoke else 120, flush=True)
    with run.verify.unity_slot(), tempfile.TemporaryDirectory(prefix='Load.', dir=run.TEMP) as scratch:
        work = Path(scratch)
        logs = Path(tempfile.mkdtemp(prefix='serverload-', dir=os.environ['OUT']))
        try:
            player, _ = run.build(work, logs, lambda runtime: instrument(runtime, args.profile))
        except Exception:
            print('\n'.join(line for line in read(logs/'build.log').splitlines() if 'error CS' in line)[:3000])
            raise
        if not shares_only:
            print('RESULT layout players ticks/s mean_ms p99_ms max_ms peak_MiB down_KBps up_KBps near_s far_s '
              'asked receipts moved records lost max_send_gap_s pass', flush=True)
        for layout in ['square','spread']:
            for count in ([10] if args.smoke else [25] if args.profile else [10,25,50,100,200,400,800]):
                with socket.socket() as probe:
                    probe.bind(('127.0.0.1',0))
                    port = probe.getsockname()[1]
                if not step(player, logs, port, count, layout, 5 if args.smoke else 120, shares_only):
                    break


if __name__ == '__main__':
    main()
