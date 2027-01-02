"""Check the largest woody species share at each landing in woods.csv."""
import argparse
import csv
from collections import Counter
from pathlib import Path


def check(path, stage):
    sites = set()
    failures = []
    with path.open(newline="") as source:
        for row in csv.DictReader(source):
            if row["stage"] != stage or row["layer"] != "combined":
                continue
            key = (row["east"], row["north"], int(row["radius"]))
            if key in sites:
                raise ValueError(f"Repeated landing and radius {key}")
            sites.add(key)
            counts = Counter({k: int(v) for k, v in list(row.items())[10:] if int(v)})
            total = sum(counts.values())
            if total != int(row["roots"]) or len(counts) != int(row["kinds"]):
                raise ValueError(f"Inconsistent totals at {key}")
            if not total:
                print(f"{key} bare")
                continue
            leader, number = counts.most_common(1)[0]
            # Allow one indivisible stem when thirds do not divide evenly.
            if number > (total + 2) // 3:
                failures.append(f"{key} {leader} {number}/{total} ({number / total:.1%})")
    starts = {(x, z) for x, z, _ in sites}
    if len(starts) < 13 or sites != {(x, z, r) for x, z in starts for r in (50, 300, 2000)}:
        raise ValueError(f"Incomplete census for {stage}")
    print(f"{stage} across {len(starts)} starts, {len(failures)} discs over a third")
    for failure in failures:
        print(failure)
    return not failures


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("table", type=Path)
    parser.add_argument("--stage", default="all")
    args = parser.parse_args()
    raise SystemExit(0 if check(args.table, args.stage) else 1)
