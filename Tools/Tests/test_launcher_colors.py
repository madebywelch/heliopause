"""Verify that both native launchers use the same sRGB values as the game."""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[2]
ROLES = {"hull", "porcelain", "rain", "sounding", "cabin", "flare"}


class LauncherColors(unittest.TestCase):
    def palette(self, path, pattern):
        declarations = re.findall(pattern, (ROOT / path).read_text(), re.MULTILINE)
        colors = {role.lower(): value.upper() for role, value in declarations}
        self.assertEqual(set(colors), ROLES, path)
        self.assertEqual(len(declarations), len(ROLES), f"Duplicate role in {path}")
        return colors

    def test_match_game(self):
        game = self.palette(
            "Assets/Heliopause/Runtime/CabinLight.cs",
            r"^\s*internal const int (\w+)Rgb\s*=\s*0x([0-9A-Fa-f]{6});",
        )
        for path, pattern in [
            ("Tools/Updater/src/draw.rs", r"^const (\w+):\s*\[u8;\s*3\]\s*=\s*rgb\(0x([0-9A-Fa-f]{6})\);"),
            ("Tools/Launcher/Launcher.swift", r"^\s*static let (\w+)\s*=\s*rgb\(0x([0-9A-Fa-f]{6})\)"),
        ]:
            with self.subTest(path=path):
                self.assertEqual(self.palette(path, pattern), game)


if __name__ == "__main__":
    unittest.main()
