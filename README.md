# Heliopause

Launch from Vesper’s basalt coast, cross to Ochre and choose your own landing site. Flying through the top of the atmosphere takes you into space. A vertical climb gets you there even if your trajectory will eventually bring you back down.

## First flight

1. Aim at the pilot chair and press **E**. Press **I** to start the engines. Let the turbines spool up. Hold **Left Shift** until the throttle reaches 20%.
2. Hold **Space** to lift off. Once clear, press **L** to stow the gear. Keep holding **Space** and increase throttle to climb faster.
3. Release **Space** to fly where the nose points. The throttle stays where you set it, even when you leave the chair. **Left Ctrl** reduces power. Below 20% you lose powered lift.
4. Use the mouse or arrow keys to steer. **Q** and **E** roll the ship. **R** levels the nose and wings. **H** brakes and holds position under power. Press **H** again to release, or use a translation control.
5. Press **V** for an exterior view. Press **F** to stand up. **Esc** opens settings and the control list.

## Warp between worlds

1. Climb above **75 km on Vesper** or **54 km on Ochre**. The destination marker appears during the climb. Steer until the other planet clears the horizon.
2. Press **J** for the ship to align and warp. You can also center the planet in the windscreen, click it and confirm. Hold **Left Option** or **Left Alt** to click an off-center planet, its label or the helm panels.
3. Warp requires a clear path, instruments, ignition, at least 20% throttle and 6% battery reserve. Steering cancels alignment. **J** cancels a pending alignment or wait. During a crossing, **J** reverses course.
4. Warp delivers you into a circular orbit 145 km above the other world. At 20% throttle you coast. **T** toggles 30× time in a stable coasting orbit. Use the ground track to pick a region. If the planet blocks the route home, the warp control offers a timed wait at 20% throttle when your orbit is safe.

## Reentry and landing

1. Return to real time. Aim the nose straight down and increase to full throttle. The ship carries its orbital velocity into the dive, so expect to travel downrange. You can also hold **C** to thrust toward the ground without pitching over.
2. From 145 km, a full-power nose-down dive takes about **54 seconds to reach 80 m above the surface**. The air glows around the hull at high speed. The glow fades as you slow. Scorch marks remain for the session.
3. Check the flight display for vertical speed and estimated stopping distance. **Brake early with H** and allow room for rising terrain. **R** levels the ship. Check the area for obstacles and deploy the gear with **L** over land. Use small translation inputs to position the ship.
4. With the throttle at 20%, hold **C** to lower the ship. Keep the descent below 3 m/s at contact and minimize sideways drift. Allow about 20 extra seconds for a careful final descent from a low hover. The pilot controls touchdown. A dive without braking can destroy the ship.
5. The steps unfold over 1.5 seconds when the gear supports the hull and the ground is clear. The hatch stays locked in flight, afloat and when the steps cannot deploy safely. A hard splashdown can submerge the cabin before buoyancy brings it back up.

## Read the helm

- **Flight** shows local horizon, pitch, bank, speed, altitude and vertical speed. Each pitch mark spans 5°. The gold wings meet the horizon in level flight.
- **Navigation** shows terrain relative to your deck. Orange ground rises above it. A gold ring locates the recorder or landing site. The cyan track projects eight seconds ahead. A red track warns of a terrain strike. Use **WX** to inspect the storm field and **NAV** to return. In space the display tracks your trajectory and route to the other world.
- **Habitat** shows remaining power, temperature in Fahrenheit, pressure and circuit states. Hold **Left Option** and click individual circuits. The instrument switch is on the helm.

## Inside and on shore

Aim at a fixture, chair, door or drawer until its prompt appears. Click or press **E**. An open hatch can be closed by aiming through its opening. Step clear of the threshold. Crossing the steps and moving clear closes it automatically.

The shower has a temperature dial and a separate flow valve. The lid and flush work independently. Shower heat and pumps draw power. The lockers and drawers are empty.

On Vesper, follow the blinking beacon. Aim at the recorder and use **E**. Return to the cabin, aim at the chart table and sit. Look down at the table and press **F** to analyze the recording. Use **E** to stand.

## Controls

| Input | On foot | At the helm |
| --- | --- | --- |
| Mouse | Look | Steer in powered flight or orbit the exterior camera |
| Left click | Use the aimed object | Select a centered planet or operate a panel |
| Left Option or Alt | | Hold to use the pointer |
| Hold right click | Inspect | Look around and inspect |
| W A S D | Walk, either Shift to move faster | Override forward thrust, reverse or strafe |
| Space | Jump when grounded | Climb |
| C | | Descend |
| E | Use or sit | Roll right. Q rolls left |
| F | Repair at the hatch or analyze at the chart table | Leave the chair |
| I | | Ignition or cutoff |
| Left Shift / Left Ctrl | | Increase or decrease throttle continuously |
| H | | Lift off or toggle braking and hold |
| Arrow keys | | Fine yaw and pitch |
| L | | Stow or deploy gear when clear of the surface |
| R | | Level pitch and bank |
| J | | Align and warp, cancel alignment or reverse course |
| T | | Toggle 30× orbital time |
| V | Exterior view from inside the ship | Toggle exterior view and keep flying |
| Esc or Tab | Pause, settings and controls | Pause, settings and controls |

