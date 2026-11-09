"""Generates the project's Shader Graphs (URP) from compact Python descriptions.

Each graph is small: input nodes (position, screen position, scene depth, time, UV, normal, properties) feed one
Custom Function node whose math lives in Assets/Shaders/HLSL/*.hlsl; its outputs drive the master stack blocks. The
graphs open and edit normally in Shader Graph; regenerate after changing this file.

Run with any Python 3:  python Art/ShaderSource/make_shadergraphs.py
"""
import json
import os
import uuid

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SG_DIR = os.path.join(ROOT, "Assets", "Shaders")
HLSL_DIR = os.path.join(SG_DIR, "HLSL")

# Fixed GUIDs for the HLSL includes so graphs can reference them before Unity imports anything.
HLSL_GUIDS = {
    "SubGameWater.hlsl": "5e2a9c41b07d4f6e9a1c3d8e7f604a11",
    "SubGameFX.hlsl": "8b4d1f02c6e94a7b8d2e5f6a9c013b22",
}


def oid():
    return uuid.uuid4().hex


def v(*xs):
    keys = "xyzw"
    return {keys[i]: float(x) for i, x in enumerate(xs)}


class Graph:
    def __init__(self, name, lit, transparent=False, blend="alpha", render_face="front", zwrite="auto",
                 cast_shadows=True, receive_shadows=True, path="SubGame"):
        self.name = name
        self.lit = lit
        self.objects = []
        self.nodes = []
        self.edges = []
        self.props = []
        self.vertex_blocks = []
        self.fragment_blocks = []
        self.x = -1400.0
        target_id, sub_id = oid(), oid()
        self.graph = {
            "m_SGVersion": 3, "m_Type": "UnityEditor.ShaderGraph.GraphData", "m_ObjectId": oid(),
            "m_Properties": [], "m_Keywords": [], "m_Dropdowns": [], "m_CategoryData": [],
            "m_Nodes": [], "m_GroupDatas": [], "m_StickyNoteDatas": [], "m_Edges": [],
            "m_VertexContext": {"m_Position": {"x": 0.0, "y": 0.0}, "m_Blocks": []},
            "m_FragmentContext": {"m_Position": {"x": 0.0, "y": 200.0}, "m_Blocks": []},
            "m_PreviewData": {"serializedMesh": {"m_SerializedMesh": "{\"mesh\":{\"instanceID\":0}}", "m_Guid": ""}, "preventRotation": False},
            "m_Path": path, "m_GraphPrecision": 1, "m_PreviewMode": 2, "m_OutputNode": {"m_Id": ""}, "m_SubDatas": [],
            "m_ActiveTargets": [{"m_Id": target_id}],
        }
        self.category = {"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.CategoryData", "m_ObjectId": oid(), "m_Name": "", "m_ChildObjectList": []}
        self.target = {
            "m_SGVersion": 1, "m_Type": "UnityEditor.Rendering.Universal.ShaderGraph.UniversalTarget", "m_ObjectId": target_id,
            "m_Datas": [], "m_ActiveSubTarget": {"m_Id": sub_id}, "m_AllowMaterialOverride": False,
            "m_SurfaceType": 1 if transparent else 0, "m_ZTestMode": 4,
            "m_ZWriteControl": {"auto": 0, "on": 1, "off": 2}[zwrite],
            "m_AlphaMode": {"alpha": 0, "premultiply": 1, "additive": 2, "multiply": 3}[blend],
            "m_RenderFace": {"both": 0, "back": 1, "front": 2}[render_face],
            "m_AlphaClip": False, "m_CastShadows": cast_shadows, "m_ReceiveShadows": receive_shadows, "m_DisableTint": False,
            "m_AdditionalMotionVectorMode": 0, "m_AlembicMotionVectors": False, "m_SupportsLODCrossFade": False,
            "m_CustomEditorGUI": "", "m_SupportVFX": False,
        }
        if lit:
            self.subtarget = {"m_SGVersion": 2, "m_Type": "UnityEditor.Rendering.Universal.ShaderGraph.UniversalLitSubTarget", "m_ObjectId": sub_id,
                              "m_WorkflowMode": 1, "m_NormalDropOffSpace": 0, "m_ClearCoat": False, "m_BlendModePreserveSpecular": True}
        else:
            self.subtarget = {"m_SGVersion": 0, "m_Type": "UnityEditor.Rendering.Universal.ShaderGraph.UniversalUnlitSubTarget", "m_ObjectId": sub_id}
        for d in ("Position", "Normal", "Tangent"):
            self.block("VertexDescription." + d)

    # ------------------------------------------------------------------ slots / nodes

    @staticmethod
    def slot(kind, sid, name, io, stage=3, value=None, ref_name=None, extra=None):
        t = {
            "f1": "Vector1MaterialSlot", "f2": "Vector2MaterialSlot", "f3": "Vector3MaterialSlot", "f4": "Vector4MaterialSlot",
            "tex": "Texture2DMaterialSlot", "texin": "Texture2DInputMaterialSlot", "rgb": "ColorRGBMaterialSlot",
            "normal": "NormalMaterialSlot", "position": "PositionMaterialSlot", "tangent": "TangentMaterialSlot",
            "screen": "ScreenPositionMaterialSlot",
        }[kind]
        d = {"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph." + t, "m_ObjectId": oid(), "m_Id": sid, "m_DisplayName": name,
             "m_SlotType": 1 if io == "out" else 0, "m_Hidden": False, "m_ShaderOutputName": ref_name or name, "m_StageCapability": stage}
        if kind in ("tex", "texin"):
            d["m_BareResource"] = False
            if kind == "texin":
                d["m_Texture"] = {"m_SerializedTexture": "", "m_Guid": ""}
                d["m_DefaultType"] = 0
            return d
        zero = {"f1": 0.0, "f2": v(0, 0), "f3": v(0, 0, 0), "f4": v(0, 0, 0, 0), "rgb": v(0, 0, 0), "normal": v(0, 0, 0),
                "position": v(0, 0, 0), "tangent": v(0, 0, 0), "screen": v(0, 0, 0, 0)}[kind]
        d["m_Value"] = value if value is not None else zero
        d["m_DefaultValue"] = zero
        d["m_Labels"] = []
        if extra:
            d.update(extra)
        return d

    def _node(self, typ, name, slots, version=0, **fields):
        node = {"m_SGVersion": version, "m_Type": "UnityEditor.ShaderGraph." + typ, "m_ObjectId": oid(), "m_Group": {"m_Id": ""},
                "m_Name": name,
                "m_DrawState": {"m_Expanded": True, "m_Position": {"serializedVersion": "2", "x": self.x, "y": 40.0 * len(self.nodes) - 400.0,
                                                                   "width": 200.0, "height": 120.0}},
                "m_Slots": [{"m_Id": s["m_ObjectId"]} for s in slots], "synonyms": [], "m_Precision": 0, "m_PreviewExpanded": False,
                "m_DismissedVersion": 0, "m_PreviewMode": 0, "m_CustomColors": {"m_SerializableColors": []}}
        node.update(fields)
        self.objects.extend(slots)
        self.objects.append(node)
        self.nodes.append(node)
        return node

    def block(self, descriptor):
        stage = 1 if descriptor.startswith("Vertex") else 2
        short = descriptor.split(".")[1]
        kinds = {
            "Position": ("position", "Position", {"m_Space": 0}), "Normal": ("normal", "Normal", {"m_Space": 0}),
            "Tangent": ("tangent", "Tangent", {"m_Space": 0}),
            "BaseColor": ("rgb", "Base Color", {"m_ColorMode": 0, "m_DefaultColor": {"r": 0.5, "g": 0.5, "b": 0.5, "a": 1.0}}),
            "NormalTS": ("normal", "Normal (Tangent Space)", {"m_Space": 3}),
            "Metallic": ("f1", "Metallic", None), "Smoothness": ("f1", "Smoothness", None),
            "Emission": ("rgb", "Emission", {"m_ColorMode": 1, "m_DefaultColor": {"r": 0.0, "g": 0.0, "b": 0.0, "a": 1.0}}),
            "Occlusion": ("f1", "Ambient Occlusion", None), "Alpha": ("f1", "Alpha", None),
        }
        kind, display, extra = kinds[short]
        defaults = {"Smoothness": 0.5, "Occlusion": 1.0, "Alpha": 1.0}
        value = defaults.get(short)
        if short == "BaseColor":
            value = v(0.5, 0.5, 0.5)
        s = self.slot(kind, 0, display, "in", stage=stage, value=value, ref_name=short, extra=extra)
        node = {"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.BlockNode", "m_ObjectId": oid(), "m_Group": {"m_Id": ""},
                "m_Name": descriptor,
                "m_DrawState": {"m_Expanded": True, "m_Position": {"serializedVersion": "2", "x": 0.0, "y": 0.0, "width": 0.0, "height": 0.0}},
                "m_Slots": [{"m_Id": s["m_ObjectId"]}], "synonyms": [], "m_Precision": 0, "m_PreviewExpanded": True, "m_DismissedVersion": 0,
                "m_PreviewMode": 0, "m_CustomColors": {"m_SerializableColors": []}, "m_SerializedDescriptor": descriptor}
        self.objects.extend([s, node])
        self.nodes.append(node)
        (self.vertex_blocks if stage == 1 else self.fragment_blocks).append(node)
        return node

    # input nodes -------------------------------------------------------

    def position(self, space=4):
        s = self.slot("f3", 0, "Out", "out")
        return self._node("PositionNode", "Position", [s], version=1, m_Space=space, m_PositionSource=0)

    def screen_position(self, raw=True):
        s = self.slot("f4", 0, "Out", "out")
        return self._node("ScreenPositionNode", "Screen Position", [s], m_ScreenSpaceType=1 if raw else 0)

    def scene_depth(self, mode=2):
        uv = self.slot("screen", 0, "UV", "in", extra={"m_ScreenSpaceType": 0})
        out = self.slot("f1", 1, "Out", "out", stage=2)
        return self._node("SceneDepthNode", "Scene Depth", [uv, out], m_DepthSamplingMode=mode)

    def time(self):
        slots = [self.slot("f1", i, n, "out") for i, n in enumerate(["Time", "Sine Time", "Cosine Time", "Delta Time", "Smooth Delta"])]
        return self._node("TimeNode", "Time", slots)

    def uv(self, channel=0):
        s = self.slot("f4", 0, "Out", "out")
        return self._node("UVNode", "UV", [s], m_OutputChannel=channel)

    def normal(self, space=2):
        s = self.slot("f3", 0, "Out", "out", value=v(0, 0, 1))
        return self._node("NormalVectorNode", "Normal Vector", [s], m_Space=space)

    # properties ----------------------------------------------------------

    def _prop(self, typ, version, name, ref, extra, exposed=True, global_decl=False):
        p = {"m_SGVersion": version, "m_Type": "UnityEditor.ShaderGraph.Internal." + typ, "m_ObjectId": oid(),
             "m_Guid": {"m_GuidSerialized": str(uuid.uuid4())}, "promotedFromAssetID": "", "promotedFromCategoryName": "", "promotedOrdering": -1,
             "m_Name": name, "m_DefaultRefNameVersion": 1, "m_RefNameGeneratedByDisplayName": name, "m_DefaultReferenceName": ref,
             "m_OverrideReferenceName": "", "m_GeneratePropertyBlock": exposed, "m_UseCustomSlotLabel": False, "m_CustomSlotLabel": "",
             "m_DismissedVersion": 0, "m_Precision": 0, "overrideHLSLDeclaration": global_decl, "hlslDeclarationOverride": 1 if global_decl else 0,
             "m_Hidden": False, "m_PerRendererData": False, "m_customAttributes": []}
        p.update(extra)
        self.objects.append(p)
        self.props.append(p)
        return p

    def color(self, name, ref, rgba, hdr=False):
        return self._prop("ColorShaderProperty", 3, name, ref, {"m_Value": {"r": rgba[0], "g": rgba[1], "b": rgba[2], "a": rgba[3]},
                                                                "isMainColor": False, "m_ColorMode": 1 if hdr else 0})

    def float(self, name, ref, value, exposed=True, global_decl=False):
        return self._prop("Vector1ShaderProperty", 1, name, ref, {"m_Value": float(value), "m_FloatType": 0, "m_LiteralFloatMode": False,
                                                                  "m_RangeValues": {"x": 0.0, "y": 1.0}, "m_SliderType": 0, "m_SliderPower": 3.0,
                                                                  "m_EnumType": 0, "m_CSharpEnumString": "", "m_EnumNames": ["Default"],
                                                                  "m_EnumValues": [0]}, exposed, global_decl)

    def vector4(self, name, ref, xyzw):
        return self._prop("Vector4ShaderProperty", 1, name, ref, {"m_Value": v(*xyzw)})

    def texture(self, name, ref, normal=False):
        return self._prop("Texture2DShaderProperty", 0, name, ref, {"m_Value": {"m_SerializedTexture": "", "m_Guid": ""}, "isMainTexture": False,
                                                                    "useTilingAndOffset": False, "useTexelSize": False, "m_Modifiable": True,
                                                                    "m_DefaultType": 3 if normal else 0})

    def prop_node(self, prop):
        typ = prop["m_Type"].split(".")[-1]
        kind = {"ColorShaderProperty": "f4", "Vector1ShaderProperty": "f1", "Vector4ShaderProperty": "f4", "Texture2DShaderProperty": "tex"}[typ]
        s = self.slot(kind, 0, prop["m_Name"], "out", ref_name="Out")
        return self._node("PropertyNode", "Property", [s], m_Property={"m_Id": prop["m_ObjectId"]})

    # custom function --------------------------------------------------------

    def custom(self, func, hlsl_file, inputs, outputs):
        """inputs/outputs: lists of (name, kind) with kind in f1..f4, texin (inputs only)."""
        slots = []
        sid = 0
        for name, kind in inputs:
            slots.append(self.slot(kind, sid, name, "in"))
            sid += 1
        for name, kind in outputs:
            slots.append(self.slot(kind, sid, name, "out"))
            sid += 1
        self.x += 500.0
        node = self._node("CustomFunctionNode", func + " (Custom Function)", slots, version=1, m_SourceType=0, m_FunctionName=func,
                          m_FunctionSource=HLSL_GUIDS[hlsl_file], m_FunctionSourceUsePragmas=True, m_FunctionBody="")
        node["_slot_ids"] = {s["m_DisplayName"]: s["m_Id"] for s in slots}
        return node

    def connect(self, out_node, in_node, in_name=None, out_slot=0, in_slot=None):
        if in_slot is None:
            in_slot = in_node["_slot_ids"][in_name] if "_slot_ids" in in_node else 0
        self.edges.append({"m_OutputSlot": {"m_Node": {"m_Id": out_node["m_ObjectId"]}, "m_SlotId": out_slot},
                           "m_InputSlot": {"m_Node": {"m_Id": in_node["m_ObjectId"]}, "m_SlotId": in_slot}})

    def to_block(self, func_node, output_name, descriptor):
        blk = next(b for b in self.nodes if b.get("m_SerializedDescriptor") == descriptor)
        self.connect(func_node, blk, out_slot=func_node["_slot_ids"][output_name], in_slot=0)

    # ------------------------------------------------------------------ save

    def save(self):
        for n in self.nodes:
            n.pop("_slot_ids", None)
        self.graph["m_Properties"] = [{"m_Id": p["m_ObjectId"]} for p in self.props]
        self.category["m_ChildObjectList"] = [{"m_Id": p["m_ObjectId"]} for p in self.props]
        self.graph["m_CategoryData"] = [{"m_Id": self.category["m_ObjectId"]}]
        self.graph["m_Nodes"] = [{"m_Id": n["m_ObjectId"]} for n in self.nodes]
        self.graph["m_Edges"] = self.edges
        self.graph["m_VertexContext"]["m_Blocks"] = [{"m_Id": b["m_ObjectId"]} for b in self.vertex_blocks]
        self.graph["m_FragmentContext"]["m_Blocks"] = [{"m_Id": b["m_ObjectId"]} for b in self.fragment_blocks]
        objs = [self.graph, self.category, self.target, self.subtarget] + self.objects
        text = "\n\n".join(json.dumps(o, indent=4) for o in objs) + "\n"
        path = os.path.join(SG_DIR, self.name + ".shadergraph")
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
        print("wrote", os.path.relpath(path, ROOT), len(self.nodes), "nodes", len(self.edges), "edges")


