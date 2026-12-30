# Dray

The open frame hauler, ship number 3. Dray is a working name: `structure.py` and `machinery.py` paint it, `table.py` writes it once. Change it there and export again. These scripts draw the outside and the rooms. Nothing is modelled by hand, so there is no blend file to keep in step.

## Reproduce

From the repository root, in Blender 5.3.1:

```sh
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/dray/export.py
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/dray/check.py
```

The export writes the files below to `Assets/Heliopause/Models/Resources`. Add `-- --check` to compare without writing, `-- --quick` to skip the baked shelter while drawing, `-- --rooms` to leave the outside files alone.

| File | Holds |
|---|---|
| `Dray.bytes`, `DrayNear.bytes`, `DrayFar.bytes`, `DrayVeryFar.bytes` | KST1 geometry, one file for each level of detail |
| `DrayInside.bytes`, `DrayInsideNear.bytes`, `DrayInsideFar.bytes` | KST1 geometry of the four rooms: for whoever stands in them, for the next room or an open door, and for a look through the glass |
| `DrayWear.bytes`, `DrayNearWear.bytes`, `DrayInsideWear.bytes`, `DrayInsideNearWear.bytes` | DRW1: four bytes a vertex in KST1 order. Rubbed bare, heated, stained, sheltered. A stain up to 115 is a streak that hangs from a joint, more is wet oil |
| `DrayPlan.json` | Every fact the game needs, in the game frame |

## Where things are

- `plan.py` has every size. Change a number there first. The shell, the check and the table all read it.
- `structure.py` spine, fore frame, arms, winches, keel, bumper. `hull.py` hold skin, crew door, stair, ramp, cab. `machinery.py` legs, engines, lift units, clamps, jets. `systems.py` bottles, reactor, radiators, pipes, tray, walk. `hullwork.py` has what they share: rolled sections, stiffeners, bolted covers, the bent straps, cast nodes and roof gutter of the cab, pressed fields and the rims of the engine rings.
- `kit.py` turns solids into triangles. `hardware.py` has latches, rams, lamps and saddles. `finish.py` names the finishes so that `HullFinish.cs` classifies them as it stands.
- `inside.py` puts the rooms together: `hold.py`, `lock.py`, `cell.py` (stairs head, worktop, bunk, table, washroom) and `cockpit.py`. `cabinwork.py` has the framed panels, posts and nosings they share. `fitout.py` is their joinery: cupboards, drawers, lamps and screens, all drawn in the frame of the wall they stand against. `check_inside.py` is their part of the check.
- `check_parts.py` looks at every level for parts that hang in the air and for two finishes in one plane. It runs alone in two minutes: `-P Tools/Blender/dray/check_parts.py`.
- `../parts/seams.py` asks of any ship whether she is closed and whether everything that carries touches what it carries: `-P Tools/Blender/parts/seams.py -- Dray`, three minutes. It names every slot through which one looks from outside into a room or a hollow, or from a room behind a lining, with place, width and the parts beside it, then every plate of the outer hull that shows in a room, every face seen from its back, every piece that does not touch its own body and every spring, ram and rod that leaves a pin in one of eleven poses. `--open` does it with the inner doors open, `--look name:x,y,z` lists what an eye at a place in the game sees. Openings that are meant stand in `../parts/openings.json`, each with its reason.
- `slip.py` draws her while she is being built, in five states, and writes `DraySlip*.bytes`, one file for each distance. It runs every drawing step above and asks of each solid from which state to which it stands (`when`), so a changed hull changes the building too: export it again after `export.py`. It adds only what the finished ship hides: floor frames, ribs, the cage of cell and cab, plain decks and the timber under the keel. `DraySlip.cs` shows a state, the view is `slip-dray`.
- `pose.py` turns a flight state into one matrix for each moving part. The game does the same sums from the table.
- `table.py` writes the table. `kst.py` reads and writes the two binary formats.

## Frames

Drawing: X starboard, Y ahead, Z up, ground at Z = 0. Game: X starboard, Y up from the hold floor, Z ahead, ground at Y = -1.25. The change is a mirror, so triangles turn over and hinge axes change sign. `check.py` proves both.

## Rules the shape follows

