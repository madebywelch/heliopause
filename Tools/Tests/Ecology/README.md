# Ecology checks

Run `python3 Tools/Tests/Ecology/verify.py` from the repository root on macOS with the Unity editor listed in `ProjectSettings/ProjectVersion.txt`. Set `UNITY_EDITOR` to override the executable or `UNITY_TIMEOUT` to change the default 600-second limit.

The runner reuses the flight verifier to snapshot saved assets, disable graphics and audio and start Play Mode in its own copy. The default cache is `Build/EcologyChecks`. Use `--cache PATH` to move it. The runner writes `ecology.json` and the Unity log there. A `superseded` result means input files changed during the run. Run again against the newer files.

The checks compare deterministic recruitment on Vesper and Lumen with dry-world controls, measure ground-cover geometry and compare visible submissions at level and downward viewing angles. These are workload counts. Frame rate still needs a rendered playtest.

The simulation starts on Vesper with landing seed `151023`. It follows real herds, their food and the recovery of a grazed root across a three-minute clock advance. Plant lifecycle checks sample all four worlds. The hunt trials place known animals on local terrain for repeatable pursuits. An obstruction tests loss of sight, then a clear run follows the same quarry through capture and the hunter through feeding and rest. The tests check both mesh detail levels and shader compilation. They do not judge visual quality.
