"""Shared Blender helpers for the procedural asset generators.

All generator code works in **Unity coordinates** (X right, Y up, Z forward, meters). `u2b` converts to Blender space
(-X, -Z, Y) and the FBX export (forward -Z, up Y, Apply Transform) maps it straight back, so a vertex authored at
Unity (1, 2, 3) imports at exactly (1, 2, 3). Faces are created with an explicit intended normal and flipped if needed,
so winding is always correct regardless of the handedness change.

UVs are world-scale: each material has a tile size in meters (TILE), so texel density is consistent across the kit.
"""
import math
import os

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
TEX = os.path.join(ROOT, "Assets", "Art", "Textures")
BLEND_DIR = os.path.join(ROOT, "Art", "BlenderSource")
PREVIEW_DIR = os.path.join(BLEND_DIR, "previews")

# meters per texture repeat (u, v)
TILE = {
    "M_Kit_IronPlate": (2.0, 2.0),
    "M_Kit_Brass": (0.5, 0.5),
    "M_Kit_Verdigris": (1.0, 1.0),
    "M_Kit_Grate": (0.5, 0.5),
    "M_Kit_TreadPlate": (0.5, 0.5),
    "M_Kit_PaintGreen": (1.0, 1.0),
    "M_Kit_PaintOchre": (1.0, 1.0),
    "M_Kit_PaintRed": (1.0, 1.0),
    "M_Kit_PaintCream": (1.0, 1.0),
    "M_Kit_PaintBlack": (1.0, 1.0),
    "M_Kit_Hazard": (1.0, 0.25),
    "M_Kit_Wood": (1.0, 1.0),
    "M_Kit_Rubber": (0.5, 0.5),
    "M_Kit_Leather": (0.5, 0.5),
    "M_Env_Rock": (6.0, 6.0),
    "M_Env_Silt": (8.0, 8.0),
    # added by the playtest pass with the scanned CC0 material sets (Assets/Art/Textures/PBR)
    "M_Kit_TreadRusty": (0.5, 0.5),
    "M_Kit_Canvas": (0.5, 0.5),
    "M_Kit_Rust": (1.0, 1.0),
    "M_Env_MarineGrowth": (2.0, 2.0),
    "M_Env_RockGrowth": (6.0, 6.0),
}

# texture set used by each material for Blender previews (Unity materials are authored separately with the same maps)
MAT_TEX = {
    "M_Kit_IronPlate": "Kit/T_Kit_IronPlate", "M_Kit_Brass": "Kit/T_Kit_Brass", "M_Kit_Verdigris": "Kit/T_Kit_Verdigris",
    "M_Kit_Grate": "Kit/T_Kit_Grate", "M_Kit_TreadPlate": "Kit/T_Kit_TreadPlate", "M_Kit_Hazard": "Kit/T_Kit_Hazard",
    "M_Kit_Wood": "Kit/T_Kit_Wood", "M_Kit_Rubber": "Kit/T_Kit_Rubber", "M_Kit_Leather": "Kit/T_Kit_Leather",
    "M_Env_Rock": "Environment/T_Env_Rock", "M_Env_Silt": "Environment/T_Env_Silt",
}
for _c in ("Green", "Ochre", "Red", "Cream", "Black"):
    MAT_TEX[f"M_Kit_Paint{_c}"] = (f"Kit/T_Kit_Paint{_c}_BC", "Kit/T_Kit_Paint_N", "Kit/T_Kit_Paint_MAS")

# flat-color materials (glass, emissives, glow) for previews: (rgb, metallic, roughness, emission strength)
FLAT = {
    "M_Kit_Glass": ((0.03, 0.07, 0.075), 0.0, 0.05, 0.0),
    "M_Emit_Tungsten": ((1.0, 0.62, 0.3), 0.0, 0.5, 12.0),
    "M_Emit_Teal": ((0.25, 0.85, 0.78), 0.0, 0.5, 6.0),
    "M_Emit_Red": ((1.0, 0.16, 0.08), 0.0, 0.5, 8.0),
    "M_Emit_Amber": ((1.0, 0.68, 0.38), 0.0, 0.5, 4.0),
    "M_Gauge_Face": ((0.85, 0.78, 0.62), 0.0, 0.4, 0.4),
    "M_Black": ((0.015, 0.014, 0.013), 0.0, 0.6, 0.0),
}


def u2b(p):
    return Vector((-p[0], -p[2], p[1]))


def trs(pos=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
    """Unity-space TRS matrix; rot is Unity Euler degrees (applied Z, then X, then Y like Quaternion.Euler)."""
    rx, ry, rz = (math.radians(a) for a in rot)
    r = Matrix.Rotation(ry, 4, "Y") @ Matrix.Rotation(rx, 4, "X") @ Matrix.Rotation(rz, 4, "Z")
    s = Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0)) if not isinstance(scale, (int, float)) else Matrix.Diagonal((scale, scale, scale, 1.0))
    return Matrix.Translation(Vector(pos)) @ r @ s


IDENTITY = Matrix.Identity(4)


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.unit_settings.system = "METRIC"
    sc.unit_settings.scale_length = 1.0
    return sc


