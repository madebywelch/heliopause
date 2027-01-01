"""Offline source and voice budget check for the Swift crowd."""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[3]
RUNTIME = ROOT / "Assets/Heliopause/Runtime"


def source(name):
    return (RUNTIME / (name + ".cs")).read_text()


class Crowd(unittest.TestCase):
    def test_local_starts(self):
        # At 23 local sources a counted jet would block the next tripod start.
        vessel = source("VesselAudio")
        census = vessel.split("void Census()")[1].split("void Awake()")[0]
        self.assertIn("owned[i].isPlaying", census)
        self.assertIn("owner.Playing<VesselAudio.Voices", source("TripodVoices"))
        self.assertNotIn(".Own(", source("CrewVoices"))
        jets = source("DriveVoices").split("void NearbyJets")[1].split("void Valves")[0]
        self.assertIn("neighbours=child.AddComponent<AudioSource>();", jets)
        self.assertNotIn(".Own(", jets)
        self.assertIn("if(local) game.sounds.Own(source)", source("TrikeAudio"))

    def test_local_mix(self):
        settings = (ROOT / "ProjectSettings/AudioManager.asset").read_text()
        real = int(re.search(r"m_RealVoiceCount: (\d+)", settings)[1])
        crew = source("CrewVoices")
        front, tail = map(int, re.search(r"Foreground=(\d+), Release=(\d+)", crew).groups())
        self.assertIn("Level(Foreground);", crew)
        self.assertIn("Level(releasing?Release:Foreground);", crew)
        self.assertIn("voice.priority=priority;", crew)
        self.assertIn("toe.priority=priority;", crew)
        self.assertIn("Slot front=new(),tail=new();", crew)
        self.assertIn("if(kind==Kind.Boot) toe=Source();", crew)
        kinds = re.search(r"enum Kind { (.*?) }", crew)[1].split(", ")
        self.assertEqual(kinds, ["Hose", "Wheels", "Oil", "Boot", "Stone", "Fitting"])
        jets = int(re.search(r"neighbours.priority=(\d+)", source("DriveVoices"))[1])

        self.assertIn("beam=Voice(grip);", source("OreAudio"))
        self.assertIn("v.priority=outside?55:40;", source("OreAudio"))
        self.assertIn("Voice.priority=0;", source("TerrainWarning"))
        self.assertIn("gearAlarm.priority=1;", source("FlightControls"))
        # Include Unity's default and chained assignments such as door.priority=...=55.
        local = {128}
        for path in RUNTIME.glob("*.cs"):
            if path.stem in ("CrewVoices", "PictureOptions"):
                continue
            code = path.read_text()
            if path.stem == "DriveVoices":
                code = code.replace(f"neighbours.priority={jets};", "")
            for rhs in re.findall(r"\.priority\s*=(?!=)([^;]+);", code):
                local.update(map(int, re.findall(r"\b\d+\b", rhs)))
        self.assertTrue({0, 1, 40, 55, 170} <= local)
        self.assertLess(max(local), front)
        self.assertLess(front, min(tail, jets))

        # One extra source for the boot toe in each bank. Stress even the
        # lowest ranked local voices, including a full mixer before crew.
        bank = len(kinds) + 1
        peers = [front]*bank + [tail]*bank + [jets]
        for count in range(real + 1):
            own = [max(local)]*count
            mixed = sorted(peers + own)[:real]
            self.assertEqual(mixed[:count], own)
        self.assertEqual(len(sorted(peers + [40]*7)[:real]), 22)


if __name__ == "__main__":
    unittest.main()
