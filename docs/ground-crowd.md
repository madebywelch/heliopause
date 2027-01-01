# One guest beside a busy pit

At 100 cuts/s the likely first delay in spread pits is **waiting for the next
mesh and collider batch**. A hundred nearby beams in one pit can instead
spend the frame on physics queries even when all the cuts share one mesh.
Neither case has a 60 fps guarantee. The server test hp-wx44s counted replies
(1857/1857 spread and 1842/1842 square in the 100-pilot mixed runs).
It did not draw a guest or count accepted cuts.

This is a source estimate for Swift on foot on Vesper, revision a185386ad.
One cut means one accepted ordinary volume record on this world. No travel,
hulls, slides, preview or loose block pickups in the base count. Ore cuts
skip GroundJudge's crumb search. A qualifying soil cut can add up to four
crumb records, each counted separately. A refusal adds no terrain record.

| Guest work | Per cut | 1/s | 30/s | 100/s | What limits it |
|---|---:|---:|---:|---:|---|
| Mean arrivals per 60 Hz frame | 1 arrival | 0.017 | 0.50 | 1.67 | Bursts, about 2 or 6 to 7 per normal 15 Hz send at 30 or 100 |
| Terrain bytes before headers | 27 | 27 | 810 | 2700 | 6 more per batch of up to 96, wall fill adds 2 per record |
| Take, Apply, Enter, Uncover | 1 each | 1 | 30 | 100 | 96 records per tick, no time limit |
| New retained list payload, estimated bytes | 272 | 272 | 8160 | 27200 | No guest eviction |
| Publish notices | 1 | 1 | 30 | 100 | Delivered together after batch, no time limit |
| Island cell slots visited by OnDug | 53 | 53 | 1590 | 5300 | 49 active slots plus 4 parked, before extra edge notices |
| Flora patch visits for matching world | P | P | 30P | 100P | P slots across layers per Disturb, dirty rectangles merge |
| Contours and possible collider bakes, one distinct nonempty chunk each | 1 | 1 | 30 | 100 | One bake per nonempty result, duplicate keys merge |
| Finest inner cells in that example | 262144 | 262144 | 7864320 | 26214400 | 64 cubed, halves per axis per level |
| Initial native output bytes reserved in that example | 311312 | 311312 | 9339360 | 31131200 | Held to swap, can grow |
| Main thread ms available per cut if the entire mesh allowance went to cuts | 42 / rate | 42 | 1.40 | 0.42 | 0.7 ms times 60 frames, shared |

## What can fall behind

CrewSession.Tick polls at least 64 events if available, then checks a 2 ms
deadline. CrewTerrain.Receive validates a whole packet before enqueueing.
Tick drains up to 96 even between sends, stopping before strike or ice
number 17. With more than eight queued the front record is treated as
settled, so a burst can lose slide animation. There is no separate time
budget for GroundLedger.Apply. Each Enter refreshes the index out to reach
plus 15 m, allocates a wake set and samples turf in Uncover. GroundLedger.Tend
allows eight thinning jobs per world, 24 settled entries at a time per block.
Fresh entries remain readable. Sliding keys wake again at each Settle for
two seconds, up to roughly 2, 60 or 200 concurrent sliding strokes if all
qualify and arrive smoothly.

