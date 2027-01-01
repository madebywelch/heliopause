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

One process hosts a fresh world in memory on loopback. It keeps time and accepts guests after everyone leaves. Stop the process to discard the world. No account or host save is involved. The server owns admissions, the seed, landing sites on Vesper, the shared clock and the ordered histories. Guests fly their own ships and draw the scene. This uses the existing protocol and adds zero bytes per update. With no guests there is no game traffic.

On the local server a Dray starts empty. The server keeps one solar pallet slot per pilot for the life of the world. Only a yard transfer changes occupancy. The captain moves an existing load and checks the hook, people and colliders in the local scene. The listener checks the captain, landing, ramp stroke and slope, released load and a clearance sample less than a second old. It trusts the captain for scene physics. A transfer or reconnect advances the slot revision and sends the result directly to the captain. Nearby observers get the latest retained crane state within 250 m. Nothing is inferred from seed or clock.

Crane v4 adds a four-byte revision and one clearance flag per report. A clear ramp adds 12 bytes for the measured foot and pitch. While clear and otherwise idle the captain refreshes twice per second, 122 bytes/s empty or 154 bytes/s loaded including replica headers, excluding transport. A closed idle ramp sends nothing.

Run `python3 -B Tools/Tests/Crew/run.py server` on a Studio. It builds once, picks an isolated loopback port, starts the empty server, joins with an ordinary muted player, checks gear, clock exchange and solar pallet transfers and leaves the server running empty for another second.

Run `python3 -B Tools/Tests/Crew/run.py serverpair` on a Studio. It starts an empty server on an isolated loopback port and joins two muted players. Both must see the other ship and the same fuel cell in pilot 2's hands. The runner cuts pilot 2's link for five seconds. Pilot 1 takes another cell while the server holds seat 2. Both players must agree on the seats, cell IDs and revisions after reconnecting and after docking both cells. The server keeps ticking for another second after both leave.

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
| Session time, pilot numbers, landing sites | Host | Welcome, then a probe once a second |
| Party, boarding, names, landings, test weather front | Host | Roster, one record per pilot, when that record changes |
| Changes to the ground, felled trees, deaths | Host. Guests ask. | Log |
| Satellites | Host | Ordered full record per satellite at join, reconnect and on changes. Only the host samples homes. A new pass sends the latest report, retained through radio silence. Per listener, 146 bytes before a pass, 187 with readings, 221 with a night record, plus 11 framing. Each machine advances orbit, pointing, gas and battery from the shared clock at zero bytes per second. |
| Guest satellite strikes | Host | The pilot sends loaded kilograms in full orbital hull samples (+3 bytes, typically once a second, zero extra on deltas). The host sweeps the guest hull between consecutive samples and publishes the changed satellite. Only that pilot receives the contact log entry (52 bytes plus 11 framing). |
| Ship collisions | Host | Log |
| Ship pose, drive, doors, air, water, reactor | Its pilot | Snapshot |
| A pilot's body | That pilot | Snapshot, on a deck or at a `Place` |
| [Parked ships](../Assets/Heliopause/Runtime/CrewParked.cs) | Host | State. Replace the list on join, reconnect and change. Each machine draws nearby hulls from the saved Place, attitude and damage. No seed or clock prediction. |
| Hull damage, cabin switches, pack and suit, vehicles | Its pilot | State. A vehicle is named by its owner and its place in their garage. |
| A safety line in orbit | The pilot on it | Its rail and length, with the body. Everyone hangs the same line from those. |
| Whether the drives are locked for someone outside, and the door shut behind the last one in | Nobody. The captain's machine sees who is outside and how much suit air they have. | Not sent |
| What an open door loses in a warp or a steep climb | The captain's machine finds it. Fuel cells go to the host as a request, cases and vehicles change as they always do. | Request, cargo facts, vehicle state |
| Somebody falling, swimming or on foot below a ship in flight | That pilot | Their body, on the deck they left or at a `Place` |
| Air going out before a door opens | Nobody. A passenger sees a room open to space while every door is shut. | Not sent |
| A pilot's shared places on the map | That pilot | State, whole list, on change. Private places are never sent. |
| A freight case, also on the bed of a vehicle | The captain who owns the box | Cargo facts, when they change |
| A friend's mining claw | The miner shows the cut. The host judges the ore. | Hose stream within 80 m. The target, normal, optional bend, ore and progress travel with a receipt number. For 0.55 s the latest accepted piece includes its own place, ore and radius. The first number sets a baseline. Each viewer animates later pieces once and stops after 0.4 s of silence. No clock prediction or remote rumble. Up to 23 bytes for a straight beam, 42 with bend and piece, plus 11 framing. At 15 Hz that is up to 795 bytes/s per listener. |
| A hand on its way to a plate | That pilot | Stream, once, as the hand sets out. What the plate does travels as before. |
| Live animals and fish | One nearby pilot, the lowest number in range | Stream. Whole animals every 1.5 s, in between only the steps of those that moved. |
| A line of chat | Host. Guests ask. | Log, only to those who may read it, about 60 bytes each |

