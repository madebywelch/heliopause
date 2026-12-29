"""Build the standalone Windows download page in a new directory."""

import argparse
from pathlib import Path
from shutil import copyfile

ROOT = Path(__file__).resolve().parents[2]
PAGE = ROOT / "docs/download.html"
FONTS = "../Tools/Updater/assets/"


def package(destination: Path) -> None:
    html = PAGE.read_text(encoding="utf-8")
    destination.mkdir(parents=True)
    for asset in (
        FONTS + "Inter-Regular.ttf",
        FONTS + "Inter-SemiBold.ttf",
        "../Tools/Mark/Mark.svg",
        "../Tools/Mark/Name.svg",
        "images/swift.webp",
    ):
        if asset not in html:
            raise ValueError(f"{PAGE} no longer references {asset}")
        source = PAGE.parent / asset
        copyfile(source, destination / source.name)
        html = html.replace(asset, source.name)

    copyfile(PAGE.parent / FONTS / "Inter-OFL.txt", destination / "Inter-OFL.txt")
    # Suppress the browser's implicit request for /favicon.ico.
    html = html.replace("</head>", '<link rel="icon" href="data:,">\n</head>')
    (destination / "index.html").write_text(html, encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("destination", type=Path)
    package(parser.parse_args().destination)
