# Art and sound

The ship, suit, pilot, land animals, interior and weather station are modeled in Blender. The game generates plants and marine animals from species-specific geometry, joint and material rules. It also generates terrain, weather, waves, instrument graphics, wet glass and the sky. Rock and interior materials use the texture sources below.

[Poly Haven CC0 materials](https://polyhaven.com/license) include [Galvanized Sheet Metal](https://polyhaven.com/a/galvanized_sheet_metal), [Rough Linen](https://polyhaven.com/a/rough_linen) and [Plywood](https://polyhaven.com/a/plywood). See [shore texture credits](../Assets/Heliopause/Shore/ShoreAssets.md) and the [Liberation Sans license](../Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt).

The man under the suit starts from [MakeHuman](https://github.com/makehumancommunity/makehuman): its base mesh, shape targets and joint weights, and from its [system assets](https://files.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip) the skins middleage_caucasian_male and young_caucasian_male, eyelashes02 and eyebrow001. All of these are released under [CC0](https://creativecommons.org/publicdomain/zero/1.0/). His proportions, clothes, hair, eyes and the final skin are made for this game by [man.py](../Tools/Blender/man.py).

## Audio

The project includes local recordings and generated sound effects. ElevenLabs generated the outdoor, ship, fuel cell, suit and storm sounds, and most of the score, from the descriptions in the [clip lists](../Tools/Audio/clips/). [generate.py](../Tools/Audio/generate.py) requests the takes and [master.py](../Tools/Audio/master.py) picks, loops and levels them. The Sound plugin supplied earlier footsteps, animal calls, ship impacts, moving fixtures, pressure cues, and the instrumental tracks *Ascent*, *Periapsis* and *Entry*. *Ascent* plays on entering orbit. It was called *Solitude* until build 0092 and is not the piece of that name for the summits. No service credentials are needed to play.

The [vehicle sound renderer](../Tools/Audio/vehicle_effects.py) combines those mechanical recordings with synthesized rotor and gear sounds for ship ignition, the trike motor and the oxygen coupling.

[outdoor_effects.py](../Tools/Audio/outdoor_effects.py) and [ship_voices.py](../Tools/Audio/ship_voices.py) synthesize a stand-in for every clip in those lists. The stand-ins set the loudness that a generated take is levelled to, and they fill in for any sound that has no take yet.

## Code

The cloud forms are adapted from [OpenCitizen](https://github.com/adamkutak/openCitizen) under the MIT License. See [the full notice](../NOTICE.md#opencitizen).
