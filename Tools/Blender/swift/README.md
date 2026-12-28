# Swift, the first ship

Ship number 6. These scripts draw her and write everything the game loads. No `.blend` file is needed.

```sh
# meshoptimizer 0.25 thins the flat parts. Build it once, outside the repository:
git clone --depth 1 -b v0.25 https://github.com/zeux/meshoptimizer.git
clang++ -O2 -shared -fPIC -std=c++11 -o libmeshopt.dylib meshoptimizer/src/*.cpp      # .so or .dll elsewhere

export MESHOPT=$PWD/libmeshopt.dylib
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/swift/export.py     # Blender 5.3.1, about a minute
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/swift/bake.py       # only when hull or paint change, half a minute on a graphics card
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/swift/check.py      # about a minute
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/parts/seams.py -- Swift --skin '^Swift/(Shell|Belly|Bell|Legs|Engines) '
```

| File | What is in it |
|---|---|
| `ship.py` | Her shape. Every measure stands in its first block |
| `shell.py` | Skins with real openings, from the drawing |
| `motion.py` | How each body moves: joints, channels, limits, speeds, states, orders and what waits for what |
| `solids.py` | What one bumps into and walks on, and the boxes for flight |
| `paints.py` | Which paint of the drawing is which finish in the game |
| `livery.py`, `bake.py` | The paint of the hull, and the two pictures that `SwiftPaint.cs` wraps round her |
| `table.py` | `SwiftPlan.json` |
| `../parts/forge.py`, `../parts/slim.py` | Shared with the Heron: solids that draw coarser on demand, triangles on their way to a file |

## Levels

| File | May stray by | Used |
|---|---|---|
| `Swift`, `SwiftNear`, `SwiftMid` | 0.4, 2 and 6 mm | Each group for itself, by its own distance |
| `SwiftLow`, `SwiftFar`, `SwiftVeryFar` | 13, 50 and 85 mm | The whole ship at once |

## The frame

Blender (x, y, z) is (x, z - 1.00, y) in the game: X starboard, Y up from her floor, Z ahead. Every mesh lies as in the state `drawn`:
everything shut, engines level, legs standing on level ground, steps out. A turn changes its sign between the two frames, `table.py` takes care of that.

## Traps

- **What moves on a curve does so in short straight runs.** The strut follows its leg in 25 of them and misses its pin by less than a millimetre.
- **The leg goes through straight down.** Its foot dips 0.32 m fore and 0.28 m aft below the ground she stands on. Draw it in only after lifting.
- **A frame narrower than the grid of the skin falls through it.** The hull is cut from the same fine grid at every level, and only then thinned.
- **The dark frames inside stand off the lining by more than a level may stray.** Closer, the two show through each other in patches.
- **The hull has one finish.** Cream, teal, joints and rivets are in the pictures. Move a joint in `livery.py` and bake again.
- **Touch plates, printer, suits and the load in the slings are not in the files.** The plan says where they belong.
