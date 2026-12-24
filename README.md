# Heliopause

Shelter in a survey ship on Vesper’s basalt coast. The same ship can lift through the storm, enter orbit and cross to Ochre, an iron-rich world with green seas.

## First flight

1. Walk forward and aim at the pilot chair. Press **E** or click when the prompt appears. Hold **Left Option** to operate the panel with the pointer. Release it to steer.
2. Press **I** to start the engines. Hold **Shift** until the throttle reads 20%. Press **H** to rise clear of the ground. The rear drives pivot down independently while the nose jets balance the ship.
3. **20% holds altitude. More throttle drives forward.** Keep the pinnacle ahead in sight. Climb with **Space** before you accelerate. Releasing **W** or leaving the seat keeps the selected throttle. **H** brakes to a powered hold. **Ctrl** lowers the throttle. Dropping below 20% removes powered lift.
4. For guided ascent, press **R** at 20% or more, then raise thrust. At 83%, the ship clears the terrain, stows its gear and pitches over into a 145 km orbit in about 3½ minutes. Guidance returns the lever to 20% to coast. Steering keys disengage ascent guidance.
5. Press **F** to stand, even during flight. Aim at the chair to sit again. **V** toggles the exterior camera from anywhere inside. Press **Esc** for settings and the control list.

## Fly to the other world

In orbit the left screen shows the destination and a diamond. Turn the ship with the mouse or arrows until the diamond is inside the center ring. The yaw and pitch readouts tell you which way to steer. If the planet blocks the route, press **T** for 30× orbital time and press it again when the route clears. Accelerated time also drains the battery faster.

When the screen reads **ALIGNED**, press **J** or click **JUMP**. The drive needs at least 20% throttle and 6% battery reserve. Throttle locks during the crossing. Press **J** again to reverse course. You can leave the chair while the ship is underway.

On arrival, the ship enters orbit. The left display now targets the world you left.

## Choose an entry point

- To choose your own approach, follow the coordinates on Navigation as you orbit. Use **T** to advance time. Turn it off at the desired position and press **C** to enter there. Orbital momentum carries you downrange. The ship brakes as it approaches the low clouds. **H** cancels the descent, and **Space** takes over the climb. Fly to a clear spot and press **O** to land locally.
- For a guided return from orbit, **R** starts the approach to Vesper’s shelf or Ochre’s mesa. **O** from orbit starts the open-water approach. Both use a preset approach corridor.
- For a manual landing, deploy the gear with **L** and reduce vertical speed below 3 m/s. Minimize bank and sideways drift. A fast water landing can submerge the cabin before buoyancy brings it back. The hatch stays locked in flight and afloat.

## Inside and on shore

Aim directly at a fixture, chair, door or drawer until its prompt appears. Click or press **E**. An open hatch can be closed by aiming through its opening. Step clear of the threshold. Crossing the steps and moving clear closes it automatically.

The shower has a temperature dial and a separate flow valve. The lid and flush work independently. Shower heat and pumps draw power. The lockers and drawers are empty.

On Vesper, follow the blinking beacon. Aim at the recorder and use **E**. Return to the cabin, aim at the chart table and sit. Look down at the table and press **F** to analyze the recording. Use **E** to stand.

## Controls

| Input | On foot | At the helm |
| --- | --- | --- |
| Mouse | Look | Steer in powered manual flight, orbit the camera in exterior view |
| Left click | Use the aimed object | Operate a key, drag the throttle or switch a Habitat circuit |
| Left Option or Alt | | Hold for the panel pointer |
| Hold right click | Inspect | Look around and inspect |
| W A S D | Walk, hold Shift to run outside | W and S override thrust while held. A and D apply lateral thrust |
| E | Use or sit | Roll right. Q rolls left |
| F | Repair at the hatch or analyze at the chart table | Leave the chair |
| I | | Ignition or cutoff |
| Left Shift / Left Ctrl | | Increase or decrease throttle continuously |
| H | | Lift off, cancel guidance or brake. Stop a burn in orbit |
| Space / C | | Climb or descend. C also begins local reentry |
| Arrow keys | | Fine yaw and pitch |
| L | | Stow or deploy gear when clear of the surface |
| R | | Ascend to orbit or start the guided approach to land |
| O | | Land below the ship, or approach open sea from orbit |
| J | | Engage interplanetary warp or reverse course |
| T | | Toggle 30× orbital time |
| V | Exterior view from inside the ship | Toggle exterior view and keep flying |
| Esc or Tab | Pause, settings and controls | Pause, settings and controls |

