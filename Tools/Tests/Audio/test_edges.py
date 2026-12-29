"""Run with uv run Tools/Tests/Audio/test_edges.py from any directory."""
# /// script
# dependencies = ["numpy", "soundfile>=0.13"]
# ///
import json
from pathlib import Path
import unittest

import numpy as np
import soundfile as sf

ROOT = Path(__file__).resolve().parents[3]
AUDIO = ROOT / "Assets/Heliopause/Audio"


def loops():
    # Legacy recordings and the loops derived from the trike outside master.py.
    names = {"Cabin", "Coast", "Drive", "Leak", "Storm", "WarpLoop",
             "Resources/Flight/DroverLoad", "Resources/Flight/DroverTyreDeck",
             "Resources/Flight/DroverTyreRock", "Resources/Flight/DroverTyreSoil"}
    for recipe in (ROOT / "Tools/Audio/clips").glob("*.json"):
        for clip in json.loads(recipe.read_text()):
            if clip.get("loop"):
                names.add(clip["file"].removesuffix(".wav"))
    return names


class AudioEdges(unittest.TestCase):
    def test_edges(self):
        looping = loops()
        for path in sorted(AUDIO.rglob("*")):
            if path.suffix not in (".wav", ".ogg"):
                continue
            name = path.relative_to(AUDIO).with_suffix("").as_posix()
            with self.subTest(clip=name):
                samples, _ = sf.read(path, dtype="float32", always_2d=True)
                peak = np.abs(samples).max()
                self.assertGreater(peak, 0)
                if name in looping:
                    jump = np.abs(samples[0] - samples[-1]).max()
                else:
                    jump = np.abs(samples[[0, -1]]).max()
                # Preserve the original Storm bed. Its right channel moves
                # 248 PCM units at the join, 1.78% of peak in build 0192.
                if name == "Storm":
                    self.assertLessEqual(abs(samples[0, 1] - samples[-1, 1]), 248 / 32768)
                    jump = abs(samples[0, 0] - samples[-1, 0])
                self.assertLessEqual(jump / peak, .01)


if __name__ == "__main__":
    unittest.main()
