import contextlib
import os
import fcntl
import json
import plistlib
import subprocess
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
        for name, content in [(verify.AUDIO, "  m_Volume: 1\n"), (verify.HARNESS, "check"), (verify.DRAY, "dray"),
                              (verify.VERSION, "m_EditorVersion: test"), (self.asset, "ship"),
                              (verify.SETTINGS, "  productName: Heliopause\n"), *((path, "ores") for path in verify.BESIDE)]:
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
        self.assertTrue(all((self.lane / path).read_text() == "ores" for path in verify.BESIDE.values()))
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
            self.assertTrue({"-batchmode", "-nographics", "-disable-audio"} <= set(cmd))
            self.assertNotIn("HELIOPAUSE_SHIP", env)
            Path(cmd[cmd.index("-logFile") + 1]).write_text("PASS built player\nPASS completed")
            return 0
        with patch.object(verify, "unity", missing_app):
            self.assertFalse(verify.run("player", files, digest, before, 5))
        self.assertIn("Invalid player", json.loads((verify.CACHE / "player.json").read_text())["error"])

    def test_player_requires_an_explicit_matching_private_name_and_strict_signature(self):
        (self.root / verify.BUILDER).write_text("build")

        def build(cmd, env, timeout):
            app = Path(env["PLAYTEST_APP"])
            self.assertEqual(app.name, "Heliopause.app")
            binary = app / "Contents/MacOS" / product
            binary.parent.mkdir(parents=True)
            binary.touch(mode=0o755)
            (app / "Contents/Info.plist").write_bytes(plistlib.dumps({"CFBundleExecutable": product}))
            Path(cmd[cmd.index("-logFile") + 1]).write_text("PASS built player\nPASS completed")
            return 0

        def run(*args):
            (self.root / verify.SETTINGS).write_text(f"  productName: {product}\n")
            with patch.object(sys, "argv", ["verify.py", "player", *args]):
                return verify.main()

        with patch.object(verify, "unity", side_effect=build) as unity, patch.object(verify.signal, "signal"), \
                patch.object(subprocess, "run") as signature:
            signature.return_value.returncode = 0
            product = "Foam0123456789abcdef"
            self.assertEqual(run("--private-product", "Other"), 1)
            unity.assert_not_called()
            self.assertEqual(run(), 1)
            signature.assert_not_called()
            self.assertEqual(run("--private-product", product), 0)
            receipt = json.loads((verify.CACHE / "player.json").read_text())
            self.assertEqual(receipt["privateProduct"], product)
            app = Path(receipt["app"])
            signature.assert_called_once_with(["codesign", "--verify", "--deep", "--strict", app])
            signature.return_value.returncode = 1
            self.assertEqual(run("--private-product", product), 1)
            product = "Heliopause"
            self.assertEqual(run(), 1)
            signature.return_value.returncode = 0
            self.assertEqual(run(), 0)
            self.assertEqual(signature.call_count, 4)

    def test_private_product_only_allows_isolated_player_names(self):
        (self.root / verify.BUILDER).write_text("build")
        with patch.object(verify, "unity") as unity, patch.object(verify.signal, "signal"), \
                patch.object(sys, "argv", ["verify.py", "quick", "--private-product", "Foam"]), \
                patch.object(sys, "stderr"):
            with self.assertRaises(SystemExit) as exit_code:
                verify.main()
            self.assertEqual(exit_code.exception.code, 2)
            for name in ("", "Heliopause", "heliopause", "../Foam", "/tmp/Foam", "a/b", "a\\b", "a:b"):
                with self.subTest(name=name), patch.object(sys, "argv", ["verify.py", "player", "--private-product", name]):
                    (self.root / verify.SETTINGS).write_text(f"  productName: {name}\n")
                    self.assertEqual(verify.main(), 1)
            unity.assert_not_called()

    def test_private_player_requires_a_local_declared_executable(self):
        app = self.root / "Heliopause.app"
        binary = app / "Contents/MacOS/Foam"
        binary.parent.mkdir(parents=True)
        info = app / "Contents/Info.plist"
        executable = plistlib.dumps({"CFBundleExecutable": "Foam"}, fmt=plistlib.FMT_BINARY)
        with patch.object(subprocess, "run") as signature:
            def reject():
                with self.assertRaisesRegex(RuntimeError, "Invalid player"):
                    verify.check_player(app, "Foam")
                signature.assert_not_called()

            info.write_bytes(executable)
            reject()
            binary.touch(mode=0o644)
            reject()
            binary.chmod(0o755)
            signature.return_value.returncode = 0
            verify.check_player(app, "Foam")
            signature.assert_called_once_with(["codesign", "--verify", "--deep", "--strict", app])
            signature.reset_mock()
            for data in (b"invalid", b"<plist>", b"<?xml version='1.0' encoding='invalid'?><plist/>",
                         b"<plist><date>not a date</date></plist>", plistlib.dumps([]), plistlib.dumps({}),
                         plistlib.dumps({"CFBundleExecutable": 3}), plistlib.dumps({"CFBundleExecutable": "../Foam"}),
                         plistlib.dumps({"CFBundleExecutable": "Heliopause"})):
                info.write_bytes(data)
                reject()
            info.unlink()
            reject()
            sidecar = self.root / "metadata"
            sidecar.write_bytes(executable)
            info.symlink_to(sidecar)
            reject()
            info.unlink()
            info.write_bytes(executable)
            outside = self.root / "Foam"
            binary.rename(outside)
            info.write_bytes(plistlib.dumps({"CFBundleExecutable": str(outside)}))
            with self.assertRaisesRegex(RuntimeError, "Invalid player"):
                verify.check_player(app, str(outside))
            info.write_bytes(executable)
            binary.symlink_to(outside)
            reject()
            binary.unlink()
            binary.parent.rmdir()
            binary.parent.symlink_to(self.root, target_is_directory=True)
            reject()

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

    def test_watch_restarts_on_the_latest_stable_edit(self):
        seen = []

        def check(command, env, timeout):
            project = Path(command[command.index("-projectPath") + 1])
            seen.append((project.name, (project / self.asset).read_text()))
            if len(seen) == 2:
                for word in ("boat", "raft", "deck"):
                    (self.root / self.asset).write_text(word)
            Path(command[command.index("-logFile") + 1]).write_text("PASS step\nPASS completed")
            return 0

        with patch.object(verify, "unity", check), patch.object(verify.STOP, "wait", side_effect=[False]*5 + [True]):
            self.assertEqual(verify.watch(verify.LANES, 5), 130)
        self.assertEqual(seen, [("quick", "ship"), ("kestrel", "ship"),
                                ("quick", "deck"), ("kestrel", "deck"), ("dray", "deck")])

    def test_watch_does_not_repeat_a_blocked_run(self):
        with patch.object(verify, "run", return_value=False) as run, \
                patch.object(verify.STOP, "wait", side_effect=[False]*5 + [True]):
            self.assertEqual(verify.watch(verify.LANES, 5), 130)
        run.assert_called_once()

    def test_mac_verification_lock_across_checkouts_releases_after_failure(self):
        def concurrent_check(*args):
            with patch.object(verify, "CACHE", self.root / "other-checkout"):
                with self.assertRaisesRegex(RuntimeError, "Another Heliopause"):
                    verify.unity([], {}, 5)
            raise RuntimeError("editor failed")

        with patch.object(sys, "platform", "darwin"), patch.object(Path, "home", return_value=self.root), \
                patch.object(subprocess, "check_output", return_value="/sbin/launchd"), \
                patch.object(verify, "run_editor") as editor:
            editor.side_effect = concurrent_check
            with self.assertRaisesRegex(RuntimeError, "editor failed"):
                verify.unity([], {}, 5)
            editor.side_effect = None
            editor.return_value = 0
            self.assertEqual(verify.unity([], {}, 5), 0)

    def test_slot_exposes_lock_for_shell_wrappers(self):
        with patch.object(sys, "platform", "darwin"), patch.object(Path, "home", return_value=self.root), \
                patch.object(subprocess, "check_output", return_value="/sbin/launchd"):
            with verify.unity_slot() as fd:
                self.assertIsInstance(fd, int)
                self.assertTrue(fcntl.fcntl(fd, fcntl.F_GETFD) & fcntl.FD_CLOEXEC)
            with self.assertRaises(OSError):
                fcntl.fcntl(fd, fcntl.F_GETFD)
        with patch.object(sys, "platform", "linux"), verify.unity_slot() as fd:
            self.assertIsNone(fd)

    def test_shared_runs_overlap_up_to_the_limit_but_never_with_an_exclusive_run(self):
        with tempfile.TemporaryDirectory() as home, patch.dict(os.environ, HOME=home), \
                patch.object(sys, "platform", "darwin"), \
                patch.object(verify.subprocess, "check_output", return_value="ps"):
            with verify.unity_slot():
                with patch.dict(os.environ, HELIOPAUSE_SHARED="1"), \
                        self.assertRaisesRegex(RuntimeError, "Another Heliopause check"), verify.unity_slot():
                    pass
            with patch.dict(os.environ, HELIOPAUSE_SHARED="1"), contextlib.ExitStack() as running:
                for _ in range(verify.SLOTS):
                    running.enter_context(verify.unity_slot())
                with self.assertRaisesRegex(RuntimeError, "shared slots are taken"), verify.unity_slot():
                    pass
                with patch.dict(os.environ, HELIOPAUSE_SHARED="0"), \
                        self.assertRaisesRegex(RuntimeError, "Another Heliopause check"), verify.unity_slot():
                    pass
            with verify.unity_slot() as fd:
                self.assertIsNotNone(fd)

    def test_mac_blocks_interactive_apps_and_unavailable_process_list(self):
        with patch.object(sys, "platform", "darwin"), patch.object(Path, "home", return_value=self.root), \
                patch.object(subprocess, "check_output") as ps, patch.object(verify, "run_editor") as editor:
            for name in ("Heliopause", "Heliopause Viewer"):
                ps.return_value = f"   /Applications/{name}.app/Contents/MacOS/{name}\n"
                with self.assertRaisesRegex(RuntimeError, f"{name} is open"):
                    verify.unity([], {}, 5)
            ps.return_value = ""
            with self.assertRaisesRegex(RuntimeError, "no processes"):
                verify.unity([], {}, 5)
            ps.side_effect = subprocess.TimeoutExpired("ps", 5)
            with self.assertRaisesRegex(RuntimeError, "Cannot check"):
                verify.unity([], {}, 5)
            editor.assert_not_called()

    def test_all_checks_one_at_a_time_and_stops_if_player_opens_between_lanes(self):
        def check(command, env, timeout):
            Path(command[command.index("-logFile") + 1]).write_text("PASS step\nPASS completed")
            return 0

        with patch.object(sys, "platform", "darwin"), patch.object(Path, "home", return_value=self.root), \
                patch.object(sys, "argv", ["verify.py", "all"]), patch.object(verify.signal, "signal"), \
                patch.object(subprocess, "check_output", return_value="/Applications/Heliopause Launcher") as ps, \
                patch.object(verify, "run_editor", side_effect=check) as editor:
            self.assertEqual(verify.main(), 0)
            commands = [call.args[0] for call in editor.call_args_list]
            self.assertEqual([Path(cmd[cmd.index("-projectPath") + 1]).name for cmd in commands],
                             ["quick", "kestrel", "dray"])
            self.assertEqual([cmd[cmd.index("-executeMethod") + 1] for cmd in commands],
                             ["Heliopause.RunChecks.Smoke", "Heliopause.RunChecks.Start", "Heliopause.DrayChecks.Start"])
            self.assertEqual([call.args[1]["HELIOPAUSE_SHIP"] for call in editor.call_args_list],
                             ["Kestrel", "Kestrel", "Dray"])
            self.assertEqual(["-quit" in cmd for cmd in commands], [True, False, False])
            for lane in verify.LANES:
                project = verify.CACHE / lane
                self.assertEqual((project / "Assets/Heliopause/Runtime/DrayChecks.cs").exists(), lane == "dray")
                self.assertEqual((project / verify.INJECT).exists(), lane != "dray")
            editor.reset_mock()
            ps.side_effect = ["/sbin/launchd", "/Games/Heliopause.app/Contents/MacOS/Heliopause"]
            self.assertEqual(verify.main(), 1)
            editor.assert_called_once()
            failed = json.loads((verify.CACHE / "kestrel.json").read_text())
            self.assertIn("Heliopause is open", failed["error"])

    def test_editor_stuck_after_reporting_failure(self):
        report = self.root / "failure.txt"
        report.write_text("Invalid draw command\nstack")
        with patch.object(verify.subprocess, "Popen") as launch, \
                patch.object(verify.STOP, "wait", return_value=False), \
                patch.object(verify.time, "monotonic", side_effect=[0, 100, 159, 160]):
            child = launch.return_value
            child.poll.return_value = None
            with self.assertRaisesRegex(RuntimeError, "60s after failure.*Invalid draw command"):
                verify.run_editor(["editor"], {}, 2000, failure_report=report)
            self.assertEqual(verify.STOP.wait.call_count, 3)
            child.terminate.assert_called_once()
            child.wait.assert_called_once()

    def test_timeout_stops_only_owned_process(self):
        with self.assertRaisesRegex(RuntimeError, "timed out"):
            verify.run_editor([sys.executable, "-c", "import time; time.sleep(20)"], {}, .05)


if __name__ == "__main__":
    unittest.main()
