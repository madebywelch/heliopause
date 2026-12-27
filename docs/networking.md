# Networking

[Heliopause](../README.md) · [Development](development.md) · [Crew checks](../Tools/Tests/Crew/README.md)

Work out what you can. Send only decisions. Give every fact one named writer.

Today one player hosts up to three guests over TCP on a private network. The rules below do not depend on that. They stay the same if a dedicated server, or many, later runs the world.

## Before adding a shared feature

Answer these in the change that adds it.

1. **Can the other machine work it out?** Same place, same time and same seed give the same terrain, weather, sea, growth and animals. Send nothing for those.
2. **Who writes it?** Exactly one machine. See [the table](#who-owns-what).
3. **What kind of news is it?** Latest value, ordered fact or request.
4. **Where is it?** On a deck, in ship metres, or on a planet, as a `Place`. Never both. Ships drop out of view beyond 2 km. People do not, so measure from where someone stands (`CrewSession.Nearby`), never from their ship. Turn local metres on the ground into a `Place` with `Tread`, because each machine lays its terrain out flat. A metre north is as long there at any latitude as at the equator, up to the height where ships begin to fly round the sphere (`CrewCoordinates.Girth`).
5. **Who needs to hear it?** Everyone nearby, everyone, or only the host.

Then build it from these parts.

| Part | Use it for | Rule |
| --- | --- | --- |
| [`CrewWire`](../Assets/Heliopause/Runtime/CrewWire.cs) | Any new message | Write one walk. It checks, writes and reads. Do not add a second list of ranges. |
| [`CrewSnapshots`](../Assets/Heliopause/Runtime/CrewSnapshot.cs) | Anything that moves | Add the field to a part of `CrewFrame`. Parts are sent whole, only when their bits change, until acknowledged. |
| [`CrewSession.Contract`](../Assets/Heliopause/Runtime/CrewReplica.cs) | World and ship state with its own channel | Add a row. It states the flow, the writer and a version. |
| [`CrewRequest`](../Assets/Heliopause/Runtime/CrewRequest.cs) | Asking another machine to act | Ask for an end state and say what was seen. Return exactly one `CrewAnswer`. |
| [`Place`](../Assets/Heliopause/Runtime/CrewPlace.cs) | Any position on a planet | Pass the world. Never read `OceanWorld.World` in shared code. |
| `BinarySystem.Time` | Any shared moment | One clock for planets, weather, growth and sea. A pilot's own 30x orbit never moves it. |

Raise the layout or version number next to any walk or channel whose bytes change. The golden packet check fails until you do. Both ends hash these numbers into a protocol number, and refuse each other by name if they differ.

### Flows

- **Stream**: sampled over and over. A stalled peer skips it. Animals, fish, boot prints.
- **State**: the newest value wins, but it is sent once, when it changes. Never leave one out or filter it by distance. A pilot who arrives later would never learn it. Damage, gear, switches, vehicles.
- **Log**: every record counts, in order. Craters, felled trees, deaths.

### Verdicts

A receiver returns one of three.

- **Applied**.
- **Ignored**: well formed, but late, elsewhere, or in disagreement with something this machine worked out. Counted, never fatal, still relayed.
- **Malformed**: the bytes break the format. The link closes and the log names the channel.

Check shape and range the same way on every machine. Judge distance and plausibility on the host only.

## Who owns what

| Fact | Writer | How it travels |
| --- | --- | --- |
| Terrain, planets, sun, weather, sea, orbital rocks | Nobody. Derived. | Seed and clock, once. Ground heights are compared at the door. |
| Plant sites and ages, animal identities, prices | Nobody. Derived. | Not sent |
| Footprint shape, tyre marks, springs, breath, clouds, sound | Nobody. Derived. | Never sent |
| Session time, pilot numbers, landing sites | Host | Welcome, then a probe once a second |
| Party, boarding, names, docks, test weather front | Host | Roster, when it changes |
| Changes to the ground, felled trees, deaths | Host. Guests ask. | Log |
| Ship collisions | Host | Log |
| Ship pose, drive, doors, air, water, reactor | Its pilot | Snapshot |
| A pilot's body | That pilot | Snapshot, on a deck or at a `Place` |
| Hull damage, cabin switches, pack and suit, vehicles | Its pilot | State. A vehicle is named by its owner and its place in their garage. |
| A safety line in orbit | The pilot on it | Its rail and length, with the body. Everyone hangs the same line from those. |
| Whether the drives are locked for someone outside, and the door shut behind the last one in | Nobody. The captain's machine sees who is outside and how much suit air they have. | Not sent |
| Air going out before a door opens | Nobody. A passenger sees a room open to space while every door is shut. | Not sent |
| A pilot's shared places on the map | That pilot | State, whole list, on change. Private places are never sent. |
| A freight case, also on the bed of a vehicle | The captain who booked it | Cargo facts, when they change |
| Live animals and fish | One nearby pilot, the lowest number in range | Stream |

The pilot simulates, the host judges, and the host alone commits anything of shared value. The host does not fly the ships. Contact flight depends on frame rate and Unity physics, so replaying a pilot's inputs elsewhere gives a different path.

## How a session runs

**Door.** A guest sends its build, protocol number, name and secret. The host answers with a pilot number, the clock, the landing sites and 256 ground heights, or with a reason: Build, Protocol, Full, Name, Timeout or Replaced. The guest refuses ground that differs by more than 1 cm. Eight sockets at most can wait outside. A ninth displaces the oldest of them and never a member of the crew.

**Pilot number.** Every message calls a pilot by number. It is public and lasts for the session. A connection has its own private number that only `CrewTransport` and the code that calls it can see. The guest makes a secret for each host address and sends it only in the greeting. A returning secret gets its number and pack back, and replaces its old connection at once. On an unencrypted network the host, and anyone recording traffic, can still read that secret.

**Order.** Facts go before anything that depends on them. Within one send: roster or cargo, then snapshots, then channels.

**Snapshots.** Fifteen times a second each part of each pilot is rounded and compared. A parked ship sends nothing. Each link gets the parts newer than those it acknowledged. At most eight snapshots are in flight. A stalled peer gets one a second, then one current picture. Joining, stalling and resuming are the same case.

**Requests.** The asker's body travels with the request, so nothing depends on a pose arriving first. No answer within three seconds is reported to the player. The host allows 20 a second, in bursts of 40.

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

In the soak, on virtual time, four pilots with a door, a walker, a low pass and an orbit need 2 KB/s per guest. The host spends 0.06 ms a send. With nothing left out by distance, 16 pilots need 8 KB/s per guest and 64 need 33 KB/s, which is why reach comes next. The pose error added by the wire stays under 1 mm. After loss, reordering, stalls and reconnects every view ends equal to its owner's.

## Known limits

- Every distance rule trusts the position a client reports. A modified client can move impossibly, ignore damage or refill its air. That is acceptable among friends and has to change before strangers join.
- Nothing is encrypted. Play on a private network.
- A guest hears about every pilot, however far away. That is fine for four. The soak shows it growing in step with the crew.
- Weather noise takes a 32-bit time. It would move in visible steps after about two weeks of one session. A session starts at zero and ends with its host, so nothing reaches that yet.
- Undocked vehicles still travel in their ship's frame and will move with it if it rocks. A rider is not drawn for someone whose own ship is more than 2 km from the rider's.
- Animal and fish records are the largest stream now.

## The route to many players

Each step waits until the one before it is measured and needed.

1. **Reach.** Full rate aboard or within 2 km, once a second farther off on the same world, facts only elsewhere.
2. **Better four-player play.** The host names who runs the animals. Damage, supplies and paid cargo survive a dropped link. The host counts impossible moves. Other ships are drawn slightly in the past so that a deck and the people on it share one instant.
3. **A host without a camera or a pilot.** This is the real structural change. `CrewSession` still reaches into the cabin, the cargo bay and the weather. Write new host code as plain C# that takes the world as a parameter.
4. **A saved shared world**, with credits held by that world.
5. **Datagrams**, from a maintained library with encryption. Snapshots already survive loss, repeats and reordering. Facts and requests need the library's ordered channel. The change stays inside `CrewTransport`.
6. **One host process per planet.** One process can hold one active world today. A warp hides the handover.
7. **Several processes for one planet**, only when one is measured to be full. Hand over a whole ship with everyone aboard. `Place` is the key that divides the world.

Players keep a number, a clock and planet addresses throughout, and never ask which machine computed something. Design against 100 players in one saved world at 200 to 240 kbit/s each, with 96 kbit/s as the floor for a poor line. Real planets are mostly empty, so distance removes most traffic. A crowd in one place is the hard limit. Promise no player count until a host without a camera has been profiled.

## Decisions for the owner

None of these blocks the work above. Each one blocks the step named.

| Question | Recommendation | Blocks |
| --- | --- | --- |
| How big is the first online version? | One persistent world for 20 to 60 players on one machine. Let measured crowds decide the rest. | 3 |
| Does a shared world survive when the host quits, and who holds the money? | Yes, saved by the host, with credits in that world's own ledger. Solo and present LAN balances never carry over. Take a helper's 20% out of the captain's pay, because today it is new money. | 4 |
| What happens to a ship when its pilot disconnects? | It returns with its damage and cargo, where it stood if landed, otherwise at its last dry landing. | 2 |
| Does 30x time exist online? | Keep it for the pilot's own orbit. Run power and heat at normal speed. | 2 |
| Steam or our own accounts? | Steam, if the game will be sold there. It covers identity, encryption, address hiding and home routers. Either one adds an outside package and needs approval. | Strangers joining |