def write_hlsl_metas():
    for file, guid in HLSL_GUIDS.items():
        meta = os.path.join(HLSL_DIR, file + ".meta")
        if os.path.exists(meta):
            continue
        with open(meta, "w", encoding="utf-8", newline="\n") as f:
            f.write("fileFormatVersion: 2\nguid: %s\nShaderIncludeImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n" % guid)


# ----------------------------------------------------------------------------------------------------------------------
# Graphs
# ----------------------------------------------------------------------------------------------------------------------

def water_surface():
    g = Graph("SG_WaterSurface", lit=True, transparent=True, blend="alpha", render_face="both", zwrite="off", cast_shadows=False)
    for d in ("BaseColor", "NormalTS", "Metallic", "Smoothness", "Emission", "Occlusion", "Alpha"):
        g.block("SurfaceDescription." + d)
    pa = g.texture("Ripple Normal A", "_NormalA", normal=True)
    pb = g.texture("Ripple Normal B", "_NormalB", normal=True)
    shallow = g.color("Shallow Color", "_ShallowColor", (0.10, 0.42, 0.40, 1.0))
    deep = g.color("Deep Color", "_DeepColor", (0.02, 0.10, 0.12, 1.0))
    foam = g.color("Foam Color", "_FoamColor", (0.75, 0.85, 0.80, 0.55))
    params = g.vector4("Params (tiling, normal strength, depth fade m, foam m)", "_Params", (0.18, 0.55, 2.2, 0.45))
    scroll = g.vector4("Scroll (A xy, B zw) m/s", "_Scroll", (0.035, 0.02, -0.025, 0.03))
    optics = g.vector4("Optics (smoothness, fresnel pow, deep alpha, shallow alpha)", "_Optics", (0.92, 4.0, 0.9, 0.35))
    f = g.custom("WaterSurface", "SubGameWater.hlsl",
                 [("PositionWS", "f3"), ("ScreenPos", "f4"), ("SceneEye", "f1"), ("Time", "f1"), ("NormalA", "texin"), ("NormalB", "texin"),
                  ("ShallowColor", "f4"), ("DeepColor", "f4"), ("FoamColor", "f4"), ("Params", "f4"), ("Scroll", "f4"), ("Optics", "f4")],
                 [("BaseColor", "f3"), ("NormalTS", "f3"), ("Smoothness", "f1"), ("Alpha", "f1"), ("Emission", "f3")])
    g.connect(g.position(4), f, "PositionWS")
    g.connect(g.screen_position(raw=True), f, "ScreenPos")
    g.connect(g.scene_depth(2), f, "SceneEye", out_slot=1)
    g.connect(g.time(), f, "Time")
    for p, n in ((pa, "NormalA"), (pb, "NormalB"), (shallow, "ShallowColor"), (deep, "DeepColor"), (foam, "FoamColor"),
                 (params, "Params"), (scroll, "Scroll"), (optics, "Optics")):
        g.connect(g.prop_node(p), f, n)
    g.to_block(f, "BaseColor", "SurfaceDescription.BaseColor")
    g.to_block(f, "NormalTS", "SurfaceDescription.NormalTS")
    g.to_block(f, "Smoothness", "SurfaceDescription.Smoothness")
    g.to_block(f, "Alpha", "SurfaceDescription.Alpha")
    g.to_block(f, "Emission", "SurfaceDescription.Emission")
    g.save()