DugGround.Begin takes unique dirty 8 m chunks within 440 m horizontally.
Multiply the contour rows by distinct scheduled chunks per cut. For example,
a small cut touching eight chunks at a corner can request eight times the
work, while seven hits in one already open chunk before Begin can share one.
Opening turf wakes extra chunks around 4 m squares with a half metre rim.
Distance levels use 64, 32, 16, 8 or 4 cells per axis. Only the central
3 by 3 by 3 can be finest at once. At the old best worker costs in
[Ground numbers](ground.md#numbers), 100 single chunks/s would consume
270, 50 or 10 worker ms/s at the first three levels, before collider work.
Those shared editor figures do not predict guest frame time.

The queue favours finest, visible, then other chunks, nearest within each
group. Advance checks elapsed time before scheduling, uploading, installing
colliders and starting the final swap. Begin, survey scheduling and finishing,
individual calls, Swap and subscriber work can exceed the target. All jobs
in the batch must finish before hardening. Later cuts wait for another batch.
A long batch therefore collects more work for the next one. There is no
reserved slot for the local tool.

Even with instant workers, a nonempty mesh needs at least three calls to
Advance. The first can upload and start the bake, the second can mark it
complete, and only the third can harden and swap. Processing either job
clears the ready flag for that call. At one update per frame at 60 Hz,
that puts the earliest swap two frame intervals (33 ms) after scheduling.
At most 20 such batches can start per second in steady state. Keeping up
with 100 cuts/s would then require grouping at least five cuts per batch
on average, even before any budget overrun.

Output starts at 4096 vertices of 60 bytes,
16384 four-byte indices and 16 open flags per chunk. GroundContour also
uses temporary scratch, including 67 cubed samples at finest resolution.
The table counts allocation volume, not resident meshes, physics or GPU bytes.

IslandStream.Flag checks footprints and loose ore near the cut. Sink checks
disturbed clods and rubble, and a moved rock can force a tile regrade.
Turned calls OnImpact once per newly published square, another 53 slots
each. Normal streaming can start one tile, urgent underfoot work can finish
synchronously. Groundwork.Regrade on an existing tile keeps its water.
Only fresh publication marks newWater. TraceWater tracks 49 wet slots and
can refresh slopes of neighbours and rebuild the shared index list on change.
There is no river rebuild per ordinary cut. FloraField.Impact also checks
tremor, heath and litter. Reground of disturbed patches can run outside
the new patch budget. Footprints, homes, parked craft and other Published
listeners share the same synchronous burst.

## The beam has a separate cost

GroundOre.Mine advances locally by dt / Beat. A completed chip calls Hand
and Send without waiting for a receipt. GroundHand throttles intermediate
hose previews while Busy until 0.3 s, drops guest previews after four
seconds and cannot submit beyond 16 unsent requests. A foreign record
can lift and re-enter every live stroke. A matching first non-sliding
preview with the same wall can be kept cheaply. Reward and the returning
piece depend on the receipt. A beam can respond while the ray still hits
old collision geometry. hp-ratka addresses repeated empty targets separately.

CrewHose streams poses independently of the log. A missing pose goes stale
after 0.4 s. One terrain packet by itself starts zero beams, chips or sounds.
For scale only, assume one visible active peer per cut/s, a clear first arch
and no returning piece in the query row. Multiply by actual visible peers
instead when their cadence differs.

| Per-peer work or capacity | One | 30 | 100 | Limit |
|---|---:|---:|---:|---|
| OrePull overlap queries/s at 60 Hz | 1320 | 39600 | 132000 | Lens, endpoint and two ten-step spans each frame, retries and piece route extra |
| Lit grit plus returning pieces, slots | 12 + 1 | 360 + 30 | 1200 + 100 | One 0.39 s return per pull, serial changes can merge |
| GroundStream grain slots | 1000 | 30000 | 100000 | Also 90 puffs and 90 sparks per stream |
| Pose matrix storage alone, bytes | 384000 | 11520000 | 38400000 | Six arrays of 1000 matrices even on initial held claw |

CrewDisplay includes busy pilots within 45 m beyond the nearest two.
No shared query or grain cap. A working soil stream also samples Stuff,
sometimes raycasts and can light the contact. Sliding sand uses the local
stream only, up to eight places of five grains per frame within 30 m.
GroundStream attenuates remote sound to zero at 40 m. CrewVoices selects
one nearest eligible hose and one stone with a tail each. The motor and
OreAudio stay local. Offers still cost work per peer.

## Order and memory

CrewTerrain rejects gaps beyond Order.Count plus queued records, skips
overlap and takes the suffix FIFO. Receipts can lead the mesh. The live
preview sits after canonical strokes. There is a **possible visual mismatch**
even with correct order. Begin queues keys, not a frozen field. Schedule
reads current open flags and plots on different frames. A border cut between
two schedules can mix revisions until the next dirty batch. Harden can
replace existing colliders before the group picture changes. This is a
code path risk, not a reproduced seam.

With ordinary 64-bit sequential layout, Order holds about 120 bytes per
GroundRecord including the unused stroke, plus 36 for log, 112 for ops and
4 for born. At two hours that is about 1.9, 56.0 or 186.8 MiB used before
list spare capacity, spatial indices, queues, plots and native data.
The dedicated host limit of 1296000 allows 3.6 hours at 100/s without
other records. A saved host reaches 32768 in about 328 s at that rate.
hp-pylv9 changes late joins but retains history and the live tail limits.
hp-fwvfx pages dedicated order on its branch, not guest lists.

Follow-ups from hp-1ai12 cover batch work (hp-pyb73), adjacent revisions
(hp-y2ie9), remote tool cost (hp-qet3c) and guest retention (hp-6s9f2).
hp-b0hnd excludes native terrain. No Unity run or frame timing here.
