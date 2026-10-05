"""Filmstrip review of diver clips.  blender -b Diver.blend -P preview_anim.py -- <out.png> <view x,y,z> <clip:frames> ...
e.g. -- strip.png 1,0.1,0.15 Walk_F:6 Run_F:6"""
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
from texlib import save_png  # noqa: E402

argv = sys.argv[sys.argv.index("--") + 1:]
out = argv[0]
view = tuple(float(v) for v in argv[1].split(","))
specs = [a.split(":") for a in argv[2:]]
arm = bpy.data.objects["Diver"]
mesh = bpy.data.objects["SK_Diver"]
sc = bpy.context.scene
cell = (300, 360)
rows = []
tmp = os.path.join(os.path.dirname(out), "_anim_cell.png")
sc.render.image_settings.file_format = "PNG"
for name, n in specs:
    act = bpy.data.actions[name]
    arm.animation_data.action = act
    f0, f1 = act.frame_range
    n = int(n)
    row = []
    for i in range(n):
        f = f0 + (f1 - f0) * i / max(1, n - (0 if name.startswith(("Walk", "Run", "Idle", "Swim", "Fall", "Downed", "Sit")) else 1))
        sc.frame_set(int(round(f)))
        blib.render_preview(tmp, [mesh], size=cell, view=view, lens=35, margin=1.0, focus=(0, 0.9, 0))
        img = bpy.data.images.load(tmp, check_existing=False)
        px = np.array(img.pixels[:], dtype=np.float32).reshape(cell[1], cell[0], 4)[::-1, :, :3]
        bpy.data.images.remove(img)
        row.append(px)
    rows.append(np.concatenate(row, axis=1))
    print("ROW", name)
w = max(r.shape[1] for r in rows)
rows = [np.pad(r, ((0, 0), (0, w - r.shape[1]), (0, 0))) for r in rows]
save_png(out, np.concatenate(rows, axis=0))
print("STRIP", out)
