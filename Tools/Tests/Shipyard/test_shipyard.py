"""Fast orchestration tests without Blender, Unity, or live resources."""
from contextlib import redirect_stderr, redirect_stdout
import gzip
import io
import json
import os
from pathlib import Path
import struct
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "Blender"))
import shipyard


def packet(label="A", donor=None, indices=(0, 1, 2)):
    def tag(value):
        data = value.encode()
        return struct.pack("<i", len(data)) + data

    one = struct.pack("<i", 1)
    prefix = b"SND1" + one + tag("path") + tag(donor) + tag("metal") if donor else b""
    part = tag("path") + tag(label) + tag("") + tag("metal")
    body = b"KST1" + one + tag("metal") + bytes(56) + one + part + bytes(12)
    geometry = struct.pack("<ii", 3, len(indices)) + bytes(72) + struct.pack(f"<{len(indices)}i", *indices)
    return gzip.compress(prefix + body + geometry, mtime=0)


class ShipyardTests(unittest.TestCase):
    def setUp(self):
        checkout = TemporaryDirectory(prefix="test shipyard ")
        self.addCleanup(checkout.cleanup)
        self.root = Path(checkout.name).resolve()
        self.out = self.root / "Logs/Shipyard"
        self.models = self.root / shipyard.MODELS
        self.models.mkdir(parents=True)
        self.blender = self.root / "fake blender"
        self.blender.write_text(f"""#!{sys.executable}
import runpy, sys
assert '-noaudio' in sys.argv and '--disable-autoexec' in sys.argv
runpy.run_path(sys.argv[sys.argv.index('-P')+1])
""")
        self.blender.chmod(0o755)
        self.hulls = {
            "Variant": shipyard.Hull(None, "variant.py", donor="Base"),
            "Base": shipyard.Hull(None, "base.py", test="validate.py"),
            "Other": shipyard.Hull(None, "other.py"),
        }
        self.base = packet()
        self.variant = packet("B", "A")
        self.script("base", self.base)
        self.script("variant", self.variant, self.base)
        self.script("other", packet("C"))
        (self.root / "validate.py").write_text("pass")
        context = patch.multiple(shipyard, ROOT=self.root, SHIPS=self.hulls, __file__=str(self.blender))
        context.start()
        self.addCleanup(context.stop)

    def script(self, name, content, donor=None):
        source = f"from pathlib import Path\nassets=Path({str(shipyard.MODELS)!r})\n"
        if donor:
            source += f"assert (assets/'Base.bytes').read_bytes()=={donor!r}\n"
        (self.root / (name + ".py")).write_text(
            source + f"(assets/'{name.title()}.bytes').write_bytes({content!r})\n")

    def invoke(self, *args, expected=0):
        output = io.StringIO()
        with redirect_stdout(output), redirect_stderr(output):
            code = shipyard.main([*args, "--blender", str(self.blender)])
        self.assertEqual(code, expected, output.getvalue())
        return json.loads((self.out / "report.json").read_text())

    def test_plan_orders_donor_and_preserves_independent_hull(self):
        self.assertEqual(shipyard.plan(["variant"]), ["Base", "Variant"])
        self.assertEqual(shipyard.plan(["BASE"]), ["Base", "Variant"])
        self.assertEqual(shipyard.plan(["other"]), ["Other"])
        self.hulls["Sibling"] = shipyard.Hull(None, "unused.py", donor="Base")
        self.assertEqual(shipyard.plan(["variant"]), ["Base", "Variant", "Sibling"])
        with self.assertRaisesRegex(ValueError, "Unknown hull"):
            shipyard.plan(["typo"])
        self.hulls["Base"] = shipyard.Hull(None, "base.py", donor="Variant")
        with self.assertRaisesRegex(ValueError, "dependency"):
            shipyard.plan(["Base"])

    def test_publish_dependencies_and_reuse_unchanged_files(self):
        result = self.invoke("build", "variant")
        self.assertEqual(result["published"], ["Base", "Variant"])
        self.assertEqual((self.models / "Variant.bytes").read_bytes(), self.variant)
        self.assertFalse((self.models / "Other.bytes").exists())
        initial = (self.models / "Base.bytes").stat().st_mtime_ns
        repeat = self.invoke("build", "base")
        self.assertEqual(repeat["published"], [])
        self.assertEqual(repeat["stages"]["Base"]["reason"], "cached")
        self.script("variant", packet("E", "A"), self.base)
        update = self.invoke("build", "variant")
        self.assertEqual(update["published"], ["Variant"])
        self.assertEqual(update["stages"]["Base"]["reason"], "cached")
        self.assertEqual((self.models / "Base.bytes").stat().st_mtime_ns, initial)

    def test_changed_donor_runs_variant_and_failure_preserves_both_assets(self):
        self.invoke("build", "Base")
        self.script("base", packet("D"))
        result = self.invoke("build", "base", expected=1)
        self.assertEqual(result["stages"]["Variant"]["reason"], "donor changed")
        self.assertEqual((self.models / "Base.bytes").read_bytes(), self.base)
        self.assertEqual((self.models / "Variant.bytes").read_bytes(), self.variant)

    def test_check_reports_stale_packages_and_build_repairs_only_affected_asset(self):
        self.invoke("build")
        file = self.models / "Other.bytes"
        stale = packet("stale", indices=(0, 1, 2, 1, 2, 0))
        file.write_bytes(stale)
        result = self.invoke("check", "other", expected=1)
        self.assertEqual(result["stages"]["Other"]["delta"]["triangles"], -1)
        self.assertEqual(file.read_bytes(), stale)
        self.assertEqual(self.invoke("build")["published"], ["Other"])
        self.assertEqual(self.invoke("check")["published"], [])

    def test_bad_geometry_is_never_published(self):
        # Valid gzip header, invalid DEFLATE block type.
        corrupt = packet()[:10] + b"\x07" + packet()[11:]
        for broken in (b"not gzip", corrupt, packet(indices=(1, 2, 3)), packet(indices=(1, 2)), packet()[:-3]):
            self.script("other", broken)
            self.invoke("build", "other", expected=1)
            self.assertFalse((self.models / "Other.bytes").exists())
        self.script("variant", packet())
        self.invoke("build", "variant", expected=1)
        self.assertEqual(list(self.models.iterdir()), [])
        (self.models / "Other.bytes").write_bytes(corrupt)
        self.script("other", packet("fixed"))
        self.assertEqual(self.invoke("build", "other")["published"], ["Other"])

    def test_rollback_when_second_replace_fails(self):
        before = self.models / "Base.bytes"
        before.write_bytes(packet("previous"))
        replace = os.replace

        def fail_last(source, destination):
            if destination == self.models / "Variant.bytes":
                raise OSError("Disk full")
            return replace(source, destination)

        with patch.object(shipyard.os, "replace", side_effect=fail_last):
            self.invoke("build", "base", expected=1)
        self.assertEqual(list(self.models.iterdir()), [before])
        self.assertEqual(before.read_bytes(), packet("previous"))

    def test_failed_checks_and_concurrent_edits_block_publication(self):
        check = self.root / "validate.py"
        check.write_text("raise SystemExit(2)")
        self.invoke("build", "base", expected=1)
        self.assertEqual(list(self.models.iterdir()), [])
        check.write_text("pass")
        with patch.object(shipyard, "unity", side_effect=RuntimeError("Unity unavailable")):
            self.invoke("build", "base", "--unity", expected=1)
        self.assertEqual(list(self.models.iterdir()), [])
        live = self.models / "Variant.bytes"
        check.write_text(f"from pathlib import Path\nPath({str(live)!r}).write_bytes(b'newer')")
        self.invoke("build", "base", expected=1)
        self.assertEqual(live.read_bytes(), b"newer")


if __name__ == "__main__":
    unittest.main()