**Mining receipts (Terrain v6).** The host judges each stroke once and keeps unanswered receipts for the reserved seat. The guest keeps the stroke and contact locally. On reconnect the host sends the last request it saw and replays unacknowledged results in order. The guest discards unsent strokes, matches by request number and applies each receipt number once, including separate receipts for fallen fragments. Neither seed nor clock can recover a receipt. This covers a live reconnect up to the ore offer. Leaving the session or restarting loses the replay queue.

Each receipt costs 20 bytes plus up to 80 bytes of refusal text. The cumulative acknowledgment and the last request number sent at join each cost 4 bytes. Add 7 bytes per replica message before transport. Two simple cuts per second cost 76 bytes/s for receipts and acknowledgments together. Idle costs nothing.

The host keeps one orbital tick of satellite history for delayed crossings. It skips flight gaps over 250 ms, samples more than 500 ms from the shared clock, warp, transfers and discontinuities. The pilot applies the scrape in hull coordinates and adds the velocity change in inertial axes to the current flight. A reply over one second old expires. Rejoining restores the host's satellite state without replaying recoil. This follows [Riot's bounded lag compensation](https://www.riotgames.com/en/news/peeking-valorants-netcode). In a friends game the pilot still supplies flight and mass. The host checks continuity and dry weight but does not simulate the pilot's controls.

A parked list costs 12 bytes per listener for framing, replica header and count, plus 71 per hull, 35 per strike and 13 per bent frame. At most eight ships fit. The host sends no cargo or pilot records for them. Meshes, ground contact and visibility are local. At rest the list costs zero bytes per second. Run `python3 -B Tools/Tests/Crew/run.py parked` on a Studio to check both ends of a broken link.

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

## How a session runs

**Door.** A guest sends its build, protocol number, name and secret. The host answers with a pilot number, the clock, the landing sites and 256 ground heights, or with a reason: Build, Protocol, Full, Name, Timeout or Replaced. Full means that the host's line, its time per frame or the ground has no room for one more. See `CrewLimits`. A single slow frame never counts as full, because friends who join together cause a few. The guest refuses ground that differs by more than 1 cm. Sixty-four sockets at most can wait outside. One more displaces the oldest of them and never a member of the crew.

**Pilot number.** Every message calls a pilot by number. It is public and lasts for the session. A connection has its own private number that only `CrewTransport` and the code that calls it can see. The guest makes a secret for each host address and sends it only in the greeting. A returning secret gets its number and pack back, and replaces its old connection at once. On an unencrypted network the host, and anyone recording traffic, can still read that secret.

**Order.** Facts go before anything that depends on them. Within one send: roster or cargo, then snapshots, then channels.

**Ship numbers.** A crew seat carries the ship number from [ShipType](../Assets/Heliopause/Runtime/ShipType.cs). Keep number 2 reserved. Old solo saves convert it to Dray before play. Check the [roster reader](../Assets/Heliopause/Runtime/CrewRoster.cs) when changing the fleet.

**Cargo.** The captain sends the landed flag and box count (6 bits), then a 12-bit length and up to 2048 bytes of JSON per box. The host relays the same data in the roster. Placement and contents come from the captain. Neither the clock nor the seed reconstructs them. A visitor keeps their own account. The save returns a visitor's box to the hold and restores a captain's own carried box to their hands.

**Old crew flights.** The host keeps pilot numbers by a hash of each greeting secret. Continue settles old orders locally. Only unpaid claims from old flights can still travel, in 26-byte settlement messages between the captain, host and helper. The host checks a guest captain's claim against saved work and consumes the proof once. The helper saves the balance and receipt before confirming. Reconnecting resends outstanding claims. Moving cargo creates no proof or payment. Message 10 and freight actions 0, 3 and 4 are retired.

**Lists.** The host shares a grid of feet and hulls across listeners, following [Epic's replication graph](https://dev.epicgames.com/documentation/en-us/unreal-engine/replication-graph-in-unreal-engine). [`CrewInterest`](../Assets/Heliopause/Runtime/CrewInterest.cs) uses planet-centred metres so neighbours across the longitude seam stay together. Twice a second, or immediately after boarding or changing planet, each listener ranks deck mates first and sorts pilots within 2.2 km of their feet by apparent size. A ship counts from twelve times as far as a suit. Distant map updates and shared facts still scan the roster in unsorted order. The grid stays on the host and adds no wire bytes.

| Who | Samples a second |
| --- | --- |
| On the same deck, and the nearest 8 | 15 |
| Up to 32 within 60 m | 7.5 |
| The next 128 within 250 m, ships within 2.2 km | 5 |
| Up to 512 within 2.2 km | 1 |
| The rest of this planet | 0.2 |
| Other planets | 0.07 |

**Snapshots.** Fifteen times a second each part of each pilot is rounded and compared. A parked ship sends nothing. Each link gets what is newer than what it has, from its own list. Air, water and power go only to people aboard. About once a second a moving pilot has a key, a whole pose. In between go small changes from that key, encoded once and copied to every listener ([`CrewChange`](../Assets/Heliopause/Runtime/CrewChange.cs)). They round to 4 mm. Whatever stops is sent whole once more, so rest is exact. Joining, stalling and resuming are the same case.

**Budget.** Each link fills at up to 64 KB/s and falls to 12 when bytes wait behind the socket. Answers and requests come first, then the eight nearest, then anyone new, then whoever has waited longest for their share, then kept facts, then history.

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

Simulated players around the shipped host code and real sockets, everybody on one square, with a herd and one trike in twenty. Plain .NET on a busy Mac Studio. The same soak takes about two and a half times as long in the built game, 2.9 ms for 100 players.

| Players in one place | To each guest | From the host | Host main thread, one send of fifteen a second |
| --- | --- | --- | --- |
| 10 | 7 KB/s | 0.5 Mbit/s | 0.14 ms |
| 30 | 9 KB/s | 2.1 Mbit/s | 0.31 ms |
| 100 | 16 KB/s | 13 Mbit/s | 1.3 ms |
| 300 | 25 KB/s | 59 Mbit/s | 6.7 ms |

Real copies of the game on one busy Mac Studio, without a picture. Every guest has a home line of 20, 60 or 120 ms with jitter and resent pieces. Three walk together, two or more ride trikes, some hover and some are 1 to 2.5 km away.

| Real copies | To each guest | From the host | Host's network work a frame, mean and worst second | Drawn from the real path | Behind |
| --- | --- | --- | --- | --- | --- |
| 10 | 2 to 12 KB/s | 0.5 to 0.7 Mbit/s | 0.4 to 1.4 ms, 2.9 ms | 2 cm walkers, 13 cm trikes, 11 cm ships | 0.3 s |
| 20 | 2 to 12 KB/s | 1.3 to 1.7 Mbit/s | 0.7 to 1.1 ms, 1.5 ms | the same | 0.3 s |

Nobody stood still or jumped in more than 0.2% of the pictures, and nobody was missing from the screen for longer than three. With half of the lines silent for 0.5 to 4 s at a time, others stand still in 2 to 5% of the pictures and catch up in steps of at most 8 m. A trike that turns during such a silence is drawn up to 60 m off until news comes. A cut line is back after 0.5 to 1 s. After an outage of 8 s at the host, everybody is back within 10.5 s.

## Known limits

- Every distance rule trusts the position a client reports. A modified client can move impossibly, ignore damage or refill its air. That is acceptable among friends and has to change before strangers join.
- Nothing is encrypted. Play on a private network.
- The transport is still TCP. One lost packet delays everything behind it, so poor and distant lines feel worse than they need to.
- Beyond 672 pilots in sight of one listener the farthest are heard every 5 s only, and may be drawn standing.
- Fuel cells travel as one list with room for 227. After about 56 Drays a further one starts without cells, sooner if they own more vehicles.
- A reconnect sends the whole history again. Most of it is trodden ground, up to 160 KB. It comes in pieces behind live news and does no harm twice, but a cursor per pilot would save it.
- What a guest asked in the last moment before its line broke can be lost. The world stays the same for everybody.
- From the fifth pilot on, each group of four new landings clears trees and rocks there, and every machine lays its plants out again once.
- Weather noise takes a 32-bit time. It would move in visible steps after about two weeks of one session. A session starts at zero and ends with its host, so nothing reaches that yet.
- Undocked vehicles still travel in their ship's frame and will move with it if it rocks.
- On the local server, players can drill wells and collect seep oil by hand. The portable pump needs a player host because its cable plugs into the host ship. Topping up the host's tripod also needs a player host.
- Players can pick up dung, gather pane skins and set, fill or recover Cellarer trays on the local server. Keeper sleep still needs a player host. Only that host can tend founders.
- Players can build homes and swap cells in home sockets on the local server. The server owns the fuel cell ledger and checks moves against pilot and vehicle frames and home socket positions. The ship meters mounted charge. A request costs 25 bytes plus 72 for a placement or spill. A reply costs 2 bytes plus 72 per changed cell, before framing.

## The route to many players

Each step waits until the one before it is measured and needed.

1. **Reach.** Done. See Lists.
2. **Better four-player play.** The host names who runs the animals. Damage, supplies and cargo survive a dropped link. The host counts impossible moves. Other ships are drawn slightly in the past so that a deck and the people on it share one instant.
3. **A host without a camera or a pilot.** The [local server](#local-crew-server) runs the same `CrewHost` and `CrewSession` as private play. Endpoint 0 sends host records and the initial gear reply. Only a player host has a seat at 0. A full roster must name the receiving guest, even when alone.
   - Craters and contacts work from numbers alone. The host keeps durable plant changes and trodden ground in `FloraHistory`. A late guest receives the same 82-byte falls and up to 192 KiB of compressed tread, newest first. Each record names its planet and seed. Guests animate falls, stamp tracks and refresh patches.
   - On Vesper the local server uses the terrain seed, shared clock and `FloraHistory` without loading plants. Players can lift, set, press and clip Ribbon Sedge and Knotbloom, compost sedge, and park or recover cases. Where the survey finds Pipereed, players can lift and set runners and cut both the original clump and its runner. Plant records cost 128 bytes for sedge or Knotbloom and 39 for Pipereed before framing.
   - The guest running the herd reports bites (32 bytes each). The server updates and shares the reserve only for rooted Ribbon Sedge in a recorded bed. It ignores bites on wild plants.
   - The server checks soil but still relies on the guest to flag shade and rocks when setting a plant. Keepnut picking and transplanting require a loaded field and remain disabled.
4. **A saved shared world**, with credits held by that world. To save, all at one moment: seed and clock, craters, felled trees, deaths, trodden ground, fuel cells, homes, landing places, and per pilot the secret as a hash, number, pack, ship pose, damage, cargo and credits. `JourneyStore` already writes a file that survives a crash half way. Save on a timer and on quit, and keep the last few. The clock must then run past two weeks, see the weather noise under known limits.
5. **Datagrams**, from a maintained library with encryption. Snapshots already survive loss, repeats and reordering. Facts and requests need the library's ordered channel. The change stays inside `CrewTransport`.
6. **One host process per planet.** One process can hold one active world today. A warp hides the handover.
7. **Several processes for one planet**, only when one is measured to be full. Hand over a whole ship with everyone aboard. `Place` is the key that divides the world.

Players keep a number, a clock and planet addresses throughout, and never ask which machine computed something. Design against 100 players in one saved world at 200 to 240 kbit/s each, with 96 kbit/s as the floor for a poor line. Real planets are mostly empty, so distance removes most traffic. A crowd in one place is the hard limit. Promise no player count until a host without a camera has been profiled.

## Decisions for the owner

None of these blocks the work above. Each one blocks the step named.

| Question | Recommendation | Blocks |
| --- | --- | --- |
| How big is the first online version? | One persistent world for 20 to 60 players on one machine. Let measured crowds decide the rest. | 3 |
| Does a shared world survive when the host quits, and who holds the money? | Yes, saved by the host, with credits in that world's own ledger. Solo and present LAN balances never carry over. | 4 |
| What happens to a ship when its pilot disconnects? | It returns with its damage and cargo, where it stood if landed, otherwise at its last dry landing. | 2 |
| Does 30x time exist online? | Keep it for the pilot's own orbit. Run power and heat at normal speed. | 2 |
| Steam or our own accounts? | Steam, if the game will be sold there. It covers identity, encryption, address hiding and home routers. Either one adds an outside package and needs approval. | Strangers joining |
