# blender -b --factory-startup -P crop_renders.py -- <renders dir>
# Crops each renders/<page>_<W>x<H>.png to its W x H viewport (headless Chrome's window is 16 x 95 px larger
# than its viewport, which sits at the top-left of the capture) and saves it as JPEG (q88), deleting the PNG.
import os
import re
import sys

import bpy
import numpy as np

root = sys.argv[sys.argv.index("--") + 1]
sc = bpy.context.scene
sc.render.image_settings.file_format = "JPEG"
sc.render.image_settings.quality = 88
sc.view_settings.view_transform = "Standard"
done = 0
for name in sorted(os.listdir(root)):
    m = re.match(r"(.+)_(\d+)x(\d+)\.png$", name)
    if not m:
        continue
    w, h = int(m.group(2)), int(m.group(3))
    path = os.path.join(root, name)
    img = bpy.data.images.load(path)
    iw, ih = img.size
    px = np.empty(iw * ih * 4, np.float32)
    img.pixels.foreach_get(px)
    a = px.reshape(ih, iw, 4)
    # Blender rows run bottom-up: the viewport's top-left is the top rows of the image, i.e. the last rows here.
    crop = a[ih - h:ih, 0:w].copy()
    out = bpy.data.images.new("crop", w, h, alpha=False)
    out.pixels.foreach_set(crop.ravel())
    jpg = os.path.splitext(path)[0] + ".jpg"
    out.filepath_raw = jpg
    out.file_format = "JPEG"
    try:
        out.save(quality=88)
    except TypeError:
        out.save()
    bpy.data.images.remove(out)
    bpy.data.images.remove(img)
    os.remove(path)
    done += 1
print("cropped", done)
