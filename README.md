# Heliopause

Start aboard **Kestrel**, a 27 m survey cutter, on a fresh patch of dry ground on Vesper. Fly to Ochre, Lumen or Rime and choose your own landing site. Flying through the top of the atmosphere takes you into space. A vertical climb gets you there even if your trajectory will eventually bring you back down.

## Install and update on Mac

Open **Heliopause Launcher.app** and click **Install** once. The launcher verifies each release and offers **Play** when ready. **What to test** shows the changes for the selected build. Clicking another build number only switches the notes. **Restore** switches the installed game. With automatic updates enabled, reopening the launcher installs a new release when the game is closed. You can play an installed build offline. See [launcher setup](Tools/Launcher/README.md) for the local feed and release commands.

## Fly with friends

One host and up to three guests can fly together. Everyone needs the same build on a trusted private network. Each installation saves a pilot name and ID locally. Sessions use direct TCP on port 47835 with no accounts, authentication, encryption or relay. Keep this port private.

1. Choose **Multiplayer** on the title screen. Enter a pilot name, check **Your address** and choose **Start hosting**. The host binds only that address. Use your LAN or private VPN IPv4 address. The address 127.0.0.1 stays on one machine.
2. Press **F2** to copy the address. Friends choose **Multiplayer**, **Join a session**, enter the host address and click **Join flight**. Each pilot starts in their own ship in a nearby clearing.
3. Press **F2** and **Invite**. The other pilot opens **F2** and chooses **Accept**. Once both ships are parked on dry ground within 250 m, select **Board** on the other pilot’s row. Boarding moves you into their aisle. Your ship stays parked.
4. Walk around or use the hatch with **E** when landed. The owner flies. **F2** and **Return to my ship** brings you home, including during flight. Leaving the party or losing your captain returns you to your own ship. Ending the host session returns everyone to the title.

Flight continues with the roster, inventory and settings open. Give yourself room before using them. The first multiplayer build synchronizes ships, pilots, parties, cabin pressure, the hatch and boarding steps. Each client simulates its own ship. Wildlife, terrain edits, damage geometry and most cabin controls remain local. Remote hulls obstruct walking. Ship-to-ship collisions and persistent shared worlds are still pending.

## First flight

For playtest feedback, read the four-digit **Build** number at the top right of the title screen or beside the FPS counter. If the counter is hidden, press **Esc** to see the number in the pause menu.

Choose **Fair weather** or **Storm front** on the title screen, then click **New session** or press **Enter**. The weather keeps changing after you start. Open **Controls & settings** to review the keys or change steering and audio settings.

1. Aim at the right-hand chair and press **E**. The left seat is for observation. Press **I** to start the engines. Let the turbines spool up. Hold **Left Shift** until the throttle reaches 20%.
2. Hold **Space** to lift off. The lift jets build thrust over the first few seconds. Once clear, press **L** to stow the gear. Keep holding **Space** and increase throttle to climb faster. The gear retracts automatically at 90 m/s. Slow below 70 m/s to deploy it again. Extended legs can still tear away under sustained airflow. Watch for the gear warning as you accelerate.
3. Release **Space** to fly where the nose points. The throttle stays where you set it, even when you leave the chair. At speed, compare your heading with your ground track. Turning the nose or firing the lift jets takes time to bend your flight path. In atmospheric flight, holding **Left Ctrl** reduces throttle to 20%. Release and press again to go below 20% and cut powered lift. Hold **C** to descend under power.
4. Use the mouse or arrow keys to steer. **Q** and **E** roll the ship. **R** levels the nose and wings. **H** brakes and holds position at 20% power. The ship leans into crosswinds and steers its jets to oppose drift. Press **H** again to release, change throttle or use a translation control. You can also start a hover from the ground with **H** at 20% or more.
5. Press **V** for an exterior view. The throttle gauge stays visible outside and appears briefly after throttle changes in the cockpit. Press **F** to stand up. Both front seats return you to the center aisle. **Esc** opens settings and the control list.

## Carry a dispatch

