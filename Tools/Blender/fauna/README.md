# Creature pipeline

[Heliopause](../../../README.md) · [Development](../../../docs/development.md)

Each creature is a Python module. Blender 5.3.1 turns it into a packed mesh, two baked maps and a skeleton. The game poses the skeleton on the CPU and skins it on the GPU.

```sh
blender -b -P Tools/Blender/fauna/build.py -- reedhart --sketch /tmp/look side,head  # the painted sculpt in 20 seconds
blender -b -P Tools/Blender/fauna/build.py -- reedhart           # about 4 minutes, with the bake
blender -b -P Tools/Blender/fauna/build.py -- reedhart --quick   # mesh and weights only, keeps the old maps
blender -b -P Tools/Blender/fauna/far.py -- Reedhart             # the fifth level, after every build
blender -b -P Tools/Blender/fauna/look.py -- Reedhart /tmp/look side,head,eye,foot --wire
blender -b -P Tools/Blender/fauna/look.py -- Reedhart /tmp/look side --bend neck0=40 jaw=12
```

Work in sketches. They skip the remesh and write no game files. The views are `side`, `left`, `front`, `rear`, `top`, `head`, `face`, `profile`, `eye`, `foot`, `hock`, `shoulder`, `mouth` and `under`, framed from the skeleton. A quick build changes the unwrap, so run the full build before you commit. Every build writes four levels and drops the fifth, so the order is always `build.py`, then `far.py`. `look.py` reads the game files back, which also tests the export. `--level 0..4` selects a level of detail and `--bend` pitches bones in degrees.

| File | Holds |
| --- | --- |
| `sculpt.py` | Signed distance shapes, the sampled volume and the skin pass. No species knowledge |
| `build.py` | Remesh, unwrap, bake, bind, reduce and pack |
| `anatomy.py` | Parts that several animals share: limbs, hooves, paws, jaw, eyes, ears, claws, horns, hair and the bone list |
| `reedhart.py` | Vesper. A wary six-legged grazer on thin legs with a mane of coarse hair |
| `sailback.py` | Ochre. A low, sprawling, scaled browser with a sail on long spines and a fat tail |
| `tidecrown.py` | Lumen. A six-legged wader with bare stilts, a drooping nose and a crown |
| `frostback.py` | Rime. A humped, heavy grazer under a skirt of guard hair, with plough horns |
| `lowmane.py` | Lumen. A cold-rim grazer with a broad brow plate and a long coat in six moving sections |
| `riftstalker.py` | Every world. A low hunter with a heavy forehand, tusks and claws |
| `ledgehorn.py` | Vesper's mountains and Rime's ridges. A hump-shouldered climber on split, soft-soled hooves under ringed horns |
| `stonepip.py` | Every world. A round burrower that stands up to watch, sculpted at four times life size |
| `ferndiver.py` | Vesper and Lumen. A shy browser under the ferns, sculpted at twice its size |
| `galekite.py` | Vesper, Ochre and Rime. A scavenger on wings of bare skin |
| `stitchcase.py` | Vesper. A water larva in the case of reed it carries, packed from two Tripo files as one body |
| `stitchcase_split.py` | Tears the packed case open along its back. Plain Python, run after `stitchcase.py` and `far.py` |
| `foldray_tips.py` | Paints the amber wing tips onto the packed Foldray. Plain Python, run once after `foldray.py` |
| `stitchcase_adult.py` | Vesper. The winged adult that leaves the case, sculpted without a source file |
| `leafturner.py` | Vesper. A litter crawler on 28 legs with a scoop for a head, bound to joints measured on its Tripo file |
| `tuftling.py` | Lumen. A ball of wool on two feet that hops and rides on Lowmanes. Bill and feet from a Tripo file, ball and curled wool made here |
| `far.py` | Appends a level of about 300 triangles to a finished pack |
| `look.py` | Studio renders of the packed result |
| `Runtime/FaunaRig.cs` | Reads the pack, owns the meshes and the bone buffer, draws each level instanced |
| `Runtime/FaunaBuild.cs` | One record for each species: feet, gait, resting pose, carriage of the head and the shape that rays hit |
| `Runtime/FaunaMotion.cs` | Poses one animal from its `FaunaContact` and its build |
| `Runtime/FlightMotion.cs` | Poses the Galekite in the air and on the ground |
| `Runtime/FaunaBuild<Name>.cs` | The records of the newer animals, with their own posers and acts |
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

Most animals have about 80,000, 24,000, 6,500 and 1,700 triangles at their four levels. The Frostback has 200,000 at the first, two thirds of it hair. The game switches at 7.5, 20 and 52 m, corrected for field of view, for `Scale` and for `Bulk`.

### The far level

