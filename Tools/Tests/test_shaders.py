"""Guard the shader variants that were left out because the game never asks for them.

Each keyword doubles the time to compile a shader. A light with a cookie, or a scene
without fog, would now be drawn wrongly instead of slowly, so it fails here first.
"""
from pathlib import Path
import re
import unittest

ASSETS = Path(__file__).resolve().parents[2] / "Assets"
GAME = ASSETS / "Heliopause"


def files(suffix):
    return sorted(p for p in GAME.rglob("*" + suffix) if "Editor" not in p.parts)


class Variants(unittest.TestCase):
    def test_fog_stays_on(self):
        scene = (ASSETS / "Scenes/Heliopause.unity").read_text()
        self.assertIn("m_Fog: 1", scene)
        self.assertIn("m_FogMode: 3", scene)
        for path in files(".cs"):
            for value in re.findall(r"RenderSettings\.fog\s*=\s*([^;]+);", path.read_text()):
                self.assertEqual("true", value.strip(), f"{path.name}: our shaders have no variant without fog. Set the density to 0.")
            self.assertNotIn("RenderSettings.fogMode", path.read_text(), path.name)

    def test_fog_is_a_constant_in_our_shaders(self):
        for path in files(".shader"):
            text = path.read_text()
            self.assertNotRegex(text, r"multi_compile_fog|/Fog\.hlsl", f"{path.name}: define FOG_EXP2 1 instead, half the variants")
            if "DistanceFog.hlsl" in text or "FOG_EXP2" in text:
                self.assertIn("#define FOG_EXP2 1", text, path.name)
                # URP reads the define once, in the first include that holds DistanceFog.hlsl.
                first = min(text.find(name) for name in ("/Lighting.hlsl", "/DistanceFog.hlsl") if name in text)
                self.assertLess(text.index("#define FOG_EXP2 1"), first, f"{path.name}: define FOG_EXP2 before the includes")

    def test_no_light_has_a_cookie(self):
        scene = (ASSETS / "Scenes/Heliopause.unity").read_text()
        self.assertEqual({"{fileID: 0}"}, set(re.findall(r"m_Cookie: (.*)", scene)))
        for path in files(".cs"):
            self.assertNotRegex(path.read_text(), r"\.cookie\s*=", f"{path.name}: add _LIGHT_COOKIES to HullSurface and SuitSurface")


if __name__ == "__main__":
    unittest.main()