1. From the right seat, press **M** or click **MAP**. Drag to turn the map, scroll to zoom and select a world or its tab. The orbits and body sizes are exaggerated for readability. The simulation keeps running.
2. While parked on dry ground, select another world and choose **Accept and set course**. The ship can hold one sealed dispatch. A Vesper to Ochre run pays 950 credits. You can also set a waypoint without accepting work.
3. Use **Esc** to return to flight. Lift off and follow the warp instructions below. Check the arrival forecast on the map, then use **WX** for local storm motion. The forecast samples the projected entry point, which can be far from where you land.
4. Land on dry ground on the destination world and let the ship settle. Open **M** and choose **Deliver and collect**. Diversions, flybys and water landings keep the dispatch aboard.

The manifest tracks the packet. It occupies no suit slot. Ending the session discards it. Completed fees persist on this installation. Dispatches and credits are local, with no marketplace or trading yet.

## Fly to daylight

1. Once airborne on the night side, read **TO DAY** on Navigation. It gives the bearing and surface distance to sunrise. Turn until **HDG** matches that bearing. If the weather chart is open, click **NAV** first.
2. With the gear stowed, hold **Space** to climb above the atmosphere, at most 75 km. Release **Space**, press **R** to level and bring the throttle to 100% with **Left Shift**. Leave the movement keys released.
3. Flight shows **TRAVERSE** as the ship accelerates toward 20 km/s along the planet’s curve. Check **TO DAY** as you fly. When it changes to **DAYLIGHT**, press **H** to brake over the sunlit side. **EST STOP** shows how much farther you’ll travel over the ground. Allow hundreds of kilometers at full speed.

Navigation reports light at the surface. You can see the star from the cockpit while the ground below is still dark. **ECLIPSE** means the other world is blocking the sun.

## Warp between worlds

1. Climb through the atmosphere. Above **75 km** you are clear of the air on every planet. Hold **Option** or **Alt** and select one of the other three planets on Navigation. Steer until the target clears the horizon.
2. Press **J** for the ship to align and warp. You can also center the planet in the windscreen, click it and confirm. Hold either **Option** or **Alt** key to click an off-center planet, its label or the helm panels.
3. Warp requires a clear path, instruments, ignition, at least 20% throttle and 6% battery reserve. Steering cancels alignment. **J** cancels a pending alignment or wait. During a crossing, **J** or **TURN** reverses course. The light trails follow the transfer direction in both cockpit and exterior views.
4. Warp curves around the destination into a sunlit circular orbit 145 km above the surface. If the destination is in eclipse, wait for daylight in a stable orbit. At 20% throttle you coast. **T** toggles 30× time in a stable coasting orbit. Use the ground track to pick a region. If the planet blocks the route home, the warp control offers a timed wait at 20% throttle when your orbit is safe.

Ochre has an inclined belt of orbiting rocks near 112 km altitude. In manual flight at 1× time, a strike can change your trajectory and damage the hull.

## Reentry and landing

1. Return to real time. Aim the nose straight down and increase to full throttle. The ship carries its orbital velocity into the dive, so expect to travel downrange. You can also hold **C** to thrust toward the ground without pitching over.
2. From 145 km, a full-power nose-down dive takes about **54 seconds to reach 80 m above the surface**. The air glows around the hull at high speed. The glow fades as you slow. Scorch marks remain on the nose and flanks for the session.
3. Check vertical speed and stopping distance on Flight. **TERRAIN** warns of a predicted collision or hard splashdown. **PULL UP** means impact is imminent. Brake early with **H** or climb with **Space**. **R** levels the ship. Deploy the gear with **L** over land and use small translation inputs to position the ship.
4. With the throttle at 20%, hold **C** to lower the ship. Below 80 m of clearance, check drift on Navigation. Over land, look for a gentle slope and **4 OF 4** dry pads. Minimize sideways drift and keep descent below 3 m/s on land or 7 m/s on water. Allow about 20 extra seconds for a careful final descent from a low hover. The pilot controls touchdown. A dive without braking can disable the drive and rupture the pressure hull.
5. The outer cover opens before the two stair flights unfold. Allow about three seconds. Press **B** inside the ship to stow or redeploy them with the hatch closed. When the display warns of a drop, check the distance before stepping off. Jump toward the low end to climb back up a gap of up to 1.65 m. A solid obstruction across the ramp path may require repositioning the ship. The hatch stays locked in flight and afloat. A hard splashdown can submerge the cabin before buoyancy brings it back up.

