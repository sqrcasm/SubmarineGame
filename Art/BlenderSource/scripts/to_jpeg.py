"""Convert PNG previews to JPEG for documentation.  blender -b --factory-startup -P to_jpeg.py -- <out_dir> <png> [...]"""
import os
import sys

import bpy

argv = sys.argv[sys.argv.index("--") + 1:]
out_dir = argv[0]
os.makedirs(out_dir, exist_ok=True)
sc = bpy.context.scene
sc.render.image_settings.file_format = "JPEG"
sc.render.image_settings.quality = 82
for p in argv[1:]:
    img = bpy.data.images.load(p)
    out = os.path.join(out_dir, os.path.splitext(os.path.basename(p))[0] + ".jpg")
    img.save_render(out, scene=sc)
    print("JPEG", out)
