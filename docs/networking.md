# Networking

[Heliopause](../README.md) · [Development](development.md) · [Crew checks](../Tools/Tests/Crew/README.md)

Work out what you can. Send only decisions. Give every fact one named writer.

In normal play one player hosts the others over TCP on a private network. How many fit follows from that machine and its line, not from a number in the code.

One rule carries the rest: what a player costs must follow from who is near them, never from how many are in the session.

## Local crew server

Run the existing player executable in a terminal on the same machine as the guest.

```sh
"$PLAYER" -batchmode -nographics -crew-server -logFile -
```

Set `PLAYER` to the executable inside the app. Wait for `Crew server listening on 127.0.0.1:47835, pilots=0`. Open another copy of the same build, choose Join and enter `127.0.0.1`. The first guest is pilot 1. Omitting `-crew-server` keeps the usual player, even in batch mode.

For a dedicated server with 200 mixed pilots, budget at least four Unity job workers. Check `jobWorkers` on the listening line. Unity chooses the default for the hardware and platform. The reported logical processor count alone does not guarantee a worker count. On a host with at least four workers, add `-job-worker-count 4` to reproduce the four-worker setup. [Unity ignores a request above its default maximum](https://docs.unity.com/en-us/engine/6000.7/script-reference/unity/jobs/lowlevel/unsafe/jobsutility/jobworkermaximumcount). The server load test uses two through 100 pilots and four above that. Each crowd process keeps two.

On a shared Studio with 200 on one square, two server workers left an average of 204.5 digs waiting to start and four left 2.3. The twelve active slots include sifting after the reply. Keep overlapping ground and each miner’s requests ordered. Run `python3 -B Tools/Tests/Crew/serverload.py --dig-queue --offline` for the queue model. Without `--offline` the same comparison counts work on a shared Studio. Only an exclusive run can establish reply times and pose gaps.

By default one process hosts a fresh world in memory on loopback. It keeps time and accepts guests after everyone leaves. Stop the process to discard the world. No account or host save is involved. The server owns admissions, the seed, landing sites on Vesper, the shared clock and the ordered histories. Guests fly their own ships and draw the scene. This uses the existing protocol and adds zero bytes per update. With no guests there is no game traffic.

To keep ground between launches, use the same file in an existing directory each time.

```sh
"$PLAYER" -batchmode -nographics -crew-server -crew-ground /path/to/world.ground -logFile -
```

The server creates a missing file and opens it exclusively. Back it up with the server stopped. A short final group is discarded. A bad checksum stops startup. The file holds the seed, relief revision, ordered terrain and shared clock. Time stops offline. Every group saves the clock, with a checkpoint every ten seconds of otherwise idle time. Earlier ground-only files open with time zero and no pilot history. The [ground limits](ground.md) still apply.

The server records the hash of each new pilot secret before welcome. Rejoining with the same secret restores the pilot number and mining canister. Each mining decision stores the pilot's next durable number, full canister balance and exact receipt in the same checksummed group as the resulting terrain. The receipt carries the durable number and a whole-stone bit. A pending pour only reserves earth in memory. The server flushes before replying or showing the cut. Cold history reads skip account changes. Disk costs beyond the ground group are 9 bytes for clock alone or 22 plus receipt length for a decision. Each report of a guest save is a group of 73 bytes including framing. Synchronous flush costs are unmeasured.

**Homes across a restart.** With `-crew-ground` the server flushes the home ledger, owners, visitor stock and locker receipts together before granting accepted moves. One compressed snapshot covers a publish tick's moves. Other changes checkpoint every minute and on clean shutdown. The last complete snapshot wins. Older journals start with no homes. A retry before the grant gets the saved withdrawal, and a retry after a lost pile reply gets the saved pile answer. Neither depends on seed or time. This adds no network bytes. A standalone home group costs 65 bytes plus the deflated UTF-8 JSON (up to 64 MiB compressed). Full snapshots accumulate in the journal and the flush can stall a tick.

**Ore awards across a restart.** The server owns what was awarded. The guest's crew save owns what was received. That save holds the last durable number, the pilot number, the cut part of the next lump and all lumps still in the air, together with the pack, boxes and stores they belong to. The world is its seed. Once the file is on disk the guest reports the number in 5 bytes, at most once per save. The live acknowledgment only frees the seat's queue. The server keeps every receipt with ore above the last reported number, rebuilds that list from the journal and offers it in order on a fresh join, with request zero and new wire numbers. The guest waits for its own inventory, skips numbers it already holds and puts the rest, fallen pieces and whole stones included, into the ship's stores. Lumps without room wait in the save. This follows [Amazon's guidance on safe retries](https://aws.amazon.com/builders-library/making-retries-safe-with-idempotent-APIs/).

If only the guest's process ends, the server still has the pack it heard of last. Gear updates carry the durable number, the cut part and the waiting lumps in 9 bytes plus 10 per stack. A nonempty flight or an ore box adds a 4 byte guest report number. The guest checkpoints the last number sent with its cargo. The later award wins. On a tie, a checkpoint covering the host's pending report supplies all ore, including any lumps already settled into boxes. A newer report still wins, even on a host without award numbers. Gear 20 includes unfinished cuts by mineral (one terminator plus 17 bytes per mineral for kind, volume and assay). It always has one count byte for boxes. While the award number is ahead of disk, or the save on disk still has lumps in the air, the guest includes each ore box (16 bytes for its ID, one for stack count and 10 per stack). A landing changes Gear even with an unchanged pack. A report newer than the checkpoint replaces saved box contents by ID, also at an equal award, keeping the saved positions. Ore from a box printed since the checkpoint waits for room in ship stores. A guest without a save folder reports at once. A server started from an older copy of its file lowers the guest's number to its own.

Journals from before these numbers reached the guest still open. Their old awards count as settled, because nobody can tell which were paid. A restart requires a fresh join. Seats, ships, gear, cargo, buildings, other replicas and pending work remain process-local on this server.

On the local server a Dray starts empty. The server keeps one solar pallet slot per pilot for the life of the world. Only a yard transfer changes occupancy. The captain moves an existing load and checks the hook, people and colliders in the local scene. The listener checks the captain, landing, ramp stroke and slope, released load and a clearance sample less than a second old. It trusts the captain for scene physics. A transfer or reconnect advances the slot revision and sends the result directly to the captain. Nearby observers get the latest retained crane state within 250 m. Nothing is inferred from seed or clock.

Crane v4 adds a four-byte revision and one clearance flag per report. A clear ramp adds 12 bytes for the measured foot and pitch. While clear and otherwise idle the captain refreshes twice per second, 122 bytes/s empty or 154 bytes/s loaded including replica headers, excluding transport. A closed idle ramp sends nothing.

Run `python3 -B Tools/Tests/Crew/run.py server` on a Studio. It builds once, picks an isolated loopback port, starts the empty server, joins with an ordinary muted player, checks gear, clock exchange and solar pallet transfers and leaves the server running empty for another second.

Run `python3 -B Tools/Tests/Crew/run.py serverpair` on a Studio. It starts an empty server on an isolated loopback port and joins two muted players. Both must see the other ship and the same fuel cell in pilot 2's hands. The runner cuts pilot 2's link for five seconds. Pilot 1 takes another cell while the server holds seat 2. Both players must agree on the seats, cell IDs and revisions after reconnecting and after docking both cells. The server keeps ticking for another second after both leave.

Endpoint 0 sends host records and the initial gear reply. Only a player host has a seat at 0. A full roster must name the receiving guest, even when alone.

- Craters and contacts work from numbers alone. The host keeps durable plant changes and trodden ground in `FloraHistory`. A late guest receives the same 82-byte falls and compressed tread in pages of up to 64 tiles or 15,000 compressed bytes plus 8 replica bytes. The host sends the nearest tile centres on the same planet first, then other planets newest first. Each cursor skips tiles that expired or were evicted before encoding. Each record names its planet and seed. Guests animate falls, stamp tracks and refresh patches.
- On Vesper the local server uses the terrain seed, shared clock and `FloraHistory` without loading plants. Players can lift, set, press and clip Ribbon Sedge and Knotbloom, compost sedge, and park or recover cases. Where the survey finds Pipereed, players can lift and set runners and cut both the original clump and its runner. Plant records cost 128 bytes for sedge or Knotbloom and 39 for Pipereed before framing.
- The guest running the herd reports bites (32 bytes each). The server updates and shares the reserve only for rooted Ribbon Sedge in a recorded bed. It ignores bites on wild plants.
- The server checks soil but still relies on the guest to flag shade and rocks when setting a plant. Keepnut picking and transplanting require a loaded field and remain disabled.

## Before adding a shared feature

Answer these in the change that adds it.

1. **Can the other machine work it out?** Same place, same time and same seed give the same terrain, weather, sea, growth and animals. Send nothing for those.
2. **Who writes it?** Exactly one machine. See [the table](#who-owns-what).
3. **What kind of news is it?** Latest value, ordered fact or request.
4. **Where is it?** On a deck, in ship metres, or on a planet, as a `Place`. Never both. People walk and ride far from their ships, so measure from where someone stands (`CrewSession.Nearby`), never from their ship. Turn local metres on the ground into a `Place` with `Tread`, because each machine lays its terrain out flat. `CrewCoordinates.Drawn` puts a ship on that ground, and `Lay` a trike that is far from its ship.
5. **Who needs to hear it, and from how far?** Name the metres in the contract row. Everyone is the expensive answer.

Then build it from these parts.

| Part | Use it for | Rule |
| --- | --- | --- |
| [`CrewWire`](../Assets/Heliopause/Runtime/CrewWire.cs) | Any new message | Write one walk. It checks, writes and reads. Do not add a second list of ranges. |
| [`CrewSnapshots`](../Assets/Heliopause/Runtime/CrewSnapshot.cs) | Anything that moves | Add the field to a part of `CrewFrame`. Parts are sent whole, only when their bits change, until acknowledged. |
| [`CrewSession.Contract`](../Assets/Heliopause/Runtime/CrewReplica.cs) | World and ship state with its own channel | Add a row. It states the flow, the writer, a version and, if the fact matters only nearby, a reach in metres. |
| [`CrewPlayback`](../Assets/Heliopause/Runtime/CrewPlayback.cs) | Drawing anything that moves on another machine | Give it a pose, a speed and a time. It hides uneven gaps, lost seconds and slow rates. |
| [`CrewRequest`](../Assets/Heliopause/Runtime/CrewRequest.cs) | Asking another machine to act | Ask for an end state and say what was seen. Return exactly one `CrewAnswer`. |
| [`Place`](../Assets/Heliopause/Runtime/CrewPlace.cs) | Any position on a planet | Pass the world. Never read `OceanWorld.World` in shared code. |
| `BinarySystem.Time` | Any shared moment | One clock for planets, weather, growth and sea. A pilot's own 30x orbit never moves it. |

Raise the layout or version number next to any walk or channel whose bytes change. The golden packet check fails until you do. Both ends hash these numbers into a protocol number, and refuse each other by name if they differ.

### Flows

- **Stream**: sampled over and over. A stalled peer skips it. Animals, fish, boot prints.
- **State**: the newest value wins, but it is sent once, when it changes. Give the row a reach and the host keeps the newest record of each pilot. Whoever comes that near gets it, however old it is, so nobody misses one by arriving late. Do that only if every record says all there is to say. Damage, gear, switches, vehicles, shared places. A pilot may have several records in one channel, one for each vehicle for example. Then override `Slot`. What stands far from its owner, such as a vehicle that was left behind, says so in `Apart` and reaches everybody. Without a reach every record goes to everybody at once. Fuel cells.
- **Log**: every record counts, in order. Changes to the ground, felled trees, deaths.

### Verdicts

A receiver returns one of three.

- **Applied**.
- **Ignored**: well formed, but late, elsewhere, or in disagreement with something this machine worked out. Counted, never fatal, still relayed.
- **Malformed**: the bytes break the format. The link closes and the log names the channel.

Check shape and range the same way on every machine. Judge distance and plausibility on the host only.

## Who owns what

| Fact | Writer | How it travels |
| --- | --- | --- |
| Terrain, planets, sun, weather, snow in the air and on everything, sea, orbital rocks | Nobody. Derived. | Seed and clock, once. Ground heights are compared at the door. |
| Plant sites and ages, animal identities, prices | Nobody. Derived. | Not sent |
| Footprint shape, tyre marks, springs, breath, clouds, sound | Nobody. Derived. | Never sent |
| Gravity revision | Host | One padding bit in Welcome on join and reconnect, zero added bytes and zero bytes per second. Each machine computes pull from world and altitude before predicting motion. A saved crew keeps its revision. A different revision cannot resume a saved ship or a live connection. Leaving restores the previous setting. |
| Session time, pilot numbers, landing sites | Host | Welcome, then a probe once a second |
| Ship hold | Captain writes item slots, host writes building stock, visitor writes their pack | While open, a directed 17 byte poll each second. On change, 16 bytes plus 24 slots of 2 to 10 bytes each. A standing pilot's sample CrewRequest takes 55 bytes plus the message kind. A receipt costs 21 bytes, a retry check 20. Gear adds 8 bytes after settlement. The drawer uses existing fittings. Dragging and block placement in the grid stay local. Seed and clock supply nothing. |
| Party, boarding, names, landings, test weather front | Host | Roster, one record per pilot, when that record changes |
| Changes to the ground, felled trees, deaths | Host. Guests ask. | Log |
| Satellites | Host | Ordered full record per satellite at join, reconnect and on changes. Only the host samples homes. A new pass sends the latest report, retained through radio silence. Per listener, 147 bytes before a pass, 188 with readings, 222 with a night record, plus 11 framing. Each machine advances orbit, pointing, gas and battery from the shared clock at zero bytes per second. |
| Belts and great rocks a scan has found | Host. Guests ask. | Log. The whole list at join and reconnect, later only new finds: 2 bytes each after a 2 byte count, plus 11 framing. Where a rock is comes from seed and clock. |
| Guest satellite strikes | Host | The pilot sends loaded kilograms in full orbital hull samples (+3 bytes, typically once a second, zero extra on deltas). The host sweeps the guest hull between consecutive samples and publishes the changed satellite. Only that pilot receives the contact log entry (52 bytes plus 11 framing). |
| Ship collisions | Host | Log |
| Ship pose, drive, doors, air, water, reactor | Its pilot | Snapshot |
| A pilot's body | That pilot | Snapshot, on a deck or at a `Place` |
| [Parked ships](../Assets/Heliopause/Runtime/CrewParked.cs) | Host | State. Replace the list on join, reconnect and change. Each machine draws nearby hulls from the saved Place, attitude and damage. No seed or clock prediction. |
| Hull damage, cabin switches, pack and suit, vehicles | Its pilot | State. A vehicle is named by its owner and its place in their garage. |
| Swift suit rail | Each pilot brings their own hooks to either Swift. | The pilot saves rail, outfit and air together, including while visiting. No seed or clock reconstruction. Zero rail bytes. CrewGear already sends the outfit and air. |
| A safety line in orbit | The pilot on it | Its rail and length, with the body. Everyone hangs the same line from those. |
| Whether the drives are locked for someone outside, and the door shut behind the last one in | Nobody. The captain's machine sees who is outside and how much suit air they have. | Not sent |
| What an open door loses in a warp or a steep climb | The captain's machine finds it. Fuel cells go to the host as a request, cases and vehicles change as they always do. | Request, cargo facts, vehicle state |
| Somebody falling, swimming or on foot below a ship in flight | That pilot | Their body, on the deck they left or at a `Place` |
| Air going out before a door opens | Nobody. A passenger sees a room open to space while every door is shut. | Not sent |
| A pilot's shared places on the map | That pilot | State, whole list, on change. Private places are never sent. |
| A freight case, also on the bed of a vehicle | The captain who owns the box | Cargo facts, when they change |
| A friend's mining claw | The miner shows the cut. The host judges the ore. | Hose stream within 80 m. The target, normal, optional bend, ore and progress travel with a receipt number. For 0.55 s the latest accepted piece includes its own place, ore and radius. The first number sets a baseline. Each viewer animates later pieces once and stops after 0.4 s of silence. No clock prediction or remote rumble. The eight nearest at work, those in view first, get the full beam or the flying soil. Everyone else within 45 m keeps the tool, a plain beam and the returning piece, without a physics query (`CrewHose.Front`). Up to 23 bytes for a straight beam, 42 with bend and piece, plus 11 framing. At 15 Hz that is up to 795 bytes/s per listener. |
| A hand on its way to a plate | That pilot | Stream, once, as the hand sets out. What the plate does travels as before. |
| Live animals and fish | One nearby pilot, the lowest number in range | Stream. Whole animals every 1.5 s, in between only the steps of those that moved. |
| A line of chat | Host. Guests ask. | Log, only to those who may read it, about 60 bytes each |

**Ground batches (Terrain v11).** The host sends the same ordered log to everyone, up to 96 records per six-byte batch header. For fine round digs, bit 4 of the version marks a packed batch. The first record costs 27 bytes. Each following cut with the same world, head, girth, material and time costs one tag plus three signed centimetre differences of 1–4 bytes each. Repeated runs cost nothing, changed runs take 3–7 bytes. A changed common field costs a tag and a full record. Mixed shapes and batches without a saving use the original format. Like [Fiedler’s delta encoding](https://gafferongames.com/post/snapshot_compression/), this needs a known baseline. Here the previous cut is always in the same packet, so a guest can replay from zero with different batch boundaries. Guests expand before validation and skip the known prefix. Seed and clock supply no missing cuts. Saves still store full records.

In the hp-sdlh5 .NET line replay with the original 20-byte receipts (300 Swift players in groups of ten, 200 cuts/s), ground including receipts and framing fell from 14.16 to 5.03 Mbit/s with equal strokes, or 6.40 with varying single-axis runs. These are modelled flat cuts at digger positions, with common radius and filter. Real changes of material, tool and elevation can cost more.

**Mining receipts (Terrain v9).** The same channel carries late join snapshots (see [Joining a busy pit](ground.md#joining-a-busy-pit)). The host judges each stroke once and keeps unanswered receipts for the reserved seat. The guest keeps the stroke and contact locally. On reconnect the host sends the last request it saw and replays unacknowledged results in order. The guest discards unsent strokes, matches by request number and applies each receipt number once, including separate receipts for fallen fragments. Neither seed nor clock can recover a receipt. A friend host uses the same numbered offers as a server with a journal. Both send a 9 byte balance before replaying 24 byte awards. A temporary dedicated server without a journal still parks only unanswered whole blocks on deliberate exit.

A friend saves the book with the ground, including while visiting another ship. Schema 37 stores issued and saved numbers, hopper and count in 14 bytes per pilot in pilot number order, then 24 bytes per outstanding award, all encoded together in base64. Older saves start every known pilot at zero. The book allows 4096 outstanding awards across the crew (128 KiB encoded for the slips). The host reserves space for queued strokes and up to four loose pieces each before accepting another stroke. Guest saves free space. A host rollback can still leave extra ore in a newer guest inventory.

A file-backed server also sends the canister balance on join or reconnect and the last durable number for 9 bytes plus 7 framing. Each receipt costs 24 bytes plus up to 80 bytes of refusal text. The cumulative acknowledgment and the last request number sent at join each cost 4 bytes. Add 7 bytes per replica message before transport. Two simple cuts per second cost 84 bytes/s for receipts and acknowledgments together. Idle costs nothing.

The host keeps one orbital tick of satellite history for delayed crossings. It skips flight gaps over 250 ms, samples more than 500 ms from the shared clock, warp, transfers and discontinuities. The pilot applies the scrape in hull coordinates and adds the velocity change in inertial axes to the current flight. A reply over one second old expires. Rejoining restores the host's satellite state without replaying recoil. This follows [Riot's bounded lag compensation](https://www.riotgames.com/en/news/peeking-valorants-netcode). In a friends game the pilot still supplies flight and mass. The host checks continuity and dry weight but does not simulate the pilot's controls.

A parked list costs 12 bytes per listener for framing, replica header and count, plus 71 per hull and 35 per strike. At most eight ships fit. The host sends no cargo or pilot records for them. Meshes, ground contact and visibility are local. At rest the list costs zero bytes per second. Run `python3 -B Tools/Tests/Crew/run.py parked` on a Studio to check both ends of a broken link.

The pilot simulates, the host judges, and the host alone commits anything of shared value. The host does not fly the ships. Contact flight depends on frame rate and Unity physics, so replaying a pilot's inputs elsewhere gives a different path.

The host also sweeps a floating pilot’s shoulders, waist and boots against the satellite. A suit hit returns only the inertial change in suit velocity to that pilot (28 bytes plus 11 framing). A suit hit leaves the panels intact.

### Guest satellite release

The pilot owns the freight case. Unfolding and aiming stay local until release.
On their own ship the guest sends a `CrewRequest` with the case ID and revision,
tethered body, orbit and panel pose. A nearby release costs 147 bytes plus 4 framing.
The host checks the carried case and flight, chooses the home and satellite ID,
then publishes the satellite. The guest removes that case on acceptance.
A retry after a dropped answer uses the same request number. The seat keeps the
decision through reconnect. A process restart loses that receipt.

### Dropped stacks in a crew

The host owns pile revisions, stacks and decisions. A guest owns their pack.
The guest checks the floor, walls and water locally, reserves one pocket and
saves the offer before sending it. The host checks the reported gear, distance
from the pilot, deck identity and the same home access as a locker. A deck is
identified by its pilot as well as its hull. A world pile uses the same flat
metres and longitude wrap as Perch. Meshes and aim stay local. Seed and clock
create no piles and remove none.

Each pocket move has one serial per pilot. A partial pickup gives the remainder
a new revision and continues while the same pilot can fit more. Two readers of
one revision cannot both take it. A guest missing an answer asks for that
serial again. If the request never arrived the host records a refusal before
the guest refunds the pocket. A saved pending pocket takes precedence over
older gear on rejoin. This follows [Amazon's guidance on retries](https://aws.amazon.com/builders-library/making-retries-safe-with-idempotent-APIs/).
A friend saves piles and replies together in schema 42. A persistent server
commits them in the same frame of the existing `-crew-ground` journal. A server
started without a journal keeps a transient world. Replies wait for the flush.
Cold ground reads, another journal write or shutdown can still wait on it.

One iron lump on the ground costs 73 bytes to offer and 71 to show, including
the four byte transport prefix. A take costs 22, a status query 17, an answer
23 plus 8 for charged items, and a removal 16. Gear adds four bytes for the
last settled serial. Pile traffic uses reliable ordered delivery. The host
shares one encoded record across listeners within 60 m. It checks up to 24
listeners per frame, with 32 records each. At most 24 decisions enter one
flush. The limit is 3,072 stack records per world, 256 per pile, 32 piles
within 10 m. New drops at the limit are refused.

Managed measurement with `Tools/Tests/Drops/run.py` on Linux, three groups
1 km apart, each with 100 pilots and 1,000 iron piles spaced 3.5 m apart.
The first row counts journal bytes. The other rows count framed network bytes.
Times cover decisions and journal encoding or visibility and packet preparation.
They exclude socket delivery, Unity, and the rest of the simulation.

| Work | Bytes | Batches | Total ms | Peak ms |
|---|---:|---:|---:|---:|
| 3,000 drops | 243,890 | 130 | 91.958 | 4.469 |
| Enter range | 17,158,428 | 429 | 46.678 | 12.706 |
| Stay still | 0 | 13 | 0.048 | 0.006 |
| Walk 2 m | 199,746 | 13 | 27.541 | 2.810 |
| Leave range | 3,836,592 | 429 | 22.592 | 1.521 |

The host checkpoint used 242,012 base64 characters. Separate waits for the
130 durable writes totalled 4,580.569 ms on this filesystem. These costs
describe the managed check only. The shared server frame budget remains unproven.

## How a session runs

**Door.** A guest sends its build, protocol number, name and secret. The host answers with a pilot number, the clock, the landing sites and 320 ground heights, or with a reason: Build, Protocol, Full, Name, Timeout or Replaced. Full means that the host's line, its time per frame or the ground has no room for one more. See `CrewLimits`. A single slow frame never counts as full, because friends who join together cause a few. The guest refuses ground that differs by more than 1 cm. The worker holds up to 320 pending sockets until admission or closure. Further callers wait in the TCP listen queue so a new arrival cannot evict a greeting queued for the game. The host requests a backlog of 320. The OS can cap it lower, so callers may still need to redial.

**Pilot number.** Every message calls a pilot by number. It is public and lasts for the session. A connection has its own private number that only `CrewTransport` and the code that calls it can see. The guest makes a secret for each host address and sends it only in the greeting. A returning secret gets its number and pack back, and replaces its old connection at once. On an unencrypted network the host, and anyone recording traffic, can still read that secret.

**Order.** Facts go before anything that depends on them. Within one send: roster or cargo, then snapshots, then channels.

**Ship numbers.** A crew seat carries the ship number from [ShipType](../Assets/Heliopause/Runtime/ShipType.cs). Keep number 2 reserved. Old solo saves convert it to Dray before play. Check the [roster reader](../Assets/Heliopause/Runtime/CrewRoster.cs) when changing the fleet.

**Visiting a ship.** Tab and the aft drawer open the same copy of the visited hold. The host checks boarding and the captain compares the requested revision and exact stack before moving items. The host compares the observed balance for whole building crates. A visitor reserves one pocket, saves the parcel and asks once. Following [Amazon’s guidance on safe retries](https://aws.amazon.com/builders-library/making-retries-safe-with-idempotent-APIs/), a lost answer is checked against the printer receipt book by pilot and number. An unseen check closes that number as refused. Schema 41 retains a pending parcel or the last settled number so an older Gear update cannot restore the previous pack. A disconnected captain must return for a pending item transfer to settle. Friends still trust each other to report what they put in.

**Cargo.** The captain sends the landed flag and box count (6 bits), then a 12-bit length and up to 2048 bytes of JSON per box. The host relays the same data in the roster. Placement and contents come from the captain. Neither the clock nor the seed reconstructs them. A visitor keeps their own account. The save returns a visitor's box to the hold and restores a captain's own carried box to their hands.

**Full holds at join.** The host queues references to the encoded seats and cargo for each publication. It sends a roster page only with positive link credit and less than 32 KiB waiting on the socket. A page targets 32 KiB and can take one larger seat within the 64 KiB payload limit. The whole frame counts against future credit. This uses the existing token bucket and socket feedback (see [RFC 3290 Appendix A](https://www.rfc-editor.org/rfc/rfc3290#appendix-A)). Each link can retain up to 16 MiB of estimated roster and ordered message data before disconnecting. Clock probes continue. Fresh snapshots and facts wait, and reliable messages follow the publications they depend on. The guest applies seats, cargo, berths and weather together after the last page validates. No extra wire fields. At 301 seats with 24 boxes each, even 600 bytes per box means 4,334,400 bytes before framing. At a 41,667 B/s share this takes over 100 seconds.

**Furnace tray orders (Homes 27).** Each furnace reading includes one byte for the percentage toward the next Wire. The tip request carries the order number followed by a two-byte home number. One open order per guest, either a pocket or a tipped ore box, with a random 8 byte number. The host keeps the last answer per pilot hash with the homes. A guest without an answer asks for it by number every 1.5 s and after a rejoin, 9 bytes before framing. An unknown number is recorded as refused before the ore goes back, so a late request cannot pay twice. A tip costs 8 bytes more each way than before. Nothing follows from seed or clock. A player host with saves batches accepted moves at publication and queues a homes checkpoint in the crew or solo flight. Even on retry, the guest keeps the pocket or box reserved until the committed checkpoint contains that pilot's accepted order. A failed write delays the answer and retries after 1.5 s. This costs no extra wire bytes. Before commit a crash rolls back tray and receipt together. After commit the host repeats the saved answer without testing space or taking ore again. Sessions without persistent homes answer immediately.

**Old crew flights.** The host keeps pilot numbers by a hash of each greeting secret. Continue settles old orders locally. Only unpaid claims from old flights can still travel, in 26-byte settlement messages between the captain, host and helper. The host checks a guest captain's claim against saved work and consumes the proof once. The helper saves the balance and receipt before confirming. Reconnecting resends outstanding claims. Moving cargo creates no proof or payment. Message 10 and freight actions 0, 3 and 4 are retired.

**Lists.** The host shares a grid of feet and hulls across listeners, following [Epic's replication graph](https://dev.epicgames.com/documentation/en-us/unreal-engine/replication-graph-in-unreal-engine). [`CrewInterest`](../Assets/Heliopause/Runtime/CrewInterest.cs) uses planet-centred metres so neighbours across the longitude seam stay together. Twice a second, or immediately after boarding or changing planet, each listener ranks deck mates first and sorts pilots within 2.2 km of their feet by apparent size. A ship counts from twelve times as far as a suit. When rebuilding a list, the host adds distant pilots in roster order. Between rebuilds, each listener checks changed fact owners and wakes pending ones at their next deadline. A bit per rank keeps delivery in list order, even when the budget runs out mid-owner. A listener who missed a publication checks the whole list for changes on return. The grid and delivery schedule stay on the host and add no wire bytes.

| Who | Samples a second |
| --- | --- |
| On the same deck, and the nearest 8 | 15 |
| Up to 32 within 60 m | 7.5 |
| Through rank 200 within 250 m, ships through 2.2 km | 5 |
| Remaining moving ships through rank 512 within 720 m | 5 |
| Other moving ships through rank 512 within 2.2 km | 1.875 |
| Other pilots through rank 512 within 2.2 km | 1 |
| Hulls just outside sight, poses only | 1.875 |
| The rest of this planet | 0.2 |
| Other planets | 0.07 |

A broadside Swift spans 4.8 pixels at the 2.2 km draw limit (9.53 m, 1080p, 52° vertical). Her lamps disappear with the hull. To refresh a ship before it enters view, the host allows 50 m plus 1.5 seconds at the sum of hull and observer deck speeds, capped at 2.2 km extra. This covers a list rebuild, eight sends and ordinary transit. These ships stay outside the local sort and gain no extra reach for shared facts. At 4 km two ships each flying at 200 m/s still get map updates only. Rates are targets for changing poses, subject to the link budget.

**Reading serverload.** [Swarm.Age](../Tools/Tests/Crew/Swarm.cs) samples the old pose just before replacement and at the end of the run. Among peers driven by the same process, `near_s` is the maximum age in the listener's clearing and `far_s` the maximum across clearings. Centres are at least 4 km apart. On the same planet, when both feet and hull are beyond 2.2 km and the hull is outside the approach range above, [CrewInterest](../Assets/Heliopause/Runtime/CrewInterest.cs) schedules a pose every five seconds. The hull and walker are out of view. The interval is a target, so the 5.1093 s and 5.7076 s maxima in hp-e6ff6 include time beyond that interval which these columns cannot explain.

Neither column times a dig. The host sends ground changes through the ordered [CrewTerrain](../Assets/Heliopause/Runtime/CrewTerrain.cs) log, independently of pose distance. The swarm counts receipts for the digger. It does not measure when another player sees the hole.

**Snapshots.** Fifteen times a second each part of each pilot is rounded and compared. A parked ship sends nothing. Each link gets what is newer than what it has, from its own list. Air, water and power go only to people aboard. About once a second a moving pilot has a key, a whole pose. In between go small changes from that key, encoded once and copied to every listener ([`CrewChange`](../Assets/Heliopause/Runtime/CrewChange.cs)). They round to 4 mm. Whatever stops is sent whole once more, so rest is exact. Joining, stalling and resuming are the same case.

**Budget.** Each link fills at up to 64 KB/s and falls to 12 when bytes wait behind the socket. Answers and requests come first, then the eight nearest, then anyone new, then whoever has waited longest for their share, then kept facts, then history.

**Joining together.** Each arrival has a private tread cursor. During one publication the host reuses compressed pages when the ordered tile addresses match. Each link queues its own packets. The host spends the whole crew's live bytes first, then sends one old packet per waiting link in turn. A link saves spare bytes for a large packet across publications. The host carries at most one 15 Hz interval of upload credit and charges the last packet's overrun against the next interval. Live records on a channel with queued history keep their place behind it. This follows the shared congestion budget in [RFC 8085 §3.1](https://www.rfc-editor.org/rfc/rfc8085#section-3.1). History needs spare upload and spare link credit to progress.

Run `python3 Tools/Tests/Crew/Join/run.py` with .NET 8 for the join model. It models fixed loads with shared packets, excluding per-pilot sorting and page generation limits. It uses the game budget, history scheduler and tread encoder with synthetic marks, 960 digs and 480 falls. It starts after admission and models a 12.5 MB/s FIFO with 1,600 live bytes per listener at 15 Hz. It checks the live allowance every publication and allows 20 seconds for the last history byte. Connection setup, real snapshot demand, other channels, client application and socket stalls are outside this model.

**Playback.** Others are drawn a little in the past, by the gap between their samples: about 0.1 s nearby and 1 s at the horizon. Without news a ship glides on for a second and comes to rest by 2.5 s, never below the ground. News is eased in. Collisions use the raw poses.

**A broken line.** The guest keeps the world and knocks again after 0.25, 0.5, 1 and 2 seconds, for up to 30. The host keeps the seat for 60. Nobody else sees them leave. The new link starts empty and fills like any other. A pilot who quits says so and leaves at once. A line that is silent for 6 s counts as broken.

- After 3 s the roster says that the pilot is away (`CrewPilot.Away`), and the next pilot nearby runs the animals. The place, the ship and the seat stay.
- A guest counts its calls. An abandoned one can get through last and must not take the seat from a later one, so the host drops it.
- Requests for a log (craters, felled trees, tracks) wait on the guest, 64 at most, and go out after its first pose.

**Requests.** The asker's body travels with the request, so nothing depends on a pose arriving first. Most unanswered requests time out after three seconds. The host allows 20 a second, in bursts of 40.

**Switches on the host ship.** A guest keeps one circuit request pending until answered. After three seconds or on return, the guest checks the request number, switch and desired position (6 bytes). The host identifies the guest by connection and returns the recorded answer (8 bytes). A missing request is marked undelivered. A repeat cannot operate the switch or undo a later change. Reusing the number for another switch or position is refused. The latest answer lives with the seat until departure or expiry. Neither the current switch position nor the clock can tell the guest what happened. This follows [Amazon’s guidance on request IDs](https://aws.amazon.com/builders-library/making-retries-safe-with-idempotent-APIs/) within a live session only.

**Chat.** A guest sends the text and the channel. The host takes the speaker from the connection, cleans the text with `ChatText`, checks the pace and sends one record to each reader. [`ChatHall`](../Assets/Heliopause/Runtime/ChatHall.cs) holds the one rule for who hears a line. It needs no screen and no Unity objects beyond a pose. Nobody receives a line they may not read. A guest tells the host whom it has muted and which channels it hides, so those lines are not sent either. Every line has a number, and the host says none twice. Nothing is sent again by itself. A line without a receipt when the link breaks goes back to the writer. A reader in a crowd gets eight Nearby lines at once and then three a second. A peer that has stopped reading still gets eight lines, then only Ship and Party, up to 32. A link with a little loss stands still for half a second now and then, and that costs no line. Both are told how many they missed. The last five lines of a ship and of a party stay in the host's memory for five minutes, for whoever comes aboard or joins. The kind for direct messages is reserved and refused.

**Meter.** **F2** shows round trip and KB/s for each link. Each closed link logs one line with bytes per message, ignored records and refused requests. It never contains a name, an address or a secret.

## Measured

Standalone players on one Mac Studio. The old figures come from build 0021 with byte counters added. Those marked * are calculated from its message sizes and timing, or simulated with the game's own collision code.

| | Build 0021 | Now |
| --- | --- | --- |
| Host to guest, poses and facts, two pilots | 70 KB/s | 1.0 KB/s |
| Guest to host, poses and facts | 26 KB/s | 0.3 KB/s |
| Host to guest, everyone parked, four pilots | 175 KB/s * | 0 |
| Host to guest, two of four flying, 200 ms round trip | 175 KB/s * | 0.9 to 1.5 KB/s |
| One request, with the asker's body | 1.9 KB behind a 2.2 KB pose | 38 bytes |
| Animals and fish, a full herd | 20 to 25 KB/s | 20 to 25 KB/s |
| Shared clock at 200 ms round trip | 100 ms late * | 1 to 6 ms off, 7 at worst |
| Head-on collisions that register at 150 ms | 23 of 30 * | 30 of 30 * |

In the soak, on virtual time, four pilots with a door, a walker, a low pass and an orbit need 1.2 KB/s per guest. The pose error added by the wire stays under 15 mm for something moving and is zero at rest. After loss, reordering, stalls and reconnects every view ends equal to its owner's.

Earlier send-only soak with simulated players around the host code and real sockets, everybody on one square, with a herd and one trike in twenty. Plain .NET on a busy Mac Studio. These send costs exclude the mixed workload below.

| Players in one place | To each guest | From the host | Host main thread, one send of fifteen a second |
| --- | --- | --- | --- |
| 10 | 7 KB/s | 0.5 Mbit/s | 0.14 ms |
| 30 | 9 KB/s | 2.1 Mbit/s | 0.31 ms |
| 100 | 16 KB/s | 13 Mbit/s | 1.3 ms |
| 300 | 25 KB/s | 59 Mbit/s | 6.7 ms |

The host divides listeners by pilot number modulo four. At 60 updates a second, one group gets poses and kept facts each update. Slower updates serve all groups that fell due. Each listener still has 15 turns a second, with the same packet format and byte budget. Urgent changes reach all groups together. Roster updates, contacts and guest sends keep their own 15 turns a second.

With at least 175 listeners due in the same update, the host makes their lists, writes their snapshots and picks their kept facts on up to eight threads. After the channels update, each worker selects references to existing fact packets against the listener’s remaining budget, including four bytes per packet for framing. Poses are taken in first and stand still until all are done, and the game thread sends everything in the usual order, so each line carries the same bytes as with one thread. Below that one thread is faster. Each listener's list is made anew at its own moment of every half second. On one square with 300 the busiest round used to make 189 lists and now makes 41. When somebody arrives, all lists are still made at once.

Real copies of the game on one busy Mac Studio, without a picture. Every guest has a home line of 20, 60 or 120 ms with jitter and resent pieces. Three walk together, two or more ride trikes, some hover and some are 1 to 2.5 km away.

| Real copies | To each guest | From the host | Host's network work a frame, mean and worst second | Drawn from the real path | Behind |
| --- | --- | --- | --- | --- | --- |
| 10 | 2 to 12 KB/s | 0.5 to 0.7 Mbit/s | 0.4 to 1.4 ms, 2.9 ms | 2 cm walkers, 13 cm trikes, 11 cm ships | 0.3 s |
| 20 | 2 to 12 KB/s | 1.3 to 1.7 Mbit/s | 0.7 to 1.1 ms, 1.5 ms | the same | 0.3 s |

Nobody stood still or jumped in more than 0.2% of the pictures, and nobody was missing from the screen for longer than three. With half of the lines silent for 0.5 to 4 s at a time, others stand still in 2 to 5% of the pictures and catch up in steps of at most 8 m. A trike that turns during such a silence is drawn up to 60 m off until news comes. A cut line is back after 0.5 to 1 s. After an outage of 8 s at the host, everybody is back within 10.5 s.

## Capacity at 300 pilots

Build 0529 with hp-5yh65. These are code limits and calculated shares. The columns count guests of a server with no pilot. Slot zero stays reserved. Assume fresh seats, no blocked docks and one item per pilot where stated. A limit on things in one ship or on messages from one guest applies independently to each pilot.

| Place and limit | Guest 101 | Guest 301 | What happens at the boundary |
| --- | --- | --- | --- |
| CrewTransport pending calls, 64 raised to 320 | Fits a simultaneous wave | Fits | Next caller waits in the TCP listen queue. OS backlog may be smaller. Handshake gets 5 s, greeting gets 15 s. After acceptance the host allows 60 s for the guest to load and send cargo and a first pose. |
| CrewLimits upload, default 12,500,000 B/s, floor 12,000 per guest | Needs 1,212,000 total | Needs 3,612,000 total | Below the floor a new call gets Full. Each link tops out at 64,000 B/s. |
| CrewLimits.Learn and Admits, 4 ms with pilot, 12 ms without | Same threshold | Same threshold | Full at threshold, held seats can resume. At 60 Hz the estimate rises at most 1/120 ms per update. Sustained overload can precede refusal by seconds. |
| CrewDoor and CrewRoster, 16-bit pilot, deck, party and dock references | Fits | Fits | New identities consume numbers for the session. After 65,535 the welcome cannot encode a new number. Ship type uses a byte independently. |
| CrewWelcome, 4,095 berths, writer 2,048 B raised to 32 KiB | 104 sites, 1,930 B | 304 sites, 3,130 B | 320 floats, 26 B of other fields including kind and rounding, 6 B/site. Old writer failed at 124 sites. Maximum now 25,876 B. |
| LandingSite and FreeBerth, groups of 4, separation 41 m, rings through 1,431 m | 25 extensions after first four | 75 extensions | Terrain, homes, ships and deck height within 10 m can exhaust ground earlier and return Full. hp-sbv2w |
| CrewGear departed packs, 64 raised to 320 | Retained | Retained | After 320 distinct departures the oldest stored pack is evicted. Live gear remains separate. |
| CrewSeat cargo, 24 boxes per pilot, 2,048 UTF-8 bytes each | Up to 2,424 boxes | Up to 7,224 boxes | Excess per seat fails encoding. Roster splits near 32 KiB between seats, sends pages together. 14,794,752 B of allowed text at 301 can overrun a 1 MiB send queue and close the link. hp-zzsqu |
| CrewTransport, 64 KiB payload, 128 incoming frames or 1 MiB per peer | Per link | Per link | Reads pause under pressure. Tick drains at least 64 available events or continues through 2 ms. Internal replica payload is 16 KiB, homes and parked ships get 65,529 B. |
| CrewMeter, 16 base slots and 32 replica slots, 30 channels used | Same per link | Same | Byte channel indices name systems. Adding a 33rd replica without expanding the meter would exceed its send array. |
| CrewInterest, ranks include preceding rings | 100 others, last in 5 Hz tier | 300 others, last 100 at 1 Hz | On a close square off deck, 8 get every send, next 24 every .13 s, next 168 every .2 s. Rank 513 falls to 5 s. Deck mates take priority. |
| CrewSnapshots, 8 outstanding and 16 KiB per snapshot | Shares link budget | Shares link budget | Stalls defer updates. Person, rank and due arrays grow. Facts use owner and slot, no byte pilot index. |
| Throng, 2,048 bodies and 128 paint slots | 100 other suits | 300 other suits | Full body pool returns -1. Paints are shared material pairs with slot zero for mirror. A 128th distinct pair throws during figure preparation. |
| CrewTrikes.Most 64 per owner, CellLedger.Garage 32 per ship | One each fits | One each fits | New serial beyond owner limit is malformed. Cell bay addressing runs out earlier. No shared 64-pilot ceiling. |
| CrewCells and CellLedger, 227 cells shared, byte count, 2 + 72 per cell | Swift unaffected, Dray empty | Same | Four issued plus two for vehicle 1. With only new Drays, 37 complete, 38th partial, later issues skipped. hp-4grtd deferred for non-Swift. |
| HomeLedger, byte home ID, 255 sites including unread | One each fits | No new site | Home 256 refused. Sockets and satellite home references also depend on site identity. hp-93ny2 |
| HomeShape and RobotCode, 2,048 parts, 1,024 fittings per home | Separate yards | Same if sharing homes | YardFits reserves 32 KiB, 168 B per pair, at most 195 pairs before pads. Byte crew and queued order counts per site, 14 corners per path. A full yard refuses growth. |
| ChatWire.Ears, 64 raised to 320, Chat version 2 | 100 filters, 215 B | 300 filters, 640 B | Host receives blocks first then mutes up to limit. 17 bits each plus 16 header bits. Speaker and heard count use 16 bits. |
| ChatHall and CrewChat, 5 recalled, 300 lines local | Same burst limit | Same | Nearby allows 8 then 3/s per reader. A stuck reader can queue 8 nearby/global or 32 other lines before missed lines are counted. History rolls off. |
| CrewReplica.MostHeld 64 per reconnecting guest | Independent | Independent | Further log requests while returning are skipped. Terrain queues 16 local wishes, batches 96 strokes. Shared places cap at 8 per pilot, parked ships at 8 per host save. |
| CrewTread and FloraTread, 4,096 tiles | One page queued per guest | Same | In the 301-walker model (hp-7v3s4), the first four pages cover all 229 tiles within 100 m for 26,582 compressed bytes. All 3,913 tiles take 414,733 bytes including replica headers. |
| CrewFoam and FoamYard, 90 clumps | One each overflows | Same | Old clumps can disappear even with permanent seals. hp-s9w4o |
| CrewMortality, 96 recent bodies, DungPat 256 | Oldest bodies displaced | Also no room for new pats | Replay loses older bodies, new pats refused. hp-7kyah |

The pilotless threshold reserves about 4.7 ms of a 60 Hz update for engine work, GroundJudge and other work outside Tick and Exchange. A pilot host keeps its drawing allowance. Neither threshold bounds the full update. Following the [replication graph](https://dev.epicgames.com/documentation/en-us/unreal-engine/replication-graph-in-unreal-engine) approach, count directed neighbours separately from population. A single square gives 9,900 at 100 and 89,700 at 300 per complete survey. Three isolated squares of 100 give 29,700 local pairs plus global work. At 300 the default equal share is 41,667 B/s, about 2,778 B per 15 Hz send before other traffic. These counts establish no timing result.

## What Rust's server numbers mean here

Build 0531 with hp-d3qru (`1ddd96ae3`), hp-jxs7j. Count the remaining contact candidates and prioritize skipping pose checks before splitting listener work. In hp-55an2 the channels together took 94% of the update at 25 pilots. That share includes other work besides contacts. The hp-9dm5p counters (Tools/Tests/Crew/tickprofile.py) separate the counts. No measured crowd results from those counters were available for this comparison.

Facepunch reports one community server with 1,000 players. That tells us neither how many shared a square nor how fast a 300-player Heliopause update will run. The changes below work within one process.

| Technique and Facepunch source | What they report | What we have | What to expect in hp-9dm5p |
| --- | --- | --- | --- |
| [Stacked grids](https://rust.facepunch.com/news/the-big-qol-update), [layer crossings](https://rust.facepunch.com/news/time-to-kill), [rounded neighbourhood and ranges by object](https://rust.facepunch.com/news/spring-clean) | Up to 0.4 ms saved on the surface client by excluding tunnel NPCs. Elevators crossing layers forced a rollback and repair. No separate gain quoted for rounding. | CrewInterest already indexes feet and hulls in 4,400 m cells by planet, checks 2,200 m exactly, weights ships 12 times farther and includes deck mates. List.Gather restores distant pilots with 5 or 15 s intervals and speeds up samples for approaching hulls within a safety margin. | Spread reduces cell visits (called “people sorted” even before filtering). All peers still enter “people listed” per full rebuild and “poses looked at” each normal send round. Another grid alone saves zero such pose visits on one square. Keep boarding and planet changes immediate. |
| [Separate collider trees by motion](https://rust.facepunch.com/news/printed_and_polished) and [reuse symmetric checks](https://rust.facepunch.com/news/maintenance) | Smaller cargo ship spikes, no figure given. Separately, up to 8 ms before occlusion changes, 10,000 queries for 350 players resolving to 500 paths. No measured saving quoted there. | CrewContacts now sorts swept intervals by world and skips disjoint intervals. It rejects landed pairs before Near and handles retained contacts separately. | With 200 landed out of 300, at most 19,900 of 44,850 possible pairs (44%) are landed together. A separate index could save only those still overlapping in the sweep, with zero additional box tests saved. Count close pairs, sweeps and box tests separately. |
| [Parallel snapshot batches](https://rust.facepunch.com/news/power-trip) and [Jobs 4](https://rust.facepunch.com/news/printed_and_polished) | Synthetic batches of 256 without parenting or caching took 6.6 → 3.6 ms for 1,000 entities and 64.4 → 10.6 ms for 10,000. With parallel occlusion too, one 1,000-player server reported 10 → 13 FPS, described as about 30% less frame time. | CrewHost.PublishFrames observes once then writes links serially. CrewSnapshots.Put shares encoded variants across links. CrewInterest already staggers rebuild deadlines. | hp-xevwy can split links across workers after freezing the survey. Keep scratch buffers private and share immutable encoded records. Expect unchanged pose visits, copies, messages and bytes. Watch for multiplied encodes and worker allocations missed by main-thread counters. |
| [Worker networking](https://rust.facepunch.com/news/make-your-mark) and [packet batching](https://rust.facepunch.com/news/printed_and_polished) | 25% less traffic in a 500-player capture with 22 bytes of encryption overhead per packet. RakNet handled up to 500,000 packets/s for 800+ players. | CrewTransport.Send queues length-prefixed messages. Flush swaps buffers on a TCP worker. Each message still has a 4-byte prefix. | Combining writes alone changes neither messages nor bytes counted at CrewHost. Removing M prefixes would save only 4M bytes before replacement framing. These counters cannot measure socket calls or packet overhead. |
| [Independent terrain jobs](https://rust.facepunch.com/news/breach-and-clear) and [dependency chains](https://rust.facepunch.com/news/power-trip) | Occlusion grid generation on a 4.5k world took 37 → 22 s isolating async work. This was startup work. | GroundJudge schedules jobs but holds one current case. A global edit count can restart a survey. | hp-f9itf can overlap disjoint footprints with local revision checks and ordered commits for overlaps. At 180 asks/s and 60 updates/s, average three original completions per update to keep up. Check waiting and replies. “Digs and crumbs judged” counts starts including crumbs. |

### Skip pose checks until a listener can receive them

For N connected pilots with N listeners, stable lists and healthy links, each send round checks N(N−1) tracks. CrewSnapshots.Pick rejects many just by comparing time. A queue of eligible tracks per link could skip those visits while retaining the same delivery order.

Assume exactly 15 rounds/s, changing poses with stationary hulls, acknowledged, room for every due record, no shared decks and everyone close on the square. With the 0.02 s allowance, the first eight peers qualify every round, the next 24 every second round, the next 168 every third and the remainder every fifteenth. The spread example puts every peer beyond the flight safety margin on the same planet, eligible every 75 rounds.

| Pilots | Possible ship pairs | Pose visits per round today | Square eligible per round, mean | Spread eligible per round, mean |
| ---: | ---: | ---: | ---: | ---: |
| 100 | 4,950 | 9,900 | 4,233 (57% fewer) | 132 |
| 300 | 44,850 | 89,700 | 24,780 (72% fewer) | 1,196 |

The target of three groups of 100 on one planet combines 99 close peers with 200 distant ones per listener. That gives 300 × (8 + 24/2 + 67/3 + 200/75) = 13,500 eligible visits per round, 85% fewer than 89,700. Moving hulls can qualify sooner. The 300 on one square row is a stress case only.

For that stress case, 300 × (8 + 24/2 + 168/3 + 99/15) = 24,780. These are modelled visits only. Rebuilding the queue by scanning every peer every round would lose the saving. Reconsider changes of ring, fresh tracks, missing acknowledgements and overdue records after a full line. Keep the current priority order and compare bytes per link. Check rounds per second and “poses left out, line full” before interpreting any reduction.

## Known limits

- Every distance rule trusts the position a client reports. A modified client can move impossibly, ignore damage or refill its air. That is acceptable among friends and has to change before strangers join.
- Nothing is encrypted. Play on a private network.
- The transport is still TCP. One lost packet delays everything behind it, so poor and distant lines feel worse than they need to.
- Beyond 512 pilots in sight of one listener the farthest are heard every 5 s only, and may be drawn standing.
- Fuel cells travel as one list with room for 227. With six cells per new Dray, the 38th gets only five and the 39th gets none. Swift has no garage.
- A reconnect restarts tread history at the pilot’s feet. The host sorts up to 4,096 tile addresses once per arrival. It queues at most one page per pilot and four per publish behind live news. Total bytes still depend on the whole world.
- What a guest asked in the last moment before its line broke can be lost. The world stays the same for everybody.
- From the fifth pilot on, each group of four new landings clears trees and rocks there, and every machine lays its plants out again once.
- Weather noise takes a 32-bit time. It would move in visible steps after about two weeks of one session. A session starts at zero and ends with its host, so nothing reaches that yet.
- Undocked vehicles still travel in their ship's frame and will move with it if it rocks.
- On the local server, players can drill wells and collect seep oil by hand. The portable pump needs a player host because its cable plugs into the host ship. Topping up the host's tripod also needs a player host.
- Players can pick up dung, gather pane skins and set, fill or recover Cellarer trays on the local server. Keeper sleep still needs a player host. Only that host can tend founders.
- Players can build homes and swap cells in home sockets on the local server. The server owns the fuel cell ledger and checks moves against pilot and vehicle frames and home socket positions. The ship meters mounted charge. A request costs 25 bytes plus 72 for a placement or spill. A reply costs 2 bytes plus 72 per changed cell, before framing.

## The route to many players

**Goal for one world** · 300 players, first with 100 on one square, then all 300 together. Aim for server updates under 16.7 ms at the 99th percentile, no lost pilots, nearby poses at most 0.5 s old and 60 FPS with 100 others in view. Build 0529 has no measured capacity yet.

| Test | What it established |
| --- | --- |
| Mixed runners, miners and Swift pilots, TCP loopback (hp-0haz5, 0489, dedicated apm2) | 10 passed in both layouts. At 25 the server took 25.25 ms at p99 on one square and 19.65 ms in groups of ten. Nobody dropped. Nearby poses stayed under 0.26 s old, distant ones reached 5.12 s on the five-second map schedule. The original test applied 0.5 s to both. |
| One rendered guest and nine bots (hp-3i6as, 0505, shared apm1) | All ten stayed connected for ten minutes. Oldest bot pose was 0.43 s. Only 1,706 receipts arrived for 3,374 dig requests in that window. |
| 25 mixed pilots after the digging fix (hp-55an2, 0514, shared apm1) | Host channels took 94% of server work on the square and 86% in separate groups, including contacts. Ground jobs took 2% and 4%. These shares neither isolate collisions nor time the later fix. |
| Client replay without sockets (hp-y2git, afd2e95cc, dedicated apm2, High, 3358×1724) | With 100 others, 71.8 FPS spread over 1 km versus 19.8 FPS within 50 m. Omitting suits and some runner work saved 21.8 to 23.7 ms per frame, still only 37.4 FPS. Simplify suits beyond the nearest group first and measure what remains. |

**What grows with the crowd**

- **Contacts.** In 0529 each publish checks every ship pair, 4,950 at 100 and 44,850 at 300. A spatial index could reduce 30 isolated groups of ten to 1,350 candidate pairs (97% fewer). It saves nothing if all overlap. Since 0517, Swifts passing more than 10.8 m apart at closest approach skip up to 6,241 box tests per pair (79 × 79). The old cutoff was 37 m. Count surviving sweeps and prune box groups inside them next.
- **Delivery.** [Lists](#how-a-session-runs) sort neighbours, and poses keep distant records from one list to the next, but facts still scan the roster. At 300 there are 89,700 directed relationships. In isolated tens only 2,700 are local. Share nearby lists as in [Epic's Fortnite replication graph](https://dev.epicgames.com/documentation/en-us/unreal-engine/replication-graph-in-unreal-engine).
- **Suits with something in hand.** Within 45 m the crowd handles ordinary field suits with tools and loads. A complete rig still costs about 14 physics queries per solve on flat ground. The closest eight complete rigs and special poses solve in every frame. Other complete rigs solve 15 times a second standing, 30 walking beyond about 17 m, and in between body, arms and tool move in one piece (`CrewDisplay.Rate`). An offline model at 60 FPS with 100 stationary miners all using complete rigs and steady aim gives 31 solves per frame instead of 100. Walkers closer than that still solve in every frame, because a planted boot would slide. No frame time measured.
- **Upload.** At 300 the 12 KB/s admission floor needs 3.6 MB/s, against 19.2 MB/s at 64 KB/s each. A separate offline test (hp-u0p6c, adfa70f14) measured 37,571 B/s per listener with 299 ships turning at 101 m, 59% of the link ceiling for snapshots alone. Facts, joins and congestion still compete for room.

**When to split.** Follow [Riot's VALORANT server measurements](https://www.riotgames.com/en/news/valorants-128-tick-servers) and measure server work separately from pacing. Only a dedicated rerun can establish the new limit. If independent planets together exceed budget, give each a process. If one planet alone still exceeds it across separated groups, divide it by `Place`. Neighbours mirror border state. Transfer a ship and everyone aboard at one agreed tick, keeping one writer, pilot numbers and the world clock. A single overloaded square still needs cheaper local work. A handover works in a [plain .NET trial](../Tools/Tests/Crew/README.md#two-servers) with two host cores and 25 simulated pilots. It adds no gap of its own to a path beyond the usual 0.5 s between samples, and requests wait up to 50 ms. After a crash the gap is 0.7 s, after a dead machine 6.7 s, nearly all of it the 6 s of silence a guest waits for. Separate processes, real sockets, the game's own ground and a stopped book are untested. No player gain has been demonstrated.

## Decisions for the owner

None of these decisions blocks measuring a crowd.

| Question | Recommendation | Blocks |
| --- | --- | --- |
| Does a shared world survive when the host quits, and who holds the money? | Yes, saved by the host, with credits in that world's own ledger. Solo and present LAN balances never carry over. | World saves |
| What happens to a ship when its pilot disconnects? | It returns with its damage and cargo, where it stood if landed, otherwise at its last dry landing. | Shared play |
| Does 30x time exist online? | Keep it for the pilot's own orbit. Run power and heat at normal speed. | Shared play |
| Steam or our own accounts? | Steam, if the game will be sold there. It covers identity, encryption, address hiding and home routers. Either one adds an outside package and needs approval. | Strangers joining |

**A saved shared world**, with credits held by that world. To save, all at one moment: seed and clock, craters, felled trees, deaths, trodden ground, fuel cells, homes, landing places, and per pilot the secret as a hash, number, pack, ship pose, damage, cargo and credits. `JourneyStore` already writes a file that survives a crash half way. Save on a timer and on quit, and keep the last few. The clock must then run past two weeks, see the weather noise under known limits.

**Datagrams**, from a maintained library with encryption. Snapshots already survive loss, repeats and reordering. Facts and requests need the library's ordered channel. The change stays inside `CrewTransport`.
