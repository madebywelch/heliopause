"""The line of strokes in GroundJudge as a model: how many it can answer in a second, before and after
strokes in different ground ran side by side. Counts updates and job time, runs no game code.
python3 -B Tools/Tests/Crew/digline.py   (no Unity, no Studio, under a minute)"""
import heapq
import math
import os
import random
from concurrent.futures import ProcessPoolExecutor

UPDATE = 1 / 60
MOST, RIM, CUT, BANK = 12, 2.5, .8, 2.3     # Most and Rim as in GroundJudge, a bot's brush, its bank in loose soil
SECONDS = 20
GONE = dict(over=True)


def asks(rate, seconds, seed, side=200):
    """Miners of the swarm: a cut every half second on a round of 9 m, 1.3 m a second, in a square."""
    dice, out = random.Random(seed), []
    for who in range(rate // 2):
        x, z, phase = dice.uniform(0, side), dice.uniform(0, side), dice.random() / 2
        for n in range(seconds * 2):
            turn = (phase + n / 2) * 1.3 / 9 + who
            out.append((phase + n / 2, who, round(x + 9 * math.cos(turn), 2), round(z + 9 * math.sin(turn), 2)))
    return sorted(out)


def cells(x, z):
    r, s = CUT, .2
    return {(i, k) for i in range(int((x - r) / s) - 1, int((x + r) / s) + 2)
            for k in range(int((z - r) / s) - 1, int((z + r) / s) + 2) if (i * s - x) ** 2 + (k * s - z) ** 2 < r * r}


def meets(a, b):
    reach = 2 * (BANK + RIM)
    return abs(a['x'] - b['x']) < reach and abs(a['z'] - b['z']) < reach


def play(wishes, most, workers, count, sift, crumbs, seconds, ordered=True):
    """Returns receipts, the ground that is gone, what was paid, how often a cell was paid twice."""
    dice = random.Random(5)
    line, free, gone, paid, log, answers = [], [0.0] * workers, set(), {}, [], []
    twice = at = update = jobs = busy = 0

    def job(length, now):
        nonlocal jobs
        start = max(now, heapq.heappop(free))
        heapq.heappush(free, start + length)
        jobs += length
        return start + length

    def begin(c, now):
        c.update(stage=1, took=cells(c['x'], c['z']) - gone, struck=len(log), ends=job(count, now))

    while True:
        now = update * UPDATE
        update += 1
        while at < len(wishes) and wishes[at][0] <= now:
            t, who, x, z = wishes[at]
            line.append(dict(n=at, t=t, who=who, x=x, z=z, stage=0, crumb=False))
            at += 1
        n, left = 0, busy
        # With every place taken, nothing behind the last one at work can begin.
        while n < len(line) and (left or busy < most):
            c = line[n]
            left -= c['stage'] > 0
            if c['stage'] and c['ends'] <= now:
                if c['stage'] == 1:
                    if ordered and any(meets(c, r) for r in log[c['struck']:]):
                        begin(c, now)
                        n += 1
                        continue
                    twice += len(c['took'] & gone)
                    gone |= c['took']
                    if c['took']:
                        log.append(c)
                    if not c['crumb']:
                        paid[c['n']] = len(c['took'])
                        answers.append((now, c))
                    if c['took'] and not c['crumb']:
                        c.update(stage=2, ends=job(sift, now))
                        n += 1
                        continue
                    line.pop(n)
                    c['stage'], busy = 0, busy - 1
                    c['over'] = True
                    continue
                line.pop(n)
                c['stage'], busy = 0, busy - 1
                c['over'] = True
                if dice.random() < crumbs:
                    line.insert(n, dict(n=-1, t=c['t'], who=c['who'], stage=0, crumb=True,
                                        x=c['x'] + dice.uniform(-1, 1), z=c['z'] + dice.uniform(-1, 1)))
                continue
            if not c['stage'] and busy < most and 'over' in c.get('behind', GONE):
                c['behind'] = next((o for o in reversed(line[:n]) if o['who'] == c['who'] or meets(o, c)), GONE) if ordered else GONE
                if c['behind'] is GONE:
                    begin(c, now)
                    busy += 1
            n += 1
        if now >= seconds and (at == len(wishes) and not line or now > seconds + 2000):
            return answers, gone, paid, twice, jobs


def compare(case):
    rate, count, sift, crumbs, workers = case
    wishes, row, load = asks(rate, SECONDS, rate), [], 0
    for most in (1, MOST):
        answers, _, paid, twice, jobs = play(wishes, most, workers, count, sift, crumbs, SECONDS)
        assert len(answers) == len(wishes) == len(paid), 'a stroke was lost or answered twice'
        assert twice == 0, 'the same earth was paid twice'
        seen = {}
        for _, c in answers:
            assert seen.get(c['who'], -1) < c['n'], 'the answers of one miner came out of order'
            seen[c['who']] = c['n']
        row += [sum(t <= SECONDS for t, _ in answers) / SECONDS, max(t - c['t'] for t, c in answers)]
        load = 1000 * jobs / len(wishes)
    return (f'{rate:7} {1000*count:4.0f}+{1000*sift:<3.0f} {crumbs:6.0%} {workers:8} | {row[0]:18.1f} {row[1]:13.2f} |'
            f' {row[2]:15.1f} {row[3]:13.2f} | {load:.1f}')


def same(way):
    """Pieces fall by dice, in another order here, so only without them is the ground the same by right."""
    most, ordered = way
    return play(asks(180, 10, 3, side=60), most, 4, .004, .010, 0, 10, ordered)


def main():
    cases = [(rate, *jobs) for rate in (10, 100, 180)
             for jobs in ((.002, .004, .02, 2), (.004, .010, .02, 2), (.004, .010, .5, 6))]
    with ProcessPoolExecutor(min(4, os.cpu_count() or 1)) as pool:
        ways = pool.map(same, ((1, True), (MOST, True), (MOST, False)))
        print('asked/s  jobs ms  pieces  workers | before: answered/s  worst wait s | now: answered/s  worst wait s | job ms/stroke')
        for line in pool.map(compare, cases):
            print(line, flush=True)
        one, many, wrong = ways
    assert one[1] == many[1] and one[2] == many[2], 'another ground or another pay than one after the other'
    print(f'SAME 90 miners on 60 m: {len(one[2])} strokes, every stroke paid as one after the other, {len(one[1])} cells gone in both')
    assert wrong[3] > 0, 'the check cannot see earth that is paid twice'
    print(f'CONTROL without the order: {wrong[3]} cells paid twice, so the check can see it')


if __name__ == '__main__':
    main()
