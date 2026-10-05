"""Render every mesh object of a .blend individually and tile the results into one contact sheet.

blender -b <file.blend> -P preview_sheet.py -- <out.png> [name_substring ...] [--cols N] [--cell WxH] [--view x,y,z]
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
from texlib import save_png  # noqa: E402

argv = sys.argv[sys.argv.index("--") + 1:]
out_path = argv[0]
cols, cell, view = 5, (420, 340), (0.9, 0.55, 1.1)
filters = []
i = 1
while i < len(argv):
    a = argv[i]
    if a == "--cols":
        cols = int(argv[i + 1]); i += 2; continue
    if a == "--cell":
        w, h = argv[i + 1].split("x"); cell = (int(w), int(h)); i += 2; continue
    if a == "--view":
        view = tuple(float(v) for v in argv[i + 1].split(",")); i += 2; continue
    filters.append(a); i += 1

sc = bpy.context.scene
targets = [o for o in sc.objects if o.type == "MESH" and not o.name.endswith("_COL") and o.parent is None
           and (not filters or any(f in o.name for f in filters))]
targets.sort(key=lambda o: o.name)
tmp = os.path.join(os.path.dirname(out_path), "_cell.png")
tiles = []
for obj in targets:
    group = [obj] + [c for c in obj.children_recursive if c.type == "MESH" and not c.name.endswith("_COL")]
    for o in sc.objects:
        if o.type == "MESH":
            o.hide_render = o not in group
    blib.render_preview(tmp, group, size=cell, view=view, lens=50, margin=1.05)
    img = bpy.data.images.load(tmp, check_existing=False)
    px = np.array(img.pixels[:], dtype=np.float32).reshape(cell[1], cell[0], 4)[::-1, :, :3]
    bpy.data.images.remove(img)
    tiles.append((obj.name, px, blib.tri_count(group)))
    print("CELL", obj.name)

rows = (len(tiles) + cols - 1) // cols
sheet = np.zeros((rows * cell[1], cols * cell[0], 3), np.float32)
for k, (name, px, tris) in enumerate(tiles):
    r, c = divmod(k, cols)
    sheet[r * cell[1]:(r + 1) * cell[1], c * cell[0]:(c + 1) * cell[0]] = px
save_png(out_path, sheet)
with open(os.path.splitext(out_path)[0] + ".txt", "w") as f:
    for k, (name, px, tris) in enumerate(tiles):
        f.write(f"{k:02d} r{k // cols} c{k % cols} {name} tris={tris}\n")
print("SHEET", out_path)