- Nothing is painted with words or numbers, and nothing is drawn that a player cannot use. The rules for every ship are in internal/knowledge/SHIP-RULES.md. Only live screens carry text.
- No control is in the model except what a hand holds to fly or to lift. The game mounts plates of dark glass: beside doors and ramps where `openings` says, in the rooms where `touchPlates` says (`touchpad` in `fitout.py`, the words are those of `TouchBoard.cs`). The wall behind stays flat.
- One function has one plate, and none that a screen at the helm has already.
- Nothing on a nacelle's cap comes nearer to the pods than its plates do: an aft pod passes it with 13 cm on its way down, so the straps end at 78 percent of the slope.
- Pods hang by four pins and touch nothing else. A claw swings along the ship, because there are only 12 cm between a pod and the door track.
- No pipe crosses a gimbal. The chamber turns in a ball and is fed through its centre.
- The crew door slides, it does not swing: the stair, the fore pod and the lift nozzle leave no room for a leaf.
- The ramp is pushed by cranks outside the hull, so its opening stays clear. Its hinge pins lie under the plates, so the open leaves lock under load.
- The service walk runs above the hold and is scenery. The game allows one floor height at any point.
- The push of the main engines goes from the ball through ring frames and hoops into bolted feet and beams, and from there into the spine. Every beam ends in something yellow.
- One number for a corner: clamp, frame and leg. Odd is starboard, 1 and 2 are ahead. The leg says L1, so nobody takes it for a clamp.
- Stripes mark three places: arm tips, bumper ends and the sides of the outer ramp leaf.

## Rules inside

- One part that a hand moves is one body, with the place for the hand in the `touch` list. `pose.py` moves it: metres for a slide, degrees for a hinge.
- The crew cell, the cab and six of the seven steps belong to the body `Cab` and ride on its springs. Rubber bellows join them to the lock, a wider gaiter closes the joint outside, and both lie against the aft bulkhead of the cell. The first step, the lock and the hold stand still.
- No outer skin shows in a room, because ice, dust and soot lie on it. The ring between cell and cab, the brow, the nose, the windows, the crew door and the frame of the ramp wear casings that belong to the rooms.
- Each of the four spring units has a clevis on its rail and a bracket under the belly. The coil is one body that stretches between its two cups, everything else of the unit belongs to the rail or to the cab.
- Plates of the shell are drawn nine millimetres short on every side. Every joint therefore needs something behind or over it: `lap` for the lower edges, the ring between cell and cab, rubber splices behind the cross joints.
- Doors run in pockets or behind a case. Nothing swings into cargo or into the way through.
- Every leaf and drawer opens all the way with the pilot in front of it. Where a leaf would be wider than the room allows, `pair` makes two of it. Beside the washroom the bunk has a fixed front.
- The way from the lock to the cell is open to the ceiling, so a head of two metres passes on every step.
- The bowl of the toilet has the outline of the Kestrel's, because the game stands the same water in it. `TOILET`, `SINK` and `SHOWER` in `plan.py` are also in `DrayWashroom.cs`.
- A plate over the ramp hinge lies on the ramp and stands up as the ramp shuts. Its angle is in `ramp.schedule`.
- The chain is one pair of links. Draw it once more for every step the hook goes down.
- The crane is a girder on two runways. The machine hangs beside the girder, which leaves the hook its height, and aft of it, which lets the hook reach the head of the ramp. Crates do not stack.
- The trike stands ahead of the Drover. It fits past the parked Drover, the Drover does not fit past the trike.
- No two bays of the hold are alike. `HUNG` and `WORN` in `hold.py` say what hangs there and what happened to the wall, `LOW` and `HIGH` in `hull.py` do the same outside.
- Names of finishes start with `Entry` in hold and lock and with neither `K /` nor a middle word in the cabin. `HullFinish.cs` then gives both rooms a dull surface without a lacquer coat.
- The game lifts both pairs of screens beside the window (`DrayBinnacle.cs`). It takes along the corners inside the box of `Housing` and leaves the rest behind, so nothing on a pair may be deeper than its back or higher than its frame.
- Screens hold printed labels and empty gauges in the group `Screens`. The game draws the values: `screens` gives the rectangle of each.
- The pilot looks over the bumper at ground 19 m ahead of the ship's origin. No screen or lamp may come into that line: the check looks through every pane from his eye.

## Levels of detail

- From 30 m every finish of everything that moves together is one draw. `JOIN` in `dray.py` lists the bodies that carry a twin, `NEAR` and `PLAIN` in `finish.py` the finishes that merge. The near level stays below 150 draws.
- The railing, the name, the big numbers, the louvres and the mirror arms last to 400 m. Holes in the frame become dark discs at 110 m.
- From 400 m a pixel is 30 cm. Nothing may stand off farther than that, so legs keep their feet and the cab its posts.

## Wear

- Chips come from the shader, on edges it finds by their curve. Do not draw them. `k.wear` says where something rubs, heats or drips, `run_off` hangs streaks below a line.
- A flat face shares its corners with its chamfer, so a rub mark smaller than the face spreads over all of it. Make marks as large as the thing that rubs.
