import contextlib
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

from Perf import perf


class Survey(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.asset = self.root / perf.PIPELINES
        self.asset.parent.mkdir(parents=True)
        self.asset.write_text("previous")
        binary = self.root / "Contents/MacOS/test-player"
        binary.parent.mkdir(parents=True)
        binary.touch()
        self.out = self.root / "out"
        self.ships = []

    def record(self, failure=None):
        def player(cmd, *, env, timeout, **options):
            ship = env["HELIOPAUSE_SHIP"]
            previous = env.get("HELIOPAUSE_PERF_STATES")
            self.assertEqual(Path(previous).read_text().split() if previous else [], self.ships)
            self.ships.append(ship)
            if ship == "Sounder" and (failure == "timeout" or failure is None and timeout < 1550):
                raise subprocess.TimeoutExpired(cmd, timeout)
            out = Path(env["HELIOPAUSE_PERF"])
            log = "PERF recording True\nPERF PASS\nPERF 2 variants, 1 states, saved True\n"
            if ship == "Swift":
                self.assertEqual(env["HELIOPAUSE_PERF_LEGS"], "start,survey")
                log += "PERF aboard True ship Swift\n"
                if failure == "wrong ship":
                    log = log.replace("Swift", "Kestrel")
            else:
                self.assertIn("crash", env["HELIOPAUSE_PERF_LEGS"].split(","))
            if ship == "Dray" and failure == "trace":
                log = log.replace("recording True", "recording False")
            if ship == "Sounder" and failure == "exception":
                log += "NullReferenceException: test\n"
            if ship == "Kestrel" and failure == "pass":
                log = log.replace("PERF PASS", "")
            if ship == "Turnstone" and failure == "save":
                log = log.replace("saved True", "saved False")
            (out / "player.log").write_text(log)
            state = "" if ship == "Swift" and failure == "empty" else " ".join(self.ships)
            (out / "Pipelines.graphicsstate").write_text(state)

        with patch.dict(os.environ, {"HELIOPAUSE_PERF_WARM": "1"}), \
                patch.object(perf, "slot", return_value=contextlib.nullcontext()), \
                patch.object(perf.subprocess, "run", side_effect=player), \
                patch.object(perf, "report"):
            perf.survey(self.root, self.out, self.root)

    def test_interrupted_capture_keeps_last_good_list(self):
        with self.assertRaises(subprocess.TimeoutExpired):
            self.record("timeout")
        self.assertEqual(self.asset.read_text(), "previous")

    def test_bad_capture_cannot_seed_the_next_ship(self):
        for failure, ship in (("trace", "Dray"), ("pass", "Kestrel"), ("wrong ship", "Swift"),
                              ("exception", "Sounder"), ("empty", "Swift"), ("save", "Turnstone")):
            with self.subTest(failure=failure):
                self.ships = []
                self.out = self.root / failure
                with self.assertRaisesRegex(RuntimeError, ship):
                    self.record(failure)
                self.assertEqual(self.asset.read_text(), "previous")
                self.assertEqual(self.ships[-1], ship)

    def test_starter_and_slow_sounder_both_in_the_final_list(self):
        self.record()
        self.assertEqual(self.asset.read_text(), "Swift Kestrel Sounder Dray Turnstone")


if __name__ == "__main__":
    unittest.main()
