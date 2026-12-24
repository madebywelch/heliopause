# Heliopause

Shelter inside a small survey ship while a squall crosses a basalt shelf. Watch the weather from the chart table, collect the recording on shore, or fly above the cloud layer. This is a single-player, first-person Unity prototype for macOS.

## First watch

1. Follow the center aisle forward. Press **E** near the pilot's chair. Hold **Left Option** to move the cockpit pointer. Click **IGN** and drag the throttle arc to 35%. On other keyboards use Left Alt.
2. Press **H** to lift. **Space** climbs, **C** descends, and releasing the controls holds your velocity near zero against the wind. **V** gives you an exterior view. The rock straight ahead can take out the windscreen. Climb above it before applying forward thrust.
3. For a guided flight, raise thrust and press **R**. At 145 km the ship enters orbit. **R** starts a return to the shelf, **O** selects open water. **H** cancels atmospheric guidance and brakes to hover. Vertical input also returns control to you.
4. For manual landing, level the ship, deploy the skids with **L**, and keep touchdown speed under 3 m/s. Ease off **C** and use short inputs near the ground. High descent rates, bank and sideways drift can damage the ship.
5. Once landed, press **F** to stand. Walk aft. Press **E** by the window to sit and watch the storm. On land, open the starboard hatch, follow the blinking beacon, use **E** to recover the recorder and return to the chart table. Press **F** there to analyze it.

## Controls

| Input | In the cabin | At the helm |
| --- | --- | --- |
| Mouse | Look, or orbit the ship in exterior view | Look, or hold Left Option to free the cockpit pointer |
| Left click | Use a nearby fixture, door, locker or drawer | Operate the highlighted key, drag the throttle or switch a Habitat circuit |
| Hold right click | Inspect | Inspect |
| V | Toggle exterior view while inside | Toggle exterior view and keep flying |
| W A S D | Walk, hold Left Shift to run outside | Translate in atmosphere. W and S apply orbital burns |
| E | Use, sit, stand, open the hatch or collect the recorder | Roll right. Q rolls left |
| F | Repair at the hatch or analyze a recording at the table | Stand when landed, afloat or in orbit |
| I | | Ignition or cutoff |
| Left Shift / Left Ctrl | | Continuously increase / decrease throttle |
| H | | Lift off or disengage guidance to hover |
| Space / C | | Rise / descend. C also begins manual return from orbit |
| Arrow keys | | Yaw and pitch |
| L | | Fold or deploy the skids when clear of the surface |
| R / O | | Guided ascent or shore return / ocean descent from orbit |
| T | | Toggle 30x orbital time. Power drains in simulation time |
| Tab or Esc | Pause, controls, quit | Pause, controls, quit |

## Power and survival

The Habitat screen shows remaining charge, live load and time left at that load. The estimate uses simulation time and turns red below five minutes. Watch it change as you move the throttle, even while parked. The 2,400 kWh pack supplies 4,800 kW at full main thrust before maneuvering and service loads. Each active light draws 2 W. At zero charge the drives, lights, instruments and ventilation shut down. There is no recharge or saved progress yet.

Powered lift requires 20% throttle. Sustained throttle above 55% on the ground can cause an unintended launch. Cutting power while airborne removes lift. The hatch stays locked over water and in flight. If a seal fails, protect the remaining oxygen and get to the hatch for repairs. Restoring a seal gives the ventilation pump time to rebuild pressure. Enter restarts after a lost hull or depleted oxygen.

## Simulation scope

The cabin is the reference frame. The landscape, sky, weather and sea respond to ship motion. A velocity controller assists atmospheric flight. The shelf and open water are the two landing environments. The far landscape is rendered scenery. Insertion and return use a local atmospheric model joined to a two-body orbital model. Collision sweeps, component failures, mesh deformation and cabin pressure approximate the consequences of impacts. The drawers hold visible supplies with no inventory system.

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

The ship, suit, pilot and interior are modeled in Blender. The coast, waves, instrument graphics, wet glass and sky projection are procedural. Generated panoramas supply the sky imagery. Generated nonmusical sound effects supply the cabin, drive, weather, footsteps, pressure leak and impact tracks.

[Poly Haven CC0 materials](https://polyhaven.com/license) include [Galvanized Sheet Metal](https://polyhaven.com/a/galvanized_sheet_metal), [Rough Linen](https://polyhaven.com/a/rough_linen) and [Plywood](https://polyhaven.com/a/plywood). See [shore texture credits](Assets/Heliopause/Shore/ShoreAssets.md) and the [Liberation Sans license](Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt).
