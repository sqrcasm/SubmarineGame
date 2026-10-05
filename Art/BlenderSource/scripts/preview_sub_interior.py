"""Render first-person views inside the submarine zones (lit by point lights at the Light_* anchors).
blender -b Submarine.blend -P preview_sub_interior.py -- <out_dir>"""
import math
import os
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402

out_dir = sys.argv[sys.argv.index("--") + 1]
sc = bpy.context.scene
for o in sc.objects:
    if o.name.endswith("_COL") or o.name in ("Exterior_LOD1", "Exterior_LOD2"):
        o.hide_render = True

# lights at anchors
for o in list(sc.objects):
    if o.type == "EMPTY" and o.name.startswith("Light_") and "Head" not in o.name and "Spot" not in o.name:
        ld = bpy.data.lights.new(o.name + "_L", "POINT")
        warm = "Emergency" not in o.name
        ld.color = (1.0, 0.62, 0.32) if warm else (1.0, 0.15, 0.08)
        ld.energy = 120 if warm else 25
        ld.shadow_soft_size = 0.1
        lo = bpy.data.objects.new(o.name + "_L", ld)
        sc.collection.objects.link(lo)
        lo.matrix_world = o.matrix_world.copy()

if sc.world is None:
    sc.world = bpy.data.worlds.new("W")
sc.world.use_nodes = True
sc.world.node_tree.nodes["Background"].inputs[0].default_value = (0.01, 0.03, 0.04, 1)
sc.world.node_tree.nodes["Background"].inputs[1].default_value = 0.3
sc.render.engine = "BLENDER_EEVEE"
sc.render.resolution_x, sc.render.resolution_y = 1280, 720
try:
    sc.eevee.taa_render_samples = 32
except AttributeError:
    pass
try:
    sc.view_settings.view_transform = "AgX"
except TypeError:
    pass

cam_data = bpy.data.cameras.new("IntCam")
cam_data.lens = 18
cam_data.clip_start = 0.05
cam = bpy.data.objects.new("IntCam", cam_data)
sc.collection.objects.link(cam)
sc.camera = cam

FLOOR = -0.8
EYE = FLOOR + 1.75
views = {
    "int_cockpit": ((0.0, FLOOR + 1.18, 7.75), (0.0, FLOOR + 0.9, 10.5)),
    "int_cockpit_back": ((0.0, EYE, 9.1), (0.0, EYE - 0.2, 5.0)),
    "int_crew": ((0.6, EYE, 2.9), (-0.2, EYE - 0.3, 7.6)),
    "int_mid_airlock": ((1.4, EYE, 0.3), (-2.4, EYE - 0.6, 0.3)),
    "int_cargo": ((0.6, EYE, -1.0), (-0.2, EYE - 0.6, -6.4)),
    "int_engine": ((0.3, EYE, -6.75), (-0.2, EYE - 0.9, -9.3)),
}
for name, (pos, target) in views.items():
    cam.location = blib.u2b(pos)
    d = blib.u2b(target) - blib.u2b(pos)
    cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = os.path.join(out_dir, name + ".png")
    bpy.ops.render.render(write_still=True)
    print("VIEW", name)
