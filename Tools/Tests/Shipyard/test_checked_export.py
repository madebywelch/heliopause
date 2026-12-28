"""Exercise the export transaction and, with BLENDER set, real packed hull failures."""
from contextlib import redirect_stdout
import gzip
import io
import json
import os
from pathlib import Path
import struct
import subprocess
import sys
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest
from unittest.mock import patch

BLENDER = Path(__file__).resolve().parents[2] / "Blender"
sys.path.insert(0, str(BLENDER))
from parts import checked_export


class ExportTests(unittest.TestCase):
    def setUp(self):
        workspace = TemporaryDirectory(prefix="check hull ")
        self.addCleanup(workspace.cleanup)
        self.out = Path(workspace.name).resolve() / "Assets"
        self.out.mkdir()
        self.ship = self.out / "Swift.bytes"
        self.ship.write_bytes(b"previous")
        self.plan = self.out / "SwiftPlan.json"

    def build(self, status, message):
        with patch.dict(sys.modules, bpy=SimpleNamespace(app=SimpleNamespace(binary_path="blender"))):
            with patch.object(subprocess, "Popen") as launch:
                launch.return_value.__enter__.return_value = SimpleNamespace(
                    stdout=io.StringIO(message), returncode=status)
                with redirect_stdout(io.StringIO()), checked_export.staged("Swift", self.out) as folder:
                    (folder / self.ship.name).write_bytes(b"candidate")
                    (folder / self.plan.name).write_bytes(b"plan")

    def test_rejects_failed_or_incomplete_check_even_if_blender_exits_zero(self):
        for code, log in ((1, "CLOSED"), (0, "FAIL"), (0, "")):
            with self.assertRaisesRegex(RuntimeError, "Swift"):
                self.build(code, log)
            self.assertEqual([self.ship], list(self.out.iterdir()))
            self.assertEqual(self.ship.read_bytes(), b"previous")

    def test_replaces_both_after_success(self):
        self.build(0, "CLOSED\nBlender quit")
        self.assertEqual(self.ship.read_bytes(), b"candidate")
        self.assertEqual(self.plan.read_bytes(), b"plan")

    def test_rollback_on_partial_write(self):
        replace = Path.replace

        def fail_on_plan(source, target):
            if target == self.plan:
                raise OSError("disk full")
            return replace(source, target)

        with patch.object(Path, "replace", fail_on_plan), self.assertRaises(OSError):
            self.build(0, "CLOSED")
        self.assertEqual(self.ship.read_bytes(), b"previous")
        self.assertFalse(self.plan.exists())

    def test_partial_models_stay_outside_game(self):
        with self.assertRaisesRegex(ValueError, "--out"):
            with checked_export.staged("Swift", self.out, partial=True):
                self.fail("started a partial export into Unity")
        with checked_export.staged("Swift", self.out.parent / "scratch", partial=True) as folder:
            self.assertTrue(folder.is_dir())


@unittest.skipUnless(os.getenv("BLENDER"), "Set BLENDER to run the geometry regressions")
class BlenderTests(unittest.TestCase):
    def setUp(self):
        workspace = TemporaryDirectory(prefix="test hull ")
        self.addCleanup(workspace.cleanup)
        self.folder = Path(workspace.name)

    def check(self, *args):
        return subprocess.run([os.environ["BLENDER"], "-b", "-noaudio", "--factory-startup",
                               "--disable-autoexec", "--python-exit-code", "1", "-P",
                               BLENDER / "parts/seams.py", "--", "--res", self.folder, *args],
                              capture_output=True, text=True, timeout=60)

    def test_reports_all_missing_ships_and_discovers_future_plans(self):
        (self.folder / "HeronPlan.json").write_text("{}")
        result = self.check("--all")
        self.assertNotEqual(0, result.returncode)
        for name in ("Dray", "Heron", "Kestrel", "Swift", "Turnstone"):
            self.assertIn("FAIL " + name, result.stdout)

    @staticmethod
    def triangles(offset):
        def tag(value):
            return struct.pack("<i", len(value)) + value

        single = struct.pack("<i", 1)
        prefix = b"KST1" + single + tag(b"metal") + bytes(56) + single
        part = tag(b"Hull") + tag(b"plate") + tag(b"") + tag(b"metal") + bytes(12)
        vertices = b"".join(struct.pack("<6f", x, y, z, 0, 0, 1) for z in (0, offset)
                            for x, y in ((0, 0), (1, 0), (0, 1)))
        return gzip.compress(prefix + part + struct.pack("<ii", 6, 6) + vertices + struct.pack("<6i", *range(6)))

    def test_unenclosed_seat_fails_without_waiting_for_room_rays(self):
        (self.folder / "Test.bytes").write_bytes(self.triangles(2))
        eye = dict(x=.3, y=.3, z=1)
        box = dict(center=eye, size=dict(x=1, y=1, z=2))
        plan = dict(ship=dict(name="Test"), rooms=[dict(name="Cab", boxes=[box])],
                    seats=[dict(name="Pilot", eye=eye)])
        (self.folder / "TestPlan.json").write_text(json.dumps(plan))
        result = self.check("Test")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("Pilot eye", result.stdout + result.stderr)

    def test_disconnected_triangles_fail_the_process(self):
        file = self.folder / "Test.bytes"
        for offset in (2.0, 0.0):
            file.write_bytes(self.triangles(offset))
            result = self.check("--files", file, "--only", "joints")
            if offset:
                self.assertNotEqual(result.returncode, 0)
                self.assertIn("FAIL every piece", result.stdout)
            else:
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertIn("CLOSED", result.stdout)


if __name__ == "__main__":
    unittest.main()
