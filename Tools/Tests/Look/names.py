#!/usr/bin/env python3
"""names.py SOURCE PROJECT [VIEWS]: stop a run that asks for a view nobody wrote.

Reads the scripts that render.sh added to PROJECT. A view name stands there as a
string, or is put together from strings, as "shade-"+way.name is. Without VIEWS
it prints every string that could be a whole name.
"""
import difflib
import re
import sys
from pathlib import Path

STRING = re.compile(r'"((?:[^"\\\n]|\\.)*)"')
WORD = re.compile(r"-?[a-z0-9]+(?:[-.][a-z0-9]+)*-?")
# A run that asks StartsWith("dig-trial") reads the words behind it by itself.
FAMILY = re.compile(r'(?:StartsWith|Contains)\("([a-z0-9]+-[a-z0-9-]+)"')
ANIMAL = re.compile(r'\bName="([A-Z][a-z]+)"')
# OreViews.cs builds ores-ochre-rareearth-main from world, ore and main.
SHOWPIECES = re.compile(r"\bShowpieces\s*=\s*\{(.*?)\};", re.S)
SHOWPIECE = re.compile(r'\((\d+),"(\w+)",(true|false)\)')
WORLD = re.compile(r'^\s*\("([A-Z]+)", \d+, 0x', re.M)
ORE = re.compile(r"(?:ores|ore-cut)-")


def added(source, project):
    for folder in ("Editor", "Runtime"):
        for path in sorted((project / "Assets/Heliopause" / folder).glob("*.cs")):
            if not (source / "Assets/Heliopause" / folder / path.name).exists():
                yield path.read_text(encoding="utf-8-sig")


def ores(text, worlds):
    """The names that the table in OreViews.cs supports, in the way Ores() builds them."""
    for table in SHOWPIECES.findall(text):
        for prefix in ("ores", "ore-cut"):
            yield prefix + "-any"
            for world, ore, main in SHOWPIECE.findall(table):
                yield f"{prefix}-{worlds[int(world)]}-{ore}".lower() + ("-main" if main == "true" else "")


def read(source, project):
    """All strings, and those that a name can begin with."""
    found, stems = set(), set()
    worlds = WORLD.findall((source / "Assets/Heliopause/Runtime/OceanWorld.cs").read_text(encoding="utf-8-sig"))
    for text in added(source, project):
        for string in STRING.findall(text):
            # What stands between the holes of an interpolated string counts as well.
            found.update(p for p in re.split(r"\{[^{}]*\}", string) if WORD.fullmatch(p))
        found.update(ores(text, worlds))
        stems.update(FAMILY.findall(text))
    for path in (source / "Assets/Heliopause/Runtime").glob("Fauna*.cs"):
        stems.update(name.lower() for name in ANIMAL.findall(path.read_text(encoding="utf-8-sig")))
    stems.update(f[:-1] for f in found if f.endswith("-") and f[0] != "-")
    return found, stems


def known(name, found, stems):
    if name in found or name in stems or re.fullmatch(r"[0-9.]+", name):
        return True
    # Ores() passes without a picture when its table lacks the combination.
    if ORE.match(name):
        return False
    parts = {f.strip("-") for f in found}
    words = name.split("-")
    ends = {i for i in range(1, len(words)) if "-".join(words[:i]) in stems}
    for i in range(1, len(words)):
        if i in ends:
            ends.update(j for j in range(i + 1, len(words) + 1)
                        if (w := "-".join(words[i:j])) in parts or re.fullmatch("[0-9]+m?", w))
    return len(words) in ends


def main():
    found, stems = read(Path(sys.argv[1]), Path(sys.argv[2]))
    whole = sorted(f for f in found if f[0].isalpha() and f[-1] != "-")
    if len(sys.argv) < 4:
        print("\n".join(whole))
        return 0
    asked = re.sub(r"^(legacy:|relief:)?(bare:)?", "", sys.argv[3])
    views = asked.split(",")
    # HomeViews.Run selects these PrinterOrder scenarios by the entire request.
    # home-order itself uses Wanted and can still be combined with other views.
    separate = {"home-furnace", "home-furnace-ready", "home-furnace-paused", "home-workshop-mark", "home-quests", "home-quest-keys",
                "home-attributes", "home-oil-plan", "home-copper-plan"}
    if len(views) > 1 and separate.intersection(views):
        print(f"LOOK FAIL run each view separately with HELIOPAUSE_LOOK_VIEWS set to one name: {asked}")
        return 1
    # What follows a slash or a colon chooses parts inside one view.
    wrong = [n for n in views if asked and not known(re.split("[/:]", n)[0], found, stems)]
    for name in wrong:
        near = difflib.get_close_matches(name, whole, 3)
        print(f"LOOK FAIL no view is called '{name}'." + (f" Close: {', '.join(near)}" if near else ""))
    return 1 if wrong else 0


if __name__ == "__main__":
    sys.exit(main())