def light_shaft():
    g = Graph("SG_LightShaft", lit=False, transparent=True, blend="additive", render_face="both", zwrite="off", cast_shadows=False,
              receive_shadows=False)
    for d in ("BaseColor", "Alpha"):
        g.block("SurfaceDescription." + d)
    tex = g.texture("Shaft Noise", "_ShaftTex")
    tint = g.color("Tint", "_Tint", (0.6, 0.9, 1.0, 1.0), hdr=True)
    params = g.vector4("Params (intensity, soft depth m, scroll, edge power)", "_Params", (0.35, 1.5, 1.0, 1.5))
    f = g.custom("LightShaft", "SubGameFX.hlsl",
                 [("PositionWS", "f3"), ("NormalWS", "f3"), ("ScreenPos", "f4"), ("SceneEye", "f1"), ("Time", "f1"), ("UV", "f4"),
                  ("ShaftTex", "texin"), ("Tint", "f4"), ("Params", "f4")],
                 [("Color", "f3"), ("Alpha", "f1")])
    g.connect(g.position(4), f, "PositionWS")
    g.connect(g.normal(2), f, "NormalWS")
    g.connect(g.screen_position(raw=True), f, "ScreenPos")
    g.connect(g.scene_depth(2), f, "SceneEye", out_slot=1)
    g.connect(g.time(), f, "Time")
    g.connect(g.uv(0), f, "UV")
    for p, n in ((tex, "ShaftTex"), (tint, "Tint"), (params, "Params")):
        g.connect(g.prop_node(p), f, n)
    g.to_block(f, "Color", "SurfaceDescription.BaseColor")
    g.to_block(f, "Alpha", "SurfaceDescription.Alpha")
    g.save()


