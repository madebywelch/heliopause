# Heron, the base builder

Ship number 5. These scripts draw her and write everything the game loads. No `.blend` file is needed.

```sh
# meshoptimizer 0.25 thins the flat parts. Build it once, outside the repository:
git clone --depth 1 -b v0.25 https://github.com/zeux/meshoptimizer.git
clang++ -O2 -shared -fPIC -std=c++11 -o libmeshopt.dylib meshoptimizer/src/*.cpp      # .so or .dll elsewhere

export MESHOPT=$PWD/libmeshopt.dylib
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/heron/export.py     # Blender 5.3.1, about a minute
blender -b --factory-startup --python-exit-code 1 -P Tools/Blender/heron/check.py      # about six minutes
```

A full export checks the staged pack in a clean Blender before installing it. For a single detail level, pass `-- --level 0 --out DIR` with a directory outside Unity Assets.

Run `check.py` after every change of shape, size or motion. The `bearings` check follows both handrails, the gangway guides and the eight trolley wheels through their travel.

| File | What is in it |
|---|---|
| `size.py` | Every size, weight and place |
| `motion.py` | How each body moves: joints, channels, limits, speeds, states, orders and what has to wait for what |
| `outside.py`, `shape.py` | The outside, and the smooth hulls it is cut from |
| `rooms.py` | Cab, lock, store and bunk, with the joinery of `../dray` |
| `solids.py` | What one bumps into and walks on, and the boxes for flight |
| `paints.py` | Which paint of the drawing is which finish in the game |
| `table.py` | `HeronPlan.json` |
| `../parts/forge.py`, `../parts/slim.py` | The Turnstone's kit under neutral names: solids that draw coarser on demand, and triangles on their way to a file |

## Levels

| File | May stray by | Used |
|---|---|---|
| `Heron`, `HeronNear`, `HeronMid` | 0.4, 2 and 6 mm | Each group for itself, by its own distance |
| `HeronLow`, `HeronFar`, `HeronVeryFar` | 13, 50 and 85 mm | The whole ship at once, from about 20, 80 and 135 m in a window 1466 pixels high |

`GroupDetail` takes a level as soon as its error is smaller than nine tenths of a pixel.

## The frame

Blender (x, y, z) is (x, z, y) in the game: X starboard, Y up from level ground under parked feet, Z ahead. Every mesh lies as in the
state `drawn`: engines aft, frame in the jaws, everything shut and the gangway level. That is a state to draw in, not one to stand in.
Begin with `parked`, `kneeling`, `flight` or `hover`. A turn changes its sign between the two frames, `table.py` takes care of that.

## Traps

- **Ask `Rig.Refusal` before a key or switch moves a channel.** Setting a channel directly ignores the rules.
- **The frame turns and changes its size only with a metre of line out.** Higher up its guides run into the trolley.
- **One door of the lock is always shut,** and the outer one waits for the gangway.
- **The gangway folds like a parallelogram.** Treads and posts turn against it, and the posts slide together. Its second length may only
  come out at the steepest angle, because its treads turn level on the way out for that angle alone.
- **A new moving part needs its holds.** `check.py ranges` sends every channel everywhere and plays with them at random.
- **A body and what carries it may touch.** The check does not look at such a pair, so look at it yourself.
- **The lines are not in the files.** The game draws them from the table `lines`.
- **Check painted surfaces.** Two coplanar finishes can flicker. `check.py flicker` samples visible surfaces for overlaps.

## Against the drawing

The owner's rules for ships came after the drawing and win: no name on the hull, no letters or labels, no tools, no overhead panel, no
instruments that show nothing, no plates on the tail that look like solar panels. The toilet is a store. `panels` in the plan says where
the control panel that all ships share is to sit.