## Read the helm

- **Flight** shows local horizon, pitch, bank, speed, altitude and vertical speed. Each pitch mark spans 5°. The gold wings meet the horizon in level flight.
- **Navigation** keeps the ship pointing up on the map as the terrain turns beneath it. It shows terrain relative to your deck. Orange ground rises above it. A gold ring marks the landing site. The cyan track projects eight seconds ahead. A red track warns of a terrain or water strike. Use **WX** to inspect surface wind and storm intensity and **NAV** to return. In space, compare **HDG** (where the nose points) with **TRACK** (where you’re moving over the ground). Above 500 km the star’s bearing, distance to its surface and incident solar flux replace the ground readings.
- Hold **Option** or **Alt** and click **WORLD** at the top of Navigation. Compare the air pressure, oxygen partial pressure and gravity at the ship with the sea-level reference for the ground below. The oxygen percentage describes the planet’s atmosphere even when the ship is in vacuum. The survey also reports terrain or ocean depth, wind, storm intensity and sunlight. Click **NAV** or **WX** to return.
- Press **Tab** at the helm for one life sweep. Hold **Option** or **Alt** and double-click Navigation to enlarge it. Use **Back** or **Esc** to return. On Ochre, **WX** tracks moving storm eyes and funnels. Strong winds can overturn the ship and acid rain damages exposed surfaces.
- Click **LIFE** to start a sweep. The detector checks for animals within 200 m every 2.4 seconds. Terrain and tree trunks can block a return. It identifies species within 64 m. Click a contact or **NEXT** to track one animal. The white ring marks its last fix. The arrow shows its direction of travel, which can differ from where the animal faces. The activity line shows what the animal was doing at the last sweep. A feeding report names the plant within reach of its muzzle. Read bearing relative to the bow and facing relative to true north. Use **FULL** to see all 200 m, then **AUTO** to follow the selected contact.
- The scanner draws 280 W while operating. Returning to the previous page keeps it running. Click **SCAN ON** to turn it off. An empty sweep only tells you what the detector can see.
- **Habitat** shows remaining power, temperature in Fahrenheit, pressure and circuit states. Hold **Option** or **Alt** and click a circuit. **LANDING** controls the forward beams and ground floods. **PORCH** controls the hatch and step lights. **EXT** also toggles Porch. The instrument switch is on the helm.

## Inside and on shore

Aim at a fixture, chair, door or drawer until its prompt appears. Click or press **E**. An open hatch can be closed by aiming through its opening. Step clear of the threshold. Crossing the steps and moving clear closes it automatically. If the ramp is stowed, **E** deploys it first. Outside, aim at the closed cover from clear of the stair path. In a crosswind, rain can blow through a partly open door and leave wet patches on the deck.

The shower has a temperature dial and a separate flow valve. The lid and flush work independently. Shower heat and pumps draw power. The lockers and drawers are empty.

Aim at the mattress and press **E** to lie down. Use **E**, **F**, **Space** or a movement key to get up. To look out the window from the mattress, jump toward it from the aisle. Hold either **Ctrl** to crouch. The suit stays low if there is too little headroom to stand. Aim at either center cushion beside the lounge table to sit. Press **E** or **F** to stand.

On foot, press **Tab** to open the pack. Drag items between storage and the eight numbered quick slots. Storage has three rows of eight slots. Use **1** through **8** to use the contents of a slot. By default, press **1** to transfer oxygen from a three-minute cartridge. The cartridge retains any surplus. On foot, use **2** to equip the 6× monocular and hold right click to look through it. **3** equips the handheld life detector. It scans automatically within 64 m and follows your view. Face a return to read its species and activity. Hold right click and aim at a tree, a smaller plant or an animal to identify it. Try the fern between the lounge and the bridge. You can identify its leaves even during warp. Press the same number to stow a tool. A hard strike with the hull or an extended leg can kill an animal and remove its signal from both scanners.

