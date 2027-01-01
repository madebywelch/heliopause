# Game checks without a running engine

Run `python3 Tools/Tests/Logic/run.py` from the checkout. A failed check,
missing dependency or compiler error gives a nonzero exit. Each named check
counts once. The assertion subtotal counts calls through the reporting hooks.
Some checks throw directly on a bad result, including the gear packet and
returning ore tests.

On the Linux seats the command uses the latest local Linux release under
`~/Development/heliosphere/internal/store.noindex/linux` (GNU tar and zstd).
To use an unpacked release, set `HELIOPAUSE_MANAGED` to its Managed directory.
It reads only Unity*.dll and Newtonsoft.Json.dll. Roslyn compiles this tree's
game sources on every run. There is no editor, player, scene or native engine.
Use a .NET 8 SDK on PATH or set `DOTNET_ROOT`. On Linux x64 a missing SDK
gets downloaded once to Temp/logic and checked against the SHA512 in
[Microsoft's release metadata](https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/8.0/releases.json).
Keep the SDK installed on a train that discards Temp between runs.

## Coverage

Main.cs.in calls selected existing checks directly. The temporary fixture
sources expose NetChecks as partial, route test logging to the console and
count successful HomeChecks assertions. The flight and track methods come
whole from mixed editor files. Game code and expected values are unchanged.
Add a check only after reading its dependencies and running it here. A new
native call in a selected check fails the command.

The command names omitted C# fixtures and the gaps in mixed fixtures.
The exclusions include the following dependencies.

- Ground and dig checks read terrain resources. Quest steps, ore surveys,
  prices in the opening journey and tap or hold sequences use a live expedition
  or input devices.
- Journey file checks need JsonUtility and engine paths. The gear check covers
  in-memory guest records and ore returns only.
- Flight, vehicle and several packet checks use native Quaternion operations.
  CrushMarks covers wear and record round trips. CrushPackets needs vehicle
  rotation. NetChecks excludes socket and session integration.
- Most home construction checks load world resources. Room topology, storage,
  wire records and selected power calculations run here.
- Frame history and scale use synthetic timings from the original checks.
  Ignore wall times printed by individual fixtures for performance decisions.
