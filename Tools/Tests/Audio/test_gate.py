# /// script
# dependencies = ["numpy", "scipy", "soundfile>=0.13", "onnxruntime", "espeakng-loader"]
# ///
"""uv run Tools/Tests/Audio/test_gate.py"""
import ctypes as ct
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

import espeakng_loader
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "Audio"))
import gate
import master

RATE = 48000
T = np.arange(RATE) / RATE


def tone(hz):
    return .2 * np.sin(2 * np.pi * hz * T)


def check(y, **clip):
    return gate.inspect(y.reshape(len(y), -1), RATE, "Example", clip)


class Gate(unittest.TestCase):
    def test_faults(self):
        hit = tone(340) * np.minimum(1, 200 * T) * np.exp(-12 * T)
        click = hit.copy()
        click[24000] += .05
        step = hit.copy()
        step[17111:21111] += .03
        floor = hit + np.random.default_rng(5).normal(0, .008, len(T))
        floor[-480:] *= np.linspace(1, 0, 480)
        for rule, y in [
            ("invalid", hit * 0), ("edge", hit + .01), ("dc", hit + .01),
            ("clip", np.clip(10 * hit, -1, 1)), ("click", click), ("click", step),
            ("attack", tone(340) * np.exp(-12*T)), ("tail", tone(340)),
            ("late", np.roll(hit, 2400)), ("repeat", hit + np.roll(hit, 24000)),
            ("floor", floor), ("hum", tone(60)), ("whine", tone(6500)), ("birdie", tone(14000)),
            ("mono", np.column_stack((hit, hit))),
        ]:
            with self.subTest(rule=rule):
                self.assertIn(rule, check(y, spatial=True))
        self.assertEqual(check(hit), {})
        gulps = hit + np.roll(hit, 24000)
        self.assertNotIn("repeat", check(gulps, phrase=True))
        self.assertIn("late", check(np.roll(hit, 2400), phrase=True))

    def test_peak_and_loop(self):
        intersample = .97 * np.sin(np.pi / 4 + 2 * np.pi * 12000 * T)
        self.assertLess(np.max(intersample), .7)
        self.assertIn("tp", check(intersample))
        loop = .2 * np.cos(2 * np.pi * 300 * T)
        self.assertIn("join", check(loop * (1 + T), loop=True))
        self.assertIn("seam-level", check(loop * (1 + 5*T), loop=True))
        self.assertIn("seam-spectrum", check(loop * T + tone(1600) * (1-T), loop=True))
        self.assertEqual(check(loop, loop=True), {})

    def test_retry(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            clip = dict(file="Test.wav", prompt="one tap", channels=1, seconds=1,
                        variants=3, peakDb=-6, loudDb=-22)
            target = root / "Test2.wav"
            target.write_bytes(b"old")
            calls = []

            def take(recipe, index, secret):
                calls.append(index)
                source = master.request_path(recipe, index)
                hit = tone(340) * np.minimum(1, 200 * T) * np.exp(-12 * T)
                master.write(source, hit[:, None] if index == 4 else np.zeros((RATE, 1)))
                return source, 0

            with (patch.object(master, "AUDIO", root), patch.object(master.generate, "TAKES", root),
                  patch.object(master.generate, "key", return_value=""), patch.object(master.generate, "take", take)):
                clip["take"] = 2
                with self.assertRaisesRegex(SystemExit, "every take rejected"):
                    master.master(clip, 1, root)
                self.assertEqual(calls, [7, 10, 13, 16, 19])
                self.assertEqual(target.read_bytes(), b"old")
                del clip["take"]
                master.master(clip, 1, root)
                self.assertEqual(calls[5:], [1, 4])
                # A list names one slot per variant and tries no other. Slot 4 is already here.
                del calls[:]
                clip["take"] = [0, 4, 0]
                master.master(clip, 1, root)
                clip["take"] = [0, 5, 0]
                with self.assertRaisesRegex(SystemExit, "every take rejected"):
                    master.master(clip, 1, root)
                self.assertEqual(calls, [5])
                self.assertEqual(target.read_bytes()[:4], b"RIFF")

    def test_vorbis_rejection(self):
        with tempfile.TemporaryDirectory() as temp:
            folder = Path(temp)
            source = folder / "bad.wav"
            master.write(source, np.tile(tone(6500), 7)[:, None])
            clip = dict(file="Fan.wav", loop=True, seconds=7, channels=1)
            result, reason = master.candidate(clip, "Fan", source, folder, .1)
            self.assertIsNone(result)
            self.assertIn("whine", reason)
            self.assertTrue((folder / "bad.ogg").is_file())

    def test_content(self):
        synth = espeakng_loader.load_library()
        rate = synth.espeak_Initialize(2, 0, espeakng_loader.get_data_path().encode(), 0)
        samples = []

        @ct.CFUNCTYPE(ct.c_int, ct.c_void_p, ct.c_int, ct.c_void_p)
        def capture(data, count, events):
            if count:
                samples.append(ct.string_at(data, 2 * count))
            return 0

        synth.espeak_SetSynthCallback(capture)
        synth.espeak_SetVoiceByName(b"en-us")
        phrase = b"This is an unexpected voice in the recording."
        synth.espeak_Synth(phrase, ct.c_size_t(len(phrase)+1), 0, 1, 0, 0, None, None)
        synth.espeak_Terminate()
        x = np.frombuffer(b"".join(samples), "<i2")[:, None] / 32768
        self.assertIn("voice", gate.inspect(x, rate, "Example", {}))
        chord = sum(tone(hz) for hz in (220, 277, 330, 440))
        self.assertIn("music", check(np.tile(chord * np.exp(-3*T), 4)))


if __name__ == "__main__":
    unittest.main()
