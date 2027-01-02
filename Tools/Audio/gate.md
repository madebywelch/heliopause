# Checking a take

Before generating, fill in the [scene sheet](scene.md) inside the recipe.

Run `uv run Tools/Audio/gate.py` to print every shipped WAV and OGG, most failed rules first. Supply paths to check just those files. Exit 1 means at least one rejection. The first run caches the [ONNX conversion of YAMNet](https://huggingface.co/zeropointnine/yamnet-onnx) in Build/Audio. Both weights and label table are pinned by revision and SHA-256. An unavailable classifier stops the check. Audio stays local.

Run `uv run Tools/Audio/master.py recipe.json` on the sound seat with ffmpeg. Use a manifest containing only the intended cues. Each variant tries up to five slots starting at the named take or zero. Existing MP3s come first. Missing slots cost a generation request only if nothing passed. Rejected source files stay in the request cache for diagnosis. To try a new batch advance the recipe's zero-based `take` by five. The highest scoring passing edit wins. A pinned take wins immediately if clean. Mastering gates the decoded PCM or Vorbis file before replacing that variant. Earlier successful variants stay installed if a later variant fails.

Read the printed model label alongside the prompt. A class score cannot judge a performance. On a seat with audio input, listen to each printed Build/Audio MP3 via the audio tool, then the winner as installed. Record one line per take in the bead comparing material, distance, timing and any extra sounds with the prompt. Reject a mismatch even if it passed the measurements. Keep the key and the generator off the Studio.

## Limits

These are Heliopause screening thresholds. Sources give the measurement or production rationale. Except for the existing edge rule and mix ceiling, the numbers are local choices exercised by `uv run Tools/Tests/Audio/test_gate.py`. A flag calls for review. A clean result cannot guarantee inaudibility.

| Rule | Rejection and reason | Basis |
| --- | --- | --- |
| invalid | Unreadable, nonfinite, silent, below 8 kHz or shorter than 10 ms. Need at least one local analysis frame. Mastering needs 20 ms for level and 550 ms for a loop edit. | master.py envelope and loop windows |
| edge, join | Over 1% of channel peak against silence or across the wrap gives a discontinuity on playback. | hp-wr5as and test_edges.py |
| click | Absolute second difference over 4% of peak and 10 times local RMS error in 10 ms blocks including neighbours. Finds isolated impulses and steps against the local texture. | [Essentia prediction error](https://essentia.upf.edu/reference/std_DiscontinuityDetector.html) |
| dc | Absolute mean over 0.005 full scale wastes headroom and moves a cut away from zero. | [Audacity DC offset](https://manual.audacityteam.org/man/dc_offset.html) |
| clip | Sample at 0.999 full scale or three identical samples at or above 0.95 magnitude indicate overload or a flat top. | [Essentia saturation](https://essentia.upf.edu/reference/std_SaturationDetector.html) |
| tp | Estimated peak over -1 dBTP at 4x polyphase interpolation. Reserve the mix ceiling even between samples. | [ITU-R BS.1770-5 Annex 2](https://www.itu.int/rec/R-REC-BS.1770/en), Sony ASWG-R001 in hp-udcwe |
| late | First 2 ms RMS frame reaching 10% of strongest arrives after 20 ms. Keep the response inside two existing 10 ms edit frames for contact cues. | master.py shot and hp-wr5as |
| attack, tail | First 2 ms above 70%, last above 15% or all final 6 ms above 10% of strongest RMS suggest a cut even if endpoints are zero. | [Essentia start and stop cuts](https://essentia.upf.edu/reference/std_StartStopCut.html) |
| repeat | After 50% level, 40 ms below 10% then another 40% hit suggests a second action. Skipped for phrase=true, a one-shot meant to hold many gulps or knocks. All other rules still apply. | master.py shot attack spacing |
| floor | Last 120 to 20 ms after the peak, median over 2% with standard deviation below 30% of mean. Look behind the fade for a stationary bed that will stack on repeats. | [Essentia loudness variation](https://essentia.upf.edu/reference/std_DynamicComplexity.html), hp-rules-audio |
| hum | Over 25% of Welch power within 2 Hz of 50 or 60 Hz in at least 500 ms of audio suggests mains bleed. | [Essentia hum](https://essentia.upf.edu/reference/std_HumDetector.html) |
| whine, birdie | In a 100 ms Hann window within 30 dB of strongest, a single bin above 4 kHz carrying over 30% of power, or over 4% beyond the wanted band, indicates a conspicuous tone. Upper band is recipe bandHz, then highCut, otherwise 12 kHz. | [Essentia spectral peaks](https://essentia.upf.edu/reference/std_SpectralPeaks.html) |
| voice, music | YAMNet score at least 0.8 for speech, conversation, synthesised speech or singing in one frame, or music in two consecutive frames. Single impacts often resemble instruments. Only warnings or voice=true expect speech. Score paths follow MusicDirector and docs/credits.md. | [YAMNet 960 ms frames at 480 ms intervals](https://www.tensorflow.org/tutorials/audio/transfer_learning_audio) |
| mono | Exactly one channel for channels=1, spatial=true and known positional banks. Declare spatial=true for new 3D recipes to catch an incorrect stereo request. | [Unity audio clips](https://docs.unity3d.com/Manual/class-AudioClip.html), clips/ship.json |
| seam-level, seam-spectrum | Compare up to 200 ms either side. Over 6 dB RMS difference or over 40% of normalised power redistributed across bands split at 125, 500, 2000 and 8000 Hz can announce each wrap even with matching samples. | master.py loop and [Essentia spectral flux](https://essentia.upf.edu/reference/std_Flux.html) |

Timing, repeat and floor rules target single effects. Loops, music and warnings have different envelopes. Narrow intentional tones, layered animal calls and slow natural swells can trigger the screens. Quiet speech, music under a second, phase cancellation on mono classification and defects masked by louder material can escape them.
