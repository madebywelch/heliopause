# Sound checks

From the repository root, run

```sh
HELIOPAUSE_LOOK_VIEWS=sound HELIOPAUSE_SHIP=Kestrel Tools/Tests/Look/render.sh "$PWD" /tmp/heliopause-sound
```

with an empty output directory. The runner copies the project, mutes the output and starts Play Mode in the copy.

The checks load every recording in `Tools/Audio/clips/outdoors.json` and pose the mix in places with a known answer: bare rock has no leaves, a rock pool has no surf, a vacuum has nothing. The tour then stands a listener in the terrain, plants and weather of Vesper, Ochre, Lumen and Rime. Each stop prints what `Soundscape` measured there, the gain of each audible layer, the wind and rain beds from `StormAudio` and the voices in use:

```
LOOK sound VESPER beside a tree: wind 5.1 ... tree 5/6.9 | Canopy 0.241 Grass 0.080 | air 0.212 ... | voices 3
```

Compare gains within one line. Recordings in the outdoor folder share a loudness, so a layer at twice the gain is 6 dB louder.

These checks cannot judge how a recording sounds. Listen in a [playable build](../../../docs/development.md) after replacing clips.

## From inside a home

`HELIOPAUSE_LOOK_VIEWS=home-audio` builds a home of two rooms thirty metres from an idling ship. It renders the mix beside the ship, on the grass, in the first room with its door open and shut, and one room further in, then again in a squall. Each line gives the level and four bands, first of the drive alone and then of everything. The recordings land in the output directory. The run fails when a wall stops less than it should.
