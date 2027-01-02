"""Trace a vesper-woods ship view in a revision 4 WOOD_CENSUS output folder.

Counts accepted roots in horizontal sectors, before terrain occlusion, vertical
range correction and fading. 382 m is an upper bound on crown range.
"""
import argparse
import csv
import gzip
import math
from collections import Counter
from pathlib import Path


def root(x, z):
    # OceanWorld.SiteSeed for default Vesper, then FloraField.RootOffset
    # for tree cells. Double precision suffices for metre-wide range bins.
    mask = 0xffffffff
    h = (0x486579dd + 1597334677*x + 2798796415*z) & mask
    h = ((h ^ (h >> 16)) * 0x7feb352d) & mask
    h = ((h ^ (h >> 15)) * 0x846ca68b) & mask
    h = (h ^ (h >> 16) ^ 0xa341316c) or 1
    for cell in (x, z):
        h ^= (h << 13) & mask
        h ^= h >> 17
        h ^= (h << 5) & mask
        yield (cell + .1 + .8 * (h >> 8) / 16777216) * 64 / 14


def trace(folder, seed, bearing):
    with (folder / "woods.csv").open(newline="") as source:
        table = csv.DictReader(source)
        site = next(row for row in table if row["seed"] == seed and
                    row["stage"] == "stack" and row["layer"] == "combined" and
                    row["radius"] == "2000")
        names = table.fieldnames[10:]
    east, north = float(site["east"]), float(site["north"])
    shrubs = {"Rushbrush", "Skirtleaf", "Burrowbush", "Knifefan"}
    # HillFromLanding's ship camera is offset (+4,-22) m. Stay within
    # the complete part of the disc even on the far side of the camera.
    ends = (240, 320, 382, 500, 600, 900, 1600, 1970)
    widths = (3, 10, 20, 40)
    counts = Counter()
    totals = Counter()
    with gzip.open(folder / "beds.csv.gz", "rt", newline="") as source:
        for row in csv.DictReader(source):
            if row["seed"] != seed:
                continue
            name = names[int(row["stack"])]
            totals[name] += 1
            x, z = root(int(row["x"]), int(row["z"]))
            x -= east + 4
            z -= north - 22
            angle = abs((math.degrees(math.atan2(x, z)) - bearing + 180) % 360 - 180)
            distance = math.hypot(x, z)
            for end in ends:
                if distance < end:
                    for width in widths:
                        if angle <= width:
                            counts[end, width, name in shrubs] += 1
                    break
    if any(totals[name] != int(site[name]) for name in names):
        raise ValueError("Root census and landing table disagree")
    print("metres trees/shrubs", *(f"±{width}°" for width in widths))
    for start, end in zip((0,) + ends, ends):
        print(f"{start}-{end}", *(f"{counts[end,w,False]}/{counts[end,w,True]}" for w in widths))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    parser.add_argument("seed")
    parser.add_argument("bearing", type=float)
    trace(**vars(parser.parse_args()))