Use **WX** at the helm to find a gap in the storm. Inspect surface conditions, visibility and corrosive rain on the instruments. A passing downburst can hide the ground. A sealed cabin protects the pilot while the hull still takes the wind load. On shore, grass bends under your boots. Each step on the cabin floor, ramp, gravel or grass plays one of four recordings for the surface under the planted foot. Rain fades your tracks faster and waves wash them away.

If the ship lands upside down, press **F** to leave the helm and walk along the ceiling to the hatch. The steps fold clear. Press **E** to open the hatch. To climb back inside, face the outer ledge and press **Space**. Open the hatch from the ledge.

Hold **O** to inspect the local ship. Internal structure shows through the pressure shell and damaged areas light up. Release to restore your camera. Broken lamps stay off until repaired. Aim at the hatch and press **F** to service the vessel.

## Engineering

Walk aft past the hatch. The engineering door starts closed. Aim at the door or its frame and press **E** from either side. The panels retract into the bulkhead and reopen if you step into the closing doorway. The workshop display shows delivered thrust, turbine speed, battery charge, total power draw, hull integrity, thermal load and seal condition.

Aim at the drive isolator and press **E** to cut propulsion and zero the throttle. Cabin power and diagnostics stay on. **Isolating the drive also cuts powered lift and hold.** The lever locks during a warp crossing. Press **E** at the lever again to reset it, then return to the helm and press **I** to restart.

## Controls

| Input | On foot | At the helm |
| --- | --- | --- |
| Mouse | Look | Steer in powered flight or orbit the exterior camera |
| Left click | Use the aimed object | Select a centered planet or operate a panel |
| Either Option or Alt | | Hold to use the pointer |
| Hold right click | Inspect | Look around and inspect |
| W A S D | Walk, either Shift to move faster | Override forward thrust, reverse or strafe |
| Space | Jump, climb onto the berth or climb back aboard | Climb |
| Either Ctrl | Hold to crouch | Left Ctrl reduces throttle |
| B | Toggle steps from inside | Toggle steps on land |
| C | | Descend |
| E | Use, sit, lie down or get up | Roll right. Q rolls left |
| F | Repair at the hatch or stand up | Leave the chair |
| I | | Ignition or cutoff |
| Left Shift / Left Ctrl | | Increase or decrease throttle |
| H | | Lift off or toggle braking and hold |
| Arrow keys | | Fine yaw and pitch |
| L | | Stow or deploy gear when clear of the surface |
| R | | Level pitch and bank |
| J | | Align and warp, cancel alignment or reverse course |
| T | | Toggle 30× orbital time |
| V | Exterior view from inside the ship | Toggle exterior view and keep flying |
| P | Show or hide FPS | Show or hide FPS |
| Tab | Inventory | Life scan |
| M | | Open or close the system map and courier manifest |
| Hold O | Inspect damage | Inspect damage |
| Esc | Pause, settings and controls | Pause, settings and controls |

Enable **Ctrl descends, Z reduces throttle** to descend with **Left Ctrl** or **C** and lower throttle with **Z**. **Switches and warnings** controls the spoken terrain alerts. Settings save locally when you start or resume a flight. The frame rate appears by default and updates every half second.

## Power and survival

The 2,400 kWh pack supplies 4,800 kW at full main thrust before maneuvering and service loads. Cabin lamps draw 2 W each. The Landing circuit draws 560 W, Porch draws 40 W and engineering diagnostics draw 16 W. Interplanetary warp adds 6,400 kW. At zero charge the drives, instruments, lights and ventilation shut down. There is no recharge or saved flight progress yet.

Sustained throttle above 55% while parked can launch the ship. A dent alone leaves the pressure liner intact. A hard strike can tear the metal, breach a window or rupture the hatch gasket. Flight and Habitat identify the strongest leak. Follow the hiss while the pressure equalizes. Structural failure can also disable propulsion while the cabin stays sealed. Aim at the hatch and press **F** to repair damage including lost landing legs. The gear mounts tolerate 60 kPa of dynamic pressure at full extension. Damage accumulates above that load. Speed alone cannot tear off the gear in vacuum. A hard splashdown stresses the frame without cutting an opening.

