# /// script
# dependencies = ["numpy"]
# ///
"""Render the two rising clicks of a finished quest from the cargo latch.

Robert chose them in hp-rv0kq7. Run again after replacing CargoLatch1.

    uv run Tools/Audio/quest_effects.py
"""
import subprocess

import numpy as np

from master import AUDIO, RATE, fade_edges, write

SOURCE = AUDIO / "Resources/Ship/CargoLatch1.wav"
GAP = .265  # seconds from the low click to the high one


def click(pitch):
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", str(SOURCE), "-af", f"asetrate={RATE * pitch:.0f},aresample={RATE}",
                          "-ac", "1", "-f", "f32le", "-"], check=True, capture_output=True).stdout
    return np.frombuffer(raw, "<f4").astype(np.float64)


low, high = click(.85), click(1.3)
start = round(GAP * RATE)
pair = np.zeros(max(len(low), start + len(high)))
pair[:len(low)] += low
pair[start:start + len(high)] += high
# Two clicks are louder than one. Keep the pair near the loudness of the single tap.
pair = pair[:, None] * 10 ** (-2.6 / 20)
fade_edges(pair)
write(AUDIO / "Resources/Ship/QuestDone.wav", pair)