`far.py` reduces the last level of a finished pack to about 300 triangles for animals that are only seen at 200 m and more. It keeps weights, coat coordinates and horns and leaves out eyes and hair. The levels before it stay byte for byte the same. It prints how much of one pixel the outline changes at 200, 500 and 1,000 m. `far.py -- Stonepip=120` asks for another number. A colony never needs one, because nothing of it is drawn beyond 140 m.

### Small animals

Lids, lips and skin are measured for a body about a metre long. Sculpt a small animal several times too large and give it the inverse as its `Scale`. The Stonepip is made at four times life size and lives at a scale of about .25, which also brings its levels four times nearer. Leave its `Bulk` at 1.

## Bones and weights

`bones()` lists name, parent, pivot and the end of the segment that claims skin. A bone with no end, such as an eyelid, gets its weights in `special()`. `region()` limits each bone to its own body parts, so the belly never follows a knee. Claims start hard and diffuse over the surface by the distance in `reach()`: 75 mm on the trunk, 14 mm at a fetlock. Each vertex keeps four weights.

The motion code finds bones by name and `skeleton()` writes them. A limb is `front|middle|rear` + `Blade|Upper|Fore|Cannon|Pastern|Hoof` + `L|R`. Hind limbs have no blade. The rest are `root`, `pelvis`, `spine0-5` (3 is the middle, 5 the chest), `neck0-3`, `head`, `jaw`, `tongue`, `muzzle`, `tail0-4`, `belly`, and `ear`, `tip`, `eye`, `upper` and `lower` with a side. `middle` limbs and `sail0-3` are optional. Extra bones that the shared motion does not know, such as the Ledgehorn's `hornL`, `hornR` and `beard`, go last in the list, where the animal's own poser finds them. They let one mesh serve a kid, a ewe and an old ram. A module may also offer `solid()`, how much of it stops the light, `drape()`, weights for flat skin, `SOFT`, a crease at the midline, `FRAMING`, stand-in joints for the shots, and `sheets()` of mixed polygons. A paw uses the same names: its `Pastern` and `Hoof` are the toes. `hinges()` gives an axis to joints that do not turn about the animal's right. A positive turn closes a lid and opens the jaw.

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

### Acts, leaps and posers of their own

- `FaunaBuild.Acts` gives a `FaunaGesture` for an act and its age: degrees added to the neck and face, how far the body rears or kneels. The shared motion eases it in.
- A climber publishes `Leap` from 0 to 1 while it is in the air, the pitch of the arc in `Air.w` and the sink of the chest at take-off and landing in `Air.z`.
- `FaunaBuild.Pose` replaces the shared motion. `ClimberMotion` wraps it and adds three bones. `PipMotion` solves every posture once and mixes pictures of them, because sixty animals can be in sight.

### Under water

Seen from above, `Breakers.shader` paints over whatever lies within a few centimetres of the bed. Give the material of a small bottom dweller `_Shoal` .08. It moves the depth of the body towards the eye and leaves its picture alone.

## Add a species

1. Copy the nearest module. Give it a reason for its form, then change the joints and check sketches before you paint. Do not start from a finished coat.
2. Leave out `middle` for a four-legged animal.
3. Copy a `Skin.mat` and the two texture `.meta` files with new GUIDs. Form is linear, Hide is sRGB, both use high quality compression. The material holds what differs in the shader: scales or hair, where ribs, nose and age marks lie, iris, pupil, hair and horn. Its colours are linear.
4. Implement the partial method of its name in `Runtime/FaunaBuild<Name>.cs`. The first five are listed in `FaunaBuild.All`. Take `Feet`, `Lip`, `Nape` and `Head` from the sculpt. Everything else is character.
5. List the new files in `Tools/FloraView/build.sh`.
6. Run `far.py`.
7. Run the ecology checks, which walk every record through its gaits. Then capture the motion strips.

```sh
HELIOPAUSE_LOOK_VIEWS=walk,trot,bound,turn,graze,idle,rest,start,fall Tools/Tests/Look/render.sh "$PWD" /tmp/motion
HELIOPAUSE_LOOK_VIEWS=riftstalker-stalk,riftstalker-pounce,riftstalker-face Tools/Tests/Look/render.sh "$PWD" /tmp/hunt
HELIOPAUSE_LOOK_VIEWS=herd,cost,frostback-cost Tools/Tests/Look/render.sh "$PWD" /tmp/herd
HELIOPAUSE_LOOK_VIEWS=ledgehorn,ledgehorn-leap,ledgehorn-file,ledgehorn-clash Tools/Tests/Look/render.sh "$PWD" /tmp/cliff
HELIOPAUSE_LOOK_VIEWS=stonepip,stonepip-town,far-level Tools/Tests/Look/render.sh "$PWD" /tmp/town
```

The first command saves ten frames of each Reedhart motion over a ruled floor and prints hoof slip. Prefix a motion with the name of another animal. The last follows the live herd through an alarm and times 24 animals, two of them hunters.
