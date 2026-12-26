# Art and sound

The ship, suit, pilot, interior and weather station are modeled in Blender. The game generates plants and animals from species-specific geometry, joint and material rules. It also generates terrain, weather, waves, instrument graphics, wet glass and the sky. Rock and interior materials use the texture sources below.

[Poly Haven CC0 materials](https://polyhaven.com/license) include [Galvanized Sheet Metal](https://polyhaven.com/a/galvanized_sheet_metal), [Rough Linen](https://polyhaven.com/a/rough_linen) and [Plywood](https://polyhaven.com/a/plywood). See [shore texture credits](../Assets/Heliopause/Shore/ShoreAssets.md) and the [Liberation Sans license](../Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt).

## Audio

The project includes local recordings and sound effects. ElevenLabs supplied the weather, switches, atmospheric transition, glass and water impact sounds. The Sound plugin supplied the footsteps, animal calls, cabin fan, wind, landing gear, ship impacts, moving fixtures, engine and pressure cues, and the instrumental tracks *Solitude*, *Periapsis* and *Entry*. No service credentials are needed to play.

The [vehicle sound renderer](../Tools/Audio/vehicle_effects.py) combines those mechanical recordings with synthesized rotor and gear sounds for ship ignition, the trike motor and the oxygen coupling.
