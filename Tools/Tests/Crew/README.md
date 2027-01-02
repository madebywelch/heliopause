# Crew checks

On macOS with Python 3.9+ and the Unity version in `ProjectSettings/ProjectVersion.txt`, run

```sh
python3 Tools/Tests/Crew/run.py              # seven independent host and guest pairs
python3 Tools/Tests/Crew/run.py keepers     # two guests claim animals on a headless listener and the keeper returns
python3 Tools/Tests/Crew/run.py transit      # just warp and host loss
python3 Tools/Tests/Crew/run.py crowd        # four players on bad links
python3 Tools/Tests/Crew/run.py ten          # ten players at once
python3 Tools/Tests/Crew/run.py soak         # fuzzing, sockets and up to 100 simulated pilots
python3 Tools/Tests/Crew/run.py pair matched reverse far
python3 Tools/Tests/Crew/run.py heron        # restart under load, then hand the Heron crane to the visitor
python3 Tools/Tests/Crew/run.py freightkeep  # restart both players with freight on the deck of a Dray, below Swift and on the crane
python3 Tools/Tests/Crew/run.py slings       # two players hang boxes below one ship
python3 Tools/Tests/Crew/run.py openings     # both scan a mat lid and a burrow, and must see the same mats hide from a walk and a run
python3 Tools/Tests/Crew/run.py touch        # each sees the hand of the other on the hatch plate
python3 Tools/Tests/Crew/run.py ladder       # the captain sees what his guest carries on the ladder
python3 Tools/Tests/Crew/run.py ladderkeep   # restart both players with freight, a cell, then a kit on the captain's ladder
python3 Tools/Tests/Crew/run.py seep         # a guest fills an oil canister, says it twice, loses the line and drains the bed
python3 Tools/Tests/Crew/run.py hose         # needs CREW_SEE. The captain sees and hears the guest dig soil and rock and pour
```

The default `pair` builds once and starts seven pairs together. Each has its own loopback port, saves, barriers and player logs under `pair/<part>/`. The runner reports each result as it finishes and fails if any part fails. Pass a part name to run just that pair.

| Part | Host, guest | Checks |
| --- | --- | --- |
| `nursery` | Kestrel, Kestrel | Two harvests, a repeated order and a contested portion. Continue restores both packs and the guest's animal claims. |
| `homes` | Dray, Kestrel | Shared terrain, wildlife, vehicles, building, a refused crossing between two plans and world replay on rejoin |
| `deck` | Kestrel, Kestrel | Chat, boarding, cabin systems, hatches, flight and returning to the parked ship |
| `hold` | Dray, Dray | The same visit with the hold, its ramp and the vehicles |
| `walks` | Kestrel, Kestrel | One and two pilots outside in orbit, lifelines and drive locks |
| `freight` | Dray, Dray | Loading, disconnect with a case, rejoin and ship mass |
| `transit` | Dray, Dray | Open stern, warp, dropout and host loss with a passenger outside |

To add a default pair, put its `TwoPilots` coroutine in `<Name>Part.cs` and add one arm to `PairChecks()` in [TwoPilots.cs](TwoPilots.cs). The runner uses the lowercase filename prefix as the part name. The coroutine starts after `Roster()` and normally ends with `yield return Sync("complete");`.

Only ships with the same plan share a deck, so every part that boards flies two of one class. `hulls` in [run.py](run.py) picks them. [Decks.cs](Decks.cs) holds the places to stand and reach on each.

`matched` gives both players a Dray instead of a Kestrel, `reverse` has the guest captain the freight run and `far` puts 200 ms between them. These variants still run the full sequence with one pair. One build serves every check named. See [the networking contract](../../../docs/networking.md) for what they protect.

| Setting | Effect |
| --- | --- |
| `CREW_LINK=delay=.1,jitter=.02,loss=.01` | Put the two-player check behind [a bad link](badlink.py). Seconds, each way. `rate` caps bytes per second. |
| `CREW_TRIP=200` | Round trip for the crowd in milliseconds |
| `CREW_SEE=/path` | Run the crowd in four windows, or the host and two walkers of the ten player check, and save their crew lists and views there. Needs a logged-in desktop. |
| `CREW_CLAW=1` | In the hose check with `CREW_SEE`, have the guest switch the multi-tool from Scan to Dig and check the flow and fill on the captain’s screen. Omit for the loose hose. |
| `CREW_CACHE=/path` | Keep the disposable project between runs, so shaders are not compiled again |
| `CREW_TMP=/path` | Use a scratch folder other than `/tmp`. Keep it short. |
| `CREW_WAIT=600` | Seconds to wait for a free Unity slot on a shared machine |
| `CREW_MANY=10` | Players in the ten player check. Each needs about a gigabyte of memory. |
| `CREW_LONG=60` | Seconds the ten player check goes on after its last test |
| `CREW_LIMIT=720` | Seconds allowed per pair |

