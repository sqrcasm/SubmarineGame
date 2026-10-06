"""Recorded CC0 layers for make_audio.py (playtest pass E1, AU-001). Decodes the sounds we use from Kenney's Impact
Sounds pack (CC0, https://kenney.nl/assets/impact-sounds) to mono 44.1 kHz WAVs in Art/AudioSource/cc0/kenney_impact/,
which make_audio.py layers under its synthesis. Blender's audio module reads the OGGs, so this runs inside Blender.

Run: blender -b --factory-startup -P Art/AudioSource/convert_cc0.py -- <folder of the unzipped pack's Audio/*.ogg>
"""
import os
import sys
import wave

import aud
import numpy as np

SR = 44100
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Art", "AudioSource", "cc0", "kenney_impact")
GROUPS = ["footstep_concrete", "impactMetal_light", "impactMetal_medium", "impactMetal_heavy", "impactPlate_light",
          "impactPlate_medium", "impactPlate_heavy", "impactGeneric_light"]


def main():
    src = sys.argv[sys.argv.index("--") + 1]
    os.makedirs(OUT, exist_ok=True)
    count = 0
    for g in GROUPS:
        for k in range(5):
            name = f"{g}_{k:03d}"
            snd = aud.Sound(os.path.join(src, name + ".ogg")).resample(SR, True).rechannel(1)
            x = np.asarray(snd.data(), dtype=np.float32).reshape(-1)
            data = (np.clip(x, -1, 1) * 32767).astype(np.int16)
            with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
                w.setnchannels(1)
                w.setsampwidth(2)
                w.setframerate(SR)
                w.writeframes(data.tobytes())
            count += 1
    print(f"CC0 converted {count} files to {OUT}")


main()