Look sensitivity, steering response, mouse steering, inverted pitch and four audio levels save locally when you resume.

## Power and survival

The 2,400 kWh pack supplies 4,800 kW at full main thrust before maneuvering and service loads. Each light draws 2 W. Interplanetary warp adds 6,400 kW. At zero charge the drives, instruments, lights and ventilation shut down. There is no recharge or saved flight progress yet.

Sustained throttle above 55% while parked can launch the ship. Watch for seal warnings after a rock strike. Aim at the hatch and press **F** to repair the hull. Ventilation then restores pressure. A hard splashdown stresses the frame without cutting an opening. Press **Enter** to restart after a lost hull or depleted oxygen.

## Simulation scope

The two playable worlds have a radius of 1,700 km and orbit a shared center of mass along circular paths about 24,890 km apart. Surface gravity is about 1.80 m/s² on Vesper and 1.35 m/s² on Ochre. In space both bodies pull on the ship. An unpowered ship can coast, fall back, or escape. Warp uses a powered path with automatic capture. Near the surface the flight model blends atmospheric drag, local gravity and powered maneuvering. Reentry heat is cosmetic.

A seed controls each world’s geological provinces, atmospheric depth, cloud fields, rainfall and waves. Terrain and collision meshes stream around the vessel. A protected starting area reserves a landing footprint and a path to the weather recorder. Distant terrain and transfer views are approximations. The ship provides a stable walking frame. Foot contact triggers steps. Engine audio blends cabin vibration with airborne exhaust as the atmosphere thins.

Collision sweeps and sampled support points approximate the hull. A missing leg changes the resting angle. Severe impacts can open glazing, rupture the hull, detach hardware and break up the ship. Fragments omit the cabin liner and screen graphics.

## Build and verify

Use Unity 6000.7.1f1 and open `Assets/Scenes/Heliopause.unity`. All five FBXs are checked in. The shore is generated when the scene loads. Blender 5.3 is needed only for geometry changes. Generator usage is in `Tools/Blender`. **Heliopause > Rebuild landing scene** regenerates the scene and materials from source. Save any hand edits separately before rebuilding. **Heliopause > Validate vessel** runs the edit-mode checks on the landing scene.

From the repository root with the editor running and the Unity CLI enabled, run

```sh
unity recompile --strict
unity cmd script eval 'Heliopause.FlightChecks.Validate(); return "OK";'
unity cmd build run --target StandaloneOSX --output-path "$PWD/Build/Heliopause.app" --confirm true
unity cmd build status
```

Run `Tools/Tests/flight-tests.sh` to import a clean temporary copy, exercise aimed use, shower contact, rain collision and helm controls, transfer between both worlds, verify tread contact, render cloud exposure checks and compare rock and water impacts. Set `UNITY_EDITOR` to the Unity executable for a custom install. The runner leaves the log on failure. It does not enter play mode in the open project.

## Compare world seeds

From the project root, render a survey into an empty directory with a graphics-enabled Unity editor. The script runs in a separate temporary project and leaves the current scene and playable seeds unchanged.

```sh
Tools/Tests/world-survey.sh "$HOME/Desktop/Heliopause-survey"
```

Open the resulting `index.html`. Each globe, orbit and coast view comes from the same seed. The renderer searches for a sunlit coast, then samples the weather there. Land fractions use 16,384 points distributed over the sphere. The two playable worlds are included alongside ten additional studies. Press **1**, **2** or **3** to change views, use the arrow keys to change worlds and press **S** to star a selection. Notes and stars are stored in the local browser when available. **Review feedback** collects the generator keys and notes for copying.

To render just a few seeds, supply each as a world profile and unsigned decimal seed. Profile 0 uses the Vesper family and 1 uses Ochre. The two default seeds can be reproduced with

```sh
Tools/Tests/world-survey.sh "$HOME/Desktop/Heliopause-pair" 0:1214609885 1:1869699390
```

## Art and sound

The ship, suit, pilot, interior and weather station are modeled in Blender. Terrain, weather, waves, instrument graphics, wet glass and the sky are procedural. Rock and interior materials use the texture sources below. Generated nonmusical sound effects supply the cabin, drive, weather, footsteps, pressure leak and impact tracks. ElevenLabs supplied the switch, atmospheric transition, broken glazing and water impact effects. All audio is local. No service connection or credentials are needed to run the game.

[Poly Haven CC0 materials](https://polyhaven.com/license) include [Galvanized Sheet Metal](https://polyhaven.com/a/galvanized_sheet_metal), [Rough Linen](https://polyhaven.com/a/rough_linen) and [Plywood](https://polyhaven.com/a/plywood). See [shore texture credits](Assets/Heliopause/Shore/ShoreAssets.md) and the [Liberation Sans license](Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt).
