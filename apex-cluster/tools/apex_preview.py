#!/usr/bin/env python3
"""Preview of the Apex picture cell, rendered by the SAME code the head unit runs.

    python3 tools/apex_preview.py            # writes docs/apex_cell.png

It compiles src/apex_demo.cpp for this computer, runs it for a few speeds, and turns the PPM it
writes into a PNG, so there is one source of truth (src/apex.h) for the car and the preview.
Needs clang++ (or g++) and Pillow.
"""
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DOCS = ROOT / "docs"
DOCS.mkdir(exist_ok=True)


def build():
    out = ROOT / "apex_demo"
    for cc in ("clang++", "g++"):
        try:
            subprocess.run(
                [cc, "-std=c++14", "-O2", "-I", str(ROOT / "src"),
                 str(ROOT / "src" / "apex_demo.cpp"), "-o", str(out)],
                check=True,
            )
            return out
        except (FileNotFoundError, subprocess.CalledProcessError):
            continue
    sys.exit("need clang++ or g++")


def read_ppm(path):
    with open(path, "rb") as f:
        assert f.readline().strip() == b"P6"
        w, h = map(int, f.readline().split())
        f.readline()
        return w, h, f.read(w * h * 3)


def main():
    try:
        from PIL import Image
    except ImportError:
        sys.exit("need Pillow (pip install pillow)")
    demo = build()
    tiles = []
    for speed in (8, 62, 143):
        subprocess.run([str(demo), str(speed), "1"], cwd=ROOT, check=True,
                       stdout=subprocess.DEVNULL)
        w, h, data = read_ppm(ROOT / "apex_cell.ppm")
        tiles.append(Image.frombytes("RGB", (w, h), data))
    gap = 16
    strip = Image.new("RGB", (len(tiles) * w + (len(tiles) - 1) * gap, h), (5, 6, 7))
    for i, t in enumerate(tiles):
        strip.paste(t, (i * (w + gap), 0))
    strip = strip.resize((strip.width * 2, strip.height * 2), Image.NEAREST)
    strip.save(DOCS / "apex_cell.png")
    print("wrote", DOCS / "apex_cell.png")


if __name__ == "__main__":
    main()
