"""Studio only, except --count or --dig-queue with --offline. A fresh unpiloted server and one crowd per population."""
import argparse
from collections import namedtuple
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


def instrument(runtime, profile=False, count=False, window=False):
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
    if window:
        # One disposable build for both sides of the thread comparison.
        host = runtime / 'CrewHost.cs'
        source = host.read_text()
        anchor = 'const int Crowd=175,Handful=4;'
        if source.count(anchor) != 1:
            raise RuntimeError('CrewHost thread threshold changed')
        host.write_text(source.replace(anchor, '''const int Handful=4;
        static readonly int Crowd=int.Parse(System.Environment.GetEnvironmentVariable("SWARM_CROWD") ?? "175");'''))
    if profile or count or window:
        tickprofile.instrument(runtime)
    if count:
        tickprofile.count(runtime)
        # Ignore server update time on a shared machine. Keep the upload
        # limit and the admission rule for friends hosting in the game.
        limits = runtime / 'CrewLimits.cs'
        source = limits.read_text()
        budget = 'server?ServerWork:Work'
        if source.count(budget) != 1:
            raise RuntimeError('CrewLimits changed')
        limits.write_text(source.replace(budget, 'server?double.PositiveInfinity:Work'))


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


def server_workers(count):
    # At 200 mixed pilots two workers leave all twelve GroundJudge slots full.
    # Keep the original small runs comparable and the drivers at two each.
    return 4 if count > 100 else 2


def check_dig_queue():
    import digline
    assert server_workers(100) == 2 and server_workers(200) == 4
    # Synthetic 20 ms of worker time per cut. Two workers can do 100/s
    # against 67 miners asking twice a second. Keep the same twelve slots.
    wishes = digline.asks(134, 6, 200)
    waits = []
    for jobs in (2, server_workers(200)):
        answers, ground, paid, twice, _ = digline.play(wishes, digline.MOST, jobs, .009, .011, 0, 6)
        assert len(answers) == len(paid) == len(wishes) and not twice
        assert sum(paid.values()) == len(ground)
        last = {}
        for _, c in answers:
            assert last.get(c['who'], -1) < c['n']
            last[c['who']] = c['n']
        waits.append(max(t - c['t'] for t, c in answers))
    assert waits[0] > .5 >= waits[1], waits
    print('OFFLINE PASS', len(wishes), 'model digs, worst waits with two and four workers', *waits)


