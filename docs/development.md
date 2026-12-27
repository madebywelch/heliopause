# Development

[Heliopause](../README.md) · [Shipyard](shipyard.md) · [Networking](networking.md) · [Simulation scope](#simulation-scope)

Run commands from the repository root.

## Build and verify

The title and game use the same landing site. Copy the unsigned number from the `Vesper landing seed` log entry into the `HELIOPAUSE_SITE_SEED` environment variable to replay a landing. Batch checks default to seed 1.

Use Unity 6000.7.1f1 and open `Assets/Scenes/Heliopause.unity`. Kestrel loads at play time from its [packaged Blender export](../Tools/Blender/Kestrel/Game/README.md). [Sounder](../Tools/Blender/Sounder/README.md) adds its own Blender export over the shared cabin and pressure hull. Edit Mode retains the Surveyor scene and its system bindings. The shore is generated when the scene loads. See the [ship production guide](shipyard.md) to compare both hulls in Unity or rebuild their geometry with Blender 5.3.1.

**Heliopause > Rebuild landing scene** regenerates the scene and materials from source. Save any hand edits separately before rebuilding. **Heliopause > Validate vessel** runs the edit-mode checks on the landing scene.

From the repository root with the editor running and the Unity CLI enabled, run

```sh
unity recompile --strict
unity cmd script eval 'Heliopause.FlightChecks.Validate(); return "OK";'
unity cmd build run --target StandaloneOSX --output-path "$PWD/Build/Heliopause.app" --confirm true
unity cmd build status
```

Use [the crew checks](../Tools/Tests/Crew/README.md) to exercise the LAN flow on one Mac, with two players, with four on bad links, with ten in one place, or with 100 simulated pilots. Every shared feature has to meet [the networking contract](networking.md). Automated batch runs mute the final audio output without changing saved volume.

Close the standalone game and viewer before running Unity checks on the same Mac. Batch mode can still use Metal and connect to WindowServer. For checks during play, use a separate machine.

Run `Tools/Tests/flight-tests.sh` for both airframes in clean temporary copies. Set `HELIOPAUSE_SHIP=Kestrel` for the new airframe checks alone or `HELIOPAUSE_SHIP=Surveyor` for the original flight and world regression suite. The older editor capture scripts use Surveyor unless you explicitly select Kestrel. The checks cover hatch rain, ramp operation, crouching, the berth, drive isolation, audio cues, FPS, storm hold, high-speed traversal and transfers between worlds. Wildlife checks cover live plant contact, lookout rotation, alarm propagation, detours and the LIFE display. The tests also check terrain under the player and parked hull, gear overload, sunlight, vegetation and cloud exposure, and compare rock and water impacts. Set `UNITY_EDITOR` to the Unity executable for a custom install. The runner leaves the log on failure. It does not enter play mode in the open project.

The Kestrel replay checks the 3.5-second ignition interlock, idle and partial reactor loads, thermal cutoff, smoke and the vent sound near the console. Surveyor compares a 2,000 m/s engine-off coast with gravitational propagation, restarts under a lower speed limit and commands reverse at 30, 60 and 144 Hz. It also checks the shutdown cue and the cabin mix.

### Freight and solo progress

Run these from the repository root on macOS. Each runner uses a private Unity project with muted output.

```sh
python3 -B Tools/Tests/Title/run.py
bash Tools/Tests/Freight/freight-tests.sh
HELIOPAUSE_FREIGHT_TEST=ramp bash Tools/Tests/Freight/freight-tests.sh
HELIOPAUSE_FREIGHT_TEST=racks bash Tools/Tests/Freight/freight-tests.sh
HELIOPAUSE_FREIGHT_TEST=vehicles bash Tools/Tests/Freight/freight-tests.sh
HELIOPAUSE_FREIGHT_TEST=helm bash Tools/Tests/Freight/freight-tests.sh
HELIOPAUSE_FREIGHT_TEST=climb bash Tools/Tests/Freight/freight-tests.sh
HELIOPAUSE_FREIGHT_TEST=left bash Tools/Tests/Freight/freight-tests.sh
python3 -B Tools/Tests/Journey/run.py
python3 -B Tools/Tests/Pad/run.py
```

The title check measures each preview switch through the next repaint and verifies that the site, weather and scene survive the switch. Set `HELIOPAUSE_HEADLESS=1` for any freight run to skip graphics, audio output and screenshots. The helm run holds every single key and ordered pair of W, A, S, D, Space and C in calm air and a gale, after takeoffs, knocks and tumbles, and fails if the ship keeps moving against a held key. It also flies fast with the nose off the course and sails a floating ship. `HELIOPAUSE_SHIP=Surveyor` works for this run too. Set `HELIOPAUSE_HELM_TRACE` to a file for the velocity in the ship's own axes. The delivery replay uses real input at the map, terminal, rack, hatch and helm. It walks through Sounder's engineering passage and tests the stern ramp from both sides. The flight captures include the stowed side fairing, the full hull and the damage view after takeoff. It skips the long climb and most of the descent. Separate trajectory checks integrate the approach to 420 m on all four worlds. The delivery replay descends the final seven meters, unloads the case and checks the balance. The runner prints the location of its screenshots and logs.

The solo game writes `Journey.sav` and a backup under Unity's persistent data folder. Set `HELIOPAUSE_SAVE_ROOT` to an absolute scratch directory for an isolated campaign. Batch mode skips saving without that override. The save stores the last dry landing, the current ledger and ship state, up to 64 significant impacts and every change to the ground as a list of 27-byte strokes, in order. A buried ship returns to its hole, and its save carries a version that builds without burials refuse. The save does not serialize an entire world. The LAN wallet is separate. The journey run also opens one save per ship from the build before ships had numbers. Those files in `Tools/Tests/Journey/Saves` stay as they were written.

### Input

All input goes through `Hands` (`Hands.cs`, `HandsPad.cs`, `HandsMenu.cs`). Game code asks for an action, `game.Hands.Down(Act.Use)`, and never for a key. To add one, name it in `Act`, give it keys in `Hands.Keys` and a button in `Hands.Rows`. `Btn.List` puts it in the list that opens with down, which is right for anything that is not needed in a hurry. Give a reason with `when`, and a `hold` to anything a slip of the thumb must not do. `Tools/Tests/Pad/reads.py` fails on a key read elsewhere and runs before every flight test. `Hands.Faults()` finds an action without a button or two on the same one.

Write hints with keys, as in `E   Open hatch`. `Hands.Say` turns each key into the sign of its button while a controller is in use. In a menu, `Hands.Offer(rect)` makes a place that the directions can reach, `Hands.On(rect)` replaces the hover test and `Hands.Push(rect)` replaces `GUI.Button`. Call `Hands.Page(id)` once per page, so that a new page starts at its first choice.

`Tools/Tests/Pad/run.py` plays an evening on Sounder with a virtual DualSense that sends the reports of a real one on a cable. It needs graphics, because it presses real menu buttons, and leaves pictures of every screen beside its log. It ends by quitting through the menu and looking for the save.

### Continuous verification on macOS

Stop Play Mode first. Run these commands from a terminal with Python 3.9+.

```sh
python3 Tools/Tests/verify.py all --watch
python3 Tools/Tests/verify.py status
```

Use a second terminal for status. Stop watching with Ctrl+C. The first command runs once, then watches saved assets, packages, project settings and the test harness. It runs the suites in sequence, stopping a pass at the first failure, blocked launch or superseded result. After a blocked run, make a new edit or restart the command to retry.

The launcher and the repository's batch runners coordinate through a per-user lock across checkouts. Python runners use `verify.unity()` or `verify.unity_slot()`. Shell runners use `Tools/Tests/guarded_unity.py`. Raw editor commands, manual app launches and older checkouts can bypass the lock.

For one pass, omit `--watch`. Select `quick` for the edit-mode vessel, world and trajectory checks. Use `kestrel` or `surveyor` for one flight. The `quick`, `kestrel` and `player` commands disable graphics and audio devices in the batch editor. The full Surveyor replay needs graphics and a muted audio mixer to check lighting and sound. The copies have separate product names, a fixed batch landing and reusable Library directories. A cold first run imports assets. Subsequent runs synchronize changed inputs. The original editor is never a verification target.

Run `python3 Tools/Tests/verify.py player` when you want a playable macOS build. This on-demand project keeps the original audio and product settings. It verifies the signature and prints a new app path under `Build/Playtests`. Each build consumes disk space until you remove it. The player input ID includes its builder script in place of the test harness. The player timeout defaults to 1,200 seconds.

The ignored `Build/FlightChecks` directory holds the cached projects, latest JSON results, input digests and up to 12 recent Unity logs per project. Require a zero exit, positive checks and the completion marker. Inspect the first failing log entry before retrying. An unlocked Unity lock file left by a compilation failure is safe to reuse. An active editor lock blocks synchronization. Keep `Tools/Tests/flight-tests.sh` for a fresh import. Set `UNITY_TIMEOUT` in seconds to override the default time limit of 600 seconds for tests or 1,200 seconds for a build. Run `python3 -B Tools/Tests/test_verify.py` to test the runner without Unity.

## Weather checks

Press **F4** in the atmosphere to open the test menu below the frame counter. Use **Fn + F4** if macOS intercepts the key. Select an event to test near your ship. On Ochre you can also trigger a tornado or hurricane. Choose **Live** to restore the weather simulation. Closing the panel keeps the selected event active. **Stock +10 t** adds building stock to your ship, up to 100 t. Whatever exceeds full racks weighs nothing.

## Live viewer

Open **Heliopause Viewer.app** separately. Check the build number in the upper right before comparing. The viewer renders the meshes locally and keeps its own weather clock. **Copy view details** copies the selection, weather and camera settings for a feedback message. It sends nothing.

- Choose **Flora** and a world, species, variety and population. The up and down arrows change species, left and right change varieties, and **W** switches worlds. Use **Age** to follow a plant from sprout to senescence. **Form** compares the base plant with pale, broad and dwarf mutations. For fungi, choose a single cap, pair or triple.
- Choose **Ship** to compare Kestrel and Sounder. Use **Entry** and scrub **Side stairs** to inspect the panels. On Sounder, switch to **Stern** and drag **Stern ramp** to inspect the hold. Flight, displays, damage, ocean physics and the planetary sky run in the game.
- Choose **Fauna** and press **W** to switch between worlds. Compare the local grazer and Riftstalker at four ages. Click a motion or cycle with left and right. Compare forward walking with backing up, sidesteps with turns, and lying down with rising. Click **Forage** on a grazer to inspect its preferred plant. **Tab** cycles through Flora, Ship and Fauna.
- Drag to orbit, scroll to zoom, and Shift-drag to move the subject vertically. **R** resets the camera. **H** hides the interface and **Esc** restores it.
- Wind speed, direction and rain carry between selections. The bearing points downwind in the scene. **Space** pauses the simulation while the camera remains free. Changing a weather slider resumes animation.

Run `Tools/FloraView/build.sh` to create `Build/Heliopause Viewer.app` using a separate Unity cache. The app contains a snapshot of the assets when it was built. To verify all 108 botanical selections, both ships, the four grazers in 12 poses, the predator and selected life stages, run the executable inside the bundle with `--viewer-check` followed by a new output directory. Keep the Unity log outside that directory.

## Animals

Land animals are sculpted, baked and bound in Blender, then posed by the game. See the [creature pipeline](../Tools/Blender/fauna/README.md) to rebuild one or add a species. Fish and whales are generated in `MarineAnatomy.cs`.

## Homes

`HomeShape` and `HomeLedger` hold the rules of a home and run without a scene. Run `python3 -B Tools/Tests/Home/run.py` for addresses, support, rooms, air, items and 16,000 random edits that must keep every kilogram of stock. `HELIOPAUSE_LOOK_VIEWS=home-play` with the look views plays the first evening with real keys, and `home-slopes` builds on ten, twenty and thirty degrees. `home-keep` plays what went wrong for the first people who lived in one: a deck meant for the home that starts another, a shelter that lost its air at the door, ground that has risen under a saved home, animals at the walls. `HELIOPAUSE_LOOK_VIEWS=home` renders every picture. `Tools/Blender/home.py` writes the parts.

Saves carry every home, also one that this build cannot read: its record goes back into the next save unchanged and its number stays taken. A record notes the radius of the planet it was measured on, so that a home keeps its latitude and longitude if the planet changes size, and `HomeLedger.Reseat` moves it to the ground that is there now. In a crew session the host's saved homes stand in the shared world, and `Journey.KeepHomes` writes only them back into the solo flight. Autosaves turn the flight into bytes on the main thread and leave the disk to another one. Animals ask `Homes.Inside` before every step.

`HomePower` is one sum for each home, in kWh, without a scene. What the sources made and a ship gave always equals what was used, given away, stored and lost in charging. `HomeSources` holds one function for the sun and one for the wind. The game, the builder's preview, the forecast and a home that nobody is near all call them. A home runs while a pilot is within 400 m or a ship is on its cable. Otherwise it only keeps the time it was last worked out, and `HomePower.Settle` catches up in at most 64 steps. `HomeYard` draws what turns, runs the sockets and the cable, and `HomeCable` lays cables on the ground.

The host runs every home. A guest's ship and the host each send only the total that has passed their end of the cable since the plug went in, so a dropped link can lose energy and never make any. The home checks run 10,000 random steps against the energy law, print what a turbine makes on each world and compare 64 steps with 600. `HELIOPAUSE_LOOK_VIEWS=power-play` with the look views carries the plug with real keys, feeds the home, revives a flat ship and takes off. `HELIOPAUSE_LOOK_VIEWS=power` renders every picture.

## Ecology checks

Run `python3 Tools/Tests/Ecology/verify.py` to [replay the grazing and hunting checks](../Tools/Tests/Ecology/README.md). Lineage and site seeds choose recurring traits. The simulation clock advances plant age, availability of forage and recovery after grazing. Light, water and soil resources affect plants. Fungi depend on litter. Recent bites and individual hunts are session state.

## Visual and audio checks

The desktop profile uses linear URP Forward+ with real-time lights, probe lighting for the cabin, metered exposure, ACES tone mapping and a live reflection probe. Run `Tools/Tests/Lighting/render.sh "$PWD" /tmp/heliopause-views` with an empty output directory for four fixed 1080p views and raw frame times. Compare two captures with `python3 Tools/Tests/Lighting/compare.py /tmp/comparison Before=/tmp/first After=/tmp/second`. Shared-machine timings reflect other workloads.

The [sound checks](../Tools/Tests/Sound/README.md) stand a listener beside trees, on bare rock, at the shore and in a sealed cabin on all four worlds and print the gain of every outdoor layer.

Views that start with `wipe-` walk out of the rain into the ship and into a home and photograph every frame of the glove that wipes the visor. `wipe-hands` needs `HELIOPAUSE_SHIP=Sounder` for its fuel cells. Run them after any change to the visor, the gloves or the held tools.

Views that start with `map-` and `place-` open the star map on foot, on the trike and at the helm, name a home with real key events and photograph its marker from the ground. Run them after any change to the map, the visor or place names.

Run `HELIOPAUSE_LOOK_VIEWS=orbit Tools/Tests/Look/render.sh "$PWD" /tmp/heliopause-orbit` after any change to the sky, clouds, haze or bloom. It holds the ship from 5 to 3,500 km above every world by day and night, climbs from 1.5 to 400 km, warps to Ochre and opens the star map and title. It reads scene light before bloom and fails on a black, blown out or non-finite planet, a bad pixel in the reflected sky, or a jump in brightness on the climb. `orbit-climb` and `orbit-warp` run those parts alone.

Run `HELIOPAUSE_LOOK_VIEWS=shade HELIOPAUSE_SHIP=Sounder Tools/Tests/Look/render.sh "$PWD" /tmp/heliopause-shade` after any change to the cloud maps or their light. It follows 512 places on the ground, frame by frame, through climbs from 0 to 60 km, by day and at low sun, and past a great storm, and fails when a cloud or its shadow moves in a step or a storm comes or goes at once. `shade-owner` and the other names in `ShadeViews.cs` run one flight. Each leaves its curves in a text file.

Run `HELIOPAUSE_LOOK_SIZE=2974x1466 HELIOPAUSE_LOOK_VIEWS=nav Tools/Tests/Look/render.sh "$PWD" /tmp/heliopause-nav` after any change to the navigation screen. It saves the pilot's view parked, hovering, in several orbits, with a destination, aligned, in warp, after leaving warp early and on arrival, and fails when a destination appears that nobody chose.

Every vehicle runs on one solver. `VehicleSpec.cs` holds a sheet of numbers for each kind: where the wheels are, their springs, dampers, travel, drive and steering shares, the masses, seat, bed, cells, solid shape and pace. Change a number there and nothing else. The trike's sheet has no `Tread`, so it always goes where it is pointed. A sheet with one is limited by the weight on each wheel, can hang a wheel over a ditch and can roll over.
Run `HELIOPAUSE_SHIP=Kestrel HELIOPAUSE_LOOK_VIEWS=tether Tools/Tests/Look/render.sh "$PWD" /tmp/heliopause-tether` after a change to a doorway, the hull or the walk outside in orbit. It plays one trip out and back with the keys. Run each of these alone as well: `tether-climb`, `tether-rush`, `tether-air` and `tether-dent` on Kestrel, `tether-stern` and `tether-blown` on Sounder. `tether-crew` puts two people on two lines, names a place on the map while floating and presses every flight key at the helm with somebody outside. `tether-mate` records a trip and plays it back through the wire format as another pilot. It fails if somebody on a line is ever handed to the crowd. The journey checks drop a pilot at 720 places round both hulls and fail if one of them does not get home.

Run `HELIOPAUSE_SHIP=Sounder HELIOPAUSE_LOOK_VIEWS=hull-audio Tools/Tests/Look/render.sh "$PWD" /tmp/heliopause-hull-audio` for the sound aboard ship. It walks through every compartment, a squall, a flight and a depressurised hold, prints each layer's gain with the level of the rendered mix, checks the relations between them and saves each situation as a WAV. `Tools/Audio/clips/ship.json` describes every ship, trike and suit recording. `Tools/Audio/ship_voices.py` renders the current stand-ins from it.

`HELIOPAUSE_FREIGHT_TEST=vehicles` replays a scripted drive of the trike against `Tools/Tests/Vehicles/trike-drive.txt`, recorded in build 0036, and compares every position, speed and spring bit for bit. First it checks the Drover as part of the ship: a walker's way past both berths, two cases strapped down one at a time, both service lines, air, three crashes with everything aboard, and saves old and new. After the replay it holds the drawn Drover against its drawing, counts what it costs near and far, and drives it on made ground at all four gravities, empty and with two of the heaviest cases: corners, stops, hills, a ditch, knocks and rollovers, and the stern ramp at its usual and steepest angle. It also times a quarter turn, rolls the Drover over 960 times on rippled ground up to 35 degrees and wants every one back on its wheels after at most one heave, drives the trike out past a parked Drover, and winches both home from the ramp switch. Last come 20 to 144 frames a second and rough ground. It reports every number out of bounds before it fails. If you mean to change how the trike drives, remove that file, run the check and keep the new `trike-drive.txt` from its output folder. `HELIOPAUSE_LOOK_VIEWS=rover-look,rover-ditch,rover-drive` photographs the Drover and drives it over real terrain through the keyboard. `rover-shoot` poses it beside the trike in low sun on sand, `rover-rain` in the rain, `rover-hold` in the hold, `rover-near` from the seat and from beside it by day and by its own lamps, and `rover-levels` compares its levels of detail at the distances where they change.

The Drover is drawn by [drover.py](../Tools/Blender/drover.py), beside the trike's [trike.py](../Tools/Blender/trike.py). Run `blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/drover.py` with Blender 5.3.1 after any change to either. It writes `Drover.bytes` with four levels of detail and the hard points that `DroverKit.cs` reads, and fails if any two parts touch: each corner through full travel and lock, the steering wheel against the dash and legs, the pedals, the clamps and straps, and a case on each receiver. It also keeps the driver's dome under a line from the hoop to the dash. The lap belt is drawn twice, open and fastened, and the model shows one of them. Wheel positions, travel, seat and the mouth of the service fitting are repeated in `VehicleSpec.cs`, and the vehicle check holds the two together. A coarser level strays from the full one by a set number of millimetres, and `VehicleDetail.cs` changes to it once that is less than a pixel.

Run `HELIOPAUSE_SHIP=Sounder HELIOPAUSE_LOOK_VIEWS=hull-audio Tools/Tests/Look/render.sh "$PWD" /tmp/heliopause-hull-audio` for the sound aboard ship. It walks through every compartment, a squall, a flight and a depressurised hold, prints each layer's gain with the level of the rendered mix, checks the relations between them and saves each situation as a WAV. `Tools/Audio/clips/ship.json` describes every ship, trike and suit recording. `Tools/Audio/ship_voices.py` renders the current stand-ins from it. `Tools/Audio/drover_voices.py` makes the Drover's motor and tyres out of the trike's recordings, so run it again after replacing those.

Run `HELIOPAUSE_LOOK_VIEWS=ground Tools/Tests/Look/render.sh "$PWD" /tmp/heliopause-ground` in both ships, with `HELIOPAUSE_SHIP=Kestrel` and `Sounder`, after any change to the terrain stream or its colliders. It holds the drawn depth of every pixel against the solid ground on the same ray at almost 500 places on the four worlds, at all latitudes, after approaches that swerve while the terrain is still hidden and after long low flights, and fails above 3 cm (20 cm in the finer sand of Ochre). It also fails if any tile of the ring is solid as another mesh than it draws. Then it warps to Rime, lands with real keys at two spots, meets the ground with the ramp, rides the trike down, away and back into the hold, walks out, reads the footprints and sets down a fuel cell. `ground-survey` and `ground-land` run those parts alone.

`Tools/Tests/Perf/perf.py` measures frame times in a built player. `build "$PWD" CACHE APP` makes a development player with a fixed route inside, `play APP OUT` runs it alone and prints the median, 95th and 99th percentile and worst frame of every place with the cause of the 30 longest frames. `HELIOPAUSE_PERF_LEGS=cost HELIOPAUSE_PERF_CAP=0 HELIOPAUSE_PERF_SCALE=1` turns one effect off at a time instead. `HELIOPAUSE_PERF_RELEASE=1` during `build` makes a release player for comparing script costs, which a development player exaggerates. The `trike` leg needs `HELIOPAUSE_SHIP=Sounder`. The player has its own preferences, saves and shader cache.

After adding a shader keyword, a render pass or a new kind of material, run `perf.py survey APP OUT "$PWD"`. It visits every world, weather and altitude in both ships, crashes each of them and renews `Pipelines.graphicsstate`, the list of shader variants that the game builds before its first picture. `HELIOPAUSE_PERF_LEGS=crash` times the same hard crash three times. A variant missing from that list still works, but stalls the frame that first needs it.

Run `HELIOPAUSE_LOOK_VIEWS=crowd-pose,crowd-levels,crowd-100 Tools/Tests/Look/render.sh "$PWD" /tmp/heliopause-crowd` after any change to the suit, its walk or `Throng.cs`. `crowd-pose` fails if the crowd's joints leave the real rig by a millimetre. `crowd-levels` puts each level of detail beside the real suit at the range where it takes over. `crowd-10` to `crowd-1000`, `crowd-fleet` and `crowd-machines` save before and after pictures with interleaved frame times. Set `HELIOPAUSE_LOOK_SIZE=2974x1466` for the owner's window.

Run `HELIOPAUSE_SHIP=Sounder HELIOPAUSE_LOOK_VIEWS=contacts Tools/Tests/Look/render.sh "$PWD" /tmp/heliopause-contacts` after any change to what the hull can touch. It flies low over the coast on every heading and fails if something stops the ship in clear air or stops it without a name. `CONTACTS_SPEED`, `CONTACTS_HEIGHT` and `CONTACTS_PLACES` choose the flights. `contacts-outrun` flies at a mountain 9 km away and photographs when it comes into view. In play, the log and the record beside every picture taken with **U** name the last ten things the hull touched, with place, speed and time.

Run `HELIOPAUSE_SHIP=Sounder HELIOPAUSE_LOOK_VIEWS=crush-checks Tools/Tests/Look/render.sh "$PWD" /tmp/heliopause-crush` after a change to the plants, the trike or the marks they share. It measures every species, drives over them, times the work and replays the packets and the save. `crush-kinds` photographs a plant of each kind on every world before and after one pass, `crush-lane` follows one lane from the first pass to its recovery, `crush-trail` drives four hundred metres in the rain and loads them again, and `crush-drive`, `crush-ride` and `crush-ship` show a drive with a reload, the rider's view and a landing. Add a world, as in `crush-trail-ochre`, to stay on one.

Trampled ground is stored as loads on quarter metre cells in `FloraTread`, never as plants. `FloraHarm` works out what a load does from the height, stem and flesh measured on the plant's own mesh. A landing shoe or the lip of the stern ramp counts as five passes on turf and buries what grew in sand, mud or snow, so nothing stands up again inside its mark. All decay and regrowth counts in lifetimes of the plant, and `FloraHarm.Pace` stretches the whole course.

Run `HELIOPAUSE_SHIP=Sounder HELIOPAUSE_LOOK_VIEWS=dent-checks Tools/Tests/Look/render.sh "$PWD" /tmp/heliopause-dents` after a change to the ramp, the landing gear, `GroundBed` or the height maps under boots and wheels. It lands on every kind of ground that the terrain offers, lowers the ramp and compares the drawn shoes and toe with the marks under them, the untouched colliders and another player's view of the same ship. `dents` photographs each one with the ramp down, lifted and after the ship has left. `dent-cost` times them. `dent-trials` drives a full trike and a full Drover over the toe, lands on hillsides, on three legs, on the belly, in rain and on the other worlds, drives and walks over the marks, looks at them from up to 42 m and checks that every shoe and the lip stand in the middle of their own mark.

Set `HELIOPAUSE_LOOK_VIEWS` to one of these names for the checks aboard ship. `doors` films every door, drawer, hatch and ramp and compares each moving frame with the same pose at rest, then opens the engineering door after boarding and counts how often the visor moves. `washroom` turns opposite the vanity mirror and counts lost frames. `film` runs the game normally, opens the engineering door while the player stands, walks through or turns, and reports light that jumps. It needs nothing newer than the door, so an older copy can be filmed for comparison. `turn` prices eight headings on the stairs and in every room, with and without the culling, the merged shadows in `HullShade` and the ship. `sight` compares every heading aboard with and without the culling in `Sightlines` under a high, an evening and a morning sun, and fails if a sealed room still draws the sea. `shade` compares the merged shadows with the same parts casting alone. Add an opening there when a hull gains a window, and extend the boxes in `RoomImages` when it gains a door. `door-day`, `door-dark`, `door-night`, `forward-day`, `forward-dark`, `forward-night`, `rail`, `bench` and `panel` are stills of the engine room and its door.

`mirror` photographs the washroom mirror with a door moving behind the viewer, a second suit, each lamp off and the hatch open. `mirror-sea` puts the open hatch over deep water and fails if the glass loses the sea.

Every object outside has a layer that a closed room can drop. Give layer 6, `Sightlines.Landscape`, to whatever stands on the ground and casts a shadow, such as terrain, rocks and homes. Layer 7 is for water, which casts none. Plants, animals and crowds stay on 21, because each mirror draws its own. Layers 8 and 9 belong to `WetMirror`. A new camera must add `Sightlines.Outdoors` to the mask it copies from the eyes, or it loses the country while the player faces a wall. A new lamp that throws shadows needs `customShadowLayers` with the `HullFinish` layers it should meet, or it shines through the hull.

The [Flora study](../Tools/Tests/Flora/README.md) reproduces the plant families, sibling portraits and matched wind replays. The [storm walk](../Tools/Tests/Storm/README.md) captures weather through the Unity listener. The [Heliosphere guide](../Tools/Review/README.md) covers publishing the studies and receiving optional feedback.

## Compare world seeds

From the project root, render a survey into an empty directory with a graphics-enabled Unity editor. The script runs in a separate temporary project and leaves the current scene and playable seeds unchanged.

```sh
Tools/Tests/world-survey.sh "$HOME/Desktop/Heliopause-survey"
```

Open the resulting `index.html`. Each globe, orbit, coast and flora view comes from the same seed. The renderer searches for a sunlit coast, then samples the weather there. Land fractions use 16,384 points distributed over the sphere. The default survey includes the playable worlds and additional studies. Press **1**, **2**, **3** or **4** to change views, use the arrow keys to change worlds and press **S** to star a selection. Notes and stars are stored in the local browser when available. **Review feedback** collects the generator keys and notes for copying.

To render just a few seeds, supply each as a world profile and unsigned decimal seed. Profiles 0 through 3 use Vesper, Ochre, Lumen and Rime, respectively. To reproduce the first pair, run

```sh
Tools/Tests/world-survey.sh "$HOME/Desktop/Heliopause-pair" 0:1214609885 1:1869699390
```

## Simulation scope

Each seed sets the oxygen fraction. At sea level in calm conditions Vesper has 18.3% oxygen at 94 kPa and Ochre has 9.7% at 67.7 kPa. Exterior pressure follows the flight density model and drops by up to 4% in a storm. Wear the suit outside on all four worlds.

The four planets each have a radius of 1,700 km. All four planets rotate in one configuration about their shared center of mass. Their centers are roughly 23,200 to 34,700 km apart. The layout depends on the four gravity parameters. If a mass changes, recompute the configuration and check the force residual on every body. Surface gravity is about 1.80 m/s² on Vesper, 1.35 on Ochre, 1.57 on Lumen and 1.12 on Rime. All four planets and the star contribute to the ship’s motion. The planets have fixed axes. The location of daylight and eclipses follows the bodies’ positions in simulation time. An unpowered ship can coast, fall back, or escape. Warp uses a powered path with automatic capture. Near the surface the flight model blends atmospheric drag, local gravity and powered maneuvering. Reentry leaves cosmetic wear. In deep space, powered cruise reaches up to 220 km/s. The star is reachable under manual thrust. Above five times the reference solar flux of 1,361 W/m² the hull loses integrity. Touching the photosphere destroys the ship. Warp only targets planets.

On Vesper, start in fair weather and watch the low grass beyond the bow. Reedharts prefer Ribbon Sedge and can also browse Lantern Mat. On Ochre, look for sailbacks on sheltered flats with Amber Cushion or Spear Reed. On Lumen, tidecrowns browse Tidal Rush. Rime’s frostbacks seek Frost Rosette. After a bite, the herd leaves that patch alone for a time. A fed animal can fold down to rest while a lookout stands guard. The viewer’s **Fauna** tab opens the preferred plant for closer inspection.

Watch from a distance to see a family change lookouts. Approach one animal on foot, then back away. A witness alerts nearby relatives. Reedharts tend to bunch together in flight. Sailbacks fan out before rejoining the group. Active thrust and low passes also disturb animals.

The game simulates up to 24 nearby land animals within 250 m. A seed determines family membership and habitat. Walking paths, feeding and alarms are local to the loaded area. Individuals can browse only where actual plants have grown. Distant ground cover represents the landscape without simulating every plant or animal on the planet.

A seed controls each world’s geological provinces, atmospheric depth, cloud fields, rainfall and waves. Clouds, rain and the weather map sample the same moving storm field. Passing cells can open dry gaps in a front. Rain depends on cloud cover overhead. On foot, your local weather can differ from the conditions at the ship. Wind and ship motion set the direction of rain against the hull. Streaks end on the ship by a depth picture taken from upwind and redrawn when the rain turns or the ramp moves. Spray, film and beads come from a sample of the same rain traced on worker threads. Navigation forecasts storm intensity eight seconds ahead along the current ground track.

On approach the game prepares terrain along the projected flight path. Nearby foliage blends between levels of detail. As you climb, distant crowns give way to the canopy color on the regional terrain. On foot, the 7 × 7 grid of local terrain tiles, nearby water and vegetation follow the observer. Up to four extra collision tiles keep the parked ship supported. Wake foam and spray drift in the water frame. Dry landings kick up sunlit dust that disperses downwind. A protected starting area reserves a landing footprint and a path to the weather station.

Scan over open water for schools of Glassfin, winged Veilrays and surfacing Ridgewhales. Both life scanners share their identities. Up to 48 nearby marine animals follow local currents and avoid shallows.

All four oceans have seeded currents. The hull drifts with the current, wind and waves when afloat. Turn the engines on and use **H** to lift into a position hold. The ocean surface follows the intact hull, windows, side extensions and engine housings. Cosmetic dents and tiny fittings do not change the cutout.

The terrain and plant generator sample the same spherical fields for heath, meadow, woodland and marsh. Elevation, moisture and shelter blend the regions across tile boundaries. Terrain color, tree density and low plant growth change together. A passing storm leaves the underlying biome intact. Keep the C# weights in `BiomeBlend` and the GPU weights in `Geology.hlsl` in sync.

Ochre’s dune provinces hold sand seas. [Tools/Dunes/dunes.cpp](../Tools/Dunes/dunes.cpp) simulates wind-blown sand offline and writes `Dunes.bytes`, which stores linked ridges, single crescents, ripples and avalanche tongues. `Dunes.cs` lays pieces of those fields along the prevailing wind and adds the sandstone. `Dunes.hlsl` mirrors it, so change the two together. The `dunes` look view compares both at about 100,000 points and logs the largest difference. `DuneRelief.cs` maps slope, sunlight and open sky around the observer, and `Sand.hlsl` shades the sand and rock from those maps. A moving observer costs one strip of a spare map a frame, never a whole map. While a sand sea is near it also raises the shadow distance to 220 m and puts the old settings back afterwards. `DuneSkin.cs` draws the nearest 96 m on a 1 m grid that stays within 15 cm of the 4 m contact mesh. Holes and furrows reach that grid as their own metre lattice, and the relief map stands back there. `DuneRocks.cs` holds the boulders, ledges, gravel and sand drifts, which `IslandStream.cs` places on each tile. Their collision mesh is coarser than what the GPU draws. Sandstone on Ochre reaches `OceanWorld.Summit`, 240 m, where every other world stops at 150 m.

Moisture, soil, latitude, elevation and the world seed shape vegetation. Heath, meadow, woodland and marsh grade into each other. Thermal weights blend them into tundra and sun flats through a temperate band. The map shows the largest local weight. Species selection and plant size use the full blend, so they vary continuously across the boundary. Wildlife is sampled once per family from local conditions. Vesper grows trailing tidewillows, rainferns, lantern mats and ribbon sedges. Ochre grows upright crown spires, shield corals, amber cushions and spear reeds. Lumen supports glass mangroves, lens ferns, dew bells and tidal rush. Rime has cairn pines, rimebrush, frost rosettes and quill moss. Each plant species has three habitat varieties with two regional populations each. Trees need grass and supporting soil across the root zone. Vesper rain cups and Ochre amber bells grow alone or in small groups where sheltered rock cracks retain moisture. Neighbors share branching, leaf shape and flexibility. These traits persist across changes in viewing distance and when revisiting a site. Gusts travel with local airflow. Leaves turn first, followed by branches and trunks. Engine wash bends nearby plants. Solid trunks obstruct movement and can fall under sustained landing loads or a hard hull strike. Felled trees stay down for the session and disappear from the surrounding canopy while the area is loaded. More distant forests use approximate coverage. Leaves and grasses have no solid collision.

Distant terrain and transfer views are approximations. The cabin provides a stable walking surface in flight. On shore, local gravity keeps you upright even if the ship rests at an angle. The thrusters respond to lift, braking, translation and rotation commands. Engine audio blends cabin vibration with airborne exhaust as the atmosphere thins.

Ground gives way to a hull that closes at more than 10 m/s with a bow or a wing tip, or 16 m/s flat on its belly. `GroundPlough` resists every patch of skin that moves into fresh soil, with a strength and an inertia for soil, sand, snow and rock in `GroundMatter`, and solves the six rates of the ship together. The ground can only take speed away. Steps are cut by distance, at most 20 cm, so the result does not depend on the frame rate and nothing tunnels at orbital speed. A dive at 150 m/s buries about 60% of Kestrel and 40% of Sounder in soil, and so does an arrival at 90 m/s with the nose a little low. A shallow crash ploughs a furrow, and wherever the hull comes down again it digs in again. Slower contact keeps the rigid response of the landing gear and the keel. Once the ship is still, the broken ground has to carry its weight for half a second without a movement. Loose ground holds less beside a steep face, so a bow stuck in a cliff drops out.

`GroundStroke` is one change to the ground: a round-ended tool drawn along a line, with the depth it cuts and the height of the ground it pushes up beside it. A crash lays furrows and one press that holds the hull. As the ship starts to pull free, a slumped pit takes its place. The same record digs out a hatch and can level or raise ground. All fields add up. The owner of the ground gives each stroke its place in the list, and a save, a guest and a late join put it exactly there. When 24 strokes meet on one 128 m tile, the owner grows an earlier stroke instead of adding one if the ground then agrees within 3 cm on every metre node. The list holds 8,192 strokes per session. `ImpactField` keeps them by world and seed, the terrain, collision, plants, stones, clods, boot prints and wheel tracks follow them, and the shader shows the nearest 16. A hole dug inland stays dry below the level of the sea.

No ground crash kills the pilot while the game is in testing. Set `ProximityFlight.LethalCrashes` to make every ground strike above 35 m/s fatal. Run `HELIOPAUSE_LOOK_VIEWS=crash-log Tools/Tests/Look/render.sh "$PWD" /tmp/heliopause-crashes` for the full table of crashes. `crash-soil-hard-90` takes pictures of the most common one, `crash-soil-nose-150-exit` shows the way out, `crash-cliff` flies into steep faces, `crash-trike` moves the ground under a parked trike and its owner, and `crash-soil-cost` measures processor time. `CrashChecks.cs` lists the other ways to come down.

Collision sweeps and sampled support points approximate the hull. A missing leg changes the resting angle. A rock can dent or puncture the hull and tear a leg off. Only a direct impact on glass can crack a pane. The center, port, starboard and observation panes fail independently. If a collision disables the ship, the cabin stays together and the hatch repair point remains usable.