The suit supplies **10 minutes** of oxygen outside, with the hatch open or when cabin air runs low. Cabin pressure and breathable oxygen are separate. A breach mixes outside gas into the cabin even after the pressure equalizes, leaving the suit reserve intact. The lower-left display shows remaining suit time and the reason you switched to it. Seal the hatch, repair any breach and turn on ventilation. Listen for the compressor and then the valve as the cabin becomes breathable. At 80% of normal cabin oxygen, the suit starts refilling automatically. A full refill takes **60 seconds**. Press **Enter** to restart if you exhaust the suit while relying on it or lose the ship to the star.

## Simulation scope

Each seed sets the oxygen fraction. At sea level in calm conditions Vesper has 18.3% oxygen at 94 kPa and Ochre has 9.7% at 67.7 kPa. Exterior pressure follows the flight density model and drops by up to 4% in a storm. Wear the suit outside on all four worlds.

The four planets each have a radius of 1,700 km. Vesper and Ochre orbit a shared center of mass about 24,890 km apart. Lumen and Rime form a second pair about 20,500 km apart. Surface gravity is about 1.80 m/s² on Vesper, 1.35 on Ochre, 1.57 on Lumen and 1.12 on Rime. Both pairs and the star contribute to the ship’s motion. The planets have fixed axes. The location of daylight and eclipses follows the bodies’ positions in simulation time. An unpowered ship can coast, fall back, or escape. Warp uses a powered path with automatic capture. Near the surface the flight model blends atmospheric drag, local gravity and powered maneuvering. Reentry leaves cosmetic wear. In deep space, powered cruise reaches up to 220 km/s. The star is reachable under manual thrust. Above five times the reference solar flux of 1,361 W/m² the hull loses integrity. Touching the photosphere destroys the ship. Warp only targets planets.

On Vesper, start in fair weather and watch the low grass beyond the bow. Reedharts prefer Ribbon Sedge and can also browse Lantern Mat. On Ochre, look for sailbacks on sheltered flats with Amber Cushion or Spear Reed. On Lumen, tidecrowns browse Tidal Rush. Rime’s frostbacks seek Frost Rosette. After a bite, the herd leaves that patch alone for a time. A fed animal can fold down to rest while a lookout stands guard. The viewer’s **Fauna** tab opens the preferred plant for closer inspection.

Watch from a distance to see a family change lookouts. Approach one animal on foot, then back away. A witness alerts nearby relatives. Reedharts tend to bunch together in flight. Sailbacks fan out before rejoining the group. Active thrust and low passes also disturb animals.

The game simulates up to 24 nearby land animals within 250 m. A seed determines family membership and habitat. Walking paths, feeding and alarms are local to the loaded area. Individuals can browse only where actual plants have grown. Distant ground cover represents the landscape without simulating every plant or animal on the planet.

A seed controls each world’s geological provinces, atmospheric depth, cloud fields, rainfall and waves. Clouds, rain and the weather map sample the same moving storm field. Passing cells can open dry gaps in a front. Rain depends on cloud cover overhead. On foot, your local weather can differ from the conditions at the ship. Wind and ship motion set the direction of rain against the hull. Navigation forecasts storm intensity eight seconds ahead along the current ground track.

On approach the game prepares terrain along the projected flight path. Nearby foliage blends between levels of detail. As you climb, distant crowns give way to the canopy color on the regional terrain. On foot, the 7 × 7 grid of local terrain tiles, nearby water and vegetation follow the observer. Up to four extra collision tiles keep the parked ship supported. Wake foam and spray drift in the water frame. Dry landings kick up sunlit dust that disperses downwind. A protected starting area reserves a landing footprint and a path to the weather station.

Scan over open water for schools of Glassfin, winged Veilrays and surfacing Ridgewhales. Both life scanners share their identities. Up to 48 nearby marine animals follow local currents and avoid shallows.

All four oceans have seeded currents. The hull drifts with the current, wind and waves when afloat. Turn the engines on, set 20% power and use **H** to lift into a position hold. The ocean surface follows the intact hull, windows, side extensions and engine housings. Cosmetic dents and tiny fittings do not change the cutout.