Look sensitivity, steering response, mouse steering, inverted pitch and four audio levels save locally when you resume.

## Power and survival

The Habitat screen shows remaining charge, current load and estimated time left. The 2,400 kWh pack supplies 4,800 kW at full main thrust before maneuvering and service loads. Each light draws 2 W. Interplanetary warp adds 6,400 kW. At zero charge the drives, instruments, lights and ventilation shut down. There is no recharge or saved flight progress yet.

Sustained throttle above 55% while parked can launch the ship. Watch for seal warnings after a rock strike. Aim at the hatch and press **F** to repair the hull. Ventilation then restores pressure. A hard splashdown stresses the frame without cutting an opening. Press **Enter** to restart after a lost hull or depleted oxygen.

## Simulation scope

The ship is the stable walking frame. Both worlds have a radius of 1,700 km. Nearby terrain and collision meshes stream around the vessel. The ocean, weather and distant terrain render against a spherical horizon. Orbital motion uses three-dimensional two-body integration. The worlds have fixed centers. Warp follows a powered route between them with automatic orbital capture. Guided returns start at planned approach coordinates. Manual entry preserves the current latitude, longitude and velocity.

This prototype covers two worlds in one system. Distant terrain and transfer views are approximations. The flight computer limits unsafe orbital burns. Collisions use swept hull sections. Severe solid impacts can open the glazing, rupture the hull, detach hardware and split the ship into physical pieces. The cabin liner and screen graphics are omitted from the debris.

## Build and verify

Use Unity 6000.7.1f1 and open `Assets/Scenes/Heliopause.unity`. All four FBXs and the baked shore are checked in. Blender 5.3 is needed only for geometry changes. Generator usage is in `Tools/Blender`. **Heliopause > Rebuild landing scene** regenerates the scene and materials from source. Save any hand edits separately before rebuilding. **Heliopause > Validate vessel** runs the edit-mode checks on the landing scene.

From the repository root with the editor running and the Unity CLI enabled, run

```sh
unity recompile --strict
unity cmd script eval 'Heliopause.FlightChecks.Validate(); return "OK";'
unity cmd build run --target StandaloneOSX --output-path "$PWD/Build/Heliopause.app" --confirm true
unity cmd build status
```

Run `Tools/Tests/flight-tests.sh` to import a clean temporary copy, exercise aimed use, shower contact, rain collision and helm controls, transfer between both worlds, verify tread contact, render cloud exposure checks and compare rock and water impacts. Set `UNITY_EDITOR` to the Unity executable for a custom install. The runner leaves the log on failure. It does not enter play mode in the open project.

## Art and sound

The ship, suit, pilot and interior are modeled in Blender. The coast, waves, instrument graphics, wet glass and sky projection are procedural. Generated panoramas supply the sky imagery. Generated nonmusical sound effects supply the cabin, drive, weather, footsteps, pressure leak and impact tracks. ElevenLabs supplied the switch, atmospheric transition, broken glazing and water impact effects. All audio is local. No service connection or credentials are needed to run the game.

[Poly Haven CC0 materials](https://polyhaven.com/license) include [Galvanized Sheet Metal](https://polyhaven.com/a/galvanized_sheet_metal), [Rough Linen](https://polyhaven.com/a/rough_linen) and [Plywood](https://polyhaven.com/a/plywood). See [shore texture credits](Assets/Heliopause/Shore/ShoreAssets.md) and the [Liberation Sans license](Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt).
