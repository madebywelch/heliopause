# Heliopause

Shelter inside a small survey ship while a squall crosses a basalt shelf. Watch the weather from the chart table, collect the recording on shore, or fly above the cloud layer. This is a single-player, first-person Unity prototype for macOS.

## First watch

1. Follow the center aisle forward. Press **E** near the pilot's chair. Hold **Left Option** to move the cockpit pointer. Click **IGN** and drag the throttle arc to 35%. On other keyboards use Left Alt.
2. Press **H** to lift. The drive cradle angles down and the forward jets fire. **Space** climbs, **C** descends. Use the mouse to steer in flight. Hold right click to look around. Press **V** for an exterior view. Climb above the pinnacle ahead before flying forward.
3. For a guided flight, set thrust above 20% and press **R**. The ship climbs clear of the shelf, retracts its gear, pitches over and accelerates downrange into a 145 km orbit. At 83% thrust this takes about 3½ minutes. In orbit, **R** selects a guided return to the shelf and **O** selects open water.
4. If you get stuck climbing, press **H** to cancel guidance and brake. Leave the drives on above 20%. Press **O** in the atmosphere to start a local approach or use **C** to descend manually. **L** deploys the skids. Keep touchdown speed below 3 m/s and minimize bank and sideways drift. A hard water entry can submerge the cabin before buoyancy brings it back.
5. Press **F** to leave the helm at any time, including during guided flight. The hatch stays locked in flight and afloat. Once landed on the shelf, walk aft. Press **E** by the window to sit and watch the storm. On land, open the starboard hatch, follow the blinking beacon, use **E** to recover the recorder and return to the chart table. Press **F** there to analyze it.

## Adjusting the controls

Open **Esc** or **Tab**. The key guide stays visible alongside look sensitivity, steering response, mouse steering, inverted pitch, master volume, engines, weather and switch feedback. Resuming saves settings locally. **Reset settings** restores defaults. The default look speed is 2.8 times the previous version.

## Controls

| Input | In the cabin | At the helm |
| --- | --- | --- |
| Mouse | Look, or orbit the ship in exterior view | Steer in powered manual flight, look when parked. Hold Left Option to work the panels |
| Left click | Use a nearby fixture, door, locker or drawer | Operate the highlighted key, drag the throttle or switch a Habitat circuit |
| Hold right click | Inspect | Free look and inspect |
| V | Toggle exterior view while inside | Toggle exterior view and keep flying |
| W A S D | Walk, hold Left Shift to run outside | Translate in atmosphere. W and S apply orbital burns |
| E | Use, sit, stand, open the hatch or collect the recorder | Roll right. Q rolls left |
| F | Repair at the hatch or analyze a recording at the table | Leave the helm, including during flight |
| I | | Ignition or cutoff |
| Left Shift / Left Ctrl | | Continuously increase / decrease throttle |
| H | | Lift off or disengage guidance to hover |
| Space / C | | Rise / descend. C also begins manual return from orbit |
| Arrow keys | | Yaw and pitch |
| L | | Fold or deploy the skids when clear of the surface |
| R / O | | Guided ascent or shore return / local landing or ocean descent from orbit |
| T | | Toggle 30x orbital time. Power drains in simulation time |
| Tab or Esc | Pause, settings, controls, quit | Pause, settings, controls, quit |

## Power and survival

The Habitat screen shows remaining charge, live load and time left at that load. The estimate uses simulation time and turns red below five minutes. Watch it change as you move the throttle, even while parked. The 2,400 kWh pack supplies 4,800 kW at full main thrust before maneuvering and service loads. Each active light draws 2 W. At zero charge the drives, lights, instruments and ventilation shut down. There is no recharge or saved progress yet.

Powered lift requires 20% throttle. Sustained throttle above 55% on the ground can cause an unintended launch. Cutting power while airborne removes lift. The hatch stays locked over water and in flight. If a seal fails, protect the remaining oxygen and get to the hatch for repairs. Restoring a seal gives the ventilation pump time to rebuild pressure. Enter restarts after a lost hull or depleted oxygen.

The wet room has a separate shower valve and temperature mixer, a hinged toilet lid and a flush button. The water heater and pumps draw from the same pack as the drives. Aim at each fixture and click or use **E**.

## Simulation scope

The cabin is the reference frame. The landscape, sky, weather and sea respond to ship motion. A velocity controller assists atmospheric flight. The current world has a 1,700 km radius. The sea, atmosphere and distant terrain are rendered from a spherical reference frame. A moving grid streams nearby volcanic islands with collision meshes. The authored shore and open ocean remain the two flight computer destinations. The gallery includes staged Unity camera views of these systems.

Guidance joins a powered atmospheric trajectory to a two-body orbit. Selecting a guided return starts a preplanned approach up-range of the target. Manual entry begins at the current orbital angle. Distant scenery is an approximation. No interplanetary transfer or heliosphere is simulated. Compound swept hull volumes approximate contacts during translation and rotation. Severe hits can tear the hull, break glazing, shear appendages and split the ship into physical sections. The cockpit display graphics and continuous cabin liner are omitted from terminal debris. The drawers hold visible supplies with no inventory system.

## Build and verify

Use Unity 6000.7.1f1 and open `Assets/Scenes/Heliopause.unity`. All four FBXs and the baked shore are checked in. Blender 5.3 is needed only for geometry changes. Generator usage is in `Tools/Blender`. **Heliopause > Rebuild landing scene** regenerates the scene and materials from source. Save any hand edits separately before rebuilding. **Heliopause > Validate vessel** runs the edit-mode checks on the landing scene.

From the repository root with the editor running and the Unity CLI enabled, run

```sh
unity recompile --strict
unity cmd script eval 'Heliopause.FlightChecks.Validate(); return "OK";'
unity cmd build run --target StandaloneOSX --output-path "$PWD/Build/Heliopause.app" --confirm true
unity cmd build status
```

Run `Tools/Tests/flight-tests.sh` to import a clean temporary copy, simulate input, operate the helm, fly both landing routes and strike the basalt outcrop. Set `UNITY_EDITOR` to the Unity executable for a custom install. The runner leaves the log on failure. It does not enter play mode in the open project.

## Art and sound

The ship, suit, pilot and interior are modeled in Blender. The coast, waves, instrument graphics, wet glass and sky projection are procedural. Generated panoramas supply the sky imagery. Generated nonmusical sound effects supply the cabin, drive, weather, footsteps, pressure leak and impact tracks. ElevenLabs supplied the switch, atmospheric transition, broken glazing and water impact effects. All audio is local. No service connection or credentials are needed to run the game.

[Poly Haven CC0 materials](https://polyhaven.com/license) include [Galvanized Sheet Metal](https://polyhaven.com/a/galvanized_sheet_metal), [Rough Linen](https://polyhaven.com/a/rough_linen) and [Plywood](https://polyhaven.com/a/plywood). See [shore texture credits](Assets/Heliopause/Shore/ShoreAssets.md) and the [Liberation Sans license](Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt).
