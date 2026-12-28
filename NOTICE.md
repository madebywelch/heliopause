# Heliopause licensing

## Original software

The [Mozilla Public License 2.0](LICENSE) (MPL-2.0) covers the original source code in [Assets/Heliopause](Assets/Heliopause/) and [Tools](Tools/). This includes the game, editor scripts, shaders, procedural generators, Blender scripts, viewers, launcher, review portal, tests and build scripts.

> This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0. If a copy of the MPL was not distributed with this file, You can obtain one at https://mozilla.org/MPL/2.0/.

You can use the covered code commercially. If you distribute a build, tell recipients where to get the matching source for the covered files, including your changes, under the MPL. Keep the license and notices with source distributions. These terms also apply to contributions to the covered code.

## Original game assets

All rights in the original Heliopause assets are reserved except for the permissions below. These assets include the Blender scenes, ship and character models, packaged meshes, artwork, textures, materials, authored level and lighting data, and screenshots. The scripts that generate or export assets are covered by the MPL. This section applies to the asset files separately supplied with the project.

The rights holders grant you a nonexclusive, royalty-free license to do the following with those assets for Heliopause development and testing.

- Copy and modify the assets in a working copy or a public or private fork of this repository.
- Build, run and playtest Heliopause, and privately share test builds with collaborators and testers.
- Share changes, screenshots and recordings in issues, pull requests and project reviews.

Include this notice or a link to it with copies you share. Other uses of the assets, including selling them, publishing standalone asset packs or shipping them in another game, require separate permission. These conditions apply only to the assets. They do not limit any rights granted by the MPL or by third parties.

## Name and logo

You may identify Heliopause by name and retain its branding in development and test builds. Label unofficial builds and forks clearly. No trademark rights or permission to imply endorsement are granted.

## Audio and third-party material

Music, recordings and sound effects are separate from the code license. The development and testing permission above extends to audio only to the extent the project has the right to grant it. Check the applicable terms before redistributing any audio, including in builds. The [credits](docs/credits.md) identify the sources.

Third-party material retains its own terms. This includes Unity software and package content, the bundled TextMesh Pro resources and shaders, [Liberation Sans](Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt) and [Poly Haven textures](https://polyhaven.com/license). Poly Haven assets remain available under CC0.

### Windows and Mac launcher

The [launcher](Tools/Updater/) bundles Inter Regular and SemiBold. Copyright (c) 2016 The Inter Project Authors. The [SIL Open Font License 1.1](Tools/Updater/assets/Inter-OFL.txt) covers both fonts.

The [Rust dependencies](Tools/Updater/Cargo.toml) retain their respective licenses. [Cargo.lock](Tools/Updater/Cargo.lock) lists the resolved versions.

### OpenCitizen

The cloud forms and cloud noise in [CloudField.hlsl](Assets/Heliopause/Shaders/CloudField.hlsl) and [CloudNoise.hlsl](Assets/Heliopause/Shaders/CloudNoise.hlsl), and the dunes in [Tools/Dunes/dunes.cpp](Tools/Dunes/dunes.cpp), [Dunes.cs](Assets/Heliopause/Runtime/Dunes.cs) and [Dunes.hlsl](Assets/Heliopause/Shaders/Dunes.hlsl), are adapted from [OpenCitizen](https://github.com/adamkutak/openCitizen). Its source code is available under the following license. None of its art, data or media is used.

> MIT License
>
> Copyright (c) 2026 OpenCitizen Contributors
>
> Permission is hereby granted, free of charge, to any person obtaining a copy
> of this software and associated documentation files (the "Software"), to deal
> in the Software without restriction, including without limitation the rights
> to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
> copies of the Software, and to permit persons to whom the Software is
> furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all
> copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
> IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
> FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
> AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
> LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
> OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
> SOFTWARE.
