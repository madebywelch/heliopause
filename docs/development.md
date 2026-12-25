# Development

[Heliopause](../README.md) · [Simulation scope](#simulation-scope)

Run commands from the repository root.

## Build and verify

Use Unity 6000.7.1f1 and open `Assets/Scenes/Heliopause.unity`. All five FBXs are checked in. The shore is generated when the scene loads. Blender 5.3 is needed only for geometry changes. Generator usage is in `Tools/Blender`. **Heliopause > Rebuild landing scene** regenerates the scene and materials from source. Save any hand edits separately before rebuilding. **Heliopause > Validate vessel** runs the edit-mode checks on the landing scene.

From the repository root with the editor running and the Unity CLI enabled, run

```sh
unity recompile --strict
unity cmd script eval 'Heliopause.FlightChecks.Validate(); return "OK";'
unity cmd build run --target StandaloneOSX --output-path "$PWD/Build/Heliopause.app" --confirm true
unity cmd build status
```

Run `Tools/Tests/flight-tests.sh` to import a clean temporary copy, exercise hatch rain, ramp operation, crouching, the berth, audio cues and storm hold, transfer between both worlds, check terrain support, gear overload, sunlight and vegetation, render cloud exposure checks and compare rock and water impacts. Set `UNITY_EDITOR` to the Unity executable for a custom install. The runner leaves the log on failure. It does not enter play mode in the open project.

## Compare world seeds

From the project root, render a survey into an empty directory with a graphics-enabled Unity editor. The script runs in a separate temporary project and leaves the current scene and playable seeds unchanged.

```sh
Tools/Tests/world-survey.sh "$HOME/Desktop/Heliopause-survey"
```

Open the resulting `index.html`. Each globe, orbit, coast and flora view comes from the same seed. The renderer searches for a sunlit coast, then samples the weather there. Land fractions use 16,384 points distributed over the sphere. The two playable worlds are included alongside ten additional studies. Press **1**, **2**, **3** or **4** to change views, use the arrow keys to change worlds and press **S** to star a selection. Notes and stars are stored in the local browser when available. **Review feedback** collects the generator keys and notes for copying.

To render just a few seeds, supply each as a world profile and unsigned decimal seed. Profile 0 uses the Vesper family and 1 uses Ochre. The two default seeds can be reproduced with

```sh
Tools/Tests/world-survey.sh "$HOME/Desktop/Heliopause-pair" 0:1214609885 1:1869699390
```

## Simulation scope

The two playable worlds have a radius of 1,700 km and orbit a shared center of mass along circular paths about 24,890 km apart. Surface gravity is about 1.80 m/s² on Vesper and 1.35 m/s² on Ochre. The pair orbits a star about 200,000 km from its shared center. All three bodies contribute to the ship’s motion. The planets have fixed axes. The location of daylight and eclipses follows the bodies’ positions in simulation time. An unpowered ship can coast, fall back, or escape. Warp uses a powered path with automatic capture. Near the surface the flight model blends atmospheric drag, local gravity and powered maneuvering. Reentry leaves cosmetic wear. In deep space, powered cruise reaches up to 220 km/s. The star is reachable under manual thrust. Above five times the reference solar flux of 1,361 W/m² the hull loses integrity. Touching the photosphere destroys the ship. Warp only targets planets.

A seed controls each world’s geological provinces, atmospheric depth, cloud fields, rainfall and waves. Clouds, rain and the weather map sample the same moving storm field. On approach the terrain streamer projects the ship’s path to prepare the ground before touchdown. It keeps up to 49 local terrain tiles. A protected starting area reserves a landing footprint and a path to the weather station.

Vegetation depends on local moisture, terrain and seed. Vesper grows trailing blue-green fronds. Ochre grows upright red and amber foliage. Plants bend in the wind and engine wash. At a distance the relief shows patches of canopy. Close up, solid trunks obstruct movement and can fall under sustained landing loads or a hard hull strike. Felled trees persist for the session. Leaves and grasses have no solid collision.

Distant terrain and transfer views are approximations. The ship provides a stable walking frame. Foot contact triggers steps. Engine audio blends cabin vibration with airborne exhaust as the atmosphere thins.

Collision sweeps and sampled support points approximate the hull. A missing leg changes the resting angle. Severe impacts can open glazing, rupture the hull, detach hardware and break up the ship. Fragments omit the cabin liner and screen graphics.
