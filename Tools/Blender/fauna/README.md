# Creature pipeline

[Heliopause](../../../README.md) · [Development](../../../docs/development.md)

Each creature is a Python module. Blender 5.3.1 turns it into a packed mesh, two baked maps and a skeleton. The game poses the skeleton on the CPU and skins it on the GPU.

```sh
blender -b -P Tools/Blender/fauna/build.py -- reedhart --sketch /tmp/look side,head  # the painted sculpt in 20 seconds
blender -b -P Tools/Blender/fauna/build.py -- reedhart           # about 4 minutes, with the bake
blender -b -P Tools/Blender/fauna/build.py -- reedhart --quick   # mesh and weights only, keeps the old maps
blender -b -P Tools/Blender/fauna/look.py -- Reedhart /tmp/look side,head,eye,foot --wire
blender -b -P Tools/Blender/fauna/look.py -- Reedhart /tmp/look side --bend neck0=40 jaw=12
```

Work in sketches. They skip the remesh and write no game files. The views are `side`, `left`, `front`, `rear`, `top`, `head`, `face`, `profile`, `eye`, `foot`, `hock`, `shoulder`, `mouth` and `under`, framed from the skeleton. A quick build changes the unwrap, so run the full build before you commit. `look.py` reads the game files back, which also tests the export. `--level 0..3` selects a level of detail and `--bend` pitches bones in degrees.

| File | Holds |
| --- | --- |
| `sculpt.py` | Signed distance shapes, the sampled volume and the skin pass. No species knowledge |
| `build.py` | Remesh, unwrap, bake, bind, reduce and pack |
| `anatomy.py` | Parts that several animals share: limbs, hooves, paws, jaw, eyes, ears, claws, horns, hair and the bone list |
| `reedhart.py` | Vesper. A wary six-legged grazer on thin legs with a quill crest |
| `sailback.py` | Ochre. A low, sprawling, scaled browser with a sail on long spines and a fat tail |
| `tidecrown.py` | Lumen. A six-legged wader with bare stilts, a drooping nose and a crown |
| `frostback.py` | Rime. A humped, heavy grazer under a skirt of guard hair, with plough horns |
| `riftstalker.py` | Every world. A low hunter with a heavy forehand, tusks and claws |
| `look.py` | Studio renders of the packed result |
| `Runtime/FaunaRig.cs` | Reads the pack, owns the meshes and the bone buffer, draws each level instanced |
| `Runtime/FaunaBuild.cs` | One record for each species: feet, gait, resting pose, carriage of the head and the shape that rays hit |
| `Runtime/FaunaMotion.cs` | Poses one animal from its `FaunaContact` and its build |
| `Shore/Resources/FaunaRig.shader` | Skinning, coat, bare skin, horn, eyes and quills |

Outputs are `Models/Resources/<Name>.bytes`, `Models/Fauna/<Name>Hide.png` (pigment, with the kind of surface in alpha) and `Models/Fauna/<Name>Form.png` (tangent normal in red and green, sky occlusion in blue, thickness in alpha).

## How a body is made

All positions are metres at scale 1 with x right, y up and z forward. The hooves stand on y = 0. Write the right side only. The field mirrors it.

1. **Skeleton.** Name the joints first (`FRONT`, `MIDDLE`, `REAR`, `SPINE`, `NECK`, `TAIL`). Everything else is placed relative to them.
2. **Muscle.** `sculpt()` returns an ordered list of additions and cuts. A `capsule` with a bulge is a muscle belly from origin to insertion, a `path` is a tendon or cord, a `loft` is a rib cage or skull. The last argument is the blend width: 5 mm keeps a tendon distinct, 50 mm or more melts a sheet of muscle into the trunk. Name the body part on every addition. Weights, texel density and paint all depend on it.
3. **Skin.** `Volume.skin` averages the field over 13 mm where `slack()` is 1. This bridges the hollows between muscles. Return 0 for the face, the lower legs and anything thinner than 20 mm.
4. **Relief.** `relief()` adds height in metres to the 1.2 million point sculpt: folds, pleats, ribs, lip lines, growth rings. `veins()` lists rough courses that are laid onto the skin. All of it reaches the game through the normal map.
5. **Pigment.** `paint()` returns linear colour and a surface code: 1 for hair, .75 for bare skin, .5 for horn.

Model the mouth a few degrees open. `GAPE` records the angle and `hinges()` tells the game to close it. Closed lips would fuse in the remesh. The eye is a hole with lids around it. The globe is a loose part.

Loose parts are appended after the bake and carry a kind in the last vertex channel. Quills, whiskers and hackles are single stiff hairs. `locks()` lays hanks of long hair that the shader combs into strands, hangs from the posed skin and rests on the ground. `horn()` draws tusks, claws and antlers. Wind every part outwards. The game culls back faces and Blender does not, so check with the game.

## Topology

