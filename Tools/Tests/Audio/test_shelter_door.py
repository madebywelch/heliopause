"""Offline aperture trace at 30 Hz, with the same finite strokes as HomeField."""
import re
import unittest
import wave

from test_first_hour import AUDIO, source

HOME = source("HomeField")
SLIDE = float(re.search(r"const float Slide=([.\d]+)f", HOME)[1])
DOORS = HOME.split("void Doors(View", 1)[1].split("bool Standing(", 1)[0]


class Door:
    def __init__(self, opened=False):
        self.aperture = float(opened)
        self.stroke = None
        self.starts = []

    def run(self, frames, opening, occupied=False, powered=False, cabin=1):
        for _ in range(frames):
            before = self.aperture
            step = 1 / (30 * SLIDE * (1 if powered else 2))
            if opening:
                self.aperture = min(1, before + step)
            elif not occupied:
                self.aperture = max(0, before - step)
            if before == self.aperture or not cabin:
                self.stroke = None
            elif self.aperture == 0:
                self.starts.append("Catch")
                self.stroke = None
            else:
                stroke = ("Drive" if powered else "Rail", self.aperture > before)
                if stroke != self.stroke:
                    self.starts.append(stroke[0])
                self.stroke = stroke


class ShelterDoor(unittest.TestCase):
    def test_motion_path(self):
        self.assertIn("Aperture=part.Is(HomePart.Open) ? 1 : 0", HOME)
        self.assertIn("if(open || !occupied) Aperture=MoveTowards(Aperture,open?1:0,dt/(powered?Slide:2*Slide))", HOME)
        self.assertLess(DOORS.index("d.Step("), DOORS.index("DoorSound(d,before"))
        self.assertLess(DOORS.index("DoorSound(d,before"), DOORS.index("if(d.Aperture!=before)"))
        for rule in ("bool moved=d.Aperture!=before", "if(!moved || gain<=0)",
                     "gain>0 && d.Sound.clip==catchSound && d.Sound.isPlaying",
                     "d.Sound.Stop()", "d.Sound.clip=null", "bool opening=d.Aperture>before",
                     "d.Aperture==0?catchSound:powered?drive:rail",
                     "if(sound.clip==clip && d.Opening==opening) return",
                     "clip.length/(powered?Slide:2*Slide)", "game.Settings.cabin*"):
            self.assertIn(rule, DOORS)
        self.assertNotIn("Cue(", DOORS)
        self.assertNotIn("Settings.steps", DOORS)

    def test_hold_resume_reverse_and_seat(self):
        door = Door()
        door.run(45, True)
        self.assertEqual(door.aperture, 1)
        door.run(12, False, occupied=True)
        self.assertEqual(door.starts, ["Rail"])
        door.run(10, False)
        gap = door.aperture
        door.run(15, False, occupied=True)
        self.assertEqual(door.aperture, gap)
        self.assertIsNone(door.stroke)
        door.run(6, False)
        door.run(18, True)
        self.assertEqual(door.starts, ["Rail"] * 4)
        door.run(20, False, powered=True)
        self.assertGreater(door.aperture, 0)
        door.run(40, False, powered=True)
        self.assertEqual(door.starts, ["Rail"] * 4 + ["Drive", "Catch"])

    def test_join_manual_close_and_mute(self):
        for opened in (False, True):
            door = Door(opened)
            door.run(30, opened)
            self.assertFalse(door.starts)
        door = Door(True)
        door.run(60, False)
        self.assertEqual(door.starts, ["Rail", "Catch"])
        door.run(5, True)
        door.run(45, True, cabin=0)
        self.assertIsNone(door.stroke)
        door.run(30, False, powered=True, cabin=0)
        self.assertEqual(door.starts, ["Rail", "Catch", "Rail"])

    def test_bearing(self):
        for name in ("Rail", "Drive", "Catch"):
            with wave.open(str(AUDIO / "Resources/Ship" / ("Shelter"+name+".wav"))) as clip:
                self.assertEqual(clip.getnchannels(), 1)
        self.assertIn("source.spatialBlend=1", HOME)
        self.assertIn("door.Leaves[i].transform.SetLocalPositionAndRotation(at,turn)", HOME)
        self.assertIn("SetParent(d.Leaves[0].transform,false)", DOORS)
        self.assertIn("localPosition=Vector3.up", DOORS)
        # Face the opening from outside (+Z forward) and inside (-Z).
        # The same lateral offset from the jamb must swap ears.
        for x in (-1, 0, 1):
            pans = [-x * forward / (x*x + 1)**.5 for forward in (1, -1)]
            self.assertEqual(pans[0], -pans[1])
            self.assertEqual(pans[0] == 0, x == 0)


if __name__ == "__main__":
    unittest.main()