def sonar_screen():
    g = Graph("SG_SonarScreen", lit=False, transparent=False, render_face="front", receive_shadows=False)
    g.block("SurfaceDescription.BaseColor")
    tint = g.color("Tint", "_Tint", (0.25, 1.0, 0.75, 1.0), hdr=True)
    params = g.vector4("Params (sweep turns/s, rings, intensity, flash)", "_Params", (0.3, 4.0, 1.6, 0.0))
    f = g.custom("SonarScreen", "SubGameFX.hlsl", [("UV", "f4"), ("Time", "f1"), ("Tint", "f4"), ("Params", "f4")], [("Color", "f3")])
    g.connect(g.uv(0), f, "UV")
    g.connect(g.time(), f, "Time")
    g.connect(g.prop_node(tint), f, "Tint")
    g.connect(g.prop_node(params), f, "Params")
    g.to_block(f, "Color", "SurfaceDescription.BaseColor")
    g.save()


def bioluminescence():
    g = Graph("SG_Bioluminescence", lit=False, transparent=True, blend="additive", render_face="both", zwrite="off", cast_shadows=False,
              receive_shadows=False)
    for d in ("BaseColor", "Alpha"):
        g.block("SurfaceDescription." + d)
    tex = g.texture("Glow Mask", "_GlowTex")
    tint = g.color("Tint", "_Tint", (0.2, 0.9, 1.0, 1.0), hdr=True)
    params = g.vector4("Params (intensity, pulse speed, pulse depth, phase scale)", "_Params", (2.0, 0.8, 0.7, 0.35))
    f = g.custom("Bioluminescence", "SubGameFX.hlsl",
                 [("PositionWS", "f3"), ("UV", "f4"), ("Time", "f1"), ("GlowTex", "texin"), ("Tint", "f4"), ("Params", "f4")],
                 [("Color", "f3"), ("Alpha", "f1")])
    g.connect(g.position(4), f, "PositionWS")
    g.connect(g.uv(0), f, "UV")
    g.connect(g.time(), f, "Time")
    for p, n in ((tex, "GlowTex"), (tint, "Tint"), (params, "Params")):
        g.connect(g.prop_node(p), f, n)
    g.to_block(f, "Color", "SurfaceDescription.BaseColor")
    g.to_block(f, "Alpha", "SurfaceDescription.Alpha")
    g.save()


