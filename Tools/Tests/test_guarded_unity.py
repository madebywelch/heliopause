import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

import guarded_unity
import verify


class ShellTests(unittest.TestCase):
    def test_blocked_process_never_executes(self):
        with tempfile.TemporaryDirectory() as home, patch.dict(os.environ, HOME=home), \
                patch.object(sys, "platform", "darwin"), patch.object(os, "execvp") as execute, \
                patch.object(subprocess, "check_output", return_value="/Games/Heliopause"):
            with self.assertRaisesRegex(RuntimeError, "Heliopause is open"):
                guarded_unity.main(["editor", "-batchmode", "-projectPath", home])
            with self.assertRaisesRegex(SystemExit, "batch command"):
                guarded_unity.main(["editor"])
            with self.assertRaisesRegex(SystemExit, "-projectPath"):
                guarded_unity.main(["editor", "-batchmode"])
            self.assertFalse((Path(home) / verify.SEARCH).exists())
            execute.assert_not_called()

    def test_editor_inherits_pid_arguments_lock_and_exit_status(self):
        driver = """
import os, sys, guarded_unity
sys.platform = 'darwin'
guarded_unity.verify.subprocess.check_output = lambda *a, **kw: '/sbin/launchd'
print(os.getpid(), flush=True)
guarded_unity.main(sys.argv[1:])
"""
        editor = """
import os, sys, verify
sys.platform = 'darwin'
verify.subprocess.check_output = lambda *a, **kw: '/sbin/launchd'
print(os.getpid())
print(sys.argv[1:])
try:
    with verify.unity_slot():
        sys.exit(1)
except RuntimeError as exc:
    print(exc)
    sys.exit(73)
"""
        with tempfile.TemporaryDirectory() as home, patch.dict(os.environ, HOME=home):
            args = ["-batchmode", "-projectPath", home, "-logFile", "a path with spaces"]
            result = subprocess.run([sys.executable, "-B", "-c", driver, sys.executable, "-B", "-c", editor, *args],
                                    text=True, cwd=Path(__file__).parent, capture_output=True, timeout=5)
            self.assertEqual(result.returncode, 73, result.stderr)
            before, after, received, error = result.stdout.splitlines()
            self.assertEqual(before, after)
            self.assertEqual(received, str(args))
            self.assertIn("Another Heliopause check", error)
            self.assertEqual((Path(home) / verify.SEARCH).read_text(), "indexOnEditorStartup = false\n")
            with patch.object(sys, "platform", "darwin"), patch.object(subprocess, "check_output", return_value="ps"):
                with verify.unity_slot() as fd:
                    self.assertIsNotNone(fd)


if __name__ == "__main__":
    unittest.main()
