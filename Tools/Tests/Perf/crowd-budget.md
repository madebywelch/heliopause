# One client among 100 neighbours

Suits account for the largest change. Skipping them saved 21.81 to 23.73 ms per
frame and about 14,050 draws. Even then the game took 26.75 ms per frame.
The render thread showed the largest mean of the three overlapping stages in
both full runs. At 100 near, switching from High to Low still left 44.89 ms
on that thread.

## Measurements and proposed 60 fps budget

All times are ms per frame. Percentages use the full mean in their own column.
Only the last column is a proposed allocation of elapsed frame time.

| Part | Frame (%) | Main (%) | Render (%) | GPU (%) | Budget |
|---|---:|---:|---:|---:|---:|
| Suits | 22.77 (46.0) | 11.54 (31.0) | 21.64 (47.5) | 3.88 (18.7) | 1.20 |
| Ships | 3.29 (6.6) | 6.60 (17.7) | 2.80 (6.1) | 0.06 (0.3) | 0.60 |
| Ore beams | 1.83 (3.7) | 2.69 (7.2) | 1.46 (3.2) | 0.37 (1.8) | 0.30 |
| Nozzle dust | 1.02 (2.1) | 1.16 (3.1) | 0.77 (1.7) | 0.34 (1.6) | 0.10 |
| Digs | 2.50 (5.0) | 6.76 (18.2) | 2.01 (4.4) | 1.25 (6.0) | 0.60 |
| Message decoding | 0.88 (1.8) | 1.23 (3.3) | 0.58 (1.3) | 0.33 (1.6) | 0.25 |
| Base scene and unexplained rest | 17.24 (34.8) | 7.22 (19.4) | 16.35 (35.8) | 14.50 (70.0) | 13.62 |
| **Full mean** | **49.53** | **37.21** | **45.60** | **20.73** | **16.67** |

The solo scene used 13.61 ms. Reserve that much at native quality, leaving
about 3.06 ms for all extra work. Give suits the largest allowance and ships
and digs equal room given their similar main thread costs. This assumes almost
all extra unexplained time can be removed or overlapped. The allocation is a
planning target. No result here establishes 60 fps, server capacity or M5 Max
performance.

## How to read the differences

hp-lpyer reviewed build 0529 (6b616b55b). All measurements come from hp-y2git
release afd2e95cc on exclusive apm2, Apple M5 Ultra, High 3358x1724, scale 1,
clear, sync off, uncapped. One client saw 34 runners, 33 miners and 33 Swift
pilots within 50 m. A synthetic 15 Hz feed ran for 12 s warmup and 60 s recorded.
Each full run logged 1080 ticks including warmup, 2178 cuts and zero ignored
messages. There were 33 ship calls per measured frame. No sockets or live server.

In work/hp-y2git/out use 3358x1724-High-near indices 4 through 11.
Follow mega.py summary using successive frames.tsv timestamps ending in mega
and positive mega samples per gpu.tsv column. Average the two full means
equally. Subtract each omitted run from this midpoint, then subtract all six
differences from the midpoint for the rest. Round only at the end.

| Run | Intervals | Timing samples | Frame | Main | Render | GPU | Draws/frame |
|---|---:|---:|---:|---:|---:|---:|---:|
| First full | 1189 | 1184 | 50.489 | 38.281 | 46.375 | 21.216 | 30990 |
| Last full | 1236 | 1231 | 48.562 | 36.146 | 44.826 | 20.242 | 31037 |
| Solo | 4409 | 4404 | 13.610 | 6.770 | 2.557 | 19.003 | 903 |

Full frame p99 was 84.99 and 82.42 ms. The 1.93 ms shift between controls
is larger than the midpoint frame differences for beams, dust and messages.
Decoding ranges from -0.08 to +1.84 ms saved. Treat small differences as
unresolved. Individual omissions can change waits and the number of updates
per frame. The rest includes interactions. Never sum across threads.
Even solo, GPU time exceeds elapsed time. See Unity's [Frame Timing Manager](https://docs.unity3d.com/6000.0/Documentation/Manual/frame-timing-manager.html)
for timing and delayed samples.

## Where to look next

- Crew hp-fsihc covers suits. The probe skips Person for non-miners and hides
  miner body renderers while keeping rigs and tools. In 0529 busy figures
  within 45 m and seated pilots can still take the full CrewDisplay path.
- Ships hp-pmbi5 covers Swift drawing. This replay includes flying ships.
  Skipping ship display saved 2.32 to 4.25 ms elapsed.
- Mining hp-qvqvs covers digs. Skipping terrain records saved 5.70 to 7.83 ms
  main. The net probe instead bypasses decoding while retaining direct records.
- Crew hp-ccqkr covers ore pull. Skipping Mine removed 501 to 549 draws.
  Dust only suppresses nozzle emission. Soil streams remain.
- Engine hp-deyny tracks the remaining 16,962 draws without suits and the
  render residual above solo. These draws still include other named work.
