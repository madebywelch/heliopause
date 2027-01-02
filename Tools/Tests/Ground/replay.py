"""Offline queue model for hp-pyb73. Steps are counts, never timings."""
from collections import deque
from itertools import groupby
from pathlib import Path
import re

runtime = Path(__file__).resolve().parents[3] / "Assets/Heliopause/Runtime"
crew = (runtime / "CrewTerrain.cs").read_text()
limit = int(re.search(r"ReplayLimit=(\d+)", crew)[1])
floor = int(re.search(r"ReplayFloor=(\d+)", crew)[1])
slide = int(float(re.search(r"Slide=([\d.]+)", (runtime / "GroundLedger.cs").read_text())[1]) * 60)


def check(rate, spread, allowance, steps):
    # One 96-record packet or 10 seconds of 15 Hz sends. A local receipt
    # precedes its echo. The second preview stays live throughout.
    total = rate * 10 if rate else 96
    own = total // 2
    live = [own, total]
    fifo, order, notices, sliding = deque(), [], [], []
    dirty, news = set(), []
    sent = lifts = published = shown = remaining = high = 0
    runs = 0
    for tick in range(100000):
        if tick % 4 == 0:
            end = min(total, (tick // 4 + 1) * rate // 15) if rate else total
            fifo.extend(range(sent, end))
            sent = end
        high = max(high, len(fifo))
        held = []
        before = len(order)
        for _ in range(min(allowance, limit)):
            if not fifo or fifo[0] in held:
                break
            old = len(fifo) > 8
            record = fifo.popleft()
            if record in live:
                live.remove(record)
            elif live:
                held, live = live, []
                lifts += 1
            order.append(record)
            key = record * 3 if spread else 0
            dirty.add(key)
            news.append(key)
            if not old and (record % 7 == 0 or record == own):
                sliding.append((tick + slide, key))
                runs += 1
        live.extend(held)
        assert live == ([own, total] if len(order) <= own else [total])
        assert 0 < len(order) - before <= limit or before == sent
        if not remaining and (dirty or news or sliding):
            # Even if upkeep exhausts the clock, one step completes.
            # Each slide wakes once more after it comes to rest.
            remaining = len(sliding)
            dirty.update(key for _, key in sliding)
            sliding = [(end, key) for end, key in sliding if end >= tick]
            # Scan, start and finish survey, contour, upload, harden,
            # collect and swap each isolated chunk, then visit notices.
            remaining += 8 * len(dirty) + len(news)
            batch, news = news, []
            dirty.clear()
            through = len(order)
        if remaining:
            remaining = max(0, remaining - steps)
            if not remaining:
                shown = through
                notices.extend(k for k, _ in groupby(batch))
                published += len(batch)
        if published == total and not sliding and not remaining:
            break
    assert runs and published == shown == total and order == list(range(total))
    assert notices == list(range(0, 3 * total, 3)) if spread else set(notices) == {0}
    assert lifts < total - 1
    if rate:
        assert high <= 8
    print(rate or "burst", "spread" if spread else "shared", allowance, steps,
          total, high, lifts, runs, len(notices), tick + 1)


print("rate layout replay steps records peakFIFO lifts slides notices ticksToRest")
for rate in (0, 30, 100):
    for spread in (False, True):
        for allowance, steps in ((limit, 32), (floor, 1)):
            check(rate, spread, allowance, steps)
