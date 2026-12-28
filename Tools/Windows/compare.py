#!/usr/bin/env python3
"""compare.py A B : compares two files of GroundProbe.cs, one from each platform, kind by kind."""
import struct
import sys
from collections import defaultdict

# Metres that two players may stand apart before anybody can see it. CrewDoor.cs refuses a guest beyond 0.01.
LIMIT = .01


def rows(path):
    for line in open(path, encoding="utf-8-sig"):
        line = line.rstrip("\r\n")
        if line.startswith("#"):
            print(f"{path}: {line[:300]}")
        elif line:
            yield line


def value(kind, bits):
    if kind == "f":
        return struct.unpack(">f", bytes.fromhex(bits))[0]
    if kind == "d":
        return struct.unpack(">d", bytes.fromhex(bits))[0]
    return None


def main(a, b):
    a, b = list(rows(a)), list(rows(b))
    print(f"{len(a)} and {len(b)} rows")
    stats = defaultdict(lambda: [0, 0, 0.])
    fatal = len(a) != len(b)
    for n, (one, two) in enumerate(zip(a, b)):
        first, second = one.split(), two.split()
        k = next((i for i, word in enumerate(first) if word in ("f", "d", "i", "s")), 0)
        name = " ".join(first[:k]) or first[0]
        if first[:k + 1] != second[:k + 1]:
            print(f"The files part at row {n}: {one[:120]} | {two[:120]}")
            fatal = True
            break
        row = stats[name]
        row[0] += 1
        if one == two:
            continue
        x, y = (value(w[k], w[k + 1]) for w in (first, second)) if first[k] in "fd" else (None, None)
        if x == y and x is not None:
            continue
        row[1] += 1
        if x is None or y is None:
            fatal = True
            if row[1] < 4:
                print(f"DIFFERENT {name}: {one[:160]} | {two[:160]}")
        else:
            row[2] = max(row[2], abs(x - y))
    for name, (count, differ, worst) in sorted(stats.items()):
        print(f"{name:24} {count:7} rows {differ:6} differ in a bit   largest gap {worst:.3g}")
        if name.startswith(("height", "survey", "dug")) and worst > LIMIT:
            fatal = True
    print("DIFFERENT PLANETS" if fatal else "THE SAME PLANETS")
    return fatal


if __name__ == "__main__":
    sys.exit(main(*sys.argv[1:3]))
