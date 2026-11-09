"""Measures every generated clip so the in-game mix can be set by target loudness instead of by ear.

For each WAV in Assets/Audio/Sfx and Assets/Audio/Loops it writes the sample peak and the maximum short-term
loudness: the loudest 400 ms RMS window, a simple stand-in for LUFS short-term on mono material. AudioAssets
(Assets/Scripts/Tools/Editor/Builders/AudioAssets.cs) turns the per-sound targets into AudioSource volumes from it.

Run with Blender's bundled Python (it has numpy):
    "C:/Program Files/Blender Foundation/Blender 5.2/5.2/python/bin/python.exe" Art/AudioSource/measure_loudness.py
Output: Art/AudioSource/loudness.json
"""
import glob
import json
import os
import wave

import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
AUDIO = os.path.join(ROOT, "Assets", "Audio")


def measure(path):
    with wave.open(path, "rb") as w:
        n, ch, sw, sr = w.getnframes(), w.getnchannels(), w.getsampwidth(), w.getframerate()
        data = w.readframes(n)
    assert sw == 2, f"{path}: expected 16-bit PCM"
    a = np.frombuffer(data, dtype=np.int16).astype(np.float64) / 32768.0
    if ch > 1:
        a = a.reshape(-1, ch).mean(axis=1)
    peak = 20 * np.log10(max(1e-9, np.abs(a).max()))
    win = int(0.4 * sr)
    sq = a * a
    if len(a) > win:
        c = np.cumsum(np.concatenate([[0.0], sq]))
        st = (c[win:] - c[:-win]) / win
        short_term = 10 * np.log10(max(1e-12, st.max()))
    else:
        short_term = 10 * np.log10(max(1e-12, sq.mean()))
    return {"peak_db": round(float(peak), 2), "short_term_db": round(float(short_term), 2), "seconds": round(len(a) / sr, 3)}


def main():
    result = {}
    for folder in ("Sfx", "Loops"):
        for p in sorted(glob.glob(os.path.join(AUDIO, folder, "*.wav"))):
            result[os.path.splitext(os.path.basename(p))[0]] = measure(p)
    out = os.path.join(os.path.dirname(__file__), "loudness.json")
    with open(out, "w", encoding="utf-8") as f:
        json.dump(result, f, indent=1, sort_keys=True)
    print(f"measured {len(result)} clips -> {out}")


if __name__ == "__main__":
    main()
