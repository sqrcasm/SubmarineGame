"""Rig the SCAPH diver: normalize to 2.0 m, build a Mixamo-named humanoid skeleton fitted to measured joint positions,
skin with automatic weights, convert the A-pose bind into a T-pose rest (Unity Humanoid friendly), export the base
texture at 2K and save Art/BlenderSource/Diver_Rig.blend. Renders deformation stress poses for review.

Blender space here (not Unity space): Z up, character faces -Y, character's left = +X.
Run: blender -b --factory-startup -P rig_diver.py
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402

ROOT = blib.ROOT
SRC = os.path.join(ROOT, "Assets", "Art", "Submarine", "SCAPH.glb")
OUT_DIR = os.path.join(ROOT, "Assets", "Art", "Characters", "Diver")
HEIGHT = 2.0


def import_and_normalize():
    blib.reset_scene()
    bpy.ops.import_scene.gltf(filepath=SRC, merge_vertices=True)
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    obj = meshes[0]
    for o in list(bpy.context.scene.objects):
        if o is not obj and o.type != "MESH":
            pass
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    obj.parent = None
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    me = obj.data
    co = np.array([v.co[:] for v in me.vertices])
    zmin, zmax = co[:, 2].min(), co[:, 2].max()
    s = HEIGHT / (zmax - zmin)
    cx = (co[:, 0].max() + co[:, 0].min()) / 2
    cy = float(np.median(co[:, 1]))
    for v in me.vertices:
        v.co = Vector(((v.co.x - cx) * s, (v.co.y - cy) * s, (v.co.z - zmin) * s))
    # weld duplicates (UVs live on loops, so seams survive), clean normals, smooth shading
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.remove_doubles(threshold=0.0005)
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    for p in me.polygons:
        p.use_smooth = True
    if me.has_custom_normals:
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    obj.name = "SK_Diver"
    me.name = "SK_Diver"
    # delete stray objects from the glTF (empties)
    for o in list(bpy.context.scene.objects):
        if o is not obj:
            bpy.data.objects.remove(o, do_unlink=True)
    return obj


def arm_axis(co, side):
    arm = co[(co[:, 0] * side > 0.30) & (co[:, 2] > 0.9)]
    c = arm.mean(0)
    _, _, vt = np.linalg.svd(arm - c, full_matrices=False)
    d = vt[0] * (1 if vt[0][0] * side > 0 else -1)
    return c, d


def joint_layout(obj):
    co = np.array([v.co[:] for v in obj.data.vertices])
    J = {}
    J["Hips"] = Vector((0.0, 0.03, 0.98))
    J["Spine"] = Vector((0.0, 0.03, 1.10))
    J["Spine1"] = Vector((0.0, 0.04, 1.26))
    J["Spine2"] = Vector((0.0, 0.05, 1.42))
    J["Neck"] = Vector((0.0, 0.04, 1.60))
    J["Head"] = Vector((0.0, 0.03, 1.68))
    J["HeadTop"] = Vector((0.0, 0.03, 1.98))
    for side, pre in ((1, "Left"), (-1, "Right")):
        c, d = arm_axis(co, side)
        c, d = Vector(c), Vector(d)
        J[pre + "Shoulder"] = Vector((side * 0.06, 0.07, 1.50))
        J[pre + "Arm"] = c + d * -0.50 + (c + d * -0.50 - c).normalized() * 0.0
        J[pre + "ForeArm"] = c + d * -0.25
        J[pre + "Hand"] = c + d * 0.0
        J[pre + "HandEnd"] = c + d * 0.22
        J[pre + "UpLeg"] = Vector((side * 0.13, 0.03, 0.95))
        J[pre + "Leg"] = Vector((side * 0.14, 0.015, 0.56))
        J[pre + "Foot"] = Vector((side * 0.16, 0.06, 0.12))
        J[pre + "ToeBase"] = Vector((side * 0.17, -0.10, 0.04))
        J[pre + "ToeEnd"] = Vector((side * 0.17, -0.19, 0.03))
    return J


BONES = [  # (name, head, tail, parent)
    ("Hips", "Hips", "Spine", None),
    ("Spine", "Spine", "Spine1", "Hips"),
    ("Spine1", "Spine1", "Spine2", "Spine"),
    ("Spine2", "Spine2", "Neck", "Spine1"),
    ("Neck", "Neck", "Head", "Spine2"),
    ("Head", "Head", "HeadTop", "Neck"),
]
for _p in ("Left", "Right"):
    BONES += [
        (_p + "Shoulder", _p + "Shoulder", _p + "Arm", "Spine2"),
        (_p + "Arm", _p + "Arm", _p + "ForeArm", _p + "Shoulder"),
        (_p + "ForeArm", _p + "ForeArm", _p + "Hand", _p + "Arm"),
        (_p + "Hand", _p + "Hand", _p + "HandEnd", _p + "ForeArm"),
        (_p + "UpLeg", _p + "UpLeg", _p + "Leg", "Hips"),
        (_p + "Leg", _p + "Leg", _p + "Foot", _p + "UpLeg"),
        (_p + "Foot", _p + "Foot", _p + "ToeBase", _p + "Leg"),
        (_p + "ToeBase", _p + "ToeBase", _p + "ToeEnd", _p + "Foot"),
    ]


def align_roll(b):
    """Z axis forward (-Y) on limbs/spine; feet and toes point forward, so they take Z up instead."""
    if "Foot" in b.name or "Toe" in b.name:
        b.align_roll(Vector((0, 0, 1)))
    else:
        b.align_roll(Vector((0, -1, 0)))


def build_armature(J):
    arm_data = bpy.data.armatures.new("Diver_Armature")
    arm = bpy.data.objects.new("Diver", arm_data)
    bpy.context.scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm_data.edit_bones
    for name, h, t, parent in BONES:
        b = eb.new(name)
        b.head = J[h]
        b.tail = J[t]
        if parent:
            b.parent = eb[parent]
            b.use_connect = False
    # Consistent rolls: X axis toward the character's left (+X) on the spine/legs so +X rotation bends forward/knee
    for b in eb:
        align_roll(b)
    bpy.ops.object.mode_set(mode="OBJECT")
    arm_data.display_type = "STICK"
    return arm


def skin(mesh, arm):
    bpy.ops.object.select_all(action="DESELECT")
    mesh.select_set(True)
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")
    groups = {g.name for g in mesh.vertex_groups}
    empty = []
    for name, *_ in BONES:
        g = mesh.vertex_groups.get(name)
        n = 0
        if g:
            gi = g.index
            n = sum(1 for v in mesh.data.vertices for ge in v.groups if ge.group == gi and ge.weight > 0.01)
        if n == 0:
            empty.append(name)
    # vertices the heat solver left without influence (loose bits like the helmet valve) go rigidly to the nearest bone
    bone_segs = [(b.name, b.head_local.copy(), b.tail_local.copy()) for b in arm.data.bones]
    fixed = 0
    for v in mesh.data.vertices:
        if sum(g.weight for g in v.groups) > 1e-3:
            continue
        def seg_dist(a, b, p=v.co):
            ab = b - a
            t = max(0.0, min(1.0, (p - a).dot(ab) / max(ab.length_squared, 1e-9)))
            return (a + ab * t - p).length
        name = min(bone_segs, key=lambda s_: seg_dist(s_[1], s_[2]))[0]
        mesh.vertex_groups[name].add([v.index], 1.0, "REPLACE")
        fixed += 1
    bpy.context.view_layer.objects.active = mesh
    bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
    bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)
    print("SKIN groups", len(groups), "bones without weights:", empty, "unweighted verts fixed:", fixed)
    return empty


def to_tpose(mesh, arm):
    """Rotate the arm chains so the upper arms are horizontal, bake that into the mesh and make it the rest pose."""
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="POSE")
    for side, pre in ((1, "Left"), (-1, "Right")):
        pb = arm.pose.bones[pre + "Arm"]
        bone = arm.data.bones[pre + "Arm"]
        d = (bone.tail_local - bone.head_local).normalized()
        target = Vector((side * 1.0, d.y * 0.3, 0.0)).normalized()
        q_arm = d.rotation_difference(target)                    # rotation in armature space
        rest = bone.matrix_local.to_quaternion()
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = rest.inverted() @ q_arm @ rest   # same rotation expressed in the bone's local frame
    bpy.context.view_layer.update()
    bpy.ops.object.mode_set(mode="OBJECT")
    # bake the deformation into the mesh, then make the pose the new rest pose
    bpy.context.view_layer.objects.active = mesh
    mod = next(m for m in mesh.modifiers if m.type == "ARMATURE")
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="POSE")
    bpy.ops.pose.armature_apply(selected=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    m = mesh.modifiers.new("Armature", "ARMATURE")
    m.object = arm
    # re-align the arm rolls after the rest change (Z forward)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    for b in arm.data.edit_bones:
        align_roll(b)
    bpy.ops.object.mode_set(mode="OBJECT")


def export_texture(mesh):
    os.makedirs(OUT_DIR, exist_ok=True)
    img = None
    for mat in mesh.data.materials:
        for n in mat.node_tree.nodes:
            if n.type == "TEX_IMAGE" and n.image:
                img = n.image
    if img is None:
        print("TEXTURE missing")
        return
    copy = img.copy()
    copy.scale(2048, 2048)
    sc = bpy.context.scene
    sc.render.image_settings.file_format = "JPEG"
    sc.render.image_settings.quality = 92
    path = os.path.join(OUT_DIR, "T_Diver_BC.jpg")
    copy.save_render(path, scene=sc)
    sc.render.image_settings.file_format = "PNG"
    mat = mesh.data.materials[0]
    mat.name = "M_Diver"
    print("TEXTURE", path)


def stress_poses(mesh, arm, out_prefix):
    """Render a few extreme poses to judge deformation at shoulders, elbows, hips and knees."""
    def R(bone, axis, deg):
        b = arm.data.bones[bone]
        rest = b.matrix_local.to_quaternion()
        return rest.inverted() @ Quaternion(Vector(axis), math.radians(deg)) @ rest

    poses = {
        "tpose": {},
        "squat": {"LeftUpLeg": R("LeftUpLeg", (1, 0, 0), -95), "RightUpLeg": R("RightUpLeg", (1, 0, 0), -95),
                  "LeftLeg": R("LeftLeg", (1, 0, 0), 120), "RightLeg": R("RightLeg", (1, 0, 0), 120),
                  "Spine": R("Spine", (1, 0, 0), 25)},
        "arms": {"LeftArm": R("LeftArm", (0, 1, 0), 75), "RightArm": R("RightArm", (0, 1, 0), -75),
                 "LeftForeArm": R("LeftForeArm", (0, 0, 1), -110), "RightForeArm": R("RightForeArm", (0, 0, 1), 110)},
        "reach": {"LeftArm": R("LeftArm", (0, 0, 1), -80), "RightArm": R("RightArm", (0, 1, 0), -60),
                  "LeftForeArm": R("LeftForeArm", (0, 0, 1), -30), "Spine1": R("Spine1", (0, 0, 1), 25)},
    }
    sc = bpy.context.scene
    for name, pose in poses.items():
        for pb in arm.pose.bones:
            pb.rotation_mode = "QUATERNION"
            pb.rotation_quaternion = pose.get(pb.name, Quaternion())
        bpy.context.view_layer.update()
        blib.render_preview(f"{out_prefix}_{name}_front.png", [mesh], size=(700, 700), view=(0.25, 0.15, 1.0), lens=45, margin=1.1)
        blib.render_preview(f"{out_prefix}_{name}_side.png", [mesh], size=(700, 700), view=(1.0, 0.15, 0.2), lens=45, margin=1.1)
    for pb in arm.pose.bones:
        pb.rotation_quaternion = Quaternion()


def main():
    mesh = import_and_normalize()
    J = joint_layout(mesh)
    for k in ("LeftArm", "LeftForeArm", "LeftHand", "HandEnd"):
        if k in J:
            print("JOINT", k, tuple(round(c, 3) for c in J[k]))
    arm = build_armature(J)
    empty = skin(mesh, arm)
    to_tpose(mesh, arm)
    export_texture(mesh)
    blib.save_blend("Diver_Rig")
    stress_poses(mesh, arm, os.path.join(blib.PREVIEW_DIR, "diver"))
    print("RIG_DONE tris", blib.tri_count([mesh]), "verts", len(mesh.data.vertices))


main()