## Crowd

Two pilots hover and two stay parked. The runner reads each player's reports and fails if any guest receives more than 6 KB/s of snapshots, or if a guest's clock is more than 20 ms from the host's. The two parked pilots then meet 1 km and 2.5 km from their ships, first on foot and then with one on a trike. Each must draw the other, both must follow one herd, and the host must accept a tree felled there. The runner stalls one link for 5 s, flips bits on another and kills a third player outright. Each has to recover with its own pilot number, with or without a new visit. The host's link summaries are printed at the end.

## Ten

[Gathering.cs](Gathering.cs) puts two ships in a hover, walks three pilots around a clearing beside two on trikes, and leaves two walking alone 1 km and 2.5 km out. One more ship visits the farthest walker, who must see it there, and then flies away. Each guest has one of three home lines: fibre, cable or a poor wireless corner. All of them join at the same moment.

Everybody on the ground records how the others are drawn, picture by picture. The check fails if any kind stands still or jumps in more than 2% of the pictures, or is missing from the screen. Each player also notes where they really are on the shared clock. The runner compares these notes with what the others drew and prints the distance and the delay.

Then, in this order, the runner

1. has the host cut three craters, a far guest fell a tree, one share a place and one dent a ship, and requires the same world on every machine,
2. silences half of the lines for up to 4 s, eight times, and allows nobody to be cut off,
3. cuts three lines, one after the other, while no other player may ever count fewer pilots,
4. cuts every line for 8 s, as when the host's router starts again,
5. lets a trike rider quit in the middle of the others and kills one more player, and starts both again,
6. compares the worlds again, with the two latecomers.

## Ore after a crash

Run `python3 -B Tools/Tests/Crew/run.py orerestart` with the award journal from hp-l8uba. Each case has one Swift guest, its own save root and a server with `-crew-ground`. The guest takes a whole stone and cuts a seam. An empty grid in the fixture lets the headless server generate the stone as it would for a distant guest (hp-52s69).

The runner kills both processes before the guest checkpoint, both after the server records it, then just the guest before the checkpoint in a fresh world. The boxed case kills only the guest after the server receives both cuts in a box saved empty. Each case rejoins twice. The check compares the saved pack, ship stores, box contents, waiting lumps and partial seam with the committed slips. The log includes the time spent in each decision’s `Flush(true)`.

The last case starts from `ground-69e287a2b.bin`, written by that revision’s GroundJournal and CrewGroundBook for a synthetic pilot. Two iron decisions straddle a Heard entry for the first. Neither may pay on join.

## Server load

[serverload.py](serverload.py) starts a server without a pilot and a crowd of runners, miners and Swift pilots ([Swarm.cs](Swarm.cs)) over real sockets, all on one square and then in groups of ten. Plain and `--profile` measure time.

A timed result passes with p99 below 16.7 ms, no lost pilots and both age limits met. `near_s` is the worst pose age within a clearing, limited to 0.5 s even on a crowded square. `far_s` is the worst age across clearings on Vesper, or zero without distant peers. Their centres are at least 4 km apart, beyond the 2.2 km sight range at swarm speeds. Allow 5.5 s for these map updates, including 0.5 s for delivery after the five-second interval. Swarm samples peers in the same process before replacement and at the end of the run.

`--count` counts the work instead, at 50, 100, 200 and 300 pilots, and holds on a busy machine. It writes `counts.txt`: one table per layout and size, then for every counter whether it stays flat or grows with the players or with the pairs. One process drives 100 pilots. If more than 1% of the poses leave late, that size runs once more with twice the processes. The test copy admits pilots however long an update takes. `--count --offline` checks the tables on generated numbers and needs no Studio.

