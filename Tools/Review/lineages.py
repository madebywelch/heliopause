"""Add the Unity family study and synchronized wind replay to an exported gallery."""
import argparse
from collections import defaultdict
import csv
import json
import math
from pathlib import Path
import re
from serve import atomic_write


def publish(source, root, trees=None):
    catalog = root / "catalog.js"
    header, sep, payload = catalog.read_text().partition("=")
    if not sep or header.strip() != "window.REVIEW":
        raise ValueError("Expected an exported Heliosphere catalog")
    views = json.loads(payload.strip().removesuffix(";"))
    lookup = {v["id"]: v for v in views}
    rows = json.loads((source / "lineages.json").read_text())
    families = defaultdict(list)
    for row in rows:
        key = row["species"]
        if not re.fullmatch("[a-zA-Z]+", key) or row["world"] not in ("Vesper", "Ochre"):
            raise ValueError("Unexpected species or world")
        families[key.lower()].append(row)
    if len(families) != 8:
        raise ValueError("Expected eight species")
    if trees and rows != json.loads((trees / "lineages.json").read_text()):
        raise ValueError("Tree footage and family portraits use different lineages")
    files = {}

    def media(name, directory=source):
        path = directory / name
        if not path.is_file() or not path.stat().st_size:
            raise ValueError(f"Missing render {path}")
        if directory != source:
            name = "canopy-" + name
        files[name] = path
        return "media/" + name

    for key, group in families.items():
        group.sort(key=lambda r: r["index"])
        if ([r["index"] for r in group] != [0, 1, 2]
                or len({(r["world"], r["species"], r["parentSeed"]) for r in group}) != 1
                or len({r["varietySeed"] for r in group}) != 3
                or len({r[k] for r in group for k in ("seed", "siblingSeed")}) != 6):
            raise ValueError(f"Inconsistent ancestry for {key}")
        view = lookup[key]
        prefix = group[0]["world"] + "-" + group[0]["species"]
        view.update(src=media(prefix + ".png"), relatives=[], source="Unity · shared camera and light",
                    line="From left to right, " + ", ".join(r["name"] for r in group) + ".")
        for r in group:
            label = r["name"].removesuffix(view["name"]).strip() or r["name"]
            base = prefix + "-" + str(r["index"])
            ident = key + "-" + str(r["index"])
            for sibling in (False, True):
                suffix = "-sibling" if sibling else ""
                detail = "Second population" if sibling else "First population"
                view["relatives"].append(dict(
                    id=ident + suffix, name=r["name"], short=label, sibling=sibling, population=detail,
                    pair=ident if sibling else ident + "-sibling", src=media(base + suffix + ".png"),
                    context=r["world"] + " / " + r["habitat"], line=r["trait"] + " · " + detail,
                    terms=[["Species", view["name"]], ["Variety", r["name"] + ". " + r["trait"] + "."],
                           ["Habitat", r["habitat"]], ["Population", "Two local forms inherit the same variety traits."]]
                    + view["terms"][:2]))
    lookup["grass"].update(src=media("grass-compare.mp4"), name="Ribbon Sedge in wind",
                           line="Earlier motion on the left, wind-driven motion on the right. Both use the same gust.",
                           source="Unity · matched geometry, camera and wind", pair=None)
    if trees:
        for clip, species, index, title in (("squall", "tidewillow", 2, "in rain"),
                                             ("breeze", "crownspire", 0, "in a dry breeze")):
            plant = families[species][index]
            with (trees / (clip + ".tsv")).open() as stream:
                speeds = [math.hypot(float(r["windX"]), float(r["windZ"]))
                          for r in csv.DictReader(stream, delimiter="\t")]
            if len(speeds) != 150 or not all(map(math.isfinite, speeds)):
                raise ValueError(f"Expected five seconds of wind at 30 fps for {clip}")
            lookup[clip].update(src=media(clip + ".mp4", trees), thumb=media(clip + ".png", trees),
                                name=plant["name"] + " " + title, source="Unity · 5 seconds · Silent",
                                context=f'{plant["world"]} / {min(speeds):.1f} to {max(speeds):.1f} m/s')
    # Publish the manifest last so a new page can resolve every URL it receives.
    for name, path in files.items():
        dest = root / "media" / name
        data = path.read_bytes()
        if not dest.is_file() or dest.read_bytes() != data:
            atomic_write(dest, data)
    payload = ("window.REVIEW = " + json.dumps(views, indent=2, ensure_ascii=False) + ";\n").encode()
    if catalog.read_bytes() != payload:
        atomic_write(catalog, payload)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("gallery", type=Path)
    parser.add_argument("--trees", type=Path, help="Output of the matching --trees-only capture")
    opts = parser.parse_args()
    publish(opts.source, opts.gallery, opts.trees)
