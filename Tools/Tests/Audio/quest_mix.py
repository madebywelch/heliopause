"""Run on the look folder from QUEST_AUDIO=1 home-audio. Requires ffmpeg."""
import csv
from pathlib import Path
import re
import subprocess
import sys


def curve(folder):
    recording = folder / "quest.wav"
    with recording.open("rb") as wav:
        wav.seek(24)  # HomeAudioChecks.Record PCM sample rate
        rate = int.from_bytes(wav.read(4), "little")

    # Mark source starts in the 100 ms interval ending at each meter reading.
    # Gains and distances are diagnostic only. The meter sees the stereo mix.
    starts = {}
    previous = set()
    for line in (folder / "quest.tsv").read_text().splitlines():
        sample, *voices = line.split("\t")
        interval = int(sample) * 10 // rate
        current = set()
        for voice in voices:
            name = voice.rsplit(":", 2)[0]
            if name not in previous and name not in current:
                starts.setdefault(interval, []).append(voice)
            current.add(name)
        previous = current

    result = subprocess.run(["ffmpeg", "-hide_banner", "-nostats", "-i", str(recording),
                             "-af", "ebur128=peak=true", "-f", "null", "-"],
                            stderr=subprocess.PIPE, text=True, check=True)
    frames, summary = result.stderr.split("Summary:")
    print(summary.strip())
    rows = re.findall(r" t:\s*([\d.]+).*? M:\s*(\S+) S:\s*(\S+).*? FTPK:\s*(\S+)\s+(\S+)", frames)
    if not rows:
        raise ValueError("Missing stereo loudness measurements")
    with (folder / "quest.csv").open("w", newline="") as output:
        writer = csv.writer(output)
        writer.writerow(["end_s", "400ms_LUFS", "3s_LUFS", "100ms_dBTP", "starts (clip:gain:metres)"])
        for i, (end, momentary, short, left, right) in enumerate(rows):
            writer.writerow([round(float(end), 1), momentary, short, max(float(left), float(right)),
                             " ".join(starts.get(i, []))])


if __name__ == "__main__":
    curve(Path(sys.argv[1]))