Moisture, soil and the world seed shape vegetation. Vesper grows trailing tidewillows, rainferns, lantern mats and ribbon sedges. Ochre grows upright crown spires, shield corals, amber cushions and spear reeds. Lumen supports glass mangroves, lens ferns, dew bells and tidal rush. Rime has cairn pines, rimebrush, frost rosettes and quill moss. Each plant species has three habitat varieties with two regional populations each. Trees need grass and supporting soil across the root zone. Vesper rain cups and Ochre amber bells grow alone or in small groups where sheltered rock cracks retain moisture. Neighbors share branching, leaf shape and flexibility. These traits persist across changes in viewing distance and when revisiting a site. Gusts travel with local airflow. Leaves turn first, followed by branches and trunks. Engine wash bends nearby plants. Solid trunks obstruct movement and can fall under sustained landing loads or a hard hull strike. Felled trees stay down for the session and disappear from the surrounding canopy while the area is loaded. More distant forests use approximate coverage. Leaves and grasses have no solid collision.

Distant terrain and transfer views are approximations. The cabin provides a stable walking surface in flight. On shore, local gravity keeps you upright even if the ship rests at an angle. The thrusters respond to lift, braking, translation and rotation commands. Engine audio blends cabin vibration with airborne exhaust as the atmosphere thins.

A heavy ground strike displaces the surface along the contact path. Glancing hits can leave a furrow leading to a crater with a raised rim. Terrain, foot and gear contacts, and disturbed vegetation follow the cut. The session keeps all cuts by world and seed, including after a warp. The material shows fine scouring on up to 16 nearby cuts. Starting a new game clears the damage. Water and normal touchdowns leave no crater.

Collision sweeps and sampled support points approximate the hull. A missing leg changes the resting angle. A rock can dent or puncture the hull and tear a leg off. Only a direct impact on glass can crack a pane. The center, port, starboard and observation panes fail independently. If a collision disables the ship, the cabin stays together and the hatch repair point remains usable.

## Build and verify

The title and game use the same landing site. Copy the unsigned number from the `Vesper landing seed` log entry into the `HELIOPAUSE_SITE_SEED` environment variable to replay a landing. Batch checks default to seed 1.

Use Unity 6000.7.1f1 and open `Assets/Scenes/Heliopause.unity`. Kestrel loads at play time from its [packaged Blender export](Tools/Blender/Kestrel/Game/README.md). Edit Mode retains the Surveyor scene and its system bindings. The shore is generated when the scene loads. Blender 5.3 is needed only for geometry changes. Generator usage is in `Tools/Blender`. **Heliopause > Rebuild landing scene** regenerates the scene and materials from source. Save any hand edits separately before rebuilding. **Heliopause > Validate vessel** runs the edit-mode checks on the landing scene.

From the repository root with the editor running and the Unity CLI enabled, run

```sh
unity recompile --strict
unity cmd script eval 'Heliopause.FlightChecks.Validate(); return "OK";'
unity cmd build run --target StandaloneOSX --output-path "$PWD/Build/Heliopause.app" --confirm true
unity cmd build status
```

Use [the two-player check](Tools/Tests/Crew/README.md) to exercise the LAN flow on one Mac. Automated batch runs mute the final audio output without changing saved volume.

Run `Tools/Tests/flight-tests.sh` for both airframes in clean temporary copies. Set `HELIOPAUSE_SHIP=Kestrel` for the new airframe checks alone or `HELIOPAUSE_SHIP=Surveyor` for the original flight and world regression suite. The older editor capture scripts use Surveyor unless you explicitly select Kestrel. The checks cover hatch rain, ramp operation, crouching, the berth, drive isolation, audio cues, FPS, storm hold, high-speed traversal and transfers between worlds. Wildlife checks cover live plant contact, lookout rotation, alarm propagation, detours and the LIFE display. The tests also check terrain under the player and parked hull, gear overload, sunlight, vegetation and cloud exposure, and compare rock and water impacts. Set `UNITY_EDITOR` to the Unity executable for a custom install. The runner leaves the log on failure. It does not enter play mode in the open project.

## Live viewer