[Contacts/compare.py](Contacts/compare.py) runs the ship contacts of an older commit and of this folder side by side in plain .NET, without Unity or a Studio, in about 15 seconds. It stops if 8000 random passes or a crowd of 25, 100 or 300 Swifts give other blows, and prints pairs, box tests and time for both. Its counts hold anywhere, its times only compare the two.

The counters stand in `COUNTERS` in [tickprofile.py](tickprofile.py), each with the line of the game it is put in front of. Move the anchor along when that line changes, or the build stops there.

## Soak

[NetSoak.cs](NetSoak.cs) runs the shipped snapshots and clock on virtual time, with a fixed seed. [BadLink.cs](BadLink.cs) adds delay, jitter, loss, repeats, reordering and disconnects. It prints bytes, host time, garbage and the largest pose error, then freezes every pilot and requires each view to match its owner bit for bit. [NetChecks.cs](NetChecks.cs) holds the unit checks, the golden packets, the fuzzing and the loopback sockets.

A golden check that fails means the bytes on the wire changed. Raise the layout number next to the walk, then paste the new value.

[Listeners/compare.py](Listeners/compare.py) needs only a .NET 8 SDK. It runs the real `CrewHost.PublishFrames` and `PublishFacts` with 100 and 300 pilots on 1, 4 and 8 threads and requires the same bytes on every line as from an older commit. A race here shows in some runs only, so run it several times after a change to what threads share.

For listener timing run `python3 Tools/Tests/Crew/Listeners/compare.py <sdk> 897f96647 6 --cadence`. The moving square runs at 60 updates a second with 100, 300 and 400 listeners. After three seconds of warmup it counts every update, including idle ones. Times cover the host timer, survey, snapshots and kept facts. Decoding and checking each pose against its source are outside the timer.

## Two players

Set `UNITY_EDITOR` to the Unity executable if it is installed outside Unity Hub. Set `CREW_REVERSE=1` to have the guest captain the ship and the host handle the ore box. Set `CREW_MATCHED=1` to give both players a Dray.

The runner builds a disposable, muted, graphics-disabled copy with its own app identifier, save folders, two pilot identities, a fixed terrain seed and a temporary loopback port. Host and guest exchange game data through the production transport. Strangers then knock with a wrong build, other channels, a bad name and a stolen place, and each hears its own refusal. Empty marker files only synchronize assertions.

[ChatPair.cs](ChatPair.cs) follows the chat through the whole visit: 20 m and 300 m apart, in a party, aboard, in a warp, after leaving and after coming back. Both players write at the same moment, and a second line proves that a missing one was never sent. Every key of the ship is pressed while each of them writes. [ChatChecks.cs](ChatChecks.cs) holds the rules without a game. [ChatCrowd.cs](ChatCrowd.cs) lets the four players of `crowd` write over their bad links: two parties, two on one ship, a mute, two pilots in flight, two walkers 2.5 km out, six lines during a stall and a friend who comes back late.

The host starts a rain front. The guest sees the same storm and cannot override it. Changing one pilot’s time acceleration must leave the shared weather and ecological clocks in sync.

Both pilots check hull damage history and contact geometry. The host makes a crater and the guest cuts a directional skid. Both check the changed surface underfoot. The host digs a trench. The guest asks for a bite and a pour on foot, gets a receipt for each, and is refused out of reach and from inside a ship. Then hulls and cutters work in one place, once with the pit first and once with the crater first, and both pilots compare the order, every kept stroke and the height of the ground on a fine lattice. They share a moving herd, cut timber, browsed plants and freight clearings. Each marks the growth beside their ship, both must derive the same trodden ground, and the host refuses a wheel path from a trike that nobody rides. While the guest is away, joins again and gets the history, the host digs on, and both must end on one ground. A reconnect must recover world changes and the guest's inventory. The fixture also checks marine records, ship contacts, ice, malformed packets and transport timeouts.

The guest operates a galley drawer while aboard. Sending the same request twice must open the drawer once. Both pilots verify the latch, the handheld detector and the distinction between their own and the other ship's equipment.

On Kestrel the guest boards the host's ship, operates the galley tap and opens and closes the wet room. Both players must see the same water use. The guest's parked ship keeps its own supply. The fixture also rejects malformed tank, air and door snapshots.

On Dray the guest opens engineering and the cargo bulkhead, then closes the bulkhead from inside the hold and steps onto the ramp while it extends. Only the hold vents. The guest uses suit oxygen while the helm and wet room stay pressurized. The captain can switch the loading light off and on while the ramp is occupied. The captain cannot close the ramp or take off while someone stands on it. The fixture then places the guest beside the exterior control to seal and reopen the stern.