# ----------------------------------------------------------------------------------------------------------------------
# Materials (names are the contract with Unity: the importer remaps by name to Assets/Art/Materials/<name>.mat)
# ----------------------------------------------------------------------------------------------------------------------

def _load_image(rel, non_color):
    path = os.path.join(TEX, rel + ".png")
    if not os.path.exists(path):
        return None
    img = bpy.data.images.load(path, check_existing=True)
    if non_color:
        img.colorspace_settings.name = "Non-Color"
    return img


def material(name):
    mat = bpy.data.materials.get(name)
    if mat:
        return mat
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    if name in MAT_TEX:
        spec = MAT_TEX[name]
        if isinstance(spec, tuple):
            bc_rel, n_rel, mas_rel = spec
        else:
            bc_rel, n_rel, mas_rel = spec + "_BC", spec + "_N", spec + "_MAS"
        bc = _load_image(bc_rel, False)
        n = _load_image(n_rel, True)
        m = _load_image(mas_rel, True)
        if bc:
            t = nt.nodes.new("ShaderNodeTexImage"); t.image = bc
            nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
        if m:
            t = nt.nodes.new("ShaderNodeTexImage"); t.image = m
            sep = nt.nodes.new("ShaderNodeSeparateColor")
            nt.links.new(t.outputs["Color"], sep.inputs["Color"])
            nt.links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])
            inv = nt.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0
            nt.links.new(t.outputs["Alpha"], inv.inputs[1])
            nt.links.new(inv.outputs["Value"], bsdf.inputs["Roughness"])
        if n:
            t = nt.nodes.new("ShaderNodeTexImage"); t.image = n
            nm = nt.nodes.new("ShaderNodeNormalMap")
            nt.links.new(t.outputs["Color"], nm.inputs["Color"])
            nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    elif name in FLAT:
        rgb, metal, rough, emit = FLAT[name]
        bsdf.inputs["Base Color"].default_value = (*rgb, 1)
        bsdf.inputs["Metallic"].default_value = metal
        bsdf.inputs["Roughness"].default_value = rough
        if emit > 0:
            bsdf.inputs["Emission Color"].default_value = (*rgb, 1)
            bsdf.inputs["Emission Strength"].default_value = emit
    return mat


# ----------------------------------------------------------------------------------------------------------------------
# Mesh builder
# ----------------------------------------------------------------------------------------------------------------------

