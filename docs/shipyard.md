# Shipyard

[Development](development.md) · [Flying and hauling](flight-guide.md)

Start with a job the pilot can finish. Kestrel carries one case beside its side hatch. On Sounder the pilot walks through engineering, enters the hold, seals the cargo bulkhead and lowers the stern ramp to load three pallet stations. That route determines where the reactor, doors and controls fit.

## Inspect the current ships

Run from the repository root on macOS with Python 3.9+ and Unity 6000.7.1f1. You can review packaged models without Blender.

```sh
python3 Tools/Blender/shipyard.py list
python3 Tools/Blender/shipyard.py verify
```

The [Unity check](../Tools/Tests/Shipyard/verify.py) loads the registered ships in a muted, isolated editor. Compare matching views in `Logs/Shipyard/unity/`. Use `pressure` and `open` for the side hatch. For Sounder, compare `cargo-forward` with `cargo-passage` from engineering, then check `cargo-seal` from the hold.

Use `verify --out Logs/Shipyard/before` to save a baseline. Check `report.json` in the output folder. A failed run can leave earlier images in place.

## Choose a hull

Sketch a side view, deck plan and pilot's view. Mark the cargo route, sightlines, hinge axes, landing pads and exhaust paths. Check clearance throughout door and gear travel.

- **Derivative.** Reuse a compatible deck, helm and boarding rig. [Sounder](../Tools/Blender/Sounder/export.py) preserves Kestrel's outboard drive mounts while [cutting away the stern](../Tools/Blender/Sounder/shipcut.py) aft of Z = −9.30 m. Its `SND1` header lists removed parts by collection path, part name and material name. [Unity](../Assets/Heliopause/Runtime/KestrelModel.cs) matches all three before loading replacements.
- **New hull.** If the route or propulsion layout demands a different structure, export a complete `KST1` model like [Kestrel](../Tools/Blender/Kestrel/Game/export.py).

Each ship has one entry in [ShipType.cs](../Assets/Heliopause/Runtime/ShipType.cs) with its number, name, model, size, dry weight, drag, seats, rooms and doors, walls, contact sections, jet ports, legs, cargo places, the outline of its landing shoes and the weight of its stern ramp. The marks on the ground follow from the last two and the dry weight. Ask that entry for what you need to know. Never ask which ship it is, because the next hull gives the wrong answer. `Hull` is the pilot's own ship and `ObservedHull` the one they stand in. The menu, saves and LAN messages use the number. Never change or reuse one. Saves of a ship numbered above Sounder carry a version that older builds refuse, so they cannot open it as a Kestrel. The title shows any number of ships. Add the new one to `ShipType.Offered` and run `Tools/Title/bake.sh` to make its picture for the menu. Run it again after a change of her shape, paint or lamps. One other class at a time shapes the plants around it.

[Dray](../Tools/Blender/dray/README.md) shares no parts with Kestrel. Its exporter writes a table beside the model, and the entry names it as `Plan`. [ShipPlan](../Assets/Heliopause/Runtime/ShipPlan.cs) reads bodies, colliders, contact boxes, legs, outlets, doors and lamps from it, and [ShipRig](../Assets/Heliopause/Runtime/ShipRig.cs) hangs every part on the body that moves it. A hull of that kind brings these pieces of its own:

- [walls](../Assets/Heliopause/Runtime/DrayWalls.cs) for in or out, linings, seals and dents, and the [skin](../Assets/Heliopause/Runtime/HullSkin.cs) that says which parts are plate and which are frame
- an [undercarriage](../Assets/Heliopause/Runtime/DrayGear.cs), a [stern gate](../Assets/Heliopause/Runtime/DrayRamp.cs) and a [way aboard](../Assets/Heliopause/Runtime/DrayBoarding.cs)
- `Balance`, `Inertia`, `Drive`, `Agility` and `LiftKN` for its weight, and `LoadKg` for the goods it is built for. Lift engines hold up only what they are rated for

A few numbers stand in code as well, because the game needs them before Unity reads files. The [Dray checks](../Tools/Tests/Dray/DrayChecks.cs) compare both. Run them with `HELIOPAUSE_SHIP=Dray bash Tools/Tests/flight-tests.sh`. [HullLevels](../Assets/Heliopause/Runtime/HullLevels.cs) picks its level of detail and the rooms that are drawn. Only another Dray can board it.

The Unity check also writes down what the game believes about each ship and compares it with the [stored records](../Tools/Tests/Sounder). It names the first line that differs. After an intended change, copy the new records over the stored ones.

A bay in the belly becomes a place for freight when the plan has `slings`: the box of the bay (`tray`) and its `eyes`, a pair for each sling across from aft to fore and two pairs at the ends, starboard first. [LoadSlings](../Assets/Heliopause/Runtime/LoadSlings.cs) draws the frames, lines and straps, takes four cases into each sling on the side without the door, and weighs them where they hang. The model shows only the empty bay and the eyes. Keep that side free up to a metre over the ground. The words `slings in` and `slings out` make the touch plate.

## Plan every pressure boundary

Every door between occupied spaces separates two pressure compartments. This applies to new hulls and refits, including small rooms such as the utility room. An open-plan galley shares the cabin air until a door separates it. Drawers and equipment lockers remain furniture.

