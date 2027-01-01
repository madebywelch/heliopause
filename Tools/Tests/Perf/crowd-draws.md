# What remained in the crowd replay

The 16,962 draw mean in hp-y2git still includes miner suits. On both
afd2e95cc and 0529 (6b616b55b), mega.py skips Person for the runners and
pilots and sets forceRenderingOff on the miners' renderers in the CrewSuit
constructor. First Show calls Dress. SuitModel.Dress clears that flag on
matching field suit parts. The tool and its grip are added later. The old
14,051 draw difference measures that particular omission. Do not use it as
the total cost of suits or assign hp-lpyer's render thread residual to tools.

## Counts from the old player

In work/hp-y2git/out/3358x1724-High-near-* take Draw Calls Count from
frames.tsv rows with leg mega. Average the two full means equally.

| Omission | Mean draws | Difference from full |
|---|---:|---:|
| Full controls 4 and 11 | 31,013 | |
| Suits as implemented | 16,962 | 14,051 |
| Ships including flight effects (hp-pmbi5 covers Swift) | 28,259 | 2,755 |
| Ore pull (hp-ccqkr) | 30,488 | 525 |
| Nozzle dust | 30,943 | 70 |
| Terrain records (hp-qvqvs) | 30,603 | 411 |
| Decoding | 30,914 | 99 |
| Alone | 903 | |

Differences are rounded independently. The suit leg logged 74,019 ship
calls, 37,013 ore calls and 37,006 active soil streams over 2,243 frames.
Each frame still had 33 ships and on average 16.5 miners doing each job.
Changing one system can change visibility and reflection work in others.
Subtracting these differences cannot isolate a pass.

## Where to look in 0529

PerfMega.cs.in gives all 33 miners a field suit, shut visor and loaded grip.
Their horizontal offsets are below 32 m, inside CrewDisplay's 45 m busy
range on level ground. Counts below are material slots before culling or
batching. They describe a fully visible group, with no claim that Unity
issued a draw for every slot in every pass.

| Crew geometry | Slots per miner | Slots for 33 |
|---|---:|---:|
| Chest and paired arms, forearms, legs, shins, boots | 9 + 2 × (5 + 9 + 8 + 8 + 6) = 81 | 2,673 |
| Left glove, neck ring and dome | 7 + 12 + 1 = 20 | 660 |
| Grip replacing right glove | 7 | 231 |
| Loaded multi-tool, soil or extraction | 31 or 33 | 1,023 to 1,089 |

Count distinct polygon material indices per geometry in Models/Suit.fbx.
The 81 agrees in both revisions. SuitFinish replaces the exported gloves
and helmet. Count Glove.Layers, unique paints in BubbleHelmet.Machine
including its helpers, and one glass layer. The shut helmet hides Head.
CrewSuit.Hold disables the open palm and ToolGrip.Attach makes the grip.

* **Suit and grip, hp-fsihc.** SuitSurface and BubbleGlass offer forward
  colour, depth or depth normals, and shadow caster passes. One colour
  pass over 3,564 slots, one depth pass and one sun slice per part would
  give 10,692 submissions. This illustrates the scale of the leak. High
  PC_RPAsset has four cascades out to 110 m. Only intersecting casters
  contribute to each slice. DepthOnly and DepthNormalsOnly are alternatives
  in this example. The log has no per-pass counters.
* **Multi-tool, hp-ldvso.** FreightCasting.Finish emits one submesh per
  used finish. ClawCasting and ClawRig give body 7, collar 2, blades 12,
  rods 6, lamps 1, hose 1, earth 1 and grate 1. Extract replaces the grate
  with eye 2 and halo 1. Most use URP Lit opaque materials. One pane is
  transparent forward and packed earth has forward and depth normals.
  All claw parts and the point light have shadows off. Mine also changes
  the nose, so its delta includes more than the beam.
* **Soil, GroundStream.Draw.** Up to six nonempty instanced clod batches
  plus haze and sparks per stream, all shadowless. Even with all 33
  retaining particles that gives at most 198 clod submissions and 66
  particle renderers before pass expansion. The dust switch only stops
  nozzle emission. Terrain cuts are separate.
* **Helmet reflection, HelmetMirror.LateUpdate.** One shared cube refreshes
  at most one face per update. An outdoor SideView request can redraw
  visible crew and shadows with at most three cascades to 28 m. Dress draws
  Relief for one wearer. The replay stands outside without using the vanity
  or crane. A reflection can add a large burst without multiplying cameras
  by the number of helmets. In the suit leg the median was 16,584, peak
  25,652, and 107 of 2,243 frames exceeded 1.2 times the median. Their
  excess above median averaged over all frames was 324 draws. This counts
  bursts of any cause. The logs cannot identify which frames drew a face.

Fix the omission before comparing suits again (hp-4rim5). The largest
confirmed recurring geometry outside the existing suit, ship, terrain
and beam work is the retained multi-tool. No new run or timing estimate.
