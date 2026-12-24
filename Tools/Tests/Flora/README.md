# Flora studies

Run `python3 Tools/Tests/Flora/capture.py /tmp/heliopause-flora` with an empty output directory outside the checkout. The command runs one low-priority Unity batch session in a disposable project copy. Allow room for a fresh Unity import and about 1 GB of frame data.

Use a GPU-capable session with the project’s Unity version, Python 3.9+, Git, FFmpeg with libx264, and ffprobe. Set `UNITY_EDITOR` when the editor is outside the standard macOS Unity Hub path. The checkout must contain commit `f33d799` for the historical wind comparison. The script reads this revision through local Git without switching branches.

## Read the results

- `lineages.json` lists the 24 named varieties, habitat, family and population seeds, geometry dimensions in metres, and near triangle counts. Resting dimensions exclude bounds padding for wind.
- `{World}-{Species}.png` groups varieties from left to right by index 0, 1, 2. Each 1440 × 1440 portrait has a matching `-sibling.png` from the other population. The six portraits for each species share orientation, framing, lighting and background. Production meshes and shaders are shown on a staged bed with the game’s rock textures.
- `grass-compare.mp4` places the historical wind response on the left and the current response on the right. Separate silent replays are `grass-before.mp4` and `grass.mp4`. Both use the current plant geometry, camera and Vesper weather from simulation second 1060, sampled for five seconds at 30 fps.
- `wind.tsv` records the matched air and rain samples for both passes. Trace coordinates are shader displacements in metres of a synthetic 31 cm blade with 17 cm tip flex. The logged travel sums consecutive three-dimensional displacements. It measures motion during this interval only.
- `unity.log` records growth reproducibility, sibling differences, shared trunk colliders, shader alignment under five wind directions, root anchoring, heading changes, response lag and state resets. The command exits nonzero on failed checks or incomplete media.

## Tree motion

Run `python3 Tools/Tests/Flora/capture.py --trees-only /tmp/heliopause-canopies` for the current tree motion without repeating the portrait or grass captures. The study keeps the same seedlings, orientation, lighting rig and staged terrain as the family views. The camera moves closer to the canopy.

- `squall.mp4` shows Veil Tidewillow in Vesper’s opening rain. The staged rain uses the flight material and wind-driven emitter settings without a ship.
- `breeze.mp4` shows Copper Crown Spire in dry Ochre conditions from simulation second 59.

Each five-second replay comes with a first-frame PNG and a TSV recording wind, rain and a probe’s displacement at the leaf and trunk. Camera and playback timing remain fixed for all 150 frames.
