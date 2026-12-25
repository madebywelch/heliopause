# Kestrel model review

Open **Kestrel.app** on macOS. This silent viewer presents the 27 m survey cutter at berth. Screens are unpowered. The ship has no flight simulation in this viewer.

| Action | Control |
|---|---|
| Orbit the exterior or turn at an interior camera | Drag |
| Zoom | Scroll or swipe vertically with two fingers |
| Move the inspection point | Shift-drag or right-drag |
| Reset the selected view | R |
| Toggle the control strip | H |
| Cycle all eleven cameras | Tab |
| Exterior, stern, open deck, helm, salon | 1, 2, 3, 4, 5 |
| Engineering, bridge, berth, boarding steps, washroom | 6, 7, 8, 9, 0 |
| Lookout, a close panoramic eye past the helm screens | P |
| Return to exterior, then quit | Esc |

The deck view hides the upper shell and glazing. Inspection cameras can pass through structure. Press R to recover the original viewpoint. The camera removes foreground hangar geometry to keep the cutter visible from outside the bay.

## Rebuild

Use Blender 5.3.1 at `/Applications/Blender.app`, Unity 6000.7.1f1 with macOS build support at its default Hub location, and the supplied Kestrel.blend. From the repository root run

```sh
cd Tools/Blender/Kestrel/Viewer
./rebuild ../Kestrel.blend
```

Blender evaluates the meshes, curves and bevels at the saved pose. The exporter transforms split normals, groups geometry by material and removable assembly, and records tint, grain, metalness, roughness, clear coat, emission and glazing. Unity renders that geometry with custom real-time shaders and a planar wet-floor reflection. Lighting and surface responses approximate the Blender scene.

The output is `Studio/Build/Kestrel.app`. The script verifies the signature and sends keyboard and mouse events to the background Metal player. It checks the eleven presets, orbit, zoom, pan, reset and toolbar visibility. Inspect `verification/0.png` through `verification/10.png` for 1920 × 1080 camera captures without the toolbar. Logs are in `export.log`, `Build.log` and `verification/player.log`.

The reviewed Blender file has SHA-256 `9703303b1f89dc750cc5875f2d0996dd20c9e118b1a69506d7f707d4e9d26ffe`. The reviewed export contains 2,672,630 triangles across 126 batches, including the bay. The derived mesh buffer, Unity cache and player bundle are generated locally.

The evaluated mesh buffer has SHA-256 `bf861bab69561ca9a587c3a636da8bb656ccdfa416424cf4ed184f6bedf29c19`. The Lookout camera uses a kneeling eye at Blender coordinates (−11.53, −0.62, 3.37) m looking along −X with a 51.5° vertical field of view. It is an inspection viewpoint.