def waterline_overlay():
    g = Graph("SG_WaterlineOverlay", lit=False, transparent=True, blend="alpha", render_face="both", zwrite="off", cast_shadows=False,
              receive_shadows=False)
    for d in ("BaseColor", "Alpha"):
        g.block("SurfaceDescription." + d)
    level = g.float("Water Level (global)", "_SubGameWaterLevel", -0.4, exposed=False, global_decl=True)
    tint = g.color("Underwater Tint", "_Tint", (0.05, 0.32, 0.34, 0.42))
    line = g.color("Meniscus Color", "_LineColor", (0.75, 0.95, 0.95, 0.85))
    params = g.vector4("Params (line width m, wobble amp, wobble freq, soft)", "_Params", (0.012, 0.01, 7.0, 0.004))
    f = g.custom("WaterlineOverlay", "SubGameFX.hlsl",
                 [("PositionWS", "f3"), ("Time", "f1"), ("WaterLevel", "f1"), ("Tint", "f4"), ("LineColor", "f4"), ("Params", "f4")],
                 [("Color", "f3"), ("Alpha", "f1")])
    g.connect(g.position(4), f, "PositionWS")
    g.connect(g.time(), f, "Time")
    for p, n in ((level, "WaterLevel"), (tint, "Tint"), (line, "LineColor"), (params, "Params")):
        g.connect(g.prop_node(p), f, n)
    g.to_block(f, "Color", "SurfaceDescription.BaseColor")
    g.to_block(f, "Alpha", "SurfaceDescription.Alpha")
    g.save()


if __name__ == "__main__":
    os.makedirs(HLSL_DIR, exist_ok=True)
    write_hlsl_metas()
    water_surface()
    light_shaft()
    sonar_screen()
    bioluminescence()
    waterline_overlay()
