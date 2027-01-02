"""Offline furnace traces at 30 Hz. Run with python3 test_drawer.py."""
from math import exp, log10
import unittest

from test_first_hour import source


class Drawer:
    """Stock supplies a count before Stream supplies this frame's raw slide."""
    bars = travel = -1
    speed = rings = stops = 0

    def frame(self, count, slide, dt=1/30):
        self.rings += self.bars >= 0 and count > self.bars and dt < 10
        self.bars = count
        moving = self.travel >= 0 and dt < 10 and slide != self.travel
        self.stops += moving and slide == 1
        self.travel = slide
        target = 4*slide*(1-slide) if moving else 0
        self.speed += max(-16*dt, min(16*dt, target-self.speed))
        return self.speed

    def stroke(self, count, frames):
        return [self.frame(count, i/33) for i in frames]


class DrawerSound(unittest.TestCase):
    def test_runtime_contract(self):
        maker = source("MakerSound")
        for line in ("moving=travel>=0 && dt<10 && slide!=travel;",
                     "settled=moving && slide==1;", "travel=slide;",
                     "landed=bars>=0 && count>bars;", "bool ring=landed && dt<10;",
                     "float target=moving ? 4*travel*(1-travel) : 0;",
                     "speed=MoveTowards(speed,target,dt*16);",
                     'stop=Resources.Load<AudioClip>("Ship/FurnaceStop");',
                     "if(settled && stop) note.Strike(stop,.16f);"):
            self.assertIn(line, maker)
        self.assertLess(maker.index("settled=moving"), maker.index("travel=slide;"))
        self.assertIn("dt/1.1f", source("MakerFurnace"))
        self.assertIn("if(fresh) dt=1000", source("MakerModel"))

    def test_one_and_grouped_batches(self):
        d = Drawer()
        d.frame(0, 0, 1000)
        for count in (1, 2, 3):
            self.assertEqual(d.frame(count, 0), 0)
        self.assertEqual((d.rings, d.stops), (3, 0))
        for count, expected in ((3, 1), (4, 2)):
            if expected == 2:
                self.assertGreater(max(d.stroke(count, range(32, -1, -1))), .99)
            for _ in range(90):
                self.assertEqual(d.frame(count, 0), 0)
            self.assertEqual(d.stops, expected-1)
            self.assertGreater(max(d.stroke(count, range(1, 34))), .99)
            self.assertEqual(d.frame(count, 1), 0)
            self.assertEqual((d.rings, d.stops), (count, expected))

    def test_taken_during_pour(self):
        d = Drawer()
        d.frame(0, 0)
        for i in range(100):
            self.assertEqual(d.frame(int(i < 45), 0), 0)
        self.assertEqual((d.rings, d.stops), (1, 0))

    def test_power_loss_resume_or_reverse(self):
        for resume in (True, False):
            d = Drawer()
            d.frame(1, 0)
            d.stroke(1, range(1, 17))
            self.assertGreater(d.speed, .99)
            d.stroke(1, [16]*2)
            self.assertEqual((d.speed, d.stops), (0, 0))
            d.stroke(int(resume), range(17, 34) if resume else range(15, -1, -1))
            self.assertEqual((d.rings, d.stops), (0, int(resume)))

    def test_loaded_full(self):
        d = Drawer()
        d.frame(6, 1, 1000)
        d.frame(6, 1)
        d.frame(5, 1)
        self.assertEqual((d.rings, d.stops, d.speed), (0, 0, 0))

    def test_closed_wall(self):
        maker = source("MakerSound")
        for fragment in ("new Hearing.Passage(true,21,0)", "gain=Cabin*path.Gain",
                         "drawerWall.cutoffFrequency=driveWall.cutoffFrequency=path.Cutoff",
                         "drive.volume=gain*.16f*speed", "note.volume=gain"):
            self.assertIn(fragment, maker)
        self.assertAlmostEqual(20*log10(10**(-.05*21)), -21)
        self.assertLess(160+21840*exp(-21/5.2), 550)


if __name__ == "__main__":
    unittest.main(verbosity=2)