Open **Heliopause Viewer.app** alongside the game. Check the build number in the upper right of each window before comparing. The viewer renders the meshes locally and keeps its own weather clock. **Copy view details** copies the selection, weather and camera settings for a feedback message. It sends nothing.

- Choose **Flora** and a world, species, variety and population. The up and down arrows change species, left and right change varieties, and **W** switches worlds. For fungi, choose a single cap, pair or triple.
- Choose **Ship** to orbit Kestrel. The study uses the exterior and cabin meshes in a fixed pose. Flight, displays, damage, ocean physics and the planetary sky run in the game.
- Choose **Fauna** and press **W** to rotate through all four land species. Click a motion or cycle with left and right. Compare forward walking with backing up, sidesteps with turns, and lying down with rising. Under **Favorite plant**, open the plant in the Flora viewer. **Tab** cycles through Flora, Ship and Fauna.
- Drag to orbit, scroll to zoom, and Shift-drag to move the subject vertically. **R** resets the camera. **H** hides the interface and **Esc** restores it.
- Wind speed, direction and rain carry between selections. The bearing points downwind in the scene. **Space** pauses the simulation while the camera remains free. Changing a weather slider resumes animation.

Run `Tools/FloraView/build.sh` to create `Build/Heliopause Viewer.app` using a separate Unity cache. The app contains a snapshot of the assets when it was built. To verify all 108 botanical selections, the ship and all four species in 12 poses with their preferred plants, run the executable inside the bundle with `--viewer-check` followed by a new output directory. Keep the Unity log outside that directory.

## Visual and audio checks

The desktop profile uses linear URP Forward+ with real-time lights, probe lighting for the cabin, metered exposure, ACES tone mapping and a live reflection probe. Run `Tools/Tests/Lighting/render.sh "$PWD" /tmp/heliopause-views` with an empty output directory for four fixed 1080p views and raw frame times. Compare two captures with `python3 Tools/Tests/Lighting/compare.py /tmp/comparison Before=/tmp/first After=/tmp/second`. Shared-machine timings reflect other workloads.

The [Flora study](Tools/Tests/Flora/README.md) reproduces the plant families, sibling portraits and matched wind replays. The [storm walk](Tools/Tests/Storm/README.md) captures weather through the Unity listener. The [Heliosphere guide](Tools/Review/README.md) covers publishing the studies and receiving optional feedback.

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

## Art and sound

The ship, suit, pilot, interior and weather station are modeled in Blender. The game generates plants and animals from species-specific geometry, joint and material rules. It also generates terrain, weather, waves, instrument graphics, wet glass and the sky. Rock and interior materials use the texture sources below.

The local mix includes cabin, drive, footstep, pressure leak and impact tracks. ElevenLabs supplied rain, wind, hull patter, thunder, mechanical switch, release, atmospheric transition, broken glazing and water impact sounds. The storm mix follows hatch travel, the listener’s position and damage to the pressure shell. Thunder follows the flash with a delay based on distance. The Sound plugin supplied the 16 surface footfalls, chair, berth, helm panel, hatch, ignition, liftoff, shower, warp, compressor and valve cues and the instrumental pieces *Solitude*, *Periapsis* and *Entry*.

The Sound plugin supplied the new cabin fan, wind, landing gear, hull impacts, scraping and hoof sounds. Each of the four land animals and three marine species has separate feeding, resting, contact, alarm and injury recordings. Game clips are edited from the original recordings, trimmed, leveled and placed in space relative to the listener.

Music starts after five seconds of play and alternates between the two pieces with 35 seconds of quiet between them. New tracks wait until warp ends. Descending through the top of the atmosphere brings in *Entry* for 30 seconds and lowers any music already playing. Adjust music independently in the pause menu. Muting music or master volume preserves your place. All audio is local. No service connection or credentials are needed to run the game.

[Poly Haven CC0 materials](https://polyhaven.com/license) include [Galvanized Sheet Metal](https://polyhaven.com/a/galvanized_sheet_metal), [Rough Linen](https://polyhaven.com/a/rough_linen) and [Plywood](https://polyhaven.com/a/plywood). See [shore texture credits](Assets/Heliopause/Shore/ShoreAssets.md) and the [Liberation Sans license](Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt).
