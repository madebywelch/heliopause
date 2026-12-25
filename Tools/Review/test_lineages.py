import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from lineages import publish


class LineageTest(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.source = self.root / "renders"
        self.source.mkdir()
        self.trees = self.root / "trees"
        self.trees.mkdir()
        (self.root / "media").mkdir()
        self.catalog = self.root / "catalog.js"
        species = ["Tidewillow", "Rainfern", "LanternMat", "RibbonSedge",
                   "CrownSpire", "ShieldCoral", "AmberCushion", "SpearReed"]
        self.rows = []
        views = [dict(id=key, clip=True) for key in ("grass", "squall", "breeze")]
        for n, name in enumerate(species):
            views.append(dict(id=name.lower(), name=name, terms=[]))
            world = "Vesper" if n < 4 else "Ochre"
            base = world + "-" + name
            (self.source / (base + ".png")).write_bytes(b"family")
            for i in range(3):
                self.rows.append(dict(species=name, index=i, world=world, habitat="Ridges",
                                      parentSeed=n, varietySeed=i, seed=2*i, siblingSeed=2*i+1,
                                      name=f"Ridge {i} {name}", trait="Narrow fronds"))
                for suffix in (".png", "-sibling.png"):
                    (self.source / f"{base}-{i}{suffix}").write_bytes(b"portrait")
        (self.source / "grass-compare.mp4").write_bytes(b"replay")
        for key in ("squall", "breeze"):
            (self.trees / (key + ".tsv")).write_text("windX\twindZ\n" + "3\t4\n" * 150)
            for suffix in (".png", ".mp4"):
                (self.trees / (key + suffix)).write_bytes(b"tree")
        for folder in (self.source, self.trees):
            (folder / "lineages.json").write_text(json.dumps(self.rows))
        self.original = "window.REVIEW = " + json.dumps(views) + ";"
        self.catalog.write_text(self.original)

    def test_paired_routes_stable_on_republish(self):
        publish(self.source, self.root, self.trees)
        once = self.catalog.read_text()
        publish(self.source, self.root, self.trees)
        self.assertEqual(self.catalog.read_text(), once)
        views = json.loads(once.partition("=")[2].strip().removesuffix(";"))
        relatives = {r["id"]: r for view in views for r in view.get("relatives", [])}
        self.assertEqual(len(relatives), 48)
        for key, entry in relatives.items():
            other = relatives[entry["pair"]]
            self.assertEqual(other["pair"], key)
            self.assertNotEqual(other["sibling"], entry["sibling"])
            self.assertTrue((self.root / entry["src"]).is_file())
        self.assertIn("5.0 to 5.0 m/s", views[1]["context"])

    def test_missing_replay_leaves_gallery_intact(self):
        (self.trees / "breeze.mp4").unlink()
        with self.assertRaisesRegex(ValueError, "Missing render"):
            publish(self.source, self.root, self.trees)
        self.assertEqual(self.catalog.read_text(), self.original)
        self.assertFalse(list((self.root / "media").iterdir()))

    def test_reject_inconsistent_population_or_tree_capture(self):
        self.rows[1]["seed"] = self.rows[0]["seed"]
        (self.source / "lineages.json").write_text(json.dumps(self.rows))
        with self.assertRaisesRegex(ValueError, "different lineages"):
            publish(self.source, self.root, self.trees)
        with self.assertRaisesRegex(ValueError, "Inconsistent ancestry"):
            publish(self.source, self.root)
        self.assertEqual(self.catalog.read_text(), self.original)