def step(player, work, port, count, layout, seconds, shares_only=False, processes=1, counting=False, threshold=None, workers=None):
    if workers is None:
        workers = server_workers(count)
    directory = work / (f'{layout}-{count}' + (f'-by-{processes}' if processes > 1 else ''))
    if threshold is not None:
        directory = directory.with_name(f'{directory.name}-crowd-{threshold}')
    directory.mkdir()
    log = directory / 'server.log'
    ticks = directory / 'ticks.txt'
    server = None
    bots = []
    memory = []
    try:
        server = run.launch(player, directory, directory, 'load', port, name='server',
                            SWARM_TICKS=str(ticks), SWARM_CROWD=str(threshold or 175), workers=workers)
        deadline = time.monotonic()+90
        while 'Crew server listening' not in read(log):
            if server.poll() is not None or time.monotonic()>deadline:
                raise RuntimeError('listener failed')
            time.sleep(.25)
        # Groups of ten stay in one process.
        share = math.ceil(count/processes/10)*10 if processes > 1 else count
        for first in range(0, count, share):
            bots.append(swarm.launch(player, directory, '127.0.0.1', port, min(share,count-first), '1,1,1', layout,
                                     seconds, first, count))
        deadline = time.monotonic()+seconds+150
        while any(crowd.poll() is None for crowd in bots):
            if time.monotonic()>deadline or server.poll() is not None:
                raise RuntimeError('server stopped or bots timed out')
            memory.append((time.time()*1000, int(subprocess.check_output(['ps','-o','rss=','-p',str(server.pid)]))))
            time.sleep(1)
        time.sleep(1)
    finally:
        for crowd in bots:
            stop(crowd)
        stop(server)
        botlogs = sorted(directory.glob('swarm*.log'))
        for path in [log, *botlogs]:
            for line in read(path).splitlines():
                if line.startswith(('LOAD ', 'DIG ', 'SWARM ', 'Crew join refused')) or 'Exception' in line:
                    print(line, flush=True)
    results = [list(map(float,line.split()[1:])) for path in botlogs for line in read(path).splitlines()
               if line.startswith('SWARM ') and 'lost' not in line]
    if len(results) != len(bots):
        raise RuntimeError('a crowd process did not finish')
    starts,ends,down,up,near,far,asked,receipts,moved,lost,gap,sends,late = zip(*results)
    # Each process clocks its own window. Judge the part they share.
    start,end = max(starts),min(ends)
    near,far,gap = max(near),max(far),max(gap)
    down,up,asked,receipts,moved,lost = map(sum,(down,up,asked,receipts,moved,lost))
    on_time = 1-sum(late)/max(1,sum(sends))
    rows = [list(map(float,line.split())) for line in read(ticks).splitlines()]
    window = [row for row in rows if start<=row[0]<end]
    elapsed = end-start
    if not window or window[-1][0]-window[0][0]<elapsed-(3 if counting else .5):
        raise RuntimeError('incomplete tick window')
    if counting:
        return Crowd(layout, count, statistics.mean(row[2] for row in window), window, elapsed, len(bots), on_time,
                     max(lost,count-min(row[2] for row in window)), asked, receipts)
    if len(window[0]) > 5:
        if shares_only:
            print('PROFILE shared', layout, count, 'pilots, requests', asked, 'receipts', receipts,
                  'new records', window[-1][3]-window[0][3], 'lost', max(lost,count-min(row[2] for row in window)))
        tickprofile.report(window, shares_only)
        if shares_only:
            return True
    print(f'POSES {100*on_time:.2f}% on time across {len(bots)} processes, server workers={workers}', flush=True)
    values = sorted(row[1] for row in window)
    p99 = values[math.ceil(len(values)*.99)-1]
    lost = max(lost,count-min(row[2] for row in window))
    records = window[-1][3]-window[0][3]
    rss = max(kb for t,kb in memory if window[0][4]<=t<=window[-1][4])/1024
    scale = 1000*elapsed*count
    # Swarm.Age splits by clearing. Other clearings are on Vesper, at least
    # 4 km apart, so allow CrewInterest.Ring.Far's period plus delivery time.
    delays = [float(line.split()[1].split('=')[1]) for path in botlogs for line in read(path).splitlines()
              if line.startswith('DIG max_s=')]
    if len(delays) != len(bots):
        raise RuntimeError('missing dig measurements')
    passed = p99<16.7 and not lost and max(near,*delays)<=.5 and far<=5+.5 and asked==receipts
    print(f'RESULT {layout} {count} {len(values)/elapsed:.2f} {statistics.mean(values):.3f} {p99:.3f} '
          f'{values[-1]:.3f} {rss:.1f} {down/scale:.2f} {up/scale:.2f} {near:.4f} {far:.4f} '
          f'{asked:g} {receipts:g} {moved:g} {records:g} {lost:g} {gap:.4f} {passed}', flush=True)
    return passed


Crowd = namedtuple('Crowd', 'layout count pilots window elapsed processes on_time lost asked receipts')


def table(crowd, out):
    values = tickprofile.tally(crowd.window, crowd.elapsed)
    rounds = values[0][0]
    out(f'\nCOUNT {crowd.layout} {crowd.count} pilots, {crowd.pilots:.1f} there, {crowd.lost:g} lost, '
        f'{len(crowd.window)/crowd.elapsed:.1f} updates/s, {rounds:.1f} rounds/s, '
        f'{crowd.processes} crowd processes, {100*crowd.on_time:.1f}% of poses on time, '
        f'{crowd.asked:g} digs sent, {crowd.receipts:g} answered')
    if rounds < 14:
        out('CAUTION fewer than 14 rounds a second. Old poses are not swept, so box tests are too low, '
            'and counts by the second show what was managed, not what was asked.')
    if crowd.on_time < ON_TIME:
        out('CAUTION the crowd could not send on time. Counts that follow its messages are too low.')
    out(f'{"counter":30}{"by":>10}{"mean":>14}{"per update":>14}{"most in one":>14}')
    for (name, unit, *_), (mean, update, most) in zip(tickprofile.COUNTERS, values):
        out(f'{name:30}{unit:>10}{mean:14,.1f}{update:14,.1f}{most:14,.0f}')
    total = sum(row[1] for row in crowd.window)
    shares = [(100*sum(column)/total, name) for name, column in
              zip(tickprofile.NAMES, zip(*(row[5:5+len(tickprofile.NAMES)] for row in crowd.window)))]
    out('share of the update, percent: ' + ', '.join(f'{name} {value:.1f}' for value, name in sorted(shares, reverse=True) if value >= .1))
    return [mean for mean, _, _ in values]


