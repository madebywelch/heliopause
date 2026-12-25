# Storm recording

Run from the project root with Bash, FFmpeg and the version of Unity listed in `ProjectSettings/ProjectVersion.txt`. Set `UNITY_EDITOR` to the executable for a custom installation. The runner uses a fresh temporary project and needs an empty output directory.

```sh
Tools/Tests/Storm/render.sh . "$HOME/Desktop/Heliopause-storm"
```

The recording uses Unity's stereo listener output with default settings and music off. Unity silences speaker playback while recording. FFmpeg wraps the captured mix as 24-bit PCM without adjusting gain. The controller looks at the hatch, presses E at 11 seconds, walks down the ramp, and presses E from outside at 28 seconds before returning. The door closes automatically in both directions.

- `storm.wav` contains roughly 42 seconds, rounded to whole audio buffers.
- `run.csv` tracks the listener position, hatch, weather, shader flash, cue onsets and RMS for each simulation frame. The sample index marks the start of the corresponding stereo buffer.
- `loudness.txt` reports the integrated loudness and true peak. `unity.log` includes recording checks and thunder timing based on distance at each flash.

For a comparison with an earlier checkout that predates `StormAudio`, use this runner with that directory as the first argument, a new destination and `--baseline` as the third argument. It uses the same walk and omits the new thunder assertions. Compare the paths and weather in the two CSVs before comparing sound. Override the default 600-second import and capture timeout with `UNITY_TIMEOUT`.
