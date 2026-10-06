"""Filmstrips for animation review (playtest pass B2.6): renders N evenly spaced frames of each action on the HD diver
into one contact sheet per call. Also used to compare before/after loops in Docs/Playtest/Screenshots/animation.

Run: blender -b --factory-startup -P anim_filmstrip.py -- <out.png> <frames_per_clip> <view> <action> [<action> ...]
  view: side | front | three_quarter
  Loads Art/BlenderSource/DiverHD.blend (written by build_diver_hd.py).
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402

VIEWS = {"side": Vector((1.0, -0.15, 0.25)), "front": Vector((0.0, -1.0, 0.2)), "three_quarter": Vector((0.75, -0.75, 0.3))}


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    out, per, view = argv[0], int(argv[1]), argv[2]
    names = argv[3:]
    bpy.ops.wm.open_mainfile(filepath=os.path.join(blib.BLEND_DIR, "DiverHD.blend"))
    sc = bpy.context.scene
    arm = next(o for o in sc.objects if o.type == "ARMATURE")
    body = sc.objects.get("SK_DiverHD_LOD0")
    for o in sc.objects:
        if o.type == "MESH":
            o.hide_render = o is not body
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x, sc.render.resolution_y = 240, 300
    sc.render.film_transparent = False
    try:
        sc.view_settings.view_transform = "AgX"
    except TypeError:
        pass
    world = sc.world or bpy.data.worlds.new("W")
    sc.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.32, 0.34, 0.36, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.9
    for nm, d, e in (("Key", (0.6, -1.0, 1.4), 3.5), ("Fill", (-1.2, -0.4, 0.5), 1.2)):
        ld = bpy.data.lights.get(nm) or bpy.data.lights.new(nm, "SUN")
        ld.energy = e
        lo = sc.objects.get(nm) or bpy.data.objects.new(nm, ld)
        if lo.name not in sc.collection.objects:
            sc.collection.objects.link(lo)
        lo.rotation_euler = (-Vector(d)).to_track_quat("-Z", "Y").to_euler()
    # Ground plane with a 10 cm grid (texture) so foot sliding and contact read in the frames.
    if "FilmGround" not in sc.objects:
        bpy.ops.mesh.primitive_plane_add(size=6, location=(0, 0, 0))
        g = bpy.context.active_object
        g.name = "FilmGround"
        m = bpy.data.materials.new("FilmGroundMat")
        m.use_nodes = True
        nt = m.node_tree
        bsdf = nt.nodes["Principled BSDF"]
        chk = nt.nodes.new("ShaderNodeTexChecker")
        chk.inputs["Scale"].default_value = 60.0
        chk.inputs["Color1"].default_value = (0.25, 0.25, 0.25, 1)
        chk.inputs["Color2"].default_value = (0.32, 0.32, 0.32, 1)
        nt.links.new(chk.outputs["Color"], bsdf.inputs["Base Color"])
        g.data.materials.append(m)
    cam_data = bpy.data.cameras.new("FilmCam")
    cam_data.lens = 50
    cam = bpy.data.objects.new("FilmCam", cam_data)
    sc.collection.objects.link(cam)
    sc.camera = cam
    d = VIEWS.get(view, VIEWS["side"]).normalized()
    cells = []
    tmp = os.path.join(os.path.dirname(out), "_film_tmp.png")
    for name in names:
        act = bpy.data.actions.get(name)
        if act is None:
            print("FILM missing", name)
            continue
        arm.animation_data.action = act
        f0, f1 = int(act.frame_range[0]), int(act.frame_range[1])
        for i in range(per):
            fr = f0 + round((f1 - f0) * i / max(1, per - 1)) if per > 1 else f0
            sc.frame_set(fr)
            pelvis = arm.matrix_world @ arm.pose.bones["pelvis"].head
            target = Vector((pelvis.x, pelvis.y, 0.95))
            cam.location = target + d * 4.4
            cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
            sc.render.filepath = tmp
            bpy.ops.render.render(write_still=True)
            img = bpy.data.images.load(tmp)
            a = np.empty(img.size[0] * img.size[1] * 4, np.float32)
            img.pixels.foreach_get(a)
            cells.append(a.reshape(img.size[1], img.size[0], 4).copy())
            bpy.data.images.remove(img)
    if not cells:
        return
    h, w = cells[0].shape[:2]
    rows = math.ceil(len(cells) / per)
    pad = 3
    sheet = np.ones(((h + pad) * rows + pad, (w + pad) * per + pad, 4), np.float32) * 0.05
    sheet[..., 3] = 1
    for k, c in enumerate(cells):
        r, col = divmod(k, per)
        y0 = sheet.shape[0] - (r + 1) * (h + pad)
        x0 = pad + col * (w + pad)
        sheet[y0:y0 + h, x0:x0 + w] = c
    img = bpy.data.images.new("film", sheet.shape[1], sheet.shape[0], alpha=False)
    img.pixels.foreach_set(sheet.ravel())
    img.filepath_raw = out
    img.file_format = "PNG"
    img.save()
    os.remove(tmp)
    print("FILM wrote", out, len(cells))


main()
