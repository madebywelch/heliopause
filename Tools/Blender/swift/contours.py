"""Bake Swift's stern ceramic from Vesper's elevation plane. Run with Python and ImageMagick."""
import gzip
import math
from pathlib import Path
import struct
import subprocess

root = Path(__file__).resolve().parents[3] / "Assets/Heliopause"
size = 1024
# ReliefMap.Expand, face zero. A ridge enclosing a basin, 16 cells across.
with gzip.open(root / "Shore/Resources/Vesper2.bytes") as source:
    plane = source.read(512 * 512 * 2)


def elevation(x, y):
    return struct.unpack_from("<H", plane, 2 * ((224 + y) * 512 + 80 + x))[0] / 8 - 1024


# Cubic B-spline across the survey points to round the turns of the cutter.
def smooth(samples):
    for i in range(size):
        cell, t = divmod((i + .5) * 16 / size, 1)
        a, b, c, d = samples[int(cell):int(cell) + 4]
        yield (a * (1-t)**3 + b * (4-6*t*t+3*t**3) + c * (1+3*t+3*t*t-3*t**3) + d * t**3) / 6


span = range(-1, 19)
rows = [list(smooth([elevation(x, y) for x in span])) for y in span]
grid = list(zip(*(smooth(column) for column in zip(*rows))))
pixels = bytearray()
# Red and green are the slopes of a hollow, blue its depth. Scale the
# elevation difference by local grade to keep each groove the same width.
for y in reversed(range(size)):
    for x, height in enumerate(grid[y]):
        dx = (grid[y][min(x+1, size-1)] - grid[y][max(x-1, 0)]) / 2
        dy = (grid[min(y+1, size-1)][x] - grid[max(y-1, 0)][x]) / 2
        grade = max(.01, math.hypot(dx, dy))
        distance = math.remainder(height, 120) / grade
        depth = math.exp(-.5 * (distance / 1.65)**2)
        slope = 120 * depth * distance / grade
        pixels.extend((round(128 + slope*dx), round(128 + slope*dy), round(255 * depth)))

output = root / "Models/Resources/SwiftContours.png"
subprocess.run(["convert", "ppm:-", "-strip", str(output)], check=True,
               input=f"P6\n{size} {size}\n255\n".encode() + pixels)