def growth(layout, crowds, rows, out):
    """Every counter of a layout beside each other, and what it follows."""
    if not crowds:
        out(f'\nGROWTH {layout}: no crowd finished')
        return []
    out(f'\nGROWTH {layout}, power of the crowd over the three largest: 0 flat, 1 players, 2 pairs')
    out(f'{"counter":30}{"by":>10}' + ''.join(f'{crowd.count:>14}' for crowd in crowds) + f'{"power":>8}')
    words = []
    for index, (name, unit, *_) in enumerate(tickprofile.COUNTERS):
        values = [row[index] for row in rows]
        power, word = tickprofile.growth([crowd.pilots for crowd in crowds], values)
        out(f'{name:30}{unit:>10}' + ''.join(f'{value:14,.1f}' for value in values) +
            ('       -' if power is None else f'{power:8.2f}') + '  ' + word)
        words.append(word)
    return words


def count_all(path, measure, only=()):
    """Write one table per layout and crowd size, then the growth of each layout."""
    words = {}
    with path.open('w') as file:
        def out(line):
            print(line, flush=True)
            print(line, file=file, flush=True)
        for layout in LAYOUTS:
            crowds, rows = [], []
            for count in [size for place, size in only if place == layout] if only else COUNT_SIZES:
                try:
                    crowd = measure(layout, count)
                    row = table(crowd, out)
                    if crowd.pilots <= 0:
                        raise RuntimeError('no pilots present during measurement')
                    rows.append(row)
                    crowds.append(crowd)
                except (RuntimeError, OSError, subprocess.SubprocessError) as error:
                    out(f'\nCOUNT {layout} {count} pilots FAILED, not in the growth: {error}')
            words[layout] = growth(layout, crowds, rows, out)
    print('tables in', path, flush=True)
    return words


