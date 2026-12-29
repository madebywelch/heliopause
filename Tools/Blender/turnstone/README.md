# Turnstone, the ship that drills

Ship number 4. These scripts draw it and write everything the game loads. No `.blend` file is needed.

```sh
# meshoptimizer 0.25 thins the flat parts. Build it once, outside the repository:
git clone --depth 1 -b v0.25 https://github.com/zeux/meshoptimizer.git
clang++ -O2 -shared -fPIC -std=c++11 -o libmeshopt.dylib meshoptimizer/src/*.cpp      # .so or .dll elsewhere

export MESHOPT=$PWD/libmeshopt.dylib
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/turnstone/export.py     # Blender 5.3.1, about two minutes
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/turnstone/check.py      # about three minutes
```

Run `check.py` after every change of shape, size or motion. It also writes `poses.json` and `routes.json` in `Tools/Tests/Turnstone`, which the game compares itself with (`HELIOPAUSE_LOOK_VIEWS=turnstone-checks`).

| File | What is in it |
|---|---|
| `facts.py` | Every size, weight and place |
| `stance.py` | How each body moves, as the drawing has it |
| `motion.py` | The same as data: joints, channels, limits, speeds, orders and what has to wait for what |
| `solids.py` | What one bumps into and walks on, and the boxes for flight |
| `outside.py`, `within.py`, `screens.py` | The drawing |
| `hullwork.py` | How the outside is put together: seams, straps, the crew door, spars, tank ties, legs, fan, hinges |
| `cabinwork.py` | The joinery inside: panels, treads, doors, chairs, dash, bunk |
| `shell.py`, `kit.py` | Skins with real openings, solids with real edges. `kit.SLACK` makes both coarser |
| `finish.py` | Which paint of the drawing is which finish in the game |
| `slim.py` | Strips instead of the black sheet behind the skin, fewer triangles where a skin is flat |
| `table.py` | `TurnstonePlan.json` |

## Levels

| File | May stray by | Used |
|---|---|---|
| `Turnstone`, `TurnstoneNear`, `TurnstoneMid` | 0.4, 2 and 6 mm | Each group for itself, by its own distance |
| `TurnstoneLow`, `TurnstoneFar`, `TurnstoneVeryFar` | 13, 50 and 85 mm | The whole ship at once, from about 20, 80 and 135 m in a window 1466 pixels high. Without plate joints, which would break into dashes |

`TurnstoneDetail` takes a level as soon as its error is smaller than nine tenths of a pixel.

## The frame

Blender (x, y, z) is (x, z - 1.22, y) in the game: X starboard, Y up from the lower floor, Z ahead. Every mesh lies as in the state `work`. A turn changes its sign between the two frames, `table.py` takes care of that.

## Traps

- **The chute stays up while the seal moves.** With the chute down the skirt of the seal runs into its end. The builder's guide had it the other way round.
- **A new moving part needs its holds.** `check.py ranges` sends every channel everywhere and plays with them at random. What it reports belongs into `HOLDS` in `motion.py`.
- **The hull shader draws both sides.** Two faces in one plane fight even when they look away from each other. `check.py flicker` finds them.
- **Pipes, drill head and the hose of the drive are not in place in the files.** One pipe and one head lie at the origin, and the game draws the rest.
- **A panel ends where the wall did.** The game mounts the controls of `touchPlates` and `openings` on the planes in `table.py`. So the sheet goes back by `cabinwork.setback()` and the panel keeps the old face. A panel put on top of a wall buries the controls.
- **A wall with a dark sheet needs `rim="liner"`.** Its rim takes the paint of the sheet and then fights with the wall it runs into.
- **A new small part belongs in a `Bit` with a bevel of .003 or less.** Wider ones keep their bevel in `TurnstoneNear`, and a bolt costs three times as much.
- **`guard` solids are not drawn.** They stand round the well, beside the hatch and in the gap of the port rail, where a suit could fall.
