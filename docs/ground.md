# Changeable ground

[Heliopause](../README.md) · [Development](development.md) · [Flight guide](flight-guide.md)

Players will dig, tunnel, build up and mine every world. This page records how, what it costs, what the prototype does today and what is still open.

## Decision

The planet stays a function of seed and place. Where somebody has dug, and only there, the terrain mesh is left out in 4 m squares and a volume takes its place. The volume is a signed distance: the terrain function with its craters first, then an ordered list of strokes that cut or add. It is meshed with dual contouring in 8 m chunks at five cell sizes.

| | Height edits only | Volume everywhere | **Height field, volume where dug** |
|---|---|---|---|
| Tunnel, overhang, roof | Never | Yes | Yes |
| Steepest wall | One cell wide, so 79° for 5 m at a 1 m grid | Vertical | Vertical, edges stay sharp |
| Untouched planet, stored | 0 | 0 if recomputed. 2.3 PB for each metre of depth at 25 cm if stored | 0 |
| Untouched ground, running cost | 0 | About 0.2 s of worker time and 400,000 triangles again for every 8 m walked, before colliders (worked out from the chunk times below) | 0. Not one chunk or job exists |
| Work for one bite | A few hundred heights | 1 to 8 chunks | 1 to 8 chunks |
| Stored for one change | 4 B for each square metre at 1 m, 256 B at hand scale | 26 B or the voxels | 26 B, 28 B against a wall |
| Seam to the old terrain | None needed | None, but the old terrain, its colliders, plants and distance blend must all be replaced | One border, on terrain edges |

Height edits fail the first requirement, a tunnel with a roof. A volume everywhere pays all day for a feature that is used in a few places, and would replace terrain that four teams build on. The hybrid needs one careful border and gives both.

Dual contouring, not marching cubes: it puts a vertex where the planes of a cell meet, so broken rock keeps its edges. A chunk beside a coarser one uses the vertices of the parent cells along the border. Both chunks compute them from the same planet coordinates, so nothing is stitched. The ground run pairs every triangle edge to prove it.

## How it works

| File | Role |
|---|---|
| `GroundLog` | The one order of every change to the ground, by hulls and by tools. Saves it, loads it and hands it on |
| `GroundChange` | The record of a tool: 26 or 28 bytes in integers. Encode, decode, validate |
| `GroundStroke`, `ImpactField` | The record of a hull and the height field that these add up to |
| `GroundLedger` | The ordered list of each world, the short list of each 4 m block, and every question about it: `Top`, `Cover`, `Sky`, `Disturbed` |
| `GroundJudge` | For the owner of the ground: what a stroke frees, where poured earth comes to rest, which loose pieces fall |
| `GroundField` | The distance at a point. Terrain, then strokes, slumps and joints |
| `GroundThinning` | Which strokes still shape a block |
| `GroundContour` | One chunk to a mesh, as a compiled job |
| `DugGround` | Which chunks exist, at what size, and when they appear |
| `Strata`, `Ore`, `Lode`, `Lodes.hlsl`, `Outcrop.hlsl` | Bodies of ore, soil depth, black sand and placers. Mirrored for the picture |
| `Strata.hlsl` | Soil and rock in a cut wall |
| `GroundTool`, `GroundHand` | The soil hose: the rules for what one pair of hands may do, and what they do with it frame by frame |
| `GroundLive` | Strokes that a hand is still working on |
| `GroundStream`, `Digging.hlsl`, `MoverRig` | Grains, dust, sparks and sound, each for loam, sand, clay and rock as `GroundLedger.Stuff` names them, the light on the ground, the canister and its lamps |
| `CrewTerrain` | The host orders and sends, guests ask |
| `CrewHose` | What another pilot's hose is doing, some 20 bytes 15 times a second while it works. The onlooker's machine names the ground itself and runs a `GroundStream` of its own at the nozzle of that suit. Only a pour says what it is made of. How full the canister is comes with each of them and once more when he lets go, for the glass and the lamps (`MoverRig`) in the hand of that suit |
| `SoilMotor` | How a pilot walks where somebody has dug |
| `Ledge`, `Leap` | The edge that a jump can catch, and the jump itself |