def offline():
    """Run the tables on numbers made by known laws, and check what they say."""
    laws = ['stays flat', 'grows with the players', 'grows with the pairs', 'never happened']
    law = lambda index: 0 if index == 0 else index % 4

    def measure(layout, count):
        if (layout, count) == ('spread', 50):
            raise RuntimeError('made to fail')
        window = []
        for tick in range(1800):
            phases = [.1]*len(tickprofile.NAMES)
            on = tick % 4 == 0
            counters = []
            for index, (_, unit, *_) in enumerate(tickprofile.COUNTERS):
                size = [40, 7*count+30, count*(count-1)//2, 0][law(index)]
                # Uneven from one update to the next, as the real ones are.
                counters.append(int(on) if index == 0 else size+size//10*(tick%3-1) if on or unit == 'standing' else 0)
            window.append([tick/60, sum(phases), count, tick, tick*1000/60, *phases, *counters])
        return Crowd(layout, count, count, window, 30, math.ceil(count/PER_PROCESS), 1, 0, 0, 0)

    with tempfile.TemporaryDirectory() as folder:
        words = count_all(Path(folder)/'counts.txt', measure)
    wanted = [laws[law(index)] for index in range(len(tickprofile.COUNTERS))]
    for layout, said in words.items():
        if said != wanted:
            raise RuntimeError(f'{layout}: {said}')
    print('OFFLINE PASS', len(wanted), 'counters, both layouts')


# Pilots that one crowd process drives, and the share of their poses that has
# to leave in its own fifteenth of a second.
PER_PROCESS, ON_TIME = 100, .99
COUNT_SIZES = [50, 100, 200, 300]
LAYOUTS = ['square', 'spread']


def free_port():
    with socket.socket() as probe:
        probe.bind(('127.0.0.1',0))
        return probe.getsockname()[1]


def timing_window(player, logs, until):
    # Allow for joining, warmup, process startup and delivery before the queue cutoff.
    def measure(layout, count, seconds, threshold=None):
        print(f'RUN {layout} {count} sample={seconds}s Crowd={threshold or 175}', flush=True)
        try:
            step(player, logs, free_port(), count, layout, seconds,
                 processes=math.ceil(count/PER_PROCESS), threshold=threshold)
        except (RuntimeError, OSError, subprocess.SubprocessError) as error:
            print(f'FAILED {layout} {count}: {error}', flush=True)

    measure('clusters', 300, 120)
    for layout in ('square', 'spread'):
        measure(layout, 25, 120)
    for count in (100, 200):
        if until-time.time() < 5*60:
            print(f'Skipping remaining thread comparisons from {count}, under five minutes left', flush=True)
            break
        for threshold in (2, 100000):
            measure('square', count, 30, threshold)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--window-until', type=int, metavar='UNIX_SECONDS',
                      help='exclusive grouped and mixed profiles, then thread pairs if time remains')
    mode.add_argument('--dig-queue', action='store_true',
                      help='compare two and four server workers with 200 on one square, counts on a shared Studio')
    mode.add_argument('--smoke', action='store_true')
    mode.add_argument('--profile', action='store_true', help='profile only 25 mixed pilots per layout')
    mode.add_argument('--count', action='store_true',
                      help='count the work at 50, 100, 200 and 300 pilots per layout, also on a busy machine')
    parser.add_argument('--offline', action='store_true', help='check --count tables or --dig-queue worker sizing without a Studio')
    parser.add_argument('--only', default='', metavar='square:100,spread:300', help='select crowds for --count or square sizes for --dig-queue')
    args = parser.parse_args()
    if args.only and not (args.count or args.dig_queue):
        parser.error('--only goes with --count or --dig-queue')
    only = [(layout, int(size)) for layout, size in (crowd.split(':') for crowd in args.only.split(',') if crowd)]
    if any(layout not in LAYOUTS for layout, _ in only):
        parser.error('a crowd is square:N or spread:N')
    if args.dig_queue and any(layout != 'square' or size <= 0 for layout, size in only):
        parser.error('--dig-queue needs square:N with a positive size')
    if args.offline:
        if args.dig_queue:
            check_dig_queue()
            return
        if not args.count:
            parser.error('--offline goes with --count or --dig-queue')
        offline()
        return
    shared = os.getenv('HELIOPAUSE_SHARED')!='0'
    shares_only = shared and args.profile
    if shared and not (args.smoke or args.profile or args.count or args.dig_queue):
        parser.error('timing needs HELIOPAUSE_SHARED=0')
    if args.window_until is not None and args.window_until <= time.time():
        parser.error('timing window expired')
    seconds = 5 if args.smoke else 30 if args.count or args.dig_queue else 120
    workers = '2 then 4 server workers, 2 per driver' if args.dig_queue else '2 server workers through 100 pilots then 4, 2 per driver'
    print(platform.node(),platform.platform(),subprocess.check_output(['sysctl','-n','machdep.cpu.brand_string']).decode().strip(),
          f'seed=151023, 60 Hz, {workers}, loopback, 1:1:1, warmup 15s, sample', seconds, flush=True)
    with run.verify.unity_slot(), tempfile.TemporaryDirectory(prefix='Load.', dir=run.TEMP) as scratch:
        work = Path(scratch)
        logs = Path(tempfile.mkdtemp(prefix='serverload-', dir=os.environ['OUT']))
        try:
            player, _ = run.build(work, logs, lambda runtime: instrument(
                runtime, args.profile or args.dig_queue, args.count or (shared and args.dig_queue), args.window_until is not None))
        except Exception:
            print('\n'.join(line for line in read(logs/'build.log').splitlines() if 'error CS' in line)[:3000])
            raise
        if args.dig_queue:
            summary = logs / 'dig-queue.txt'
            if shared:
                summary.write_text('pilots workers asked answered peak_queue peak_before_dispatch lost\n')
            for layout, count in only or [('square', 200)]:
                for jobs in (2, server_workers(200)):
                    print('DIG server workers', jobs, flush=True)
                    folder = logs / f'workers-{jobs}'
                    folder.mkdir(exist_ok=True)
                    result = step(player, folder, free_port(), count, layout, seconds,
                                  processes=math.ceil(count/PER_PROCESS), counting=shared, workers=jobs)
                    if shared:
                        table(result, print)
                        peaks = {counter[0]: most for counter, (_, _, most) in
                                 zip(tickprofile.COUNTERS, tickprofile.tally(result.window, result.elapsed))}
                        with summary.open('a') as file:
                            print(count, jobs, int(result.asked), int(result.receipts),
                                  int(peaks['digs waiting']), int(peaks['digs before dispatch']), int(result.lost), file=file)
            if shared:
                print(summary.read_text(), flush=True)
            return
        if args.count:
            def measure(layout, count):
                processes = math.ceil(count/PER_PROCESS)
                crowd = step(player, logs, free_port(), count, layout, seconds, processes=processes, counting=True)
                if crowd.on_time < ON_TIME:
                    print(f'COUNT {layout} {count}: {100*crowd.on_time:.1f}% of poses on time, again with twice the processes', flush=True)
                    crowd = step(player, logs, free_port(), count, layout, seconds, processes=2*processes, counting=True)
                return crowd
            count_all(logs/'counts.txt', measure, only)
            return
        if not shares_only:
            print('RESULT layout players ticks/s mean_ms p99_ms max_ms peak_MiB down_KBps up_KBps near_s far_s '
              'asked receipts moved records lost max_send_gap_s pass', flush=True)
        if args.window_until is not None:
            return timing_window(player, logs, args.window_until)
        for layout in ['square','spread']:
            for count in ([10] if args.smoke else [25] if args.profile else [10,25,50,100,200,400,800]):
                if not step(player, logs, free_port(), count, layout, seconds, shares_only):
                    break


if __name__ == '__main__':
    main()
