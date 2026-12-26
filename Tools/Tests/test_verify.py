import fcntl
import json
import os
import subprocess
import shutil
import time
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

import verify


class VerificationTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name).resolve()
        cache = self.root / "Build/FlightChecks"
        cache.mkdir(parents=True)
        paths = patch.multiple(verify, ROOT=self.root, CACHE=cache)
        paths.start()
        self.addCleanup(paths.stop)
        self.lane = cache / "quick"
        self.asset = Path("Assets/flight.cs")
        for name, content in [(verify.AUDIO, "  m_Volume: 1\n"), (verify.HARNESS, "check"),
                              (verify.VERSION, "m_EditorVersion: test"), (self.asset, "ship"),
                              (verify.SETTINGS, "  productName: Heliopause\n")]:
            path = self.root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(content)
        self.before = verify.revision(self.root)
        self.files, self.digest = verify.snapshot(self.root, self.before)

    def test_rejects_unowned_locked_and_linked_directories(self):
        self.lane.mkdir()
        with self.assertRaises(ValueError):
            verify.sync(self.lane, self.files)
        (self.lane / ".flight-cache").touch()
        lock = self.lane / "Temp/UnityLockfile"
        lock.parent.mkdir()
        with lock.open("w") as owner:
            fcntl.flock(owner, fcntl.LOCK_EX)
            with self.assertRaises(RuntimeError):
                verify.sync(self.lane, self.files)
        self.assertFalse((self.lane / self.asset).exists())
        lock.unlink()
        (self.lane / "Assets").symlink_to(self.root / "Assets")
        with self.assertRaises(ValueError):
            verify.sync(self.lane, self.files)
        self.assertEqual((self.root / self.asset).read_text(), "ship")

    def test_unlocked_unity_file_after_compile_failure_does_not_block_recovery(self):
        verify.sync(self.lane, self.files)
        lock = self.lane / "Temp/UnityLockfile"
        lock.parent.mkdir()
        lock.touch()
        (self.lane / self.asset).write_text("#error")
        verify.sync(self.lane, self.files)
        self.assertEqual((self.lane / self.asset).read_text(), "ship")

    def test_cache_survives_deletion_and_only_test_copy_is_muted(self):
        verify.sync(self.lane, self.files)
        library = self.lane / "Library/cache"
        library.parent.mkdir()
        library.touch()
        (self.root / self.asset).unlink()
        files, digest = verify.snapshot(self.root, verify.revision(self.root))
        self.assertNotEqual(self.digest, digest)
        verify.sync(self.lane, files)
        self.assertTrue(library.exists())
        self.assertFalse((self.lane / self.asset).exists())
        self.assertIn("Heliopause-check-quick", (self.lane / verify.SETTINGS).read_text())
        self.assertEqual((self.root / verify.SETTINGS).read_text(), "  productName: Heliopause\n")
        self.assertEqual((self.lane / verify.INJECT).read_text(), "check")
        self.assertEqual((self.lane / verify.AUDIO).read_text(), "  m_Volume: 0\n")
        self.assertEqual((self.root / verify.AUDIO).read_text(), "  m_Volume: 1\n")

    def test_player_keeps_game_audio_and_identity_without_test_harness(self):
        (self.root / verify.BUILDER).write_text("build")
        before = verify.revision(self.root, True)
        files, digest = verify.snapshot(self.root, before)
        self.assertNotEqual(self.digest, digest)
        player = verify.CACHE / "player"
        verify.sync(player, files)
        for path in (verify.SETTINGS, verify.AUDIO):
            self.assertEqual((player / path).read_bytes(), (self.root / path).read_bytes())
        self.assertFalse((player / verify.INJECT).exists())
        self.assertEqual((player / verify.INJECT.with_name(verify.BUILDER.name)).read_text(), "build")

        def missing_app(cmd, env, timeout):
            self.assertIn("Heliopause.PlaytestBuilder.Build", cmd)
            self.assertNotIn("HELIOPAUSE_SHIP", env)
            Path(cmd[cmd.index("-logFile") + 1]).write_text("PASS built player\nPASS completed")
            return 0
        with patch.object(verify, "unity", missing_app):
            self.assertFalse(verify.run("player", files, digest, before, 5))
        self.assertIn("Invalid player", json.loads((verify.CACHE / "player.json").read_text())["error"])

    def test_snapshot_integrity_and_required_mute(self):
        (self.root / self.asset).write_text("boat")
        with self.assertRaises(RuntimeError):
            verify.snapshot(self.root, self.before)
        (self.root / verify.AUDIO).write_text("missing")
        with self.assertRaises(ValueError):
            verify.snapshot(self.root, verify.revision(self.root))

    def test_rejects_simultaneous_writers(self):
        with (verify.CACHE / "quick.lock").open("a") as handle:
            fcntl.flock(handle, fcntl.LOCK_EX)
            self.assertFalse(verify.run("quick", self.files, self.digest, self.before, 5))
        self.assertFalse(self.lane.exists())

    def test_requires_matching_inputs_clean_exit_and_positive_evidence(self):
        for code, report, edit, expected in [
            (0, "PASS step", False, "failed"),
            (0, "FAIL early\nPASS step\nPASS completed", False, "failed"),
            (1, "PASS step\nPASS completed", False, "failed"),
            (0, "PASS step\nPASS completed", False, "passed"),
            (0, "PASS step\nPASS completed", True, "superseded"),
        ]:
            def editor(cmd, env, timeout):
                if edit:
                    (self.root / self.asset).write_text("new")
                Path(cmd[cmd.index("-logFile") + 1]).write_text(report)
                return code
            with patch.object(verify, "unity", editor):
                ok = verify.run("quick", self.files, self.digest, self.before, 5)
            self.assertEqual(ok, expected == "passed")
            result = json.loads((verify.CACHE / "quick.json").read_text())
            self.assertEqual(result["state"], expected)

    def test_watch_coalesces_edits_and_does_not_queue_fast_checks_behind_replays(self):
        script = self.root / "Tools/Tests/verify.py"
        shutil.copy(verify.__file__, script)
        editor = self.root / "fake-editor"
        editor.write_text("""#!/bin/sh
while [ $# -gt 0 ]; do
    case "$1" in
        -logFile) shift; log=$1 ;;
        -projectPath) shift; project=$1 ;;
    esac
    shift
done
cd "$project" || exit 1
cat Assets/flight.cs >> ../$(basename "$project").seen
while [ "$(basename "$project")" = surveyor ] && [ ! -f ../release ]; do sleep 0.1; done
echo 'PASS step' > "$log"
echo 'PASS completed' >> "$log"
""")
        editor.chmod(0o700)
        child = subprocess.Popen([sys.executable, script, "all", "--watch"],
                                 env=dict(os.environ, UNITY_EDITOR=str(editor)), stdout=subprocess.DEVNULL)

        def seen(lane, value):
            path = verify.CACHE / (lane + ".seen")
            until = time.monotonic() + 8
            while time.monotonic() < until:
                if path.exists() and path.read_text() == value:
                    return
                time.sleep(.05)
            self.fail(f"Missing {value} in {path}")

        try:
            seen("surveyor", "ship")
            seen("quick", "ship")
            for word in ("boat", "raft", "deck"):
                (self.root / self.asset).write_text(word)
            seen("quick", "shipdeck")
            seen("surveyor", "ship")
            (verify.CACHE / "release").touch()
            seen("surveyor", "shipdeck")
        finally:
            child.terminate()
            child.wait(8)

    def test_timeout_stops_only_owned_process(self):
        with self.assertRaisesRegex(RuntimeError, "timed out"):
            verify.unity([sys.executable, "-c", "import time; time.sleep(20)"], {}, .05)


if __name__ == "__main__":
    unittest.main()