1. Mark each compartment on the deck plan. Estimate its free volume in cubic metres after subtracting fixed equipment. Mark the two spaces that meet at each closed door. Exterior hatches and loading ramps connect one compartment to the environment.
2. Extend the bulkhead from the deck to the overhead and tie its edges into the hull liner. Reserve room for the gasket, actuator and full travel of the leaves. Check handles, controls, cargo and a standing suit against the swept volume. Fit reachable controls on both faces, including when the leaves are fully retracted. A closing door must reopen for an obstruction.
3. Match the plan in [ShipAir](../Assets/Heliopause/Runtime/ShipAir.cs). Give the ship its own `Air` in ShipType with a `Room` and a positive free volume for every independent space, and use the closed leaf positions for the zones of its plan. Add one `Door` per opening with its own `Control`. Feed actual aperture into `Step` throughout travel. Reuse a layout only when its rooms, volumes and door positions still match.
4. Carry each room's pressure and breathable air through saves, boarding and multiplayer. Use the same boundary for suit supply, leaks, sound and the habitat display. Keep moving door poses and obstruction checks synchronized between the captain and visitors.

On Sounder the side hatch opens into the cabin. Separate doors lead from the cabin to the utility room and engineering. Engineering has a second door into the hold. Opening the stern ramp with that door closed must leave engineering, the cabin and the utility room pressurized.

## Check hull seams

Use Blender 5.3.1 to inspect the packed geometry without opening Unity.

```sh
blender -b -noaudio --factory-startup --python-exit-code 1 -P Tools/Blender/parts/seams.py -- --all
blender -b -noaudio --factory-startup --python-exit-code 1 -P Tools/Blender/parts/seams.py -- Swift
```

The fleet check covers Dray, Kestrel, Swift, Turnstone and every additional ship with a `*Plan.json` in Resources. Sounder is an overlay on Kestrel and Surveyor is procedural. Neither has an independent closed model to inspect. Use `--res DIR` to check another set of packed models.

A failed check exits nonzero. Read the first failing category and inspect the named parts at the reported point. Coordinates are metres across, forward and up from the deck. Use `--look cabin:x,y,z` with Unity coordinates to list visible seams from a particular eye. Repair the drawing and rerun the check. Each intentional opening in [openings.json](../Tools/Blender/parts/openings.json) has a location and a reason.

A complete export checks the most detailed packed hull and its rooms before replacing any files. This covers seams, exposed outer skin, backfaces and detached pieces. Dray also exercises its joints in eleven poses. For a new ship, use [Swift’s exporter](../Tools/Blender/swift/export.py) as the example for `checked_export.staged`. Keep partial `--level` experiments in a scratch `--out` folder outside Unity Assets. Inspect lower detail levels during the flight checks.

## Build the geometry

Open [Kestrel.blend](../Tools/Blender/Kestrel/Kestrel.blend) in Blender 5.3.1. After generator edits, [regenerate and inspect the scene](../Tools/Blender/Kestrel/README.md#reproduce) first. [Game preparation scripts](../Tools/Blender/Kestrel/Game/) fit the deck and moving parts during export.

Work in metres. Blender `(x, y, z)` maps to ship `(-y, z - 2.25, -x)`. In Unity, +X points starboard, +Y up and +Z forward. Give each moving part its own pivot and parent. Keep lamps and glazing separately addressable for damage.

Add a `Hull` to `SHIPS` in [shipyard.py](../Tools/Blender/shipyard.py). Use repository-relative paths for the scene, exporter and optional test. Include imported helpers in `inputs`. Set `donor="Kestrel"` when reading Kestrel's export. Resolve [Resources](../Assets/Heliopause/Models/Resources/) from the exporter's `__file__` to keep `<Ship>.bytes` in the temporary project.

```sh
python3 Tools/Blender/shipyard.py build sounder --unity
python3 Tools/Blender/shipyard.py check
```

`build sounder --unity` processes Kestrel first and tests both ships before replacing changed `.bytes` files. An open editor can import those changes. Builds reuse verified exports until inputs change or you pass `--fresh`.

`check` always rebuilds, compares bytes and leaves packaged assets untouched. If identical inputs produce different exports, try explicit triangles in `Mesh.from_pydata` to stabilize face order.

## Check the working ship

Update the [walking surfaces](../Assets/Heliopause/Runtime/KestrelWalk.cs), [hull contacts](../Assets/Heliopause/Runtime/KestrelHull.cs), [weather boundary](../Assets/Heliopause/Runtime/WeatherShell.cs) and [thruster mounts](../Assets/Heliopause/Runtime/KestrelDrives.cs) wherever the shape changed. The mesh export does not generate these systems. The sea needs no table: [HullVolume.cs](../Assets/Heliopause/Runtime/HullVolume.cs) measures what a ship keeps dry from its triangles when it loads. Export every outer door in its closed place, and let no opening wider than 0.3 m lead into a room.

For each new opening, add a probe in [PressureChecks.cs](../Tools/Tests/Shipyard/PressureChecks.cs) using the closed geometry and a normal across it. Check both sides. Simulate a breach from each occupied side, isolate the adjacent room, then reopen and verify air flows toward the breach. The Unity verification step requires a pressure check for every hull registered in `SHIPS`. Plain `build` and `check` only validate the export. Use `--unity` to check the layout before publishing new geometry.

Run the [flight checks](development.md#freight-and-solo-progress) at a repeatable landing seed. Carry freight through the opening, operate both controls, step into a closing doorway and check the seals in a storm. [Board a friend's ship](../Tools/Tests/Crew/README.md), vent the hold and confirm both pilots see the same pressures from different rooms. Return to your own ship and verify its doors and air reserves.

## Preserve the lesson

Record the failing pose or seed, expected result and test command in the ship's README. Two regression tests from build 0016 show where to capture the lesson.

- A triangle can span a cargo opening even when all three corners lie outside it. [The crop test](../Tools/Tests/Sounder/check_crop.py) verifies the remaining area and face orientation.
- Choosing a ship on the title must not touch the rig that stands ready behind it. [The title test](../Tools/Tests/Title/TitleChecks.cs) checks both directions and verifies that no second hull or collider appears.
