"""Fail when game code reads a key, the mouse or a controller outside the input layer. Needs no Unity."""
from pathlib import Path
import re
import sys

ROOT = Path(__file__).resolve().parents[3]
GAME = ROOT / "Assets/Heliopause"
LAYER = {"Hands.cs", "HandsPad.cs", "HandsMenu.cs", "HandsFeel.cs", "HandsTools.cs", "PadSigns.cs", "KeyMap.cs"}
READS = re.compile(
    r"\b(?:Keyboard|Mouse|Gamepad|Joystick|Pointer|Touchscreen)\s*\.\s*(?:current|all)\b"
    r"|UnityEngine\.InputSystem\b|\bUnityEngine\.Input\b|\bInput\.(?:Get|mouse|any|input)\w*"
    r"|\.keyCode\b|\bKeyCode\.")
# Unity's own text fields for a pilot name, an address and a line of chat listen to Tab and Enter themselves.
FIELDS = {"CrewMenu.cs", "ChatPanel.cs", "ChatComposer.cs"}


def bare(line):
    return re.sub(r'"(?:\\.|[^"\\])*"', '""', line).split("//")[0]


def only_fields(path):
    return not re.search(r"\b(?:Keyboard|Mouse|Gamepad)\b", path.read_text(errors="replace"))


def strays(root=GAME):
    for path in sorted(root.rglob("*.cs")):
        if path.name in LAYER or path.name in FIELDS and only_fields(path) or "Editor" in path.parts:
            continue
        for number, line in enumerate(path.read_text(errors="replace").splitlines(), 1):
            if READS.search(bare(line)):
                yield f"{path.relative_to(ROOT)}:{number}: {line.strip()[:120]}"


def outdated(root=ROOT / "Tools/Tests"):
    """Tests reach private methods by name, so the compiler misses one that still hands over a keyboard."""
    for path in sorted(root.rglob("*.cs")):
        for number, line in enumerate(path.read_text(errors="replace").splitlines(), 1):
            if "Action<Keyboard" in line:
                yield f"{path.relative_to(ROOT)}:{number}: {line.strip()[:120]}"


if __name__ == "__main__":
    found = [*strays(), *outdated()]
    for line in found:
        print("FAIL", line)
    if found:
        sys.exit("Ask game.Hands for an action instead. Name it in Act, give it keys in Hands.Keys and a button in Hands.Rows.")
    print("PASS every key, click and button is read by Hands")
