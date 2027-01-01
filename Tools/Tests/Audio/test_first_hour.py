"""Offline First iron to Copper by air check. Run with python3."""
from array import array
from math import log10
from pathlib import Path
import re
import sys
import unittest
import wave

GAME = Path(__file__).resolve().parents[3] / "Assets/Heliopause"
AUDIO = GAME / "Audio"


def source(name):
    return (GAME / "Runtime" / (name + ".cs")).read_text()


def loudest_tenth(path):
    """Max 100 ms RMS, including quiet padding for a shorter contact."""
    with wave.open(str(path)) as clip:
        assert clip.getsampwidth() == 2
        samples = array("h", clip.readframes(clip.getnframes()))
        if sys.byteorder != "little":
            samples.byteswap()
        width = clip.getframerate() // 10 * clip.getnchannels()
    total = peak = sum(x*x for x in samples[:width])
    for old, new in zip(samples, samples[width:]):
        total += new*new - old*old
        peak = max(total, peak)
    return 10 * log10(peak / width / 32768**2)


class FirstHour(unittest.TestCase):
    def test_contacts(self):
        # Same reference as MinuteViews.Fall inside the near distance.
        vessel = source("VesselAudio")
        home = source("HomeField")
        maker = source("MakerSound")
        cable = source("HomeYard")

        def gain(code, pattern):
            match = re.search(pattern, code)
            self.assertIsNotNone(match, pattern)
            return float(match[1])

        answer = gain(vessel, r"const float Answer=([.\d]+)f")

        def takes(stem, scale, count=3, folder="Ship", first=False):
            levels = []
            for i in range(1, count+1):
                base = AUDIO / "Resources" / folder
                name = stem if count == 1 else stem + str(i)
                if first and i == 1:
                    base, name = AUDIO, stem
                levels.append(loudest_tenth(base / (name + ".wav")) + 20*log10(.85*scale))
            if __name__ == "__main__":
                print(stem, round(.85*scale, 4), [round(x, 1) for x in levels])
            return levels

        def neighbours(name, *groups):
            levels = sum(groups, [])
            self.assertLessEqual(max(levels)-min(levels), 6, (name, levels))

        neighbours("Swift hatch", takes("HatchOpen", answer, first=True),
                   takes("HatchClose", gain(vessel, r"door.clip==hatchClose\?([.\d]+)f"), first=True))
        neighbours("shelter door", takes("LeafOpen", gain(home, r"open\?([.\d]+)f:.*f\);")),
                   takes("LeafClose", gain(home, r"open\?[.\d]+f:([.\d]+)f\);")))
        neighbours("cable and switches",
                   takes("TripodRelease", gain(cable, r"CableAsk.Take=>([.\d]+)f"), 1, "Outdoors"),
                   takes("TripodPlug", gain(cable, r"CableAsk.Connect=>([.\d]+)f"), 1, "Outdoors"),
                   takes("Relay", answer, first=True), takes("Release", answer, first=True))
        neighbours("handling", takes("CargoLatch", answer), takes("CargoSet", answer),
                   takes("OrePack", gain(vessel, r"pack.Strike\(hit,([.\d]+)f"), folder="Suit"))
        neighbours("gear", takes("GearUp", answer, 1, "Flight"),
                   takes("GearLatch", answer*gain(vessel, r"carriage.Strike\(latches.Next\(\),([.\d]+)f")))
        neighbours("first pour, drawer and repeated bars",
                   takes("FurnaceBar", gain(maker, r"rang\?([.\d]+)f"), 1),
                   takes("FurnacePour", gain(maker, r"poured\?[^:]+:([.\d]+)f"), 1),
                   takes("FurnaceBar", gain(maker, r"rang\?[^:]+:([.\d]+)f"), 1))

    def test_generated_contacts(self):
        # Reference 100 ms RMS at unity from MakerSound.Struck and OreFlight.Knock.
        # A full-strength single lump should sit beside the box, as should the chime.
        for file, pattern, rms in [
            ("MakerSound", r"note.volume=([.\d]+)f", -10.7),
            ("OreBox", r"voice.Strike\(knocks.*?,([.\d]+)f\*game.Settings.cues", -18.3),
        ]:
            match = re.search(pattern, source(file))
            self.assertIsNotNone(match, file)
            level = rms + 20*log10(.85*float(match[1]))
            self.assertLessEqual(abs(level + 28.3), 6, file)

    def test_routes(self):
        # A bare PlayOneShot is invisible to the minutes trace.
        for file, calls in {
            "Expedition": ["sounds.Hatch(open)"],
            "HomeYard": ["CableAsk.Take=>pullOut", "CableAsk.Connect=>plugIn", "Cue(clip,where,gain,workshop:true)"],
            "HomeField": ["Cue(setting.Next(),where,VesselAudio.Answer,3.6f,workshop:true)", "Cue(latching.Next(),where,VesselAudio.Answer,3.6f,workshop:true)", "source.volume=1", "source.Strike("],
            "MakerSound": ["note.Strike(relay,VesselAudio.Answer)", "work.Play()", "note.Strike(chime)"],
            "MakerPrinter": ["Finish()"],
            "Inventory": ["LampClick("],
            "VesselAudio": ["claw.volume=1", "handling.volume=1", "GripSound((on?relays:released).Next())", "Cue(carriage,gearTurn", "Handle((secured?clamp:stow).Next())"],
            "LoadSlings": ["sounds.Cargo(false)", "game.Clamp(done>row.Clack)"],
            "OreBox": ["sounds.OreLanded()", "sounds.Cargo(false)", "voice.Strike(knocks"],
        }.items():
            for call in calls:
                self.assertIn(call, source(file), file + " lost " + call)


if __name__ == "__main__":
    unittest.main()