`axes()` sets the sampling of the sculpt. `layout()` sets the density of the game mesh. `focus()` writes either one as a base cell with finer spots. Both give cell size along each axis, so a smaller cell buys more polygons there. The remesher sees every cell as a cube and lays even quads, which puts dense loops around the eyes and hooves and wide ones on the trunk.

QuadriFlow can pinch a thin limb shut. The build measures how far each polygon lies from the sculpt, strictest at the eyelids, and mirrors the better half of the body onto the other. Set `SEED` to `None` to search 12 seeds, then record the one it keeps. The log names the worst places. If the same place fails in every seed, use smaller cells across it. Sheets thinner than three cells, such as ears, belong in `THIN` and are laid out by hand in `sheets()`.

Most animals have about 80,000, 24,000, 6,500 and 1,700 triangles at their four levels. The Frostback has 200,000 at the first, two thirds of it hair. The game switches at 7.5, 20 and 52 m, corrected for field of view.

## Bones and weights

`bones()` lists name, parent, pivot and the end of the segment that claims skin. A bone with no end, such as an eyelid, gets its weights in `special()`. `region()` limits each bone to its own body parts, so the belly never follows a knee. Claims start hard and diffuse over the surface by the distance in `reach()`: 75 mm on the trunk, 14 mm at a fetlock. Each vertex keeps four weights.

The motion code finds bones by name and `skeleton()` writes them. A limb is `front|middle|rear` + `Blade|Upper|Fore|Cannon|Pastern|Hoof` + `L|R`. Hind limbs have no blade. The rest are `root`, `pelvis`, `spine0-5` (3 is the middle, 5 the chest), `neck0-3`, `head`, `jaw`, `tongue`, `muzzle`, `tail0-4`, `belly`, and `ear`, `tip`, `eye`, `upper` and `lower` with a side. `middle` limbs and `sail0-3` are optional. A paw uses the same names: its `Pastern` and `Hoof` are the toes. `hinges()` gives an axis to joints that do not turn about the animal's right. A positive turn closes a lid and opens the jaw.

Rest rotations are all identity. A bone's matrix is its turn in body space about its pivot, so there is no bind pose to export.

## Motion

`FaunaMotion` has no clips and stores nothing in the save or on the network. It reads the same `FaunaContact` on every machine.

- `FaunaModels.Lag` sets footfall order. A walk is a hind-to-fore wave with 60 to 67% of the stride on the ground, a trot alternates two tripods or two diagonals, a bound lands in pairs. `Cycle` turns the phase into time since landing. `Aim` places the sole, and `FaunaField.PlantFeet` pins it to terrain.
- `Limb` rolls the hoof about its toe, folds the cannon, then closes the triangle of thigh and lower limb. The hock is tied to the stifle. The blade slides on the ribs. If a planted foot is out of reach, the body sinks instead of the foot sliding.
- `Trunk` carries weight shift, banking, spine flexion, slope and the order of lying down and rising.
- `Neck` solves the bow that puts the lips at the roots, and keeps the head steady over the body.
- A Riftstalker's `Vigilance` lowers it into a stalk: the chest sinks between the blades, steps lengthen and the head holds still. `Pounce` throws the fore paws ahead.
- Springs carry inertia into the neck, ears, gut, crest and sail. The tail passes a swing from joint to joint.
- `Habit` schedules blinks, ear flicks, weight shifts, a look up from grazing, nibbling and shaking off rain.

Every input is eased and joint turns are blended, never positions. A state change cannot pop or stretch a bone.

## Add a species

1. Copy the nearest module. Give it a reason for its form, then change the joints and check sketches before you paint. Do not start from a finished coat.
2. Leave out `middle` for a four-legged animal.
3. Copy a `Skin.mat` and the two texture `.meta` files with new GUIDs. Form is linear, Hide is sRGB, both use high quality compression. The material holds what differs in the shader: scales or hair, where ribs, nose and age marks lie, iris, pupil, hair and horn. Its colours are linear.
4. Add a record to `FaunaBuild.All` at its species index. Take `Feet`, `Lip`, `Nape` and `Head` from the sculpt. Everything else is character.
5. List the new files in `Tools/FloraView/build.sh`.
6. Run the ecology checks, which walk every record through its gaits. Then capture the motion strips.

```sh
HELIOPAUSE_LOOK_VIEWS=walk,trot,bound,turn,graze,idle,rest,start,fall Tools/Tests/Look/render.sh "$PWD" /tmp/motion
HELIOPAUSE_LOOK_VIEWS=riftstalker-stalk,riftstalker-pounce,riftstalker-face Tools/Tests/Look/render.sh "$PWD" /tmp/hunt
HELIOPAUSE_LOOK_VIEWS=herd,cost,frostback-cost Tools/Tests/Look/render.sh "$PWD" /tmp/herd
```

The first command saves ten frames of each Reedhart motion over a ruled floor and prints hoof slip. Prefix a motion with the name of another animal. The last follows the live herd through an alarm and times 24 animals, two of them hunters.
