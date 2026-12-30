# Windows build, made on a Mac

```sh
UNITY_EDITOR=/path/to/Unity.app/Contents/MacOS/Unity Tools/Windows/build.sh Build/Windows/Heliopause
```

Needs the project's Unity version with **Windows Build Support (Mono)**. The result is a folder with `Heliopause.exe`. `Build.txt` in it holds the build number, because Unity writes its own version into the exe. Everything in the folder belongs to the game. What must not be given away goes to `….symbols` beside it.

The script works on a copy of the project. These files join that copy and never the Mac player.

| File | Why |
|---|---|
| `WindowsBuilder.cs` | Direct3D 12 first, Vulkan second, one copy of the game at a time |
| `GraphicsCheck.cs` | Without Direct3D 12 at feature level 12.1 and without Vulkan, Unity goes on with Direct3D 11 and draws nothing. The game says so and quits. Writes system, card and driver into the log |
| `InterfaceLight.cs` | Direct3D 12 draws every text and panel too dark without it |
| `PipelineRecorder.cs` | Only with `WINDOWS_RECORD=1`. Records the pipelines a flight needs. Put the file it leaves here as `Pipelines.graphicsstate` and the next build prepares them |
| `GroundProbe.cs` | Only with `WINDOWS_PROBE=1`. Writes the land in numbers. `compare.py` compares it with a Mac |

`Pipelines.graphicsstate` in the project is written for Metal and stays out of the Windows player. Until there is one for Windows, new things stutter once.

`messages.sh LOG` lists all messages of a build. "Potentially uninitialized variable" is the compiler's word for a function with an early `return`. The Mac build has the same ones.

## A Mac and a PC in one session

What two games work out for themselves, and what a difference would do. Measured with build 0073, 248,952 numbers, Arm Mac against x64 Windows build. That one ran under Wine, whose C library stands in for the one of Microsoft, so repeat it once on a real PC.

| What | Rule | If it differed | Measured |
|---|---|---|---|
| Height of the land | Single precision, `Math.Sin` and `Math.Cos` on the way | Hills in other places. The host refuses a guest from 1 cm on | Same to the last bit, 150,000 places |
| Ore bodies | Integer hashes, rounded places | Ore for one and rock for the other. The host decides what is dug | Same |
| Herds and their timetable | Integer hashes and slopes | Animals in other places | Same, 117 herds |
| Dug ground | Centimetres as integers, sent by the host. Jobs in Burst with strict floats | Holes of another shape | Same, 70 strokes on each world |
| Sky | Table in the build, then only sums, products and roots | Refused at the door as another protocol | Same number |
| Messages | Written bit by bit, never as a struct from memory. Both are little endian | Refused as malformed | Same rules on both |
| `Math.Sin`, `Cos`, `Asin`, `Atan2`, `Exp`, `Log` | Each system has its own | Last digit of a double, gone after rounding to single precision | Up to one in five differs, by 4e-16 at most |

What follows for new code. A choice that both games make alone must not hang on the last digit of those six functions. Never cast a negative float to an unsigned integer: Arm gives nought and x64 wraps around. Never put `HashCode.Combine`, `GetHashCode` or a struct from memory into a message. Burst jobs that shape the ground stay `FloatMode.Strict`.

After a change to the land, run the probe again:

```sh
WINDOWS_PROBE=1 Tools/Windows/build.sh Build/Windows/probe    # start it with HELIOPAUSE_PROBE=C:\somewhere\win.txt and -batchmode -nographics
python3 Tools/Windows/compare.py mac.txt win.txt              # the Mac's file comes from -executeMethod Heliopause.GroundProbe.Run
```

## Stage one Windows depot offline

```sh
WINDOWS_STEAM=1 Tools/Windows/build.sh Build/Windows/SteamPlayer
python3 Tools/Windows/Steam/stage.py Build/Windows/SteamPlayer Build/Steam
```

The Steam build keeps local search and omits the online Almanac request.
Staging checks its Steam.txt build stamp and leaves it outside the depot.
Use a new destination. The script lists each
file and its byte count. Only `Build/Steam/content` goes into the depot.
It holds the original build number, player, crash handler, runtime DLLs,
D3D12, Mono and game data. Launch `Heliopause.exe` at the depot root.

The [SteamPipe maps](https://partner.steamgames.com/doc/sdk/uploading)
sit beside `content`. In the staged copies, fill in AppID in `app.vdf`
and use the same Windows depot number for the empty key under Depots
and DepotID in `windows.vdf`. Preview stays on. Staging runs no Steam tools.