The guest opens the side hatch by looking at it and pressing E. The captain cannot seal the ship with someone in the doorway. Both players fly with the side hatch and stern open. The captain seals and locks the ship in flight. The captain then flies into the ground with the guest standing in the cabin. Both must lie in the same hole, nobody may leave the cabin, and the captain pulls the ship free again. Touchdown must preserve that lock until the captain releases it. The guest then operates the hatch again, returns to their own ship and reconnects.

On Dray, compare the parked trike, service hose, tank readings and dashboard on both clients. Boarding disconnects a live service line. Before connecting, each client checks the fuel cell ledger, its packets and the host's decisions when two guests ask for one cell, swap one in a stranded trike or disconnect while carrying. The transport checks also exercise service range and reject invalid scan readings.

The helper picks up an ore box, sets it down on deck and removes it again. Both players check the box and the ship's mass. When the helper disconnects or returns to their own ship, the box returns to the hold.

The helper vents the cabin. The fixture sets up an unobstructed departure orbit. J must refuse warp until the captain seals the cabin. The captain then presses J to warp and presses J again to drop out in deep space. Both players must see the same primary and altitude and be able to target that primary. The captain starts a new return warp. The runner kills its own host process during the crossing and requires the guest to reach the title and start a solo session.

The first line gives the directory containing `build.log` and one folder of player logs per check. Check `CREW FAIL` and the last passing stage on each player. `Crew link closed` lines hold the traffic of every link. The runner removes its temporary project and app on exit.

## Movement during repair

Generate both traces and pass them to one muted player on this Mac.

```sh
trace=$(uv run --no-project --with aioquic==1.10.0 python -B Tools/Tests/Crew/movement.py) &&
CREW_MOVEMENT="$trace" python3 -B Tools/Tests/Crew/run.py movement
```

The host moves one metre per second for three seconds and writes four scars.
At 15 Hz it sends a sequence and three floats (16 bytes). Each scar is a
29-byte GroundRecord. The link takes 30 ms each way. Hold the packet with
pose 15 and the second scar for another 200 ms. TCP uses the ordered pause
from badlink.py. The other run passes encrypted packets between two aioquic
endpoints on a virtual clock. One connection carries replaceable poses in
[QUIC DATAGRAM](https://www.rfc-editor.org/rfc/rfc9221.html#section-5.4)
and the scars on a reliable stream under the same congestion controller.

The player reads the received ground log and draws the latest sequence with
CrewPlayback at 60 Hz, without gliding as in cabin playback. After half a
second of warmup it counts frames below 10% of reported speed as still (Gathering.See), checks
for reversal and reports peak age of the newest available sample. Only QUIC
should draw past one metre before the second scar arrives.

Both send 836 application bytes. TCP adds four bytes per record. The QUIC
counter includes packet protection, acknowledgments and retransmission in
both directions after setup. The TCP model has no packet counter, so these
totals cannot establish a difference in physical link usage. This isolates
delivery with self-contained poses. Live CrewSnapshots still need reliable
keys and a recoverable final resting pose before switching transports.

`python3 -B Tools/Tests/Crew/digline.py` plays the line of strokes in `GroundJudge` as a model, in seconds and without Unity: strokes answered per second, longest wait, and whether the same earth is ever paid twice. Its job times are assumed, not measured.

## Two servers

[Border/run.py](Border/run.py) lets two servers share a planet in plain .NET, in about half a minute and without Unity or a Studio. Each server is the game's own `CrewHost` with its lists and snapshots. The book, the judges and the seven messages of a handover exist only in [Border.cs.in](Border/Border.cs.in). All of it runs in one process on a virtual clock.

25 pilots walk, ride and fly to and fro over the border, dig one hole on it and share the hold of a ship. One server is stopped 42 times, at each of the seven messages, as giver and as taker, by a crash, a dead machine and five seconds of sleep. The run fails if a pilot is lost or doubled, a request gets two answers, two machines have different ground, or the ore paid is not the ore gone from the ground. Two more runs each leave out one check of the book and have to fail.

```sh
python3 -B Tools/Tests/Crew/Border/run.py <.NET 8 SDK folder> [crossings] [seed]
```
