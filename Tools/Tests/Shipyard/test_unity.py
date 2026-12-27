"""Run with python3 -m unittest Tools.Tests.Shipyard.test_unity from the repository."""
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

from Tools.Tests.Shipyard import verify as qa


class ShipChecks(unittest.TestCase):
    def setUp(self):
        context = tempfile.TemporaryDirectory()
        self.addCleanup(context.cleanup)
        self.root = Path(context.name).resolve()
        self.cache = self.root / "cache"
        self.output = self.root / "results"
        self.candidates = self.root / "previews"
        self.candidates.mkdir()
        for name, data in (
            (qa.flight.VERSION, "m_EditorVersion: test"),
            (qa.flight.AUDIO, "  m_Volume: 1"),
            (qa.flight.SETTINGS, "  productName: Heliopause"),
            *((name, "harness") for name in qa.INJECT),
            (qa.MODELS / "Kestrel.bytes", "original"),
            (qa.MODELS / "Sounder.bytes", "ship"),
        ):
            path = self.root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(data)

    def test_silent_copy_one_overlay_and_warm_reset(self):
        with self.assertRaisesRegex(ValueError, "No Kestrel"):
            qa.snapshot(self.root, self.candidates)
        (self.candidates / "Sounder.bytes").write_bytes(b"new")
        files, _ = qa.snapshot(self.root, self.candidates)
        for target in qa.INJECT.values():
            self.assertEqual(files[target], b"harness")
        self.assertEqual(files[qa.MODELS / "Kestrel.bytes"], b"original")
        self.assertEqual(files[qa.MODELS / "Sounder.bytes"], b"new")
        self.assertEqual(files[qa.flight.AUDIO], b"  m_Volume: 0")
        self.assertEqual((self.root / qa.flight.AUDIO).read_text(), "  m_Volume: 1")
        with qa.exclusive(self.cache):
            project = self.cache / "shipyard"
            qa.sync(project, files)
            self.assertIn("Heliopause-check-shipyard", (project / qa.flight.SETTINGS).read_text())
            qa.sync(project, qa.snapshot(self.root, None)[0])
            self.assertEqual((project / qa.MODELS / "Sounder.bytes").read_bytes(), b"ship")

    def test_reject_busy_and_unowned_projects(self):
        with qa.exclusive(self.cache):
            with self.assertRaisesRegex(RuntimeError, "Another ship check"), qa.exclusive(self.cache):
                self.fail("duplicate cache lock")
        self.output.mkdir()
        with self.assertRaisesRegex(ValueError, "unowned"):
            qa.sync(self.output, {})
        with self.assertRaisesRegex(ValueError, "outside Assets"):
            qa.run(self.root, self.root / "Assets", self.cache, None, 5)

    def test_bad_compile_cannot_reuse_previous_success(self):
        self.output.mkdir()
        (self.output / "unity.log").write_text(qa.COMPLETE)
        (self.output / "Kestrel-ramp.png").write_bytes(b"prior")
        def fail(command, env, timeout):
            stage = Path(env["HELIOPAUSE_CAPTURES"])
            self.assertNotEqual(stage, self.output)
            self.assertIn("-disable-audio", command)
            (stage / "unity.log").write_text("error CS0000: failed")
            (stage / "Kestrel-ramp.png").write_bytes(b"partial")
            return 1
        with patch.object(qa.flight, "unity", fail), self.assertRaisesRegex(RuntimeError, "CS0000"):
            qa.run(self.root, self.output, self.cache, None, 5)
        report = json.loads((self.output / "shipyard-qa.json").read_text())
        self.assertEqual(report["state"], "failed")
        self.assertNotIn("images", report)
        self.assertEqual((self.output / "Kestrel-ramp.png").read_bytes(), b"prior")

    def test_missing_or_unchanged_images_and_socket_failure(self):
        log = self.root / "unity.log"
        log.write_text("Unhandled exception during build: invalid length for domain sockets")
        with self.assertRaisesRegex(RuntimeError, "shorter TMPDIR"):
            qa.evidence(self.root, 1)
        log.write_text(qa.COMPLETE)
        with self.assertRaisesRegex(RuntimeError, "pressure boundary checks for Kestrel"):
            qa.evidence(self.root, 0)
        self.record_passes(log)
        with patch.object(qa, "SHIPS", (*qa.SHIPS, "NewShip")):
            with self.assertRaisesRegex(RuntimeError, "pressure boundary checks for NewShip"):
                qa.evidence(self.root, 0)
        for ship in qa.SHIPS:
            for view in qa.VIEWS:
                (self.root / f"{ship}-{view}.png").write_bytes(b"\x89PNG\r\n\x1a\nIEND\xae\x42\x60\x82")
        with self.assertRaisesRegex(RuntimeError, "Sounder-bay.png"):
            qa.evidence(self.root, 0)
        for view in qa.HOLD_VIEWS:
            (self.root / f"Sounder-{view}.png").write_bytes((self.root / "Kestrel-ramp.png").read_bytes())
        with self.assertRaisesRegex(RuntimeError, "identical"):
            qa.evidence(self.root, 0)

    def test_changed_ship_numbers_are_named_and_kept(self):
        kept = self.root / "kept"
        for folder in (kept, self.output):
            folder.mkdir()
        for ship in qa.SHIPS:
            (kept / f"{ship}.txt").write_text(f"ship {ship}\nmass 1\n")
            (self.root / f"{ship}.txt").write_text(f"ship {ship}\nmass 1\n")
        qa.compare_records(self.root, kept, self.output)
        with self.assertRaisesRegex(RuntimeError, "Missing record of Kestrel"):
            qa.compare_records(self.root, kept, self.output)
        for ship in qa.SHIPS:
            (self.root / f"{ship}.txt").write_text(f"ship {ship}\nmass {1 + (ship == 'Sounder')}\n")
        with self.assertRaisesRegex(RuntimeError, "^Sounder was 'mass 1' and is now 'mass 2'"):
            qa.compare_records(self.root, kept, self.output)
        self.assertIn("mass 2", (self.output / "Sounder.txt").read_text())

    def record_passes(self, log):
        log.write_text("\n".join([qa.COMPLETE, *(f"PASS {s} {what}" for s in qa.SHIPS for what in ("pressure boundaries","main engines"))]))

    def test_gate_captures_change_and_enter_report(self):
        self.record_passes(self.root / "unity.log")
        for ship in qa.SHIPS:
            for view in qa.VIEWS + (qa.HOLD_VIEWS if ship == "Sounder" else ()):
                (self.root / f"{ship}-{view}.png").write_bytes(
                    b"\x89PNG\r\n\x1a\n" + view.encode() + b"IEND\xae\x42\x60\x82")
        _, images = qa.evidence(self.root, 0)
        self.assertIn("Sounder-cargo-seal.png", images)
        (self.root / "Sounder-cargo-passage.png").write_bytes((self.root / "Sounder-cargo-forward.png").read_bytes())
        with self.assertRaisesRegex(RuntimeError, "cargo-forward and cargo-passage views are identical"):
            qa.evidence(self.root, 0)


if __name__ == "__main__":
    unittest.main()
