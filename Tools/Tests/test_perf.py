import contextlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

from Perf import perf


def recording(ships):
    state = {"renderPass": 1, "subPassIndex": 0, "vertexLayout": 1, "renderState": 1}
    variants = []
    for name in [*ships, "warmed"]:
        variants.append({"first": {"Hash": name}, "second": {
            "shaderName": name, "shaderAssetGUID": name, "shaderAssetLocalIdentifierInFile": 1,
            "subShaderIndex": 0, "passIndex": 0, "keywordNames": "",
            "graphicsStateInfoSet": [] if name == "warmed" else [state],
        }})
    return json.dumps({"m_VariantInfoMap": variants,
                       "m_VertexLayoutInfoMap": [{"first": 1, "second": {}}],
                       "m_RenderStateMap": [{"first": 1, "second": {}}],
                       "m_RenderPassInfoMap": [{"first": 1, "second": {"subPassCount": 1, "subPasses": []}}]})


def names(path):
    return [v["second"]["shaderName"] for v in json.loads(Path(path).read_text())["m_VariantInfoMap"]]


class Survey(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.asset = self.root / perf.PIPELINES
        self.asset.parent.mkdir(parents=True)
        self.first = self.root / perf.FIRST
        self.previous = recording(["previous"])
        self.asset.write_text(self.previous)
        self.first.write_text(self.previous)
        binary = self.root / "Contents/MacOS/test-player"
        binary.parent.mkdir(parents=True)
        binary.touch()
        self.out = self.root / "out"
        self.ships = []

    def record(self, failure=None):
        survey = []

        def player(cmd, *, env, timeout, **options):
            ship = env["HELIOPAUSE_SHIP"]
            previous = env.get("HELIOPAUSE_PERF_STATES")
            self.assertEqual(names(previous) if previous else [], survey + ["warmed"] if survey else [])
            self.ships.append(ship)
            survey.append(ship)
            if ship == "Dray" and (failure == "timeout" or failure is None and timeout < 1550):
                raise subprocess.TimeoutExpired(cmd, timeout)
            out = Path(env["HELIOPAUSE_PERF"])
            log = "PERF recording True\nPERF PASS\nPERF 2 variants, 1 states, saved True\n"
            if ship == "Swift":
                self.assertEqual(env["HELIOPAUSE_PERF_LEGS"], "start,survey")
                self.assertEqual(env["HELIOPAUSE_PERF_CONTINUE"], "1")
                log += "PERF aboard True ship Swift\n"
                if failure != "no return":
                    log += "PERF aboard again True ship Swift\n"
                if failure != "missing walk":
                    (out / "Walk.graphicsstate").write_text(recording([] if failure == "no draws" else self.ships))
                survey.append("scan")
                if failure == "wrong ship":
                    log = log.replace("Swift", "Kestrel")
            else:
                self.assertNotIn("HELIOPAUSE_PERF_CONTINUE", env)
                self.assertIn("crash", env["HELIOPAUSE_PERF_LEGS"].split(","))
            if ship == "Dray" and failure == "trace":
                log = log.replace("recording True", "recording False")
            if ship == "Dray" and failure == "exception":
                log += "NullReferenceException: test\n"
            if ship == "Kestrel" and failure == "pass":
                log = log.replace("PERF PASS", "")
            if ship == "Turnstone" and failure == "save":
                log = log.replace("saved True", "saved False")
            (out / "player.log").write_text(log)
            state = "" if ship == "Swift" and failure == "empty" else recording(survey)
            (out / "Pipelines.graphicsstate").write_text(state)

        with patch.dict(os.environ, {"HELIOPAUSE_PERF_WARM": "1"}), \
                patch.object(perf, "slot", return_value=contextlib.nullcontext()), \
                patch.object(perf.subprocess, "run", side_effect=player), \
                patch.object(perf, "report"):
            perf.survey(self.root, self.out, self.root)

    def test_interrupted_capture_keeps_last_good_list(self):
        with self.assertRaises(subprocess.TimeoutExpired):
            self.record("timeout")
        self.assertEqual(self.asset.read_text(), self.previous)
        self.assertEqual(self.first.read_text(), self.previous)

    def test_bad_capture_cannot_seed_the_next_ship(self):
        for failure, ship in (("trace", "Dray"), ("pass", "Kestrel"), ("wrong ship", "Swift"), ("no return", "Swift"),
                              ("missing walk", "Swift"), ("no draws", "Swift"),
                              ("exception", "Dray"), ("empty", "Swift"), ("save", "Turnstone")):
            with self.subTest(failure=failure):
                self.ships = []
                self.out = self.root / failure
                with self.assertRaisesRegex(RuntimeError, ship):
                    self.record(failure)
                self.assertEqual(self.asset.read_text(), self.previous)
                self.assertEqual(self.first.read_text(), self.previous)
                self.assertEqual(self.ships[-1], ship)

    def test_starter_and_slow_dray_both_in_the_final_list(self):
        self.record()
        # Both lists also cover Swift's night approach and exit.
        night = names(Path(perf.__file__).with_name("night.json"))
        self.assertEqual(names(self.asset), ["Swift", "scan", "Kestrel", "Dray", "Turnstone", "warmed", *night])
        self.assertEqual(self.asset.read_bytes(), (self.out / "Turnstone/Pipelines.graphicsstate").read_bytes())
        # What was only built and never drawn is no part of the first minute.
        self.assertEqual(names(self.first), ["Swift", *night])

    def test_each_state_warms_with_its_own_subpass_last(self):
        def state(chain, index):
            return {"renderPass": chain, "subPassIndex": index}
        passes = [{"first": 10, "second": {"subPassCount": 1, "subPasses": ["only", "", "", ""]}},
                  {"first": 20, "second": {"subPassCount": 3, "subPasses": ["depth", "scene", "blit", ""]}}]
        states = [state(10, 0), state(10, -1), state(20, 0), state(20, 1), state(20, 1), state(20, 2)]
        found = perf.aligned({"m_VariantInfoMap": [{"second": {"graphicsStateInfoSet": states}}], "m_RenderPassInfoMap": passes})
        chains = {entry["first"]: entry["second"] for entry in found["m_RenderPassInfoMap"]}
        ends = []
        for s in found["m_VariantInfoMap"][0]["second"]["graphicsStateInfoSet"]:
            chain = chains[s["renderPass"]]
            self.assertEqual(len(chain["subPasses"]), 4)
            ends.append(chain["subPasses"][chain["subPassCount"] - 1])
        self.assertEqual(ends, ["only", "only", "depth", "scene", "scene", "blit"])
        self.assertEqual(len(chains), 4)
        self.assertEqual(json.dumps(perf.aligned(found)), json.dumps(found))


if __name__ == "__main__":
    unittest.main()