**Soil and rock.** The loose layer is 0.2 to 2 m thick, deeper in hollows and thin on slopes. A dune is sand for 12 m down. Rock stands and breaks along one bedding plane and two joint sets. A bank of earth slides to 50° within two seconds and poured spoil rests at 35°. So does deep dry sand after a cut ([below](#dry-sand)). The slump is part of the shape of the stroke, not a simulation, so it needs no messages and is the same everywhere. Earth over a tunnel stays up while rock carries it and falls in where the bore reaches the soil. A bore in rock moves nothing but itself, however deep it lies.

**The same for everybody.** Everything that is kept follows from the order of the list and from the shape that each stroke comes to rest in: its bounds, the opened squares, the short lists. The clock decides nothing. A guest who gets the whole list in one frame ends up on the same ground, to the last bit, as the host who lived through it.

**The soil hose.** Dig starts a round stroke at the visible contact. Its centre travels 0.35 brush radii along the sight line on the first pull. The far tip is therefore 1.35 radii deep. The ring follows the intersection with the cut. A side view at its left edge shows the angle against local level and the distance to the tip, with a tick every metre. Holding extends the cut along the aim as the mesh recedes. Walking leaves that direction alone. Level chooses a passage when the pull starts walking forward into a wall or down into the ground. Start at rest to follow a plane, even while walking afterwards. A building survey keeps its own plane.

The hand is on one stroke at a time. It grows with every new mesh, some ten to twenty times a second, and stands at the end of the ground's list as a live stroke that no log knows (`GroundLive`). A stroke is written down once the hand has left its line, after 2.4 m, after 1.6 s, or when the button comes up. `GroundJudge` then measures it against the ground without any live stroke, and it becomes one record. Only dry sand starts moving when the stroke ends. A straight sweep costs a record every 2.4 m. A guest shows himself his own live strokes, asks the host at the same moment, and keeps them until the record comes back. A round cut is sampled thirty times a second whatever the frame rate, and between two samples the hand shows a part of the next bite. The moment a new mesh can be hit by the sight line still varies with frame rate.

A round or flat pour wholly outside a solid home wall can lean against it. The host clips the new pile and its rounded join to the nearest qualifying wall before billing. Kind 3 records that plane in place of the spoil byte and two extra bytes. The low 12 bits give the outward bearing in 4096 steps per turn. The high 12 give one plus the distance from the stroke midpoint in 2 cm steps. Guests and saves replay the plane even if the home moves. Old pours keep their original spread.

Three bits in the first byte of a record mark these strokes: `Fine`, and a `GroundForm` of round, passage, ramp or plane for a cut, round, pad or lump for a fill. A fill keeps the width of its crest in the free upper bits of the girth. Older saves have zeros there and read as before. The walls that this tool leaves are bound, so no bank slides after it except in dry sand, and neighbouring strokes melt into each other over 16 cm.

Between two meshes the vertex shader (`DigStep`) lets the face run from where it was to where it is, so the ground sinks evenly at any frame rate.

<a id="dry-sand"></a>**Dry sand.** Sand has no hold when it is dry. It rests near 34° (OSHA 1926 Subpart P, Appendix B, Kleinhans 2011), and here at the 35° of poured earth. A cut that starts in deep loose sand (`GroundMatter.Runs`, the sand sea of Ochre) carries a mark, `GroundChange.Slides`. A Panewort bed can hold a roof. Start a fresh round cut or passage under the bed with at least 35 cm of intact ground above its crown. The roots reach 45 to 60 cm, so leaving half a metre exposes some cups while the roof stands. Such a stroke takes no slide mark. The start of the stroke decides for its whole length, just as on bare dunes.

A sliding round Soil Hose cut keeps its 0.1 m crest mark. Other cuts, including those a hull makes in the volume, use kind 2 in the low nibble of the first byte. That leaves the crest free for the slope of a ramp or plane. A passage opens into a trench, with banks rising from its floor unless rock carries the roof. While the hand is on the stroke the wall stands. Once the record is written, the bank runs down within two seconds, for everybody, and grains and dust run with it. `GroundHiss` gives it one quiet voice at that place, as loud as the bank is fast. A basalt rock that drops into a dug hole sounds once where it lands (`StoneLanding`). Old records keep their original banks. A Soil Hose bank reaches 10 m at most. From 7 m on it ends in a steep scarp, since on a dune flank as steep as sand can lie it would never end.

**Crowded places.** Every 4 m block keeps its own list. After each 24 new strokes a worker finds out which of them still shape a surface there. The others are dropped from that block, and half metre cells that lie well inside the air are marked as open. So an answer costs what the surface nearby costs, not what the past costs. This replaces the baked voxels of the first plan. It loses no sharp edge, and only specks of about 10 cm go with it.

**Pouring.** Loose earth first rolls down to where it can lie. Then a cone rises there until the air that it fills holds the load. More earth on a heap raises that heap: the larger cone takes the place of the smaller one. The foot lies on the lowest ground that it covers. A pour from the soil hose melts into the ground over 20 cm. `GroundField.Pour` is that shape, and the judge bills by it, so the rim is paid for too. When the canister cannot pay for a stroke, the hose stops until the button is pressed again, because the next stroke would stand on earth that is not there.

**Loose pieces.** After a hand stroke a worker looks round the cut for pieces that hang in the air or hold on by a blade thinner than 17 cm. Each falls as one more small stroke in the list, so nobody else has to look for it, and it belongs to the digger.

**Ore.** Nineteen ores lie where the land gives a cause for them, as `Ore.cs` lists. A main body has small showings around it for kilometres, and as many again stay below. A hull, a cutter and the scanner all ask `Lode` at the same place, so they find the same. Gold grains lie on the bedrock along the shore and on the floor of any valley, however high. Grade follows shoots down the dip and rises with depth. Nothing is stored. Above a body the turf thins and the ground takes the colour of what weather makes of it. `dig-break-ore` cuts a trench across a reef and compares the scanner with the answer for a miner on its walls.

**Replaying a crowd.** A guest takes up to 96 records in host order per update. With one or two waiting the target is 0.5 ms. A longer queue gets 1.8 ms, leaving 0.2 ms for cleanup. After the first stroke the guest budgets the slowest stroke so far for the next one. A single stroke or restoring live previews can still overrun. The queue never sorts the log because later banks depend on earlier strokes. Instead, each dirty chunk enters the mesh queue once per batch. After the closest ring, guest chunks touching the 50 m circle go ahead of more distant visible chunks. Touching surfaces still swap together. This changes local scheduling only. The host sends the same records and no extra bytes.

**Appearing.** A stroke marks the chunks it touches. Workers contour them and bake their colliders. The main thread starts no further step in a frame once 0.7 ms are spent. Colliders go in one at a time, then the whole place changes its picture in one frame. The hole in the terrain opens after the volume is there, and plants, stones and parked ships hear about it at that moment. The same path changes the cell sizes as a pilot walks: 12.5 cm for the pilot's chunk and those around it, then 25 cm, 50 cm, 1 m and 2 m.

**Walking in it.** A capsule that rests on facets trips over each of them, stops dead at a lump in the roof and climbs a wall in steps. So within 4 m of dug ground the body hangs over the floor instead. Nine rays give the mean height and slope under both boots, and only what stands higher than 42 cm can touch him. Walls count as upright, ease him aside from 5 cm away and leave him his pace when he brushes them. He looks a quarter of a second ahead for a low roof and stoops as far as it takes, down to 1.2 m. He walks up 40°, scrambles up a 50° bank and slides from 54°. A step costs 0.03 ms. The old walk (**F4**) keeps its capsule.

**Everything else.** `TryFloor`, `TryGround`, `TryLand` and `Height` answer with the dug surface. Plants on moved ground are gone. Stones drop with the ground under them. A parked ship falls when the ground under its feet is dug away. Boots print on tunnel floors. Wind and rain fade with the share of sky at the ear, rain stops under a roof, and a work light comes on.

## Hulls and cutters in one place

A crash moves the height of the land. A tool cuts or fills its volume, which starts from that height. Both are records of one order in `GroundLog`, and its owner is whoever owns the ground: the host today, a region server later. Two lists cannot do this, however well each is ordered. A crater decides how far the bank over a tunnel slides and which squares open above it, so the two lists would have to reach everybody in the same mixture, which is one list.

- **When a hull lands on dug ground,** `GroundLedger.Struck` measures every tool stroke near it again, in the old order: how far its bank slides, which blocks have to know it and which squares lie open. So a crater that reaches a tunnel opens it.
- **A hull stroke counts from the land** and knows nothing of a pit that is already there. Where somebody has dug, the owner adds the same hole to the volume as the next records (`GroundLog.Deepen`). A ship ploughs through the floor of a pit or through a heap, and no core of soil stays where a hull has left. More than 1.5 m down in a pit the land above is left out, so the turf round its rim does not move with a hull on the floor.
- **A buried ship is held by the soil against its sides and its back.** After each stroke near it the share that still lies there is measured. It makes the ship lighter to pull free. Below a quarter she is let go and settles on what is under her. A tunnel through the rock below does not move her.
- **A hull that is pulled out** changes one stroke in small steps, 10 to 20 records from the first movement to the hole. Each moves the land at once, for everybody. The tool strokes near it are measured again only after the first and the last, and the volume gets its hole with the last. So a step costs little, and a save can leave out the steps between that nothing else followed (`GroundLog.Capture`). On the floor of a pit the steps leave no record at all, since the turf round the rim must not follow.
- **One picture.** Beside a pit the terrain tiles wait with a crater until the volume has it too, so no gap opens between them. Elsewhere the picture of a tile follows a hull over 0.4 s. The volume cannot, so beside one the tiles change at once too. The cabin of a wreck stays empty in both. In a dune the fine sand skin leaves the opened squares out.
- **How deep a wreck lies** follows from the records and not from the tiles, which show a change some frames later. So she counts as equally buried after the crash and after loading.
- **Saves of builds 0049 to 0057** hold hull strokes only and no order. `GroundLog.Parse` tells them by their first byte and reads them as the start of the order.
- **A question that a crash overtakes** is asked again. `GroundJudge` never pays for ground that a hull has just thrown out.
- **Many diggers** are judged side by side, up to twelve strokes at once. Strokes of one pilot, and strokes that meet in one place, stay in the order they were asked. Before a stroke is written down, every record that came in since it was measured is compared with its ground. One that touches it sends the stroke back to be measured again, so the same earth is never paid twice.

The two-player check lets a hull and a cutter meet three times, pit first, crater first and both at once, and compares the order, every kept stroke and the ground to the last bit, then once more after the guest has left and come back.

### Keeping ground on a dedicated server

Add `-crew-ground /path/to/world.ground` to the [local crew server](networking.md) command. Use a file in an existing directory and the same path on restart. The server creates a missing file and opens it exclusively. Without the option every launch still starts fresh. This keeps the landing seed, terrain revision, ground order, clock, pilot numbers and mining balances. See [networking](networking.md) for receipt recovery and the limits on other state. Journey files are separate.

The server flushes each group before sending its ground changes or mining receipts and at the end of an update that changed ground. On startup it verifies each group in order before applying it as settled ground. A short final group is discarded. An invalid header, corrupt complete group or incompatible version stops startup. Keep a backup of the file with the server stopped.

A page ends at the first committed group reaching 1,024 records since the previous boundary. Its checkpoint keeps the byte offset, first record number and hull slot counts under the same checksum as the seed and terrain revision. Late arrivals can read pages in order. The server holds the unfinished page and at most one decoded old page. These pages count across restarts. A guest of a persistent server always receives the ordered batches. The temporary block lists on disk-backed worlds cover only active queries, so they cannot supply a complete guest snapshot.

The persistent server pages each world's strokes, settled operations, birth times and spatial links through temporary files beside the journal. Each list caches up to 256 entries per world. A fixed directory of 65,536 offsets per world points into the spatial links. A query builds the blocks it needs in stroke order. Active fields, especially a heavily worked pit, can still use memory proportional to the local history. The log counts occupied entries after eviction, excluding spare capacity, active jobs and the fixed directory.

After the first sealed page and then whenever the sealed order has at least doubled, the server writes a checksummed `.state` file beside the journal. It includes settled banks and the depths under pressed hulls. Startup validates the journal and rebuilds hull indices and ice in order. A matching checkpoint lets it replay only the later digs and impacts against the ledger. A missing, checksum-damaged or mismatched checkpoint costs a full replay. Only the journal needs backing up. Leave space for scratch files and two copies of the checkpoint during replacement.

### What the meshes carry

| Channel | Terrain tiles and clods | Volume |
| --- | --- | --- |
| `COLOR` | Rock tone, wetness, one for streamed ground | The same, wetness replaced by bedrock, dry floor in alpha |
| `TEXCOORD1` | Habitat cover | The same |
| `TEXCOORD2` | Bedrock, then 1 for a dry floor, 1.3 on the wall of a hole, 2 for a clod | Depth below the surface, loose layer, 3 plus the hidden share of the sky, spoil |
| `TEXCOORD3` | Slope of the height that is still to go, that height, time of the change | Not there |

`TEXCOORD0` and `TEXCOORD4` to `TEXCOORD7` are free. The last two numbers of `TEXCOORD2` are free on tiles as long as the third stays below 2.5, which marks the volume. A mesh without a channel hands the shader another one in its place, so a new one needs values that tell it apart, and `IslandStream.Publish` has to clear the old layout of a reused tile.

## Around ships and the date line

- Poured earth stops short of pilots, hulls, landing gear and a stern ramp that is down. It may lie on the roof over a pilot in a tunnel. A parked trike rides up on it.
- The foot of an open ramp follows the ground when somebody digs or pours there.
- Tools refuse the last 60 m on both sides of the date line. The count of metres starts again there, and no lattice of blocks fits on both sides, so a pit across it would be cut in two. Hulls still plough across.
- A site that is out of sight costs nothing until somebody comes near.

## Numbers

Measured on the farm (M5 Ultra, editor, machines shared with other teams at loads of 40 to 140). Trust the growth inside a run, not the absolute values. The target Mac has not been measured.

**The test site:** a pit of 8 by 9 m, a 20 m ramp and a 16 m tunnel, dug at two strokes a second.

| | |
|---|---|
| Ground moved | 349 m³ solid, 436 m³ as loose spoil |
| Records | 47, 1,222 bytes, 359 bytes compressed |
| Main thread for the mesh | 0.13 to 0.24 ms mean, 0.8 to 6.9 ms worst of about 420 frames, over five runs |
| Main thread for one bite | 0.09 to 0.17 ms mean, 0.4 to 0.6 ms worst |
| From the wish to the owner's answer | 20 to 29 ms mean, on a worker |
| From the answer to the new mesh and collider | 40 to 70 ms for one bite, 65 to 120 ms for a tunnel stroke |
| One chunk on one worker, best case | 2.7 ms at 12.5 cm, 0.5 at 25 cm, 0.1 at 50 cm |
| Whole site near the pilot | 64,000 triangles |
| Open edges between chunks, six observer distances, all five sizes | 0 |
| Rays from above through 9,250 points of the site | 0 fell through, 11 met the mesh more than 20 cm from the field |

**One hole, 2,000 random bites by hand** (11 m wide, 11 m deep, 1,140 m³):

| Bites before | Answer | Main thread: judge, mesh, plants, worst frame of each | Longest list of a block | Before this change |
|---|---|---|---|---|
| 0 (idle) | | 0, 0.2, 10.6 ms | | |
| 100 | 24 ms | 0.4, 0.9, 7.2 ms | 70 | 4 ms in the frame of the bite at 50 |
| 300 | 23 ms | 0.4, 1.1, 8.0 ms | 184 | 28 ms in the frame |
| 1,000 | 19 ms | 0.5, 0.9, 8.1 ms | 459 | 131 ms in the frame |
| 2,000 | 19 ms | 0.8, 1.0, 8.9 ms | 576 | not reached |

These are from the quietest full run. In a second one, on a machine so busy that the average frame took twice as long, single frames reached 16 ms for the judge, 10 ms for the mesh and 74 ms for the plants. Standing on whole ground for 3,600 frames gave plant updates of up to 45 ms by themselves, so the farm cannot settle the question of hitches. The target Mac has to.

The mesh follows within 0.2 to 0.7 s in that hole, all of it on workers. Random bites leave far more facets than an orderly digger does. One bite in about 1.2 shook loose a piece that became a second record. Nothing larger than 20 cm was left hanging in the air.

**A shaft to 60 m with galleries:** a stroke costs the same at 60 m as at 10 m. The worst plant update is 6.5 ms, as on whole ground, where it was 251 ms. The mesh takes 0.3 ms at worst, where it was 31 ms. 49 chunks exist, where there were 990.

## Many players

| State | Owner | Sent | Cost |
|---|---|---|---|
| Ground changes | Host today, region server later. Never a client | Accepted strokes in order, to everybody near | 26 B each, 28 B against a wall. A digger makes two a second, so 52 B/s for each listener, and up to twice that while pieces break loose |
| A wish to dig or pour | The guest | 26 B and the last refusal he knew when he let go of the hose, one at a time | Refused unless the pilot is outside, both ends are within the reach of his hand in three dimensions, girth and length fit the tool, and he stays under 4 strokes a second |
| A guest's hopper | The host | A receipt to that guest: what came out, ore and grade, what he holds, and why if nothing happened | 12 B for each stroke, and the sentence of a refusal |
| Shape, slump, ore, stains, plants | Nobody. Derived | Nothing | 0 |

Two players dig the same spot: the owner takes one first. He measures the second stroke against the ground that the first one left, pays only for what was still there, and drops a stroke that frees nothing. Everybody follows one order, including a guest who arrives while others are digging. A pour that would bury a pilot or a ship is refused, and so is a pour from an empty hopper. After a refusal the host also refuses the pours that were already on their way, since they may stand on earth that never came. The guest pours again once he has heard of it and let go of the button. Every stroke gets one receipt, in the order of asking, also one that is out of reach or too soon: the guest settles his strokes by that order alone.

### Joining a busy pit

Servers using `-crew-ground` replay the original order because only active blocks are in memory. On other hosts at 512 records a new guest can start from a snapshot. The host freezes the state between records at order length N. Compression runs on a worker. Guests arriving within the next 511 records share that copy. Each gets a separate landing snapshot at its own order length M, centred on its first ship pose. This follows the spatial interest approach in Epic’s *Replication Graph* documentation. A 128 m half-width around the ship has another 128 m of neighbouring blocks. A further 128 m for tool origins covers runs, banks and block edges, including at the longitude seam. The guest gets even discarded strokes there, with block references and cell births renumbered in the original order. A distant hull keeps its first and last record for slot continuity. A hull reaching a local tile keeps every replacement.

The landing snapshot goes first. It installs a temporary world without claiming any part of the permanent order. Batches from N up to M fill the gap in the shared copy. Later batches alternate with distant pages. The guest applies new landing-world strokes immediately and retains the whole suffix in order. Once the complete snapshot passes validation, it replaces the temporary ground and the guest applies the suffix to it before physics runs again. This can stall after a long transfer. Travel beyond the landing area depends on the full copy. A broken line discards temporary ground and partial pages. Reconnects use replay with duplicate suppression. Orders below 512 use replay. Host capture still scans history per arrival.

Terrain v12 keeps the landing when the shared copy exceeds 128 MiB raw or compressed, or compression fails. After filling the gap to M, the host alternates live batches with batches covering [0, N). The guest checks the older stream separately against the hull counts at N. It replays the landing planet into a private ledger and impact field under the usual per-frame replay budget. Other worlds can populate directly. After N, the queued suffix follows in order. When replay catches up, the guest publishes the whole landing world between frames. On interruption only the contiguous history survives for reconnect. If the landing itself cannot be sent, the shared image or ordinary replay still works without it.

For a quiet join with L compressed landing bytes including the four-byte raw size, framed terrain bytes through local installation are 15 for the request watermark, 15 for the landing world, N and five hull counts, L, and 24 per 4096-byte page (13 for the tag, M, size and offset plus 11 for replica and transport). Twenty identical arrivals use twenty times that. This excludes the roster, other channels and later history. Pages share the host’s history budget.

The snapshot holds a single ordered table of strokes, the settled bank bounds, and each 4 m block's kept and pending references and cell openings. A pending batch still thins in the usual order. Open squares, chunk coverage, collected rocks, hull slots with their original press depths, and ice come along too. A guest builds the shape of each tool stroke without measuring slopes or opening the ground again. It can skip all historical calls to `GroundLog.Take` and the thinning work already done on the host. At 162,000 records this skips at least 1,688 updates of replay at up to 96 records per update. Transfer, decoding, survey, remaining thinning, mesh work and live records still take time.

The original strokes stay in the table on both machines, even when every block has dropped them. A later crash can bring one back through `Struck` and `Relay`, including from across a block border. This costs space proportional to history. The snapshot does not change saved flights. The order boundary follows Ongaro and Ousterhout, *In Search of an Understandable Consensus Algorithm*, section 7.

A guest's wish and the strokes of a guest's own hull use the same message. The host gives both their place in [the one order](#hulls-and-cutters-in-one-place).

## Try it

Take the soil hose with **7**. The [flight guide](flight-guide.md#dig-the-ground) has the controls.

```sh
HELIOPAUSE_LOOK_VIEWS=dig bash Tools/Tests/Look/render.sh "$PWD" /tmp/ground
HELIOPAUSE_LOOK_VIEWS=dig-trial-crowd-deep bash Tools/Tests/Look/render.sh "$PWD" /tmp/trial
```

The first digs a pit, a ramp and a tunnel through a vein beside the landing site, walks down it, photographs it, and checks the seams, the wire format and a replay. The second runs single cases from `GroundTrials`: `record`, `replay`, `snapshot`, `crowd`, `deep`, `keys`, `pour`, `guest` and `ship`. `dig-trial` runs all of them. Run `dig-trial-journal` separately to compare a checkpoint and replacement hull tail with uninterrupted play across a block border. It pads the order with repeated pickup records, commits dig 1,296,001 and its receipt, and reopens after a short final write. The flight suite and the [two-player check](../Tools/Tests/Crew/README.md) cover the rules in the game.

## Long histories in memory

Every stroke stays reachable, because a crash can lay bare any of them. `GroundPast` keeps the newest 32,768 to 36,863 entries of each list as they are, which is all that a solo or player-hosted flight can hold. Older pages of 4,096 keep the raw stroke (36 bytes), its bank (12 bytes) and one byte for its world. The rest of the shape is worked out from the stroke when it is read. Old hull strokes, ice and collected blocks stay whole. A server with a ground journal pages through files instead.

At 720,000 records, two hours at 100 per second, plain lists held 187 MiB for order, log, ops and births, and 5.5 MiB more for the slot table, before spare capacity. `Tools/Tests/Ground/PastChecks.cs` measures 48.5 MiB with spare capacity for the same lists, on .NET without Unity. Memory still grows by about 49 bytes per record, up to the limit of the server. Blocks, fields, meshes and colliders are not part of these numbers. Code that looks for strokes near a place asks `GroundLedger.Around`, which reads raw strokes only.

## Limits

- Solo and player-hosted flights hold 32,768 changes within the save budget. A dedicated server without a journal holds 1,296,000 across all worlds. At 100 miners making 1.8 records each per second that is 120 minutes. Crashes, loose pieces and other changes share the allowance. At the limit the ground refuses more.
- With `-crew-ground` the limit is 134,217,728 across all worlds. One week at 187.6 records/s uses 113,460,480. At 27 bytes per dig, one dig and one 24-byte receipt per group cost about 14.64 GB of journal for that week (56 bytes of framing and order data, 22 bytes of account data, 32 bytes per sealed page). Allow more for other account updates, refusals and longer receipts. Scratch and state sizes depend on the number of squares touched. Spatial links and byte positions use 64 bits. Old state images rebuild from the unchanged journal.
- Each receipt waits for a synchronous disk flush. At 187.6 groups/s the whole budget per group averages 5.33 ms including gameplay. Checkpoint copies and prefix reads also run on the server thread. The record limit does not guarantee this rate.
- A guest on a persistent server, a returning guest, or one whose snapshot is over 128 MiB, still gets the whole order. For 1,296,000 tool records that is 34,992,000 bytes plus 13,500 six-byte batch headers, or 35,073,000 bytes before transport overhead. At 64,000 bytes/s that alone takes 548 seconds. Applying up to 96 records per update at 60 updates per second takes at least 225 seconds and can overlap transfer. At most 16 of those can be hull, ice or pickup records. At the week count that is 3,070,524,240 bytes for 27-byte records in full batches, over 13 hours at the same bandwidth before live traffic. Guests keep the order in memory. Guests at different positions can repeatedly evict the single cached page. These are counts, not measured join times.
- A light touch that only scars the ground (`Scar`) leaves no mark on the floor of a pit.
- Sand runs back only after a cut that starts in the sand sea of Ochre. Shallow sand elsewhere holds, and so do cuts in older saves. On a dune flank near the angle of rest a bank still ends in a steep scarp.
- Sand that has run into a pit counts as dug, so a pit of 2.4 m in a dune fills the canister in four seconds.
- Rock never caves in, however wide the roof. Slumped earth counts as dug and goes to the digger.
- A full hopper (40 m³) does not stop the cutter. What does not fit is lost.
- A heap can also fill a tunnel that runs less than 15 cm below its foot.
- Pits below sea level stay dry.
- A pit fades from about 260 m and is gone at 363 m, with the terrain that it is cut into. Pictures from 120 and 240 m show no seam. Large earthworks need a height overlay for the distance.
- Suits and tools in a tunnel still take the light of the open sky. Only the ground darkens.
- A ship knows the highest ground only. One that comes to rest with her bow in the mouth of a tunnel is eased up on its roof, by a metre in the slope check. One that slides against the wall of a deep pit, while the floor is dug from under her in large strokes, can be lifted onto its rim.
- Animals know the surface, not tunnels. The trike has not been tried on dug ground.
- The host can judge only strokes on the world where he is.
- Placers find valleys from the ground around them. The home team's river map will know better.

## Next

1. Sand that runs back after passages, levelling and hulls, under boots and engine wash.
2. Save and send crowded places as their short lists instead of their history.
3. A power limit for each kind of rock, and ore as freight.
4. Mean height change for each 4 m square, sent with the region, so that quarries and dams show from the air.
5. Water: a table under the ground, and pits that fill.
6. Roof stability: measure the free span once per stroke and drop what cannot hold as a second record. The search for loose pieces is the start of it.

## For the owner to decide

Settled for now: 100 m deep, no roof falls on a player, pits stay dry, a full hopper does not stop the cutter.

| Question | Recommendation |
|---|---|
| Where may a player dig? | The date line remains off limits |
| How deep? | 100 m at first. Tested to 60 m. Neither the format nor the cost sets a limit |
| Does the ground heal? | Yes, where nobody has a claim: hand-sized holes in a month, the rest within a year. Claims and tunnels in use stay |
| Can a roof fall on a player? | Not yet. First as a warning sound and dust, later as a real risk for wide roofs in poor rock |
| How common is ore? | Two or three showings in a square kilometre, as `Ore.cs` has them |
| Should pits below the water table flood? | Yes, with the water work |
