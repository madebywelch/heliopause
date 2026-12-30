# Art and sound

AI agents write the code and build the models with scripts. Some animal bodies start with Tripo3D. ElevenLabs generates most of the sound effects and music. Robert directs the work, plays the game and decides what ships.

## Animals

Tripo3D generated the starting meshes and textures for Dewneck, Foldray, Hemling, Leafturner, Longhand, Mender, Pocketbill, Stitchcase, Thatchcurl, Thimbleback and Tuftling. A [Blender script](../Tools/Blender/fauna/tripo.py) rebuilds each mesh, transfers the surface details to new textures and prepares the body for animation.

The [animal scripts](../Tools/Blender/fauna/) sculpt Ferndiver, Frostback, Galekite, Ledgehorn, Lowmane, Reedhart, Riftstalker, Sailback, Stonepip and Tidecrown in Blender. The game builds Glassfin, Ridgewhale and Veilray from [rules for each species](../Assets/Heliopause/Runtime/MarineAnatomy.cs).

## Models and textures

[Blender scripts](../Tools/Blender/) build the ships and their interiors, ground vehicles, pilot, suits, building robot, home components, fuel cell and weather station. They also bake [Swift’s paint](../Tools/Blender/swift/livery.py) into hull textures.

The game generates plants, terrain, weather, waves, instrument graphics, wet glass and the sky. It also renders the [ship portraits for the menu](../Tools/Title/bake.sh). Separate scripts generate [visor frost](../Tools/Frost/frost.py) and render the [logo and lettering](../Tools/Mark/).

[Poly Haven CC0 materials](https://polyhaven.com/license) include [Galvanized Sheet Metal](https://polyhaven.com/a/galvanized_sheet_metal), [Rough Linen](https://polyhaven.com/a/rough_linen) and [Plywood](https://polyhaven.com/a/plywood). See [shore texture credits](../Assets/Heliopause/Shore/ShoreAssets.md) and the [Liberation Sans license](../Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt).

The pilot uses the base mesh, shape targets and joint weights from [MakeHuman](https://github.com/makehumancommunity/makehuman). Its [system assets](https://files.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip) supply the skins middleage_caucasian_male and young_caucasian_male, eyelashes02 and eyebrow001. All of these are released under [CC0](https://creativecommons.org/publicdomain/zero/1.0/). His proportions, clothes, hair, eyes and the final skin are made for this game by [man.py](../Tools/Blender/man.py).

## Audio

The project includes local recordings and generated sound effects. ElevenLabs generated the outdoor, ship, fuel cell, drilling, suit and storm sounds, and most of the score, from the descriptions in the [clip lists](../Tools/Audio/clips/). [generate.py](../Tools/Audio/generate.py) requests the takes and [master.py](../Tools/Audio/master.py) picks, loops and levels them.

The Sound plugin supplied earlier footsteps, animal calls, ship impacts, moving fixtures, pressure cues, and the instrumental tracks *Ascent*, *Periapsis* and *Entry*. *Ascent* plays on entering orbit. It was called *Solitude* until build 0092 and is not the piece of that name for the summits. No service credentials are needed to play.

The [vehicle sound renderer](../Tools/Audio/vehicle_effects.py) combines mechanical recordings with synthesized rotor and gear sounds for ship ignition, the trike motor and the oxygen coupling. [Drover’s motor sounds](../Tools/Audio/drover_voices.py) come from slowed and layered trike recordings.

Scripts synthesize [Stonepip alarm calls](../Tools/Audio/colony_whistles.py), [Galekite whistles and Ferndiver barks](../Tools/Audio/wing_voices.py) and [the crack of breaking stems](../Tools/Audio/stem_effects.py).

[outdoor_effects.py](../Tools/Audio/outdoor_effects.py) and [ship_voices.py](../Tools/Audio/ship_voices.py) synthesize stand-ins for outdoor, ship, trike and suit sounds. These can fill in until a recording is ready and serve as loudness references during mastering.

## Code

The cloud forms are adapted from [OpenCitizen](https://github.com/adamkutak/openCitizen) under the MIT License. See [the full notice](../NOTICE.md#opencitizen).