class MB:
    """Accumulates primitives (Unity space) into one bmesh with material slots and world-scale UVs."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.mats = []

    # --- low level -----------------------------------------------------------------------------------------------
    def mat_index(self, mat_name):
        if mat_name not in self.mats:
            self.mats.append(mat_name)
        return self.mats.index(mat_name)

    def verts(self, pts):
        return [self.bm.verts.new(u2b(p)) for p in pts]

    def face(self, bverts, mat, normal_u, uvs=None):
        """Create a face from BMVerts; flip it if it doesn't face normal_u (Unity space). uvs: list aligned with bverts."""
        try:
            f = self.bm.faces.new(bverts)
        except ValueError:
            return None  # duplicate face
        f.material_index = self.mat_index(mat)
        f.normal_update()
        if f.normal.dot(u2b(normal_u)) < 0:
            f.normal_flip()
        if uvs is not None:
            lookup = {v: uv for v, uv in zip(bverts, uvs)}
            for loop in f.loops:
                loop[self.uv].uv = lookup[loop.vert]
        f.smooth = True
        return f

    def tile(self, mat):
        return TILE.get(mat, (1.0, 1.0))

    def planar_uv(self, pts_u, normal_u, mat):
        """Box projection: drop the dominant axis of the normal, scale by the material's tile size."""
        tu, tv = self.tile(mat)
        n = Vector(normal_u)
        ax = max(range(3), key=lambda i: abs(n[i]))
        if ax == 0:      # X-facing: u = z, v = y
            return [((p[2] if n[0] < 0 else -p[2]) / tu, p[1] / tv) for p in pts_u]
        if ax == 1:      # Y-facing: u = x, v = z
            return [(p[0] / tu, (p[2] if n[1] > 0 else -p[2]) / tv) for p in pts_u]
        return [((p[0] if n[2] < 0 else -p[0]) / tu, p[1] / tv) for p in pts_u]  # Z-facing: u = x, v = y

    def poly(self, pts_u, mat, normal_u=None, m=IDENTITY, uvs=None):
        """Single planar polygon from Unity-space points (transformed by m)."""
        P = [m @ Vector(p) for p in pts_u]
        if normal_u is None:
            normal_u = (P[1] - P[0]).cross(P[2] - P[0]).normalized()
        else:
            normal_u = (m.to_3x3() @ Vector(normal_u)).normalized()
        if uvs is None:
            uvs = self.planar_uv(P, normal_u, mat)
        return self.face(self.verts(P), mat, normal_u, uvs)

    # --- primitives ----------------------------------------------------------------------------------------------
    def box(self, center, size, mat, m=IDENTITY, bevel=0.0, faces=("+x", "-x", "+y", "-y", "+z", "-z"), mats=None):
        """Axis-aligned (in local space) box, optional chamfer. mats: dict face->material override."""
        cx, cy, cz = center
        hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
        mats = mats or {}
        if bevel <= 0.0:
            corners = {}
            for sx in (-1, 1):
                for sy in (-1, 1):
                    for sz in (-1, 1):
                        corners[(sx, sy, sz)] = m @ Vector((cx + sx * hx, cy + sy * hy, cz + sz * hz))
            spec = {
                "+x": ([(1, -1, -1), (1, 1, -1), (1, 1, 1), (1, -1, 1)], (1, 0, 0)),
                "-x": ([(-1, -1, 1), (-1, 1, 1), (-1, 1, -1), (-1, -1, -1)], (-1, 0, 0)),
                "+y": ([(-1, 1, -1), (-1, 1, 1), (1, 1, 1), (1, 1, -1)], (0, 1, 0)),
                "-y": ([(-1, -1, 1), (-1, -1, -1), (1, -1, -1), (1, -1, 1)], (0, -1, 0)),
                "+z": ([(1, -1, 1), (1, 1, 1), (-1, 1, 1), (-1, -1, 1)], (0, 0, 1)),
                "-z": ([(-1, -1, -1), (-1, 1, -1), (1, 1, -1), (1, -1, -1)], (0, 0, -1)),
            }
            for key in faces:
                ids, n = spec[key]
                pts = [corners[i] for i in ids]
                nn = (m.to_3x3() @ Vector(n)).normalized()
                mt = mats.get(key, mat)
                self.face(self.verts(pts), mt, nn, self.planar_uv(pts, nn, mt))
            return
        self._chamfer_box(center, size, mat, m, min(bevel, min(size) * 0.45), mats)

    def _chamfer_box(self, center, size, mat, m, b, mats):
        c = Vector(center)
        h = Vector(size) / 2
        R = m.to_3x3()
        cache = {}

        def vert(p):
            key = tuple(round(x, 6) for x in p)
            if key not in cache:
                cache[key] = self.bm.verts.new(u2b(m @ (c + Vector(p))))
            return cache[key]

        def world(p):
            return m @ (c + Vector(p))

        def add(points, n, mt):
            nn = (R @ Vector(n)).normalized()
            wpts = [world(p) for p in points]
            self.face([vert(p) for p in points], mt, nn, self.planar_uv(wpts, nn, mt))

        inner = h - Vector((b, b, b))
        for axis in range(3):
            for sgn in (-1, 1):
                a1, a2 = [i for i in range(3) if i != axis]
                key = ("+" if sgn > 0 else "-") + "xyz"[axis]
                pts = []
                for s1, s2 in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                    p = [0, 0, 0]
                    p[axis] = sgn * h[axis]
                    p[a1] = s1 * inner[a1]
                    p[a2] = s2 * inner[a2]
                    pts.append(tuple(p))
                n = [0, 0, 0]
                n[axis] = sgn
                add(pts, n, mats.get(key, mat))
        # edge chamfers
        for axis in range(3):
            a1, a2 = [i for i in range(3) if i != axis]
            for s1 in (-1, 1):
                for s2 in (-1, 1):
                    pts = []
                    for t in (-1, 1):
                        for (o1, o2) in ((s1 * h[a1], s2 * inner[a2]), (s1 * inner[a1], s2 * h[a2])):
                            p = [0, 0, 0]
                            p[axis] = t * inner[axis]
                            p[a1] = o1
                            p[a2] = o2
                            pts.append(tuple(p))
                    quad = [pts[0], pts[1], pts[3], pts[2]]
                    n = [0, 0, 0]
                    n[a1] = s1
                    n[a2] = s2
                    add(quad, n, mat)
        # corner triangles
        for sx in (-1, 1):
            for sy in (-1, 1):
                for sz in (-1, 1):
                    pts = [(sx * h[0], sy * inner[1], sz * inner[2]),
                           (sx * inner[0], sy * h[1], sz * inner[2]),
                           (sx * inner[0], sy * inner[1], sz * h[2])]
                    add(pts, (sx, sy, sz), mat)

    def cylinder(self, p0, p1, radius, mat, segments=16, caps=True, cap_mat=None, radius1=None, m=IDENTITY, uv_offset=0.0):
        """Cylinder/cone between Unity-space points p0 and p1 (before m)."""
        a = m @ Vector(p0)
        b = m @ Vector(p1)
        r0 = radius * _scale_of(m)
        r1 = (radius1 if radius1 is not None else radius) * _scale_of(m)
        axis = (b - a)
        length = axis.length
        z = axis.normalized()
        x = _perp(z)
        y = z.cross(x)
        tu, tv = self.tile(mat)
        ring0, ring1, uv0, uv1 = [], [], [], []
        circ = 2 * math.pi * max(r0, r1)
        for i in range(segments + 1):
            ang = 2 * math.pi * i / segments
            d = x * math.cos(ang) + y * math.sin(ang)
            if i < segments:
                ring0.append(self.bm.verts.new(u2b(a + d * r0)))
                ring1.append(self.bm.verts.new(u2b(b + d * r1)))
            u = (i / segments) * circ / tu
            uv0.append((u, uv_offset / tv))
            uv1.append((u, (uv_offset + length) / tv))
        for i in range(segments):
            j = (i + 1) % segments
            mid = 2 * math.pi * (i + 0.5) / segments
            n = (x * math.cos(mid) + y * math.sin(mid))
            slope = (r0 - r1) / max(length, 1e-6)
            n = (n + z * slope).normalized()
            self.face([ring0[i], ring0[j], ring1[j], ring1[i]], mat, n, [uv0[i], uv0[i + 1], uv1[i + 1], uv1[i]])
        if caps:
            cm = cap_mat or mat
            for ring, center, nrm, rr in ((ring0, a, -z, r0), (ring1, b, z, r1)):
                if rr <= 1e-6:
                    continue
                ctu, ctv = self.tile(cm)
                uvs = []
                for i in range(segments):
                    ang = 2 * math.pi * i / segments
                    uvs.append((math.cos(ang) * rr / ctu, math.sin(ang) * rr / ctv))
                self.face(list(ring), cm, nrm, uvs)

    def ring(self, center, axis, r_out, r_in, depth, mat, segments=24, m=IDENTITY):
        """Thick washer/flange (porthole rims, flanges). axis: Unity-space direction of the ring normal."""
        prof = [(r_in, -depth / 2), (r_out, -depth / 2), (r_out, depth / 2), (r_in, depth / 2), (r_in, -depth / 2)]
        self.lathe(prof, mat, segments=segments, m=m @ _frame(center, axis), closed_loop=True)

    def torus(self, center, axis, major, minor, mat, seg_major=24, seg_minor=8, m=IDENTITY):
        frame = m @ _frame(center, axis)
        tu, tv = self.tile(mat)
        grid = []
        for i in range(seg_major):
            a = 2 * math.pi * i / seg_major
            row = []
            for j in range(seg_minor):
                b = 2 * math.pi * j / seg_minor
                r = major + minor * math.cos(b)
                p = Vector((r * math.cos(a), minor * math.sin(b), r * math.sin(a)))
                row.append(self.bm.verts.new(u2b(frame @ p)))
            grid.append(row)
        for i in range(seg_major):
            i2 = (i + 1) % seg_major
            for j in range(seg_minor):
                j2 = (j + 1) % seg_minor
                a = 2 * math.pi * (i + 0.5) / seg_major
                b = 2 * math.pi * (j + 0.5) / seg_minor
                n_local = Vector((math.cos(b) * math.cos(a), math.sin(b), math.cos(b) * math.sin(a)))
                n = (frame.to_3x3() @ n_local).normalized()
                u0 = i / seg_major * 2 * math.pi * major / tu
                u1 = (i + 1) / seg_major * 2 * math.pi * major / tu
                v0 = j / seg_minor * 2 * math.pi * minor / tv
                v1 = (j + 1) / seg_minor * 2 * math.pi * minor / tv
                self.face([grid[i][j], grid[i2][j], grid[i2][j2], grid[i][j2]], mat, n, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)])

    def lathe(self, profile, mat, segments=24, m=IDENTITY, a0=0.0, a1=2 * math.pi, closed_loop=False, mats=None):
        """Revolve (r, h) profile points around local +Y. Normal points to the right of the traversal direction,
        i.e. traverse bottom-center -> outer -> top-center for a solid. mats: optional per-segment material list."""
        full = abs((a1 - a0) - 2 * math.pi) < 1e-6
        steps = segments if full else segments + 1
        tu, tv = self.tile(mat)
        rings = []
        for (r, hgt) in profile:
            if r <= 1e-6:
                rings.append([self.bm.verts.new(u2b(m @ Vector((0, hgt, 0))))] * steps)
                continue
            row = []
            for i in range(steps):
                ang = a0 + (a1 - a0) * i / segments
                row.append(self.bm.verts.new(u2b(m @ Vector((r * math.cos(ang), hgt, r * math.sin(ang))))))
            rings.append(row)
        vacc = [0.0]
        for k in range(1, len(profile)):
            (r0, h0), (r1, h1) = profile[k - 1], profile[k]
            vacc.append(vacc[-1] + math.hypot(r1 - r0, h1 - h0))
        R = m.to_3x3()
        for k in range(len(profile) - 1):
            (r0, h0), (r1, h1) = profile[k], profile[k + 1]
            seg_mat = mats[k] if mats else mat
            stu, stv = self.tile(seg_mat)
            dr, dh = r1 - r0, h1 - h0
            n2 = Vector((dh, -dr))
            if n2.length < 1e-9:
                continue
            n2.normalize()
            ravg = max((r0 + r1) / 2, 0.02)
            for i in range(segments):
                i2 = (i + 1) % steps if full else i + 1
                mid = a0 + (a1 - a0) * (i + 0.5) / segments
                n_local = Vector((n2.x * math.cos(mid), n2.y, n2.x * math.sin(mid)))
                n = (R @ n_local).normalized()
                vs = [rings[k][i], rings[k][i2], rings[k + 1][i2], rings[k + 1][i]]
                u_a = (a0 + (a1 - a0) * i / segments) * ravg / stu
                u_b = (a0 + (a1 - a0) * (i + 1) / segments) * ravg / stu
                uvs = [(u_a, vacc[k] / stv), (u_b, vacc[k] / stv), (u_b, vacc[k + 1] / stv), (u_a, vacc[k + 1] / stv)]
                uniq = []
                uniq_uv = []
                for v, uv in zip(vs, uvs):
                    if v not in uniq:
                        uniq.append(v)
                        uniq_uv.append(uv)
                if len(uniq) >= 3:
                    self.face(uniq, seg_mat, n, uniq_uv)

    def prism(self, poly2d, depth, mat, m=IDENTITY, side_mat=None, caps=True, back_cap=True):
        """Extrude a 2D polygon (local XY, any winding) along local +Z from 0 to depth."""
        area = sum(poly2d[i][0] * poly2d[(i + 1) % len(poly2d)][1] - poly2d[(i + 1) % len(poly2d)][0] * poly2d[i][1] for i in range(len(poly2d)))
        pts = list(poly2d) if area > 0 else list(reversed(poly2d))   # make CCW
        R = m.to_3x3()
        front = [m @ Vector((x, y, 0)) for x, y in pts]
        back = [m @ Vector((x, y, depth)) for x, y in pts]
        fv = [self.bm.verts.new(u2b(p)) for p in front]
        bv = [self.bm.verts.new(u2b(p)) for p in back]
        if caps:
            nf = (R @ Vector((0, 0, -1))).normalized()
            self.face(fv, mat, nf, self.planar_uv(front, nf, mat))
            if back_cap:
                nb = (R @ Vector((0, 0, 1))).normalized()
                self.face(bv, mat, nb, self.planar_uv(back, nb, mat))
        sm = side_mat or mat
        n = len(pts)
        for i in range(n):
            j = (i + 1) % n
            ex, ey = pts[j][0] - pts[i][0], pts[j][1] - pts[i][1]
            nl = Vector((ey, -ex, 0)).normalized()
            nn = (R @ nl).normalized()
            quad = [front[i], front[j], back[j], back[i]]
            self.face([fv[i], fv[j], bv[j], bv[i]], sm, nn, self.planar_uv(quad, nn, sm))

    def tube(self, points, radius, mat, segments=10, bend=0.0, bend_steps=4, caps=True, m=IDENTITY):
        """Pipe along a polyline (Unity space) with optional rounded corners of radius `bend`."""
        P = [m @ Vector(p) for p in points]
        path = _round_corners(P, bend, bend_steps) if bend > 0 and len(P) > 2 else P
        tu, tv = self.tile(mat)
        frames = _parallel_transport(path)
        rings = []
        dist = 0.0
        vcoords = []
        for k, (p, (t, nx, ny)) in enumerate(zip(path, frames)):
            if k > 0:
                dist += (path[k] - path[k - 1]).length
            vcoords.append(dist / tv)
            row = []
            for i in range(segments):
                ang = 2 * math.pi * i / segments
                row.append(self.bm.verts.new(u2b(p + (nx * math.cos(ang) + ny * math.sin(ang)) * radius)))
            rings.append(row)
        circ = 2 * math.pi * radius
        for k in range(len(path) - 1):
            t, nx, ny = frames[k]
            t2, nx2, ny2 = frames[k + 1]
            for i in range(segments):
                j = (i + 1) % segments
                mid = 2 * math.pi * (i + 0.5) / segments
                n = ((nx + nx2) * math.cos(mid) + (ny + ny2) * math.sin(mid)).normalized()
                u0 = i / segments * circ / tu
                u1 = (i + 1) / segments * circ / tu
                self.face([rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]], mat, n,
                          [(u0, vcoords[k]), (u1, vcoords[k]), (u1, vcoords[k + 1]), (u0, vcoords[k + 1])])
        if caps:
            for row, (t, nx, ny), sgn in ((rings[0], frames[0], -1), (rings[-1], frames[-1], 1)):
                uvs = [(math.cos(2 * math.pi * i / segments) * radius / tu, math.sin(2 * math.pi * i / segments) * radius / tv) for i in range(segments)]
                self.face(list(row), mat, t * sgn, uvs)

    def sweep(self, profile, path, mat, closed=False, up=(0, 1, 0), m=IDENTITY, caps=True):
        """Sweep a closed 2D profile [(x, y)...] (x = side, y = up relative to the path) along a polyline path.
        The profile is oriented with a fixed `up` hint, which suits door frames, trims and rails."""
        P = [m @ Vector(p) for p in path]
        n_path = len(P)
        upv = (m.to_3x3() @ Vector(up)).normalized()
        tu, tv = self.tile(mat)
        rings = []
        frames = []
        for k in range(n_path):
            if closed:
                prev_p = P[k - 1]
                next_p = P[(k + 1) % n_path]
            else:
                prev_p = P[max(k - 1, 0)]
                next_p = P[min(k + 1, n_path - 1)]
            t = (next_p - prev_p).normalized()
            side = t.cross(upv)
            if side.length < 1e-6:
                side = _perp(t)
            side.normalize()
            yv = side.cross(t).normalized()
            # miter: scale the profile so walls keep constant thickness through corners
            scale = 1.0
            if 0 < k < n_path - 1 or closed:
                d1 = (P[k] - prev_p).normalized()
                d2 = (next_p - P[k]).normalized()
                cosh = max(0.2, d1.dot(t))
                scale = 1.0 / cosh if d1.length > 0 and d2.length > 0 else 1.0
            row = [self.bm.verts.new(u2b(P[k] + side * (px * scale) + yv * py)) for px, py in profile]
            rings.append(row)
            frames.append((t, side, yv))
        n_prof = len(profile)
        dist = [0.0]
        for k in range(1, n_path):
            dist.append(dist[-1] + (P[k] - P[k - 1]).length)
        if closed:
            dist.append(dist[-1] + (P[0] - P[-1]).length)
        perim = [0.0]
        for i in range(1, n_prof + 1):
            a, b = profile[i - 1], profile[i % n_prof]
            perim.append(perim[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
        segs = n_path if closed else n_path - 1
        for k in range(segs):
            k2 = (k + 1) % n_path
            t, side, yv = frames[k]
            for i in range(n_prof):
                j = (i + 1) % n_prof
                ex, ey = profile[j][0] - profile[i][0], profile[j][1] - profile[i][1]
                nl = Vector((ey, -ex)).normalized()  # outward for CCW profiles
                n = (side * nl.x + yv * nl.y).normalized()
                uvs = [(dist[k] / tu, perim[i] / tv), (dist[k] / tu, perim[i + 1] / tv),
                       (dist[k + 1] / tu, perim[i + 1] / tv), (dist[k + 1] / tu, perim[i] / tv)]
                self.face([rings[k][i], rings[k][j], rings[k2][j], rings[k2][i]], mat, n, uvs)
        if caps and not closed:
            for row, (t, side, yv), sgn in ((rings[0], frames[0], -1), (rings[-1], frames[-1], 1)):
                pts = [P[0] if sgn < 0 else P[-1]]
                uvs = [(px / tu, py / tv) for px, py in profile]
                self.face(list(row), mat, t * sgn, uvs)

    # --- finish ----------------------------------------------------------------------------------------------
    def build(self, collection=None, smooth_angle=50.0, weighted=True, parent=None):
        mesh = bpy.data.meshes.new(self.name)
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=1e-5)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for name in self.mats:
            mesh.materials.append(material(name))
        mesh.set_sharp_from_angle(angle=math.radians(smooth_angle))
        obj = bpy.data.objects.new(self.name, mesh)
        (collection or bpy.context.scene.collection).objects.link(obj)
        if weighted:
            mod = obj.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL")
            mod.keep_sharp = True
            mod.weight = 50
        if parent is not None:
            obj.parent = parent
        return obj


def _scale_of(m):
    return m.to_3x3().col[0].length


def _perp(z):
    ref = Vector((0, 1, 0)) if abs(z.y) < 0.9 else Vector((1, 0, 0))
    x = ref.cross(z).normalized()
    return x


def _frame(center, axis):
    """Matrix whose local +Y is `axis` and origin is `center` (Unity space)."""
    y = Vector(axis).normalized()
    x = _perp(y)
    z = x.cross(y)
    mat = Matrix((
        (x.x, y.x, z.x, center[0]),
        (x.y, y.y, z.y, center[1]),
        (x.z, y.z, z.z, center[2]),
        (0, 0, 0, 1)))
    return mat


def _parallel_transport(path):
    frames = []
    t0 = (path[1] - path[0]).normalized()
    nx = _perp(t0)
    for k in range(len(path)):
        if k == 0:
            t = t0
        elif k == len(path) - 1:
            t = (path[k] - path[k - 1]).normalized()
        else:
            t = ((path[k] - path[k - 1]).normalized() + (path[k + 1] - path[k]).normalized()).normalized()
        nx = (nx - t * nx.dot(t))
        if nx.length < 1e-6:
            nx = _perp(t)
        nx.normalize()
        ny = t.cross(nx)
        frames.append((t, nx, ny))
    return frames


def _round_corners(P, radius, steps):
    out = [P[0]]
    for k in range(1, len(P) - 1):
        a, b, c = P[k - 1], P[k], P[k + 1]
        d1 = (b - a).normalized()
        d2 = (c - b).normalized()
        r = min(radius, (b - a).length * 0.49, (c - b).length * 0.49)
        start = b - d1 * r
        end = b + d2 * r
        for s in range(steps + 1):
            t = s / steps
            q = (1 - t) ** 2 * start + 2 * (1 - t) * t * b + t * t * end  # quadratic bezier through the corner
            out.append(q)
    out.append(P[-1])
    return out


# ----------------------------------------------------------------------------------------------------------------------
# Scene / export utilities
# ----------------------------------------------------------------------------------------------------------------------

def collection(name, parent=None):
    col = bpy.data.collections.get(name) or bpy.data.collections.new(name)
    if col.name not in [c.name for c in (parent or bpy.context.scene.collection).children]:
        (parent or bpy.context.scene.collection).children.link(col)
    return col


def empty(name, pos=(0, 0, 0), parent=None, collection_=None):
    e = bpy.data.objects.new(name, None)
    e.location = u2b(pos)
    (collection_ or bpy.context.scene.collection).objects.link(e)
    if parent:
        e.parent = parent
    return e


def tri_count(objs):
    dg = bpy.context.evaluated_depsgraph_get()
    total = 0
    for o in objs:
        if o.type != "MESH":
            continue
        me = o.evaluated_get(dg).to_mesh()
        me.calc_loop_triangles()
        total += len(me.loop_triangles)
        o.evaluated_get(dg).to_mesh_clear()
    return total


GROUP_EMPTIES = {"Exterior", "Interior", "Anchors", "InteriorCollision"}


def export_fbx(path, objects):
    """Export roots + descendants. The exporter's Apply Transform (needed for an exact Unity-space round trip) only
    converts objects up to one level below a root correctly, so deeper objects are temporarily re-parented to their root
    (world pose kept) and restored afterwards. Pure grouping empties (GROUP_EMPTIES) are left out of the file."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    restore = []
    for root in objects:
        for o in list(root.children_recursive):
            if o.parent is not root:
                world = o.matrix_world.copy()
                restore.append((o, o.parent, world))
                o.parent = root
                o.matrix_world = world
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
        for c in o.children_recursive:
            if not (c.type == "EMPTY" and c.name in GROUP_EMPTIES):
                c.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=True, object_types={"MESH", "EMPTY"}, use_mesh_modifiers=True, mesh_smooth_type="OFF",
        add_leaf_bones=False, bake_anim=False, path_mode="STRIP", axis_forward="-Z", axis_up="Y", use_custom_props=False)
    for o, parent, world in reversed(restore):
        o.parent = parent
        o.matrix_world = world


def save_blend(name):
    os.makedirs(BLEND_DIR, exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(BLEND_DIR, name + ".blend"), compress=True)


def render_preview(path, objects=None, size=(960, 640), view=(1.0, 0.7, 1.2), lens=40, margin=1.15, engine="BLENDER_EEVEE", focus=None, world_strength=0.6):
    """Quick lit turntable-style still for review. view: Unity-space direction from target toward the camera."""
    sc = bpy.context.scene
    objs = objects or [o for o in sc.objects if o.type == "MESH"]
    mn = Vector((1e9, 1e9, 1e9))
    mx = -mn
    for o in objs:
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            mn = Vector(map(min, mn, w))
            mx = Vector(map(max, mx, w))
    center = (mn + mx) / 2 if focus is None else u2b(focus)
    radius = (mx - mn).length / 2
    cam_data = bpy.data.cameras.get("PreviewCam") or bpy.data.cameras.new("PreviewCam")
    cam_data.lens = lens
    cam_data.clip_end = 2000
    cam = bpy.data.objects.get("PreviewCam") or bpy.data.objects.new("PreviewCam", cam_data)
    if cam.name not in sc.collection.objects:
        sc.collection.objects.link(cam)
    d = u2b(view).normalized()
    fov = 2 * math.atan(18.0 / lens)
    dist = radius * margin / math.sin(fov / 2)
    cam.location = center + d * dist
    cam.rotation_euler = (center - cam.location).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam
    for nm, loc, energy in (("KeyL", (1.0, -1.2, 1.5), 4.0), ("FillL", (-1.4, -0.6, 0.6), 1.5), ("RimL", (0.2, 1.6, 1.2), 3.0)):
        ld = bpy.data.lights.get(nm) or bpy.data.lights.new(nm, "SUN")
        ld.energy = energy
        lo = bpy.data.objects.get(nm) or bpy.data.objects.new(nm, ld)
        if lo.name not in sc.collection.objects:
            sc.collection.objects.link(lo)
        lo.rotation_euler = (-Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    if sc.world is None:
        sc.world = bpy.data.worlds.new("PreviewWorld")
    sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes.get("Background")
    bg.inputs[0].default_value = (0.05, 0.06, 0.065, 1)
    bg.inputs[1].default_value = world_strength
    sc.render.engine = engine
    sc.render.resolution_x, sc.render.resolution_y = size
    sc.render.film_transparent = False
    try:
        sc.view_settings.view_transform = "AgX"
    except TypeError:
        pass
    if engine == "BLENDER_EEVEE":
        try:
            sc.eevee.taa_render_samples = 24
        except AttributeError:
            pass
    os.makedirs(os.path.dirname(path), exist_ok=True)
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    return path


# ----------------------------------------------------------------------------------------------------------------------
# 2D outline helpers and planar fills shared by the kit and submarine generators
# ----------------------------------------------------------------------------------------------------------------------

def rounded_top_outline(w, h, r, seg=6):
    """Door/arch opening: straight sides and bottom, rounded top corners. CCW, bottom-left first, origin bottom-center."""
    pts = [(-w / 2, 0.0), (w / 2, 0.0)]
    for i in range(seg + 1):
        a = (math.pi / 2) * i / seg
        pts.append((w / 2 - r + r * math.cos(a), h - r + r * math.sin(a)))
    for i in range(seg + 1):
        a = math.pi / 2 + (math.pi / 2) * i / seg
        pts.append((-w / 2 + r + r * math.cos(a), h - r + r * math.sin(a)))
    return pts


def circle(r, seg=16, cx=0.0, cy=0.0, start=0.0):
    return [(cx + r * math.cos(start + 2 * math.pi * i / seg), cy + r * math.sin(start + 2 * math.pi * i / seg)) for i in range(seg)]


def _ray_poly(c, d, poly):
    """Distance along ray c + t*d to the nearest crossing of a closed 2D polygon."""
    best = None
    n = len(poly)
    for i in range(n):
        px, py = poly[i]
        qx, qy = poly[(i + 1) % n]
        ex, ey = qx - px, qy - py
        den = d[0] * ey - d[1] * ex
        if abs(den) < 1e-12:
            continue
        t = ((px - c[0]) * ey - (py - c[1]) * ex) / den
        u = ((px - c[0]) * d[1] - (py - c[1]) * d[0]) / den
        if t > 1e-9 and -1e-9 <= u <= 1 + 1e-9 and (best is None or t < best):
            best = t
    return best


def bridge(mb, c, outer, inner, z, normal_z, mat, samples=24, m=IDENTITY):
    """Planar region between two polygons that are star-shaped around c (e.g. wall with porthole, bulkhead disc with
    a door opening). Quads are built along shared rays, which include every vertex angle of both polygons."""
    angles = {round(2 * math.pi * i / samples, 6) for i in range(samples)}
    for poly in (outer, inner):
        for x, y in poly:
            angles.add(round(math.atan2(y - c[1], x - c[0]) % (2 * math.pi), 6))
    angles = sorted(angles)
    ring_in, ring_out = [], []
    for a in angles:
        d = (math.cos(a), math.sin(a))
        ti = _ray_poly(c, d, inner)
        to = _ray_poly(c, d, outer)
        ring_in.append((c[0] + d[0] * ti, c[1] + d[1] * ti))
        ring_out.append((c[0] + d[0] * to, c[1] + d[1] * to))
    n = len(angles)
    for i in range(n):
        j = (i + 1) % n
        pts = [ring_in[i], ring_in[j], ring_out[j], ring_out[i]]
        uniq = []
        for p in pts:
            if all(abs(p[0] - q[0]) > 1e-6 or abs(p[1] - q[1]) > 1e-6 for q in uniq):
                uniq.append(p)
        if len(uniq) >= 3:
            mb.poly([(x, y, z) for x, y in uniq], mat, normal_u=(0, 0, normal_z), m=m)


def face_with_round_hole(mb, w, h, cx, cy, r, z, normal_z, mat, seg=24, m=IDENTITY):
    rect = [(-w / 2, 0.0), (w / 2, 0.0), (w / 2, h), (-w / 2, h)]
    bridge(mb, (cx, cy), rect, circle(r, seg, cx, cy), z, normal_z, mat, samples=seg, m=m)


def face_around_opening(mb, w, h, outline, z, normal_z, mat, m=IDENTITY):
    """Rectangle [-w/2,w/2]x[0,h] at depth z minus an opening touching the bottom edge (outline from
    rounded_top_outline). Built from left/right slabs plus vertical strips above the opening's top curve."""
    xs = [p[0] for p in outline]
    left, right = min(xs), max(xs)
    mb.poly([(-w / 2, 0, z), (left, 0, z), (left, h, z), (-w / 2, h, z)], mat, normal_u=(0, 0, normal_z), m=m)
    mb.poly([(right, 0, z), (w / 2, 0, z), (w / 2, h, z), (right, h, z)], mat, normal_u=(0, 0, normal_z), m=m)
    top = [p for p in outline if p[1] > 0.0]
    top = sorted(top, key=lambda p: p[0])
    for i in range(len(top) - 1):
        (x0, y0), (x1, y1) = top[i], top[i + 1]
        if x1 - x0 < 1e-6:
            continue
        mb.poly([(x0, y0, z), (x1, y1, z), (x1, h, z), (x0, h, z)], mat, normal_u=(0, 0, normal_z), m=m)


def opening_jambs(mb, outline, z0, z1, mat, m=IDENTITY):
    """Inner surfaces of an opening through a wall from z0 to z1 (normals point into the opening)."""
    pts = outline
    n = len(pts)
    for i in range(n):
        a, b = pts[i], pts[(i + 1) % n]
        if a[1] == 0.0 and b[1] == 0.0:
            continue  # no surface along the floor
        ex, ey = b[0] - a[0], b[1] - a[1]
        nrm = (-ey, ex, 0)  # inward for CCW outline
        mb.poly([(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], mat, normal_u=nrm, m=m)


# ----------------------------------------------------------------------------------------------------------------------
# Object transforms authored in Unity space (verified to round-trip exactly through the FBX export)
# ----------------------------------------------------------------------------------------------------------------------

U2B = Matrix(((-1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))


def set_unity_transform(obj, unity_matrix, parent=None):
    """Place obj with a Unity-space world matrix (from trs) and optionally parent it (keeping the world pose)."""
    obj.matrix_world = U2B @ unity_matrix @ U2B.inverted()
    if parent is not None:
        world = obj.matrix_world.copy()
        obj.parent = parent
        obj.matrix_world = world
    return obj


def mesh_at(name, pivot_matrix, build_fn, parent=None, weighted=True):
    """Build a mesh whose vertices are authored in the pivot's local Unity space, placed at pivot_matrix."""
    mb = MB(name)
    build_fn(mb)
    obj = mb.build(weighted=weighted)
    return set_unity_transform(obj, pivot_matrix, parent)


def anchor(name, unity_matrix, parent=None):
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.2
    bpy.context.scene.collection.objects.link(e)
    return set_unity_transform(e, unity_matrix, parent)
