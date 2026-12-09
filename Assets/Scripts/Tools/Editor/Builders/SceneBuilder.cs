using System.Collections.Generic;
using System.Linq;
using SubGame.Core;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Generates Scenes/RestStation_Start: "Hadal Rest Station", a pressurised moon-pool hangar 40 m down. The sub
    /// docks in the pool (deck flush with the walkway); services line the port deck; the pool opens to the sea below.
    ///
    /// Layout (world, 4 m kit grid): hall x [-12, 8], z [-20, 16], floor y = 0, ceiling y = 8. Pool x [-4, 4],
    /// z [-16, 12], water y = -0.4. Dock pose (0, 0.8, 0) facing +Z; outer hatch on the port side at z = 0.3.
    /// </summary>
    public static class SceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/RestStation_Start.unity";
        private const string Kit = "Assets/Art/Kit/";
        private const string Props = "Assets/Art/Props/";

        private const StaticEditorFlags StructureFlags = StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic |
                                                         StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;
        private const StaticEditorFlags PropFlags = StaticEditorFlags.ContributeGI | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;

        private static readonly Color Tungsten = new Color(1f, 0.82f, 0.62f);
        private static readonly Color PoolTeal = new Color(0.25f, 0.85f, 0.8f);

        private static Light sun;
        private static readonly List<Light> poolLights = new List<Light>();

        public static string Build()
        {
            if (FxBuilder.Water == null || FxBuilder.GodRay == null || FxBuilder.FloodCone == null) FxBuilder.Build();   // same guard as PrefabBuilder
            // The volume profiles and the marine snow material are LookBuilder statics too: run on its own after a script
            // reload, this builder used to save the volumes with no profile and the snow with no material (magenta squares).
            if (LookBuilder.Base == null || LookBuilder.MarineSnow == null) LookBuilder.Build();
            poolLights.Clear();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Transform systems = Root("Systems");
            Transform lighting = Root("Lighting");
            Transform station = Root("Station");
            Transform hall = Child(station, "Hangar");
            Transform services = Child(station, "Services");
            Transform clutter = Child(station, "Props");
            Transform exterior = Child(station, "Exterior");
            Transform gameplay = Root("Gameplay");
            Transform world = Root("OpenWater");

            BuildLighting(lighting);
            BuildHangar(hall);
            BuildServices(services);
            BuildClutter(clutter);
            BuildExterior(exterior);
            BuildGameplay(gameplay);
            BuildOpenWater(world);
            BuildSystems(systems);
            ConfigureLightingSettings();
            KitLods(station);
            KitLods(world);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings();
            BuildUtil.Log("scene saved: " + ScenePath + " objects=" + Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Length);
            return ScenePath;
        }

        // ------------------------------------------------------------------ helpers

        private static Transform Root(string name) => new GameObject(name).transform;

        private static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        private static GameObject Place(string path, Transform parent, Vector3 pos, float yaw, StaticEditorFlags flags, Vector3? scale = null, string name = null)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning("[AGENT] missing " + path);
                return null;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            if (scale.HasValue) go.transform.localScale = scale.Value;
            if (name != null) go.name = name;
            SetFlags(go, flags);
            return go;
        }

        private static void SetFlags(GameObject go, StaticEditorFlags flags)
        {
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
        }

        /// <summary>
        /// Drops a placed prop onto whatever is below it (bench, table, floor) so set dressing never floats (LV-001).
        /// The prop is placed above its intended spot and lowered until its renderer bounds touch the first collider below.
        /// </summary>
        private static GameObject Snap(GameObject go)
        {
            if (go == null) return null;
            Physics.SyncTransforms();
            Renderer[] rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return go;
            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);
            var own = new HashSet<Collider>(go.GetComponentsInChildren<Collider>(true));
            float best = float.PositiveInfinity;
            // Five probes (centre and inset corners) so a prop on an edge lands on the support, not past it.
            Vector3 e = b.extents * 0.6f;
            foreach (Vector3 o in new[] { Vector3.zero, new Vector3(e.x, 0f, e.z), new Vector3(-e.x, 0f, e.z), new Vector3(e.x, 0f, -e.z), new Vector3(-e.x, 0f, -e.z) })
            {
                foreach (RaycastHit h in Physics.RaycastAll(new Vector3(b.center.x + o.x, b.min.y + 0.01f, b.center.z + o.z), Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!own.Contains(h.collider) && h.distance < best) best = h.distance;
                }
            }

            if (float.IsPositiveInfinity(best)) return go;
            go.transform.position += Vector3.down * (best - 0.01f);
            return go;
        }

        /// <summary>Adds a box collider fitted to the renderers when the object has no collider of its own.</summary>
        private static void EnsureCollider(GameObject go)
        {
            if (go == null || go.GetComponentInChildren<Collider>(true) != null) return;
            Renderer[] rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);
            var box = go.AddComponent<BoxCollider>();
            Matrix4x4 w2l = go.transform.worldToLocalMatrix;
            Vector3 c = w2l.MultiplyPoint3x4(b.center);
            Vector3 e = b.extents;
            Vector3 size = new Vector3(
                Mathf.Abs(w2l.m00) * e.x + Mathf.Abs(w2l.m01) * e.y + Mathf.Abs(w2l.m02) * e.z,
                Mathf.Abs(w2l.m10) * e.x + Mathf.Abs(w2l.m11) * e.y + Mathf.Abs(w2l.m12) * e.z,
                Mathf.Abs(w2l.m20) * e.x + Mathf.Abs(w2l.m21) * e.y + Mathf.Abs(w2l.m22) * e.z) * 2f;
            box.center = c;
            box.size = size;
        }

        private static void MeshColliders(GameObject go)
        {
            if (go == null) return;
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.name.EndsWith("_LOD1") || mf.name.EndsWith("_LOD2")) continue;   // collide with the full mesh only
                if (mf.GetComponent<Collider>() == null && mf.sharedMesh != null) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
            }
        }

        /// <summary>Kit pieces with a detail LOD (build_station_kit.py, pass E4): the full mesh while a piece is more than
        /// about a fifth of the screen tall (a 4 m wall up to about 17 m away), then the stripped one; structure is never
        /// culled. Rocks keep their own switch points (RockLods).</summary>
        private static void KitLods(Transform root)
        {
            foreach (LODGroup group in root.GetComponentsInChildren<LODGroup>(true))
            {
                if (!group.name.StartsWith("SM_Kit_") && !group.name.StartsWith("Gangway") && group.GetComponentInParent<RuinMarker>() == null)
                {
                    bool kit = false;
                    foreach (Renderer r in group.GetComponentsInChildren<Renderer>(true)) kit |= r.name.StartsWith("SM_Kit_");
                    if (!kit) continue;
                }

                LOD[] lods = group.GetLODs();
                if (lods.Length < 2) continue;
                lods[0].screenRelativeTransitionHeight = 0.18f;
                lods[1].screenRelativeTransitionHeight = 0f;
                group.SetLODs(lods);
                group.fadeMode = LODFadeMode.None;
            }
        }

        /// <summary>Raycasts the generated seabed straight down at (x, z).</summary>
        private static bool Ground(Vector3 xz, out Vector3 point)
        {
            if (Physics.Raycast(new Vector3(xz.x, -3f, xz.z), Vector3.down, out RaycastHit hit, 900f, ~0, QueryTriggerInteraction.Ignore))   // the trench floor is 600 m down
            {
                point = hit.point;
                return true;
            }

            point = new Vector3(xz.x, -24.2f, xz.z);
            return false;
        }

        private static Light PointLight(Transform parent, string name, Vector3 pos, Color color, float range, float intensity, LightmapBakeType mode)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.lightmapBakeType = mode;
            l.shadows = mode == LightmapBakeType.Baked ? LightShadows.Soft : LightShadows.None;
            go.AddComponent<UniversalAdditionalLightData>();
            return l;
        }

        private static Light SpotLight(Transform parent, string name, Vector3 pos, Vector3 euler, Color color, float range, float angle, float intensity, LightmapBakeType mode)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(euler));
            var l = go.AddComponent<Light>();
            l.type = LightType.Spot;
            l.color = color;
            l.range = range;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.5f;
            l.intensity = intensity;
            l.lightmapBakeType = mode;
            l.shadows = mode == LightmapBakeType.Baked ? LightShadows.Soft : LightShadows.None;
            go.AddComponent<UniversalAdditionalLightData>();
            return l;
        }

        // ------------------------------------------------------------------ hangar shell

        private static void BuildHangar(Transform hall)
        {
            Transform floors = Child(hall, "Floors");
            Transform rims = Child(hall, "PoolRims");
            Transform walls = Child(hall, "Walls");
            Transform ceiling = Child(hall, "Ceiling");
            Transform frame = Child(hall, "Frame");
            Transform lamps = Child(hall, "Lamps");

            // Floors: port deck x[-12,-4], starboard deck x[4,8], bow z[12,16] and stern z[-20,-16] across the hall.
            var tiles = new List<Vector3>();
            for (float z = -14f; z <= 10f; z += 4f)
            {
                tiles.Add(new Vector3(-10f, 0f, z));
                tiles.Add(new Vector3(-6f, 0f, z));
                tiles.Add(new Vector3(6f, 0f, z));
            }

            for (float x = -10f; x <= 6f; x += 4f)
            {
                tiles.Add(new Vector3(x, 0f, 14f));
                tiles.Add(new Vector3(x, 0f, -18f));
            }

            foreach (Vector3 p in tiles)
            {
                // Grates over the service trench along the port wall, tread plate elsewhere.
                bool grate = Mathf.Approximately(p.x, -10f) && (p.z > -15f && p.z < -5f);
                GameObject tile = Place(Kit + (grate ? "SM_Kit_FloorGrate_4x4.fbx" : "SM_Kit_Floor_4x4.fbx"), floors, p, 0f, StructureFlags);
                if (tile == null) continue;
                var box = tile.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, -0.1f, 0f);
                box.size = new Vector3(4f, 0.2f, 4f);
            }

            // Pool rims sit 1 cm under the deck: only the hazard lip, fenders and pool walls show.
            for (float z = -14f; z <= 10f; z += 4f)
            {
                // The boarding gangway (z -0.35..0.95) crosses the joint of the two port modules either side of z = 0:
                // those leave their kerb out under it (pass D3: it poked 9.5 cm up through the gangway's deck).
                string port = Mathf.Approximately(z, -2f) ? "SM_Kit_PoolEdge_4_GapStart.fbx" : Mathf.Approximately(z, 2f) ? "SM_Kit_PoolEdge_4_GapEnd.fbx" : null;
                Rim(rims, new Vector3(-5f, -0.01f, z), 90f, port);
                Rim(rims, new Vector3(5f, -0.01f, z), -90f);
            }

            foreach (float x in new[] { -2f, 2f })
            {
                Rim(rims, new Vector3(x, -0.01f, 13f), 180f);
                Rim(rims, new Vector3(x, -0.01f, -17f), 0f);
            }

            // Walls: two 4 m rows. Portholes look out into the sea; one door per long wall (sealed corridors).
            for (int row = 0; row < 2; row++)
            {
                float y = row * 4f;
                for (float z = -18f; z <= 14f; z += 4f)
                {
                    WallPiece(walls, new Vector3(-12f, y, z), 90f, row, z, "port");
                    WallPiece(walls, new Vector3(8f, y, z), -90f, row, z, "starboard");
                }

                for (float x = -10f; x <= 6f; x += 4f)
                {
                    WallPiece(walls, new Vector3(x, y, 16f), 180f, row, x, "bow");
                    WallPiece(walls, new Vector3(x, y, -20f), 0f, row, x, "stern");
                }
            }

            // Ceiling with its own I-beams; extra transverse beams and pillars against the walls.
            for (float x = -10f; x <= 6f; x += 4f)
            {
                for (float z = -18f; z <= 14f; z += 4f)
                {
                    Place(Kit + "SM_Kit_Ceiling_4x4.fbx", ceiling, new Vector3(x, 8f, z), 0f, StructureFlags);
                }
            }

            foreach (float z in new[] { -16f, -8f, 0f, 8f })
            {
                for (float x = -12f; x < 8f; x += 4f)
                {
                    Place(Kit + "SM_Kit_Beam_4.fbx", frame, new Vector3(x, 7.55f, z), 0f, StructureFlags);
                }

                foreach (float x in new[] { -11.65f, 7.65f })
                {
                    EnsureCollider(Place(Kit + "SM_Kit_Pillar.fbx", frame, new Vector3(x, 0f, z), 0f, StructureFlags));
                    EnsureCollider(Place(Kit + "SM_Kit_Pillar.fbx", frame, new Vector3(x, 4f, z), 0f, StructureFlags));
                }
            }

            // Pipes and cable runs along the long walls at 3.4 m and 6.2 m.
            for (float z = -20f; z < 16f; z += 4f)
            {
                Place(Kit + "SM_Kit_PipeBundle_4.fbx", frame, new Vector3(-11.7f, 3.4f, z), -90f, PropFlags);
                Place(Kit + "SM_Kit_CableRun_4.fbx", frame, new Vector3(7.86f, 6.2f, z + 4f), 90f, PropFlags);   // brackets on the wall (they stopped 11 cm short)
            }

            // Pendant lamps over the decks (baked) and caged wall lamps (baked).
            var pendants = new List<Vector3>
            {
                new Vector3(-8f, 8f, -14f), new Vector3(-8f, 8f, -6f), new Vector3(-8f, 8f, 2f), new Vector3(-8f, 8f, 10f),
                new Vector3(6f, 8f, -12f), new Vector3(6f, 8f, -2f), new Vector3(6f, 8f, 8f),
                new Vector3(-4f, 8f, 14f), new Vector3(2f, 8f, 14f), new Vector3(-4f, 8f, -18f), new Vector3(2f, 8f, -18f),
            };
            foreach (Vector3 p in pendants)
            {
                Place(Kit + "SM_Kit_Lamp_Dome.fbx", lamps, p, 0f, PropFlags);
                PointLight(lamps, "Light_Pendant", p + Vector3.down * 1.35f, Tungsten, 18f, 48f, LightmapBakeType.Baked);
            }

            foreach (float z in new[] { -12f, -4f, 4f, 12f })
            {
                Place(Kit + "SM_Kit_Lamp_Cage.fbx", lamps, new Vector3(-12.0f, 2.7f, z), 90f, PropFlags);   // back plate on the wall (was 3 cm off)
                PointLight(lamps, "Light_WallCage", new Vector3(-11.6f, 2.5f, z), Tungsten, 8f, 9f, LightmapBakeType.Baked);
                Place(Kit + "SM_Kit_Lamp_Cage.fbx", lamps, new Vector3(8.0f, 2.7f, z - 2f), -90f, PropFlags);
                PointLight(lamps, "Light_WallCage", new Vector3(7.6f, 2.5f, z - 2f), Tungsten, 8f, 9f, LightmapBakeType.Baked);
            }

            // The pool glows teal from lamps under the surface; two realtime spots throw caustics onto the ceiling.
            PointLight(lamps, "Light_PoolGlow", new Vector3(0f, -1.0f, -9f), PoolTeal, 11f, 16f, LightmapBakeType.Baked);
            PointLight(lamps, "Light_PoolGlow", new Vector3(0f, -1.0f, 6f), PoolTeal, 11f, 16f, LightmapBakeType.Baked);
            Light ca = SpotLight(lamps, "Light_PoolCaustics", new Vector3(0f, -1.2f, -8f), new Vector3(-90f, 0f, 0f), PoolTeal * 0.8f + Color.white * 0.2f, 14f, 125f, 22f, LightmapBakeType.Realtime);
            Light cb = SpotLight(lamps, "Light_PoolCaustics", new Vector3(0f, -1.2f, 6f), new Vector3(-90f, 0f, 0f), PoolTeal * 0.8f + Color.white * 0.2f, 14f, 125f, 22f, LightmapBakeType.Realtime);
            poolLights.Add(ca);
            poolLights.Add(cb);

            // Air pocket: inside this box the water surface is the pool, not the ocean 40 m up.
            var air = new GameObject("AirPocket_Hangar") { layer = 2 };
            air.transform.SetParent(hall, false);
            air.transform.position = new Vector3(-2f, 2.85f, -2f);
            var airBox = air.AddComponent<BoxCollider>();
            airBox.isTrigger = true;
            airBox.size = new Vector3(20f, 10.7f, 36f);
            air.AddComponent<AirPocketVolume>();

            // Reflection probes (baked, box projected), one per half of the hall.
            Probe(hall, new Vector3(-2f, 3.5f, -8f), new Vector3(20f, 8f, 18f));
            Probe(hall, new Vector3(-2f, 3.5f, 7f), new Vector3(20f, 8f, 18f));

            // Adaptive Probe Volume around the station (the open water uses the dynamic ambient probe).
            var apv = new GameObject("ProbeVolume_Station");
            apv.transform.SetParent(hall, false);
            apv.transform.position = new Vector3(-2f, 3f, -2f);
            var pv = apv.AddComponent<ProbeVolume>();
            pv.mode = ProbeVolume.Mode.Local;
            pv.size = new Vector3(24f, 12f, 40f);
        }

        private static void Rim(Transform parent, Vector3 pos, float yaw, string variant = null)
        {
            GameObject rim = Place(Kit + (variant ?? "SM_Kit_PoolEdge_4.fbx"), parent, pos, yaw, StructureFlags);
            MeshColliders(rim);
        }

        private static void WallPiece(Transform parent, Vector3 pos, float yaw, int row, float along, string wall)
        {
            // Explicit layout (playtest LV-013): the old rule used Mathf.RoundToInt(along / 4), but every module centre is
            // at x.5 modules, banker's rounding never produced k == -1, and the sealed bulkhead doors were never built.
            string piece = "SM_Kit_Wall_4x4.fbx";
            if (row == 1) piece = "SM_Kit_WallPorthole_4x4.fbx";
            if (row == 0 && wall == "port" && along <= -14f) piece = "SM_Kit_WallPorthole_4x4.fbx";
            bool isDoor = row == 0 && ((wall == "port" && Mathf.Approximately(along, 14f)) || (wall == "stern" && Mathf.Approximately(along, 2f)));
            if (isDoor) piece = "SM_Kit_WallDoor_4x4.fbx";
            GameObject wallGo = Place(Kit + piece, parent, pos, yaw, StructureFlags);
            if (wallGo == null) return;
            if (piece == "SM_Kit_WallDoor_4x4.fbx")
            {
                // Door walls collide with their own mesh (the opening is filled by the sealed door's collider).
                MeshColliders(wallGo);
            }
            else
            {
                var box = wallGo.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 2f, -0.15f);
                box.size = new Vector3(4f, 4f, 0.3f);
            }

            if (piece == "SM_Kit_WallDoor_4x4.fbx")
            {
                // Sealed bulkhead door to the (unbuilt) crew quarters.
                GameObject door = Place(Kit + "SM_Kit_BulkheadDoor.fbx", wallGo.transform, Vector3.zero, 0f, PropFlags);
                if (door != null)
                {
                    door.transform.localPosition = new Vector3(-0.9f, 0f, 0.15f);   // in front of the coaming, 5 cm overlap
                    door.transform.localRotation = Quaternion.identity;
                    EnsureCollider(door);
                }
            }

            // The outside (pass D4, approach readability): from the sea the station was a dark block, because the water
            // takes lit plating within about 30 m. Lit portholes and marker lamps along the roof edge and the deck line
            // draw its outline from 50 m; the roof-edge lamps also bake small pools of light onto the plating. The
            // glow discs face the sea only, so from inside the portholes still look out into the water.
            if (piece == "SM_Kit_WallPorthole_4x4.fbx")
            {
                var glowMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_Emit_WindowGlow.mat");
                MeshRenderer glow = FxBuilder.FxObject("WindowGlow", wallGo.transform, FxBuilder.WindowDisc, glowMat, new Vector3(0f, 2.1f, -0.185f), Quaternion.identity, Vector3.one);
                GameObjectUtility.SetStaticEditorFlags(glow.gameObject, StaticEditorFlags.OccludeeStatic);
            }

            if (row == 1 || !isDoor)
            {
                Vector3 at = wallGo.transform.TransformPoint(new Vector3(0f, row == 1 ? 3.55f : 0.55f, -0.3f));
                GameObject lamp = Place(Kit + "SM_Kit_MarkerLamp.fbx", parent, at, yaw + 180f, PropFlags);
                if (lamp != null)
                {
                    foreach (MeshRenderer r in lamp.GetComponentsInChildren<MeshRenderer>()) r.receiveGI = ReceiveGI.LightProbes;
                }

                if (row == 1) PointLight(parent, "Light_Marker", wallGo.transform.TransformPoint(new Vector3(0f, 3.35f, -0.7f)), Tungsten, 5f, 2.2f, LightmapBakeType.Baked);
            }
        }

        private static void Probe(Transform parent, Vector3 center, Vector3 size)
        {
            var go = new GameObject("ReflectionProbe");
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            var rp = go.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Baked;
            rp.size = size;
            rp.boxProjection = true;
            rp.resolution = 128;
            rp.hdr = true;
            rp.importance = 1;
        }

        // ------------------------------------------------------------------ services

        private static void BuildServices(Transform services)
        {
            // Boarding gangway from the port deck to the sub's outer hatch (deck slightly proud of the floor).
            GameObject gangway = Place(Kit + "SM_Kit_Gangway.fbx", services, new Vector3(-5.15f, 0.015f, 0.3f), 90f, PropFlags, null, "Gangway_Hatch");
            if (gangway != null) SetFlags(gangway, PropFlags);
            // Pre-dive checklist board beside the gangway head (PT-008), facing the spawn points: the first open step's
            // lamp blinks in the opening view, left of the hatch so it never hides it.
            Checklist(services, ChecklistPosition, ChecklistYaw);
            // The diver's manual open on its lectern (D-157), ahead and left of the spawn points and facing them, clear of
            // the walk to the gangway and of the sight lines to the checklist.
            ManualLecternProp(services, ManualLecternPosition, ManualLecternYaw);

            // Docking clamps either side of the pool; arms swing up when the sub releases.
            foreach (float z in new[] { -8f, 7f })
            {
                Clamp(services, new Vector3(-4.65f, 0f, z), 90f);
                Clamp(services, new Vector3(4.65f, 0f, z), -90f);
            }

            var dock = new GameObject("DockingPort_Main");
            dock.transform.SetParent(services, false);
            dock.transform.SetPositionAndRotation(new Vector3(0f, 0.8f, 0f), Quaternion.identity);
            dock.AddComponent<DockingPort>();

            Place(Props + "SM_Prop_Crane.fbx", services, new Vector3(-6f, 0f, -12f), 0f, PropFlags);

            // Signage over every service point, the dock and the station nameplate (wall-mounted, faces into the hall).
            // Wall-mounted plates sit on the wall face (x = -12 / 8 / z = 16 / -20). The walls' T-ribs stand 9 cm proud at
            // each module centre +/- 1 m (+/- 1.25 m on porthole walls): plates up to 1.8 m wide sit flush in a clear span
            // at a module centre; wider ones are bolted across the rib faces (RibMount), clear of the rub rail too (D3).
            // The nameplate sits below the upper row's portholes (it used to cover one).
            Sign(services, "Station", new Vector3(-2f, 4.4f, -19.995f), 0f, RibMount);
            Sign(services, "Dock", new Vector3(-11.995f, 4.6f, 2f), 90f, RibMount);   // clear of the wall pillar at z 0
            // Port-wall signs sit under the pipe bundle (y 3.1-3.7) and between the caged lamps (z = -12, -4, 4, 12).
            Sign(services, "Salvage", new Vector3(-11.995f, 2.45f, 6.0f), 90f, RibMount);
            Sign(services, "Supplies", new Vector3(-11.995f, 2.55f, -2f), 90f);
            // Clear of the wall pillar at z -8 (it hid "P" and "F" from an angle: "WORKSHOI", "UEL").
            Sign(services, "Workshop", new Vector3(-11.995f, 2.55f, -10f), 90f);
            Sign(services, "Fuel", new Vector3(-11.995f, 2.6f, -6f), 90f);
            // Over the expedition board, on the rib faces and under the header conduits.
            Sign(services, "Expeditions", new Vector3(-6.5f, 2.88f, 15.995f), 180f, RibMount);   // under the header conduits
            Sign(services, "Hazard", new Vector3(7.995f, 1.5f, -6f), -90f);
            Sign(services, "Hazard", new Vector3(7.995f, 1.5f, 6f), -90f);

            // Storytelling notices at eye height, in the clear wall spans (pillars at z = 0 and 8, the shelf at z = 2.2):
            // a memorial by the dock, the harbourmaster's warning and a missing-sub poster, Marta's rates by her
            // counter, and the expedition chalkboard beside the board.
            Notice(services, "Memorial", new Vector3(-11.995f, 1.3f, 1.0f), 90f, RibMount);   // the brass plaque on the frame
            Notice(services, "Crews", new Vector3(-11.995f, 1.25f, 3.4f), 90f);
            Notice(services, "Missing", new Vector3(-11.995f, 1.22f, 3.85f), 90f);
            Notice(services, "Rates", new Vector3(-11.995f, 1.3f, 4.45f), 90f);
            Notice(services, "Chalkboard", new Vector3(-9.95f, 1.15f, 15.995f), 180f);

            // Each service point has a Company terminal kiosk (CRT + receipt printer, playtest pass C) on free floor
            // beside it, facing the same way; the supply locker is the kiosk itself.
            Terminal(services, Props + "SM_Prop_FuelPump.fbx", new Vector3(-4.75f, 0f, -4.2f), -90f, TerminalKind.FuelPump, "Fuel Pump No. 2",
                "Diesel-electric blend, metered by the litre. Payment up front.", "Use the fuel pump", new Color(1f, 0.6f, 0.25f), new Vector3(0f, 1.0f, 0.1f),
                new Vector3(-4.75f, 0f, -3.1f), 2);
            Terminal(services, Props + "SM_Prop_SalvageCounter.fbx", new Vector3(-9.6f, 0f, 6f), 90f, TerminalKind.Salvage, "Salvage Exchange",
                "Old Marta weighs everything twice and pays once. Brass, copper and curiosities.", "Sell salvage", new Color(1f, 0.75f, 0.4f), new Vector3(0f, 1.2f, 0.2f),
                new Vector3(-9.6f, 0f, 8.1f), 5);
            Terminal(services, Props + "SM_Prop_Terminal.fbx", new Vector3(-10.8f, 0f, -1.5f), 90f, TerminalKind.Supplies, "Supply Locker",
                "Requisitions terminal. Stores are loaded aboard before launch.", "Order supplies", new Color(0.35f, 1f, 0.8f), new Vector3(0f, 1.3f, 0.1f),
                null, 7);
            Terminal(services, Props + "SM_Prop_UpgradeBench.fbx", new Vector3(-11.3f, 0f, -9.5f), 90f, TerminalKind.Workshop, "Workshop",
                "Refits, patches and questionable modifications. The submarine must be in the cradle.", "Use the workshop", new Color(1f, 0.7f, 0.35f), new Vector3(0f, 1.0f, 0.2f),
                new Vector3(-11.3f, 0f, -11.2f), 9);
            Terminal(services, Props + "SM_Prop_ExpeditionBoard.fbx", new Vector3(-6.5f, 0f, 15.6f), 180f, TerminalKind.ExpeditionBoard, "Expedition Board",
                "Charts of the shelf and the trench. Pick a ruin, mind the depth, plot the course.", "Study the expedition board", new Color(1f, 0.85f, 0.6f), new Vector3(0f, 1.1f, 0.75f),
                new Vector3(-4.8f, 0f, 15.1f), 11);
        }

        /// <summary>Stand-off that puts a plate's back on the walls' rib faces (9 cm ribs plus a 5 mm gap).</summary>
        private const float RibMount = 0.095f;

        private static GameObject Notice(Transform parent, string key, Vector3 pos, float yaw, float standOff = 0f)
        {
            pos += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * standOff;
            GameObject notice = Place(Props + "SM_Notice_" + key + ".fbx", parent, pos, yaw, PropFlags, null, "Notice_" + key);
            if (notice == null) return null;
            foreach (MeshRenderer r in notice.GetComponentsInChildren<MeshRenderer>()) r.receiveGI = ReceiveGI.LightProbes;
            return notice;
        }

        private static readonly Vector3 ChecklistPosition = new Vector3(-5.0f, 0f, 2.2f);
        private const float ChecklistYaw = -95f;

        /// <summary>Adds or replaces the checklist board in the open station scene without a rebuild (probe-lit: no
        /// re-bake needed).</summary>
        [MenuItem("SubGame/Build/Upgrade Checklist Board")]
        public static string UpgradeChecklist()
        {
            GameObject services = GameObject.Find("Station/Services");
            if (services == null) return "no Station/Services in the open scene";
            Transform old = services.transform.Find("Notice_Checklist");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Checklist(services.transform, ChecklistPosition, ChecklistYaw);
            EditorSceneManager.MarkSceneDirty(services.scene);
            EditorSceneManager.SaveScene(services.scene);
            return "checklist board at " + ChecklistPosition;
        }

        private static readonly Vector3 ManualLecternPosition = new Vector3(-5.9f, 0f, 3.3f);
        private const float ManualLecternYaw = -140f;

        /// <summary>Adds or replaces the manual's lectern in the open station scene without a rebuild (probe-lit: no
        /// re-bake needed).</summary>
        [MenuItem("SubGame/Build/Upgrade Manual Lectern")]
        public static string UpgradeManualLectern()
        {
            GameObject services = GameObject.Find("Station/Services");
            if (services == null) return "no Station/Services in the open scene";
            Transform old = services.transform.Find("Prop_ManualLectern");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            ManualLecternProp(services.transform, ManualLecternPosition, ManualLecternYaw);
            EditorSceneManager.MarkSceneDirty(services.scene);
            EditorSceneManager.SaveScene(services.scene);
            return "manual lectern at " + ManualLecternPosition;
        }

        /// <summary>The diver's manual on its lectern (build_manual_lectern.py): probe-lit and out of the bake like the
        /// notices' jewels, so adding it needs no re-bake; colliders for the column and the desk, and an Interact trigger
        /// over the book whose ManualLectern opens the book on the reader's screen.</summary>
        private static void ManualLecternProp(Transform parent, Vector3 pos, float yaw)
        {
            GameObject go = Place(Props + "SM_Prop_Manual.fbx", parent, pos, yaw, StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic,
                null, "Prop_ManualLectern");
            if (go == null) return;
            foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>()) r.receiveGI = ReceiveGI.LightProbes;
            var column = go.AddComponent<BoxCollider>();
            column.center = new Vector3(0f, 0.5f, 0f);
            column.size = new Vector3(0.14f, 1.0f, 0.14f);
            var foot = go.AddComponent<BoxCollider>();
            foot.center = new Vector3(0f, 0.045f, 0f);
            foot.size = new Vector3(0.4f, 0.09f, 0.4f);
            var desk = go.AddComponent<BoxCollider>();
            desk.center = new Vector3(0f, 1.04f, 0.02f);
            desk.size = new Vector3(0.62f, 0.2f, 0.46f);
            var trigger = new GameObject("Interact") { layer = GameLayers.Interactable };
            trigger.transform.SetParent(go.transform, false);
            trigger.transform.localPosition = new Vector3(0f, 1.12f, 0.06f);
            var box = trigger.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(0.8f, 0.5f, 0.7f);
            go.AddComponent<ManualLectern>();
        }

        /// <summary>Rock LOD switch points (screen height): full mesh up close where the lamps rake it, 30 % past a few
        /// metres, 10 % in the murk, culled beyond sight.</summary>
        private static void RockLods(GameObject rock)
        {
            LODGroup group = rock.GetComponent<LODGroup>();
            if (group == null) return;
            LOD[] lods = group.GetLODs();
            float[] heights = { 0.3f, 0.08f, 0.012f };
            for (int i = 0; i < lods.Length && i < heights.Length; i++) lods[i].screenRelativeTransitionHeight = heights[i];
            group.SetLODs(lods);
            group.fadeMode = LODFadeMode.None;
        }

        /// <summary>The pre-dive checklist board (build_notices.py): its jewel lamps go to a LaunchChecklist (lit at
        /// runtime, so not static), plus colliders for the post and the plate.</summary>
        private static void Checklist(Transform parent, Vector3 pos, float yaw)
        {
            GameObject board = Notice(parent, "Checklist", pos, yaw);
            if (board == null) return;
            var next = new Renderer[LaunchChecklist.StepCount];
            var done = new Renderer[LaunchChecklist.StepCount];
            foreach (MeshRenderer r in board.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = r.gameObject.name;
                bool isNext = n.StartsWith("Lamp_Next_"), isDone = n.StartsWith("Lamp_Done_");
                if (!isNext && !isDone) continue;
                int i = n[n.Length - 1] - '0';
                if (i < 0 || i >= LaunchChecklist.StepCount) continue;
                if (isNext) next[i] = r;
                else done[i] = r;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, 0);
                r.shadowCastingMode = ShadowCastingMode.Off;
            }

            var post = board.AddComponent<BoxCollider>();
            post.center = new Vector3(0f, 0.6f, 0f);
            post.size = new Vector3(0.14f, 1.2f, 0.14f);
            var plate = board.AddComponent<BoxCollider>();
            plate.center = new Vector3(0f, 1.42f, 0.03f);
            plate.size = new Vector3(0.86f, 0.46f, 0.08f);
            board.AddComponent<LaunchChecklist>().Configure(next, done);
        }

        private static GameObject Sign(Transform parent, string key, Vector3 pos, float yaw, float standOff = 0f)
        {
            pos += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * standOff;
            GameObject sign = Place(Props + "SM_Sign_" + key + ".fbx", parent, pos, yaw, PropFlags, null, "Sign_" + key);
            if (sign == null) return null;
            foreach (MeshRenderer r in sign.GetComponentsInChildren<MeshRenderer>()) r.receiveGI = ReceiveGI.LightProbes;
            return sign;
        }

        private static void Clamp(Transform parent, Vector3 pos, float yaw)
        {
            GameObject clamp = Place(Props + "SM_Prop_DockClamp.fbx", parent, pos, yaw, PropFlags);
            if (clamp == null) return;
            Transform arm = clamp.transform.Find("Arm");
            if (arm != null) SetFlags(arm.gameObject, 0);   // moves at runtime
            var base0 = clamp.AddComponent<BoxCollider>();
            base0.center = new Vector3(0f, 0.5f, 0f);
            base0.size = new Vector3(0.9f, 1.05f, 0.9f);
            var visual = clamp.AddComponent<DockClampArm>();
            BuildUtil.Set(visual, "arm", arm);
        }

        private static void Terminal(Transform parent, string asset, Vector3 pos, float yaw, TerminalKind kind, string title, string flavor, string prompt, Color lampColor, Vector3 triggerCenter,
            Vector3? kioskPosition, int terminalNumber)
        {
            GameObject go = Place(asset, parent, pos, yaw, PropFlags);
            if (go == null) return;
            EnsureCollider(go);
            var trigger = new GameObject("Interact") { layer = GameLayers.Interactable };
            trigger.transform.SetParent(go.transform, false);
            trigger.transform.localPosition = triggerCenter;
            var box = trigger.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = kind == TerminalKind.Salvage ? new Vector3(3.1f, 1.4f, 1.2f) : new Vector3(1.4f, 1.6f, 1.2f);
            // Baked work light over every service point: pools of light where the gameplay happens.
            Vector3 over = go.transform.TransformPoint(triggerCenter + new Vector3(0f, 2.6f, 0.6f));
            SpotLight(go.transform, "WorkLight", over, new Vector3(90f, 0f, 0f), new Color(1f, 0.86f, 0.68f), 9f, 95f, 26f, LightmapBakeType.Baked);
            Light lamp = PointLight(go.transform, "StatusLamp", go.transform.TransformPoint(triggerCenter + new Vector3(0f, 0.9f, 0.4f)), lampColor, 3.5f, 3f, LightmapBakeType.Realtime);
            var terminal = go.AddComponent<StationTerminal>();
            terminal.Configure(kind, title, "HADAL REST STATION", flavor, prompt, lamp);

            // The Company terminal: CRT (render texture behind the CrtScreen shader) and the receipt printer.
            GameObject kiosk = go;
            if (kioskPosition.HasValue)
            {
                kiosk = Place(Props + "SM_Prop_Terminal.fbx", go.transform, kioskPosition.Value, yaw, PropFlags, name: "Kiosk_" + kind);
                if (kiosk == null) return;
                EnsureCollider(kiosk);
                var kioskTrigger = new GameObject("Interact") { layer = GameLayers.Interactable };
                kioskTrigger.transform.SetParent(kiosk.transform, false);
                kioskTrigger.transform.localPosition = new Vector3(0f, 1.3f, 0.1f);
                var kioskBox = kioskTrigger.AddComponent<BoxCollider>();
                kioskBox.isTrigger = true;
                kioskBox.size = new Vector3(1.1f, 1.2f, 1.0f);
            }

            Transform screen = BuildUtil.FindDeep(kiosk.transform, "Screen");
            Transform slot = BuildUtil.FindDeep(kiosk.transform, "PrinterSlot");
            if (screen == null || screen.GetComponent<Renderer>() == null)
            {
                Debug.LogWarning("[AGENT] kiosk without a Screen: " + kind);
                return;
            }

            Renderer screenRenderer = screen.GetComponent<Renderer>();
            screenRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(UiAssetBuilder.CrtMaterialPath);
            screenRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(screen.gameObject, 0);
            var crt = screen.gameObject.AddComponent<CrtDisplay>();
            crt.Configure(screenRenderer, new Vector2Int(1024, 860));
            var pick = screen.gameObject.AddComponent<MeshCollider>();
            pick.sharedMesh = screen.GetComponent<MeshFilter>().sharedMesh;
            screen.gameObject.layer = 2;   // Ignore Raycast: the terminal picks rows with Collider.Raycast only
            ReceiptPrinter printer = kiosk.AddComponent<ReceiptPrinter>();
            printer.Configure(slot != null ? slot : screen);
            terminal.SetHardware(crt, printer, terminalNumber);
        }

        // ------------------------------------------------------------------ clutter / storytelling

        private static void BuildClutter(Transform parent)
        {
            GameObject P(string name, Vector3 pos, float yaw, bool collide = true)
            {
                GameObject go = Place(Props + name + ".fbx", parent, pos, yaw, PropFlags);
                if (collide) EnsureCollider(go);
                if (go != null)
                {
                    foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>()) r.receiveGI = ReceiveGI.LightProbes;
                }

                return go;
            }

            // Stern deck: salvage drop-off with today's haul (the test scrap spawns around it).
            P("SM_Prop_ScrapPile", new Vector3(-9.0f, 0f, -17.6f), 20f);
            P("SM_Prop_Crate_Wood", new Vector3(-11.35f, 0f, -18.6f), 5f);   // clear of the scrap pile (static scan: 23 cm overlap)
            P("SM_Prop_Crate_Wood", new Vector3(-10.9f, 0f, -15.0f), -12f);   // clear of the scrap pile and the pillar (LV-009)
            P("SM_Prop_Crate_Metal", new Vector3(-6.4f, 0f, -18.8f), 0f);
            P("SM_Prop_Barrel", new Vector3(-5.4f, 0f, -19.1f), 0f);
            P("SM_Prop_Barrel", new Vector3(-4.55f, 0f, -18.45f), 40f);
            P("SM_Prop_GasTank", new Vector3(4.6f, 0f, -19.3f), 0f);
            P("SM_Prop_GasTank", new Vector3(5.2f, 0f, -19.3f), 0f);

            // Port deck: lockers (one forced open from the inside), shelving, the break table.
            P("SM_Prop_Locker", new Vector3(-11.6f, 0f, -5.6f), 90f);
            P("SM_Prop_Locker", new Vector3(-11.6f, 0f, -4.9f), 90f);
            P("SM_Prop_Locker_Forced", new Vector3(-11.6f, 0f, -4.2f), 90f);
            P("SM_Prop_Shelf", new Vector3(-11.55f, 0f, 2.2f), 90f);
            // On the workbench top (it hung in mid-air 0.3 m past the bench edge: LV-001). Snapped to the surface below.
            Snap(P("SM_Prop_Toolbox", new Vector3(-11.2f, 1.6f, -8.85f), 30f, false));
            P("SM_Prop_Table", new Vector3(-8.2f, 0f, 11.2f), 10f);
            P("SM_Prop_Chair", new Vector3(-9.65f, 0f, 12.0f), 110f);   // pulled out of the table end (LV-009)
            P("SM_Prop_Chair", new Vector3(-6.95f, 0f, 10.45f), -70f);   // clear of the table end (LV-009)
            Snap(P("SM_Prop_Mug", new Vector3(-8.0f, 1.2f, 11.3f), 0f, false));
            Snap(P("SM_Prop_Mug", new Vector3(-8.5f, 1.2f, 11.0f), 200f, false));

            // Starboard deck: crates waiting for the crane, bollards at the pool edge.
            P("SM_Prop_Crate_Metal", new Vector3(6.6f, 0f, -14.2f), 12f);
            P("SM_Prop_Crate_Metal", new Vector3(6.4f, 0f, -12.7f), -6f);
            P("SM_Prop_Crate_Wood", new Vector3(6.8f, 0f, -11.6f), 3f);
            P("SM_Prop_Barrel", new Vector3(7.2f, 0f, 3.5f), 0f);
            P("SM_Prop_Barrel", new Vector3(6.5f, 0f, 4.25f), 70f);
            P("SM_Prop_Bunk", new Vector3(7.4f, 0f, 10.5f), -90f);
            // Bollards at the pool edge, kept clear of the boarding gangway (z -0.4 .. 1.0): one used to sit on it (PT-006).
            foreach (float z in new[] { -9.6f, 3.2f, 11.4f }) P("SM_Prop_Bollard", new Vector3(-4.55f, 0f, z), 0f);
            foreach (float z in new[] { -9.6f, 0.4f, 11.4f }) P("SM_Prop_Bollard", new Vector3(4.55f, 0f, z), 0f);

            // Railings along the pool edge where nobody needs to board (bow and stern ends).
            foreach (float x in new[] { -4f, 0f })
            {
                GameObject r1 = Place(Kit + "SM_Kit_Railing_4.fbx", parent, new Vector3(x, 0f, 12.15f), 0f, PropFlags);
                GameObject r2 = Place(Kit + "SM_Kit_Railing_4.fbx", parent, new Vector3(x, 0f, -16.15f), 0f, PropFlags);
                if (r1 != null) r1.name = "Railing_Bow";
                if (r2 != null) r2.name = "Railing_Stern";
            }

            // The rails run on to x = 4, where the next section would stand: end stanchions carry them (pass D3).
            Place(Kit + "SM_Kit_RailPost.fbx", parent, new Vector3(4f, 0f, 12.15f), 0f, PropFlags);
            Place(Kit + "SM_Kit_RailPost.fbx", parent, new Vector3(4f, 0f, -16.15f), 0f, PropFlags);
        }

        // ------------------------------------------------------------------ exterior

        private static void BuildExterior(Transform parent)
        {
            Vector3[] legs =
            {
                new Vector3(-11f, -0.2f, -19f), new Vector3(7f, -0.2f, -19f), new Vector3(-11f, -0.2f, 15f), new Vector3(7f, -0.2f, 15f),
                new Vector3(-11f, -0.2f, -2f), new Vector3(7f, -0.2f, -2f),
            };
            foreach (Vector3 p in legs)
            {
                GameObject leg = Place(Kit + "SM_Kit_ExteriorLeg.fbx", parent, p, 0f, PropFlags);
                if (leg == null) continue;
                var cap = leg.AddComponent<CapsuleCollider>();
                cap.center = new Vector3(0f, -12f, 0f);
                cap.height = 24f;
                cap.radius = 0.75f;
                foreach (MeshRenderer r in leg.GetComponentsInChildren<MeshRenderer>()) r.receiveGI = ReceiveGI.LightProbes;
            }

            // Floodlights under the station deck aimed at the seabed (realtime, no shadows), with scattering beams (pass
            // D4: the same shaft shader as the sub's headlights, dimmed by the water between beam and eye).
            // Mounted to the deck underside (y -0.2) inside its footprint; they used to hang free 0.3 m below and outside it.
            var floods = new List<Light>();
            var beams = new List<Renderer>();
            foreach (Vector3 p in new[] { new Vector3(-11.6f, -0.3f, -10f), new Vector3(7.6f, -0.3f, 6f), new Vector3(-2f, -0.3f, 15.6f), new Vector3(-2f, -0.3f, -19.6f) })
            {
                Place(Kit + "SM_Kit_Floodlight.fbx", parent, p, 0f, PropFlags);
                Vector3 outward = new Vector3(p.x + 2f, 0f, p.z + 2f).normalized;
                Light l = SpotLight(parent, "Light_Flood", p + Vector3.down * 0.5f, Quaternion.LookRotation(Vector3.down * 2f + outward).eulerAngles,
                    new Color(1f, 0.9f, 0.75f), 55f, 75f, 1100f, LightmapBakeType.Realtime);
                l.shadows = LightShadows.None;
                floods.Add(l);
                beams.Add(FxBuilder.FxObject("Beam", l.transform, FxBuilder.FloodCone, FxBuilder.Beam, new Vector3(0f, 0f, 0.25f), Quaternion.identity, Vector3.one));
            }

            var beamRig = new GameObject("FloodBeams");
            beamRig.transform.SetParent(parent, false);
            beamRig.transform.position = new Vector3(-2f, -6f, -2f);   // HeadlightCones tests the water 3 m ahead of itself
            beamRig.AddComponent<HeadlightCones>().Configure(floods.ToArray(), beams.ToArray(), 1100f, 0.11f);

            // Homing strobes on the roof corners (pass D4). They were steady red lamps, and red is the first colour the
            // water takes; white double flashes (StationBeacon) carry through the murk to a crew coming home.
            var lenses = new List<Renderer>();
            var strobes = new List<Light>();
            foreach (Vector3 p in new[] { new Vector3(-12f, 8.2f, -20f), new Vector3(8f, 8.2f, -20f), new Vector3(-12f, 8.2f, 16f), new Vector3(8f, 8.2f, 16f) })
            {
                GameObject strobe = Place(Kit + "SM_Kit_StrobeBeacon.fbx", parent, p, 0f, PropFlags);
                if (strobe != null) lenses.AddRange(strobe.GetComponentsInChildren<Renderer>());
                Light l = PointLight(parent, "Light_Strobe", p + Vector3.up * 0.4f, new Color(0.8f, 0.92f, 1f), 14f, 0f, LightmapBakeType.Realtime);
                l.enabled = false;
                strobes.Add(l);
            }

            parent.gameObject.AddComponent<StationBeacon>().Configure(lenses.ToArray(), strobes.ToArray());
        }

        // ------------------------------------------------------------------ gameplay markers

        private static void BuildGameplay(Transform parent)
        {
            for (int i = 0; i < 4; i++)
            {
                var sp = new GameObject("PlayerSpawn_" + i);
                sp.transform.SetParent(parent, false);
                sp.transform.SetPositionAndRotation(new Vector3(-8.5f + (i % 2) * 1.2f, 0.02f, 1.2f + (i / 2) * 1.4f), Quaternion.Euler(0f, 90f, 0f));
                SerializedObject so = new SerializedObject(sp.AddComponent<PlayerSpawnPoint>());
                so.FindProperty("order").intValue = i;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // Test scrap around the drop-off pile on the stern deck.
            var items = DataAssetBuilder.ScrapMeshes.Select(s => AssetDatabase.LoadAssetAtPath<ItemDefinition>($"{DataAssetBuilder.Root}/Items/{s.id}.asset")).ToArray();
            Vector3[] spots =
            {
                new Vector3(-8.0f, 0.02f, -16.2f), new Vector3(-7.2f, 0.02f, -17.4f), new Vector3(-8.6f, 0.02f, -15.4f),
                new Vector3(-10.2f, 0.02f, -15.8f), new Vector3(-7.6f, 0.02f, -18.6f), new Vector3(-9.6f, 0.02f, -14.8f),
            };
            int[] presets = { 42, 55, 96, 63, 0, 48 };
            for (int i = 0; i < spots.Length && i < items.Length; i++)
            {
                var go = new GameObject("TestScrap_" + i);
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(spots[i], Quaternion.Euler(0f, i * 57f, 0f));
                go.AddComponent<ScrapSpawnPoint>().Configure(items[i], presets[i]);
            }

            // Editor-only stand-in for the networked submarine so the dock isn't empty in the scene view.
            var subModel = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabBuilder.SubModelPath);
            if (subModel != null)
            {
                var preview = (GameObject)PrefabUtility.InstantiatePrefab(subModel, parent);
                preview.name = "Sub_EditorPreview";
                preview.tag = "EditorOnly";
                preview.transform.SetPositionAndRotation(new Vector3(0f, 0.8f, 0f), Quaternion.identity);
                preview.AddComponent<EditorPreviewOnly>();
                foreach (MeshCollider mc in preview.GetComponentsInChildren<MeshCollider>(true)) mc.enabled = false;
            }
        }

        // ------------------------------------------------------------------ open water

        private static void BuildOpenWater(Transform parent)
        {
            // Seabed: chunked silt terrain from Blender (plateau under the station, slopes toward the ruins).
            GameObject bed = Place("Assets/Art/Environment/SM_Env_Seabed.fbx", parent, Vector3.zero, 0f, StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
            if (bed != null)
            {
                foreach (MeshFilter mf in bed.GetComponentsInChildren<MeshFilter>())
                {
                    mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                    var r = mf.GetComponent<MeshRenderer>();
                    r.receiveGI = ReceiveGI.LightProbes;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }
            }

            Physics.SyncTransforms();

            // Occlusion culling only pays off in and around the hall. Bounding the view volume keeps the bake from gridding
            // the whole square kilometre of seabed. Farther out, frustum culling and the fog do the job.
            var occlusion = new GameObject("OcclusionArea_Station").AddComponent<OcclusionArea>();
            occlusion.transform.SetParent(parent, false);
            occlusion.center = new Vector3(-2f, -10f, -2f);
            occlusion.size = new Vector3(90f, 50f, 100f);

            // Boulders: deterministic scatter, kept off the station footprint and the departure lane.
            Transform rocks = Child(parent, "Rocks");
            var rockRng = new System.Random(31);
            for (int i = 0; i < 170; i++)
            {
                float a = (float)(rockRng.NextDouble() * Mathf.PI * 2);
                float rad = 25f + (float)System.Math.Pow(rockRng.NextDouble(), 0.7) * 240f;
                var xz = new Vector2(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad + 60f);
                if (xz.x > -18f && xz.x < 14f && xz.y > -26f && xz.y < 22f) continue;   // station
                if (Mathf.Abs(xz.x) < 10f && xz.y > 14f && xz.y < 140f) continue;       // departure lane
                if (!Ground(new Vector3(xz.x, 0f, xz.y), out Vector3 ground)) continue;
                float scale = rockRng.NextDouble() < 0.08 ? 4f + (float)rockRng.NextDouble() * 4f : 0.6f + (float)rockRng.NextDouble() * 2.4f;
                // Boulders use the 10 m meshes (built at size, so the scanned rock keeps its texel scale); the rest the
                // 2 m rocks. Each has three LODs; LOD1 doubles as the collider.
                bool big = scale >= 4f;
                string asset = big ? $"Assets/Art/Environment/SM_Env_RockBig_{i % 3}.fbx" : $"Assets/Art/Environment/SM_Env_Rock_{i % 5}.fbx";
                GameObject rock = Place(asset, rocks, ground + Vector3.down * 0.15f * scale, (float)rockRng.NextDouble() * 360f,
                    StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic, Vector3.one * (big ? scale / 5f : scale));
                if (rock == null) continue;
                foreach (MeshFilter mf in rock.GetComponentsInChildren<MeshFilter>())
                {
                    bool lod2 = mf.name.EndsWith("_LOD2");
                    if (scale > 1.5f && mf.name.EndsWith("_LOD1")) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                    var r = mf.GetComponent<MeshRenderer>();
                    r.receiveGI = ReceiveGI.LightProbes;
                    r.shadowCastingMode = scale > 3f && !lod2 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                }

                RockLods(rock);
            }

            // Fake god rays slanting down through the open water around the station.
            Transform raysRoot = Child(parent, "GodRays");
            var rayRenderers = new List<Renderer>();
            Vector3[] rayBases = { new Vector3(-30f, 34f, 40f), new Vector3(10f, 36f, 70f), new Vector3(-6f, 35f, 120f), new Vector3(28f, 34f, 30f),
                                   new Vector3(-40f, 36f, -20f), new Vector3(20f, 35f, 170f), new Vector3(-18f, 34f, 230f) };
            Quaternion rayDir = Quaternion.LookRotation(Quaternion.Euler(72f, 28f, 0f) * Vector3.forward);
            for (int i = 0; i < rayBases.Length; i++)
            {
                rayRenderers.Add(FxBuilder.FxObject("GodRay_" + i, raysRoot, FxBuilder.GodRayCone, FxBuilder.GodRay, rayBases[i], rayDir * Quaternion.Euler(0f, 0f, i * 37f),
                    Vector3.one * (0.8f + 0.12f * (i % 3))));
            }

            raysRoot.gameObject.AddComponent<GodRays>().Configure(rayRenderers.ToArray());

            // Bioluminescent clusters around the station legs and along the way out.
            Transform bioRoot = Child(parent, "Bioluminescence");
            var rng = new System.Random(7);
            Vector3[] bioCenters = { new Vector3(-11f, -24.2f, -19f), new Vector3(7f, -24.2f, -19f), new Vector3(-11f, -24.2f, 15f), new Vector3(7f, -24.2f, 15f),
                                     new Vector3(-14f, -24.2f, -2f), new Vector3(10f, -24.2f, -2f), new Vector3(4f, -24.2f, 60f), new Vector3(-9f, -24.2f, 110f),
                                     new Vector3(15f, -24.2f, 160f), new Vector3(25f, -24.2f, 400f), new Vector3(36f, -24.2f, 430f) };
            foreach (Vector3 c in bioCenters)
            {
                int n = 4 + rng.Next(5);
                for (int k = 0; k < n; k++)
                {
                    var p = c + new Vector3((float)(rng.NextDouble() * 6 - 3), 0f, (float)(rng.NextDouble() * 6 - 3));
                    if (Ground(p, out Vector3 g)) p = g;
                    float s = 0.6f + (float)rng.NextDouble() * 1.2f;
                    FxBuilder.FxObject("Bio", bioRoot, FxBuilder.BioCard, FxBuilder.Bio, p, Quaternion.Euler(0f, rng.Next(360), 0f), Vector3.one * s);
                }
            }

            // Leviathan silhouettes for the threat director (inactive until a pass starts).
            Transform threat = Child(parent, "Threat");
            var silhouettes = new List<Transform>();
            for (int i = 0; i < 2; i++)
            {
                MeshRenderer lev = FxBuilder.FxObject("Leviathan_" + i, threat, FxBuilder.Leviathan, FxBuilder.Silhouette, new Vector3(0f, -40f, 200f + i * 50f),
                    Quaternion.identity, Vector3.one * (1f + 0.35f * i));
                lev.gameObject.SetActive(false);
                silhouettes.Add(lev.transform);
            }

            threat.gameObject.AddComponent<ThreatDirector>().Configure(silhouettes.ToArray());

            // Placeholder ruin markers for each destination.
            var maps = new[] { "map_chapel", "map_foundry", "map_cathedral" };
            Vector3[] spots = { new Vector3(30f, -18f, 420f), new Vector3(-520f, -18f, 780f), new Vector3(900f, -18f, 1850f) };
            for (int i = 0; i < maps.Length; i++)
            {
                var map = AssetDatabase.LoadAssetAtPath<MapDefinition>($"{DataAssetBuilder.Root}/Maps/{maps[i]}.asset");
                if (Ground(spots[i], out Vector3 floor)) spots[i] = floor + Vector3.up * 6f;
                var root = new GameObject("RuinMarker_" + maps[i]);
                root.transform.SetParent(parent, false);
                root.transform.position = spots[i];
                var visuals = new GameObject("Visuals");
                visuals.transform.SetParent(root.transform, false);
                // Ruin pieces stand on (and sink into) the seabed under the marker; they floated 2 m above it (LV-004).
                Vector3 Base(Vector3 offset)
                {
                    Vector3 p = spots[i] + offset;
                    return Ground(p, out Vector3 g) ? g + Vector3.down * 0.3f : new Vector3(p.x, spots[i].y - 6.3f, p.z);
                }

                Place(Kit + "SM_Kit_Pillar.fbx", visuals.transform, Base(new Vector3(-3f, 0f, 1f)), 20f, 0);
                GameObject leaning = Place(Kit + "SM_Kit_Pillar.fbx", visuals.transform, Base(new Vector3(2.5f, 0f, -1f)), 0f, 0);
                if (leaning != null) leaning.transform.rotation = Quaternion.Euler(0f, 40f, 24f);
                Place(Kit + "SM_Kit_WallPorthole_4x4.fbx", visuals.transform, Base(new Vector3(0f, 0f, 3f)), 180f, 0);
                Place(Kit + "SM_Kit_Beacon.fbx", visuals.transform, Base(new Vector3(-3f, 0f, 1f)) + Vector3.up * 4.05f, 0f, 0);
                Light beacon = PointLight(visuals.transform, "Beacon", Base(new Vector3(-3f, 0f, 1f)) + Vector3.up * 4.6f, new Color(1f, 0.55f, 0.2f), 60f, 420f, LightmapBakeType.Realtime);
                root.AddComponent<RuinMarker>().Configure(map, beacon, visuals);
            }

            // The Sunken Chapel replaces its placeholder (milestone 2): the kit, the collar at the quay, the loot points.
            Physics.SyncTransforms();
            BuildUtil.Log(ChapelBuilder.BuildChapel(parent));
            BuildRouteLights(parent);
        }

        // ------------------------------------------------------------------ route lights (navigation aids, 2026-10)

        private static readonly Vector3 RouteStart = new Vector3(0f, 0f, 60f);
        private const float RouteSpacing = 40f;
        private const float RouteStopShort = 30f;

        /// <summary>Adds or replaces the route lights in the open station scene without a rebuild (emission only and not
        /// static: no re-bake needed).</summary>
        [MenuItem("SubGame/Build/Upgrade Route Lights")]
        public static string UpgradeRouteLights()
        {
            GameObject world = GameObject.Find("OpenWater");
            if (world == null) return "no OpenWater in the open scene";
            Transform old = world.transform.Find("RouteLights");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Physics.SyncTransforms();
            string summary = BuildRouteLights(world.transform);
            EditorSceneManager.MarkSceneDirty(world.scene);
            EditorSceneManager.SaveScene(world.scene);
            return summary;
        }

        /// <summary>The old salvage line to each ruin (RouteLights): from the end of the departure lane straight to the
        /// marker, a lamp every 40 m on an 8 m mast of kit pipe standing in the silt, leaning a little, stopping 30 m
        /// short of the ruin's own beacon. About one lamp in ten is dead (never two in a row) and one in eight flickers;
        /// past two thirds of the way to the trench cathedral nearly all are dead. Not static: lit at runtime, out of the
        /// bake.</summary>
        private static string BuildRouteLights(Transform parent)
        {
            var pipe = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + "SM_Kit_Pipe_4.fbx");
            var head = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + "SM_Kit_StrobeBeacon.fbx");
            if (pipe == null || head == null) return "route lights: kit meshes missing";
            Transform root = Child(parent, "RouteLights");
            var summary = new System.Text.StringBuilder("route lights:");
            RuinMarker[] markers = Object.FindObjectsByType<RuinMarker>(FindObjectsInactive.Include).Where(m => m.Map != null).OrderBy(m => m.Map.Id).ToArray();
            foreach (RuinMarker marker in markers)
            {
                string id = marker.Map.Id;
                Vector3 end = marker.transform.position;
                var flat = new Vector3(end.x - RouteStart.x, 0f, end.z - RouteStart.z);
                float length = flat.magnitude - RouteStopShort;
                if (length <= 0f) continue;
                Vector3 dir = flat.normalized;
                int count = Mathf.FloorToInt(length / RouteSpacing) + 1;
                bool trench = id == "map_cathedral";
                var line = new GameObject("RouteLights_" + id);
                line.transform.SetParent(root, false);
                var visuals = new GameObject("Visuals");
                visuals.transform.SetParent(line.transform, false);
                var rng = new System.Random(id.Aggregate(17, (h, ch) => h * 31 + ch));
                var lenses = new Renderer[count];
                var states = new byte[count];
                int dead = 0, flickering = 0;
                for (int k = 0; k < count; k++)
                {
                    Ground(RouteStart + dir * (k * RouteSpacing), out Vector3 ground);
                    var mast = new GameObject("Lamp_" + k.ToString("00"));
                    mast.transform.SetParent(visuals.transform, false);
                    float lean = (float)rng.NextDouble() * 5f, yaw = (float)rng.NextDouble() * 360f;
                    mast.transform.SetPositionAndRotation(ground + Vector3.down * 0.4f, Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(lean, 0f, 0f));
                    for (int j = 0; j < 2; j++)
                    {
                        var segment = (GameObject)PrefabUtility.InstantiatePrefab(pipe, mast.transform);
                        segment.transform.localPosition = new Vector3(0f, j * 4f, 0f);
                        segment.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);   // the pipe runs along +X
                    }

                    var lamp = (GameObject)PrefabUtility.InstantiatePrefab(head, mast.transform);
                    lamp.transform.localPosition = new Vector3(0f, 8f, 0f);
                    lamp.transform.localScale = Vector3.one * 2.2f;
                    foreach (MeshRenderer r in mast.GetComponentsInChildren<MeshRenderer>())
                    {
                        r.shadowCastingMode = ShadowCastingMode.Off;
                        r.receiveGI = ReceiveGI.LightProbes;
                    }

                    lenses[k] = lamp.GetComponentInChildren<Renderer>();
                    double roll = rng.NextDouble();
                    bool late = trench && k > count * 2 / 3;
                    byte state = late ? (roll < 0.85 ? RouteLights.Dead : RouteLights.Flickering)
                        : k >= 2 && roll < 0.1 && states[k - 1] != RouteLights.Dead ? RouteLights.Dead
                        : roll > 0.88 ? RouteLights.Flickering
                        : RouteLights.Working;
                    states[k] = state;
                    if (state == RouteLights.Dead) dead++;
                    else if (state == RouteLights.Flickering) flickering++;
                }

                line.AddComponent<RouteLights>().Configure(marker.Map, visuals, lenses, states, RouteSpacing);
                summary.Append($" {id} {count} lamps ({dead} dead, {flickering} flickering, {length + RouteStopShort:0} m);");
            }

            return summary.ToString();
        }

        // ------------------------------------------------------------------ lighting rig + systems

        private static void BuildLighting(Transform parent)
        {
            var sunGo = new GameObject("Sun");
            sunGo.transform.SetParent(parent, false);
            sunGo.transform.rotation = Quaternion.Euler(72f, 28f, 0f);
            sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.72f, 0.92f, 1f);
            sun.intensity = 0.4f;
            sun.shadows = LightShadows.None;
            sun.lightmapBakeType = LightmapBakeType.Realtime;
            sunGo.AddComponent<UniversalAdditionalLightData>();
            sun.cookie = AssetDatabase.LoadAssetAtPath<Texture>("Assets/Art/Textures/FX/Caustics/T_FX_Caustics_00.png");
            RenderSettings.sun = sun;
            // Saved off: play starts in the hangar, where UnderwaterEnvironment keeps it off, and ramps it up in open
            // water. Left on (it has no shadows), it painted its caustic cookie over the docked sub in edit-mode shots.
            sun.intensity = 0f;
            sun.enabled = false;
        }

        private static void BuildSystems(Transform parent)
        {
            // Networking (NGO requires the NetworkManager to be a root object)
            var netGo = new GameObject("NetworkManager");
            var transport = netGo.AddComponent<UnityTransport>();
            transport.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");
            var nm = netGo.AddComponent<NetworkManager>();
            nm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                PlayerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabBuilder.PlayerPath),
                TickRate = 30,
                ConnectionApproval = false,
                EnableSceneManagement = true,
                ForceSamePrefabs = true,
            };
            nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabBuilder.PrefabListPath));

            var bootGo = new GameObject("SessionBootstrap");
            bootGo.transform.SetParent(parent, false);
            var boot = bootGo.AddComponent<SessionBootstrap>();
            BuildUtil.Set(boot, "networkManager", nm);
            var sessionPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabBuilder.SessionPath);
            BuildUtil.Set(boot, "sessionPrefab", sessionPrefab != null ? sessionPrefab.GetComponent<GameSession>() : null);

            // Water + look
            var waterGo = new GameObject("WaterWorld");
            waterGo.transform.SetParent(parent, false);
            var water = waterGo.AddComponent<WaterWorld>();
            BuildUtil.Set(water, "profile", AssetDatabase.LoadAssetAtPath<WaterEnvironmentProfile>(DataAssetBuilder.Root + "/WaterProfile_Default.asset"));

            Volume Vol(string name, VolumeProfile profile, float priority, float weight)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                var v = go.AddComponent<Volume>();
                v.isGlobal = true;
                v.priority = priority;
                v.weight = weight;
                v.sharedProfile = profile;
                return v;
            }

            Vol("Volume_Base", LookBuilder.Base, 0f, 1f);
            Volume surface = Vol("Volume_Surface", LookBuilder.Surface, 1f, 0f);
            Volume shallow = Vol("Volume_Shallow", LookBuilder.Shallow, 2f, 0f);
            Volume deep = Vol("Volume_Deep", LookBuilder.Deep, 3f, 0f);
            Volume abyss = Vol("Volume_Abyss", LookBuilder.Abyss, 4f, 0f);
            Volume interior = Vol("Volume_Interior", LookBuilder.Interior, 10f, 1f);
            var envGo = new GameObject("UnderwaterEnvironment");
            envGo.transform.SetParent(parent, false);
            envGo.AddComponent<UnderwaterEnvironment>().Configure(sun, interior, new[] { surface, shallow, deep, abyss });

            var caustics = envGo.AddComponent<CausticsAnimator>();
            Texture[] frames = AssetDatabase.FindAssets("T_FX_Caustics_ t:Texture2D", new[] { "Assets/Art/Textures/FX/Caustics" })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p).Select(AssetDatabase.LoadAssetAtPath<Texture>).ToArray();
            var cookieLights = new List<Light> { sun };
            cookieLights.AddRange(poolLights);
            caustics.Configure(cookieLights.ToArray(), frames);

            BuildMarineSnow(parent);

            // Audio, UI, input
            var audioGo = new GameObject("AudioDirector");
            audioGo.transform.SetParent(parent, false);
            var director = audioGo.AddComponent<AudioDirector>();
            AudioAssets.Wire(director);
            var ambience = audioGo.AddComponent<AmbienceDirector>();
            var mixer = AssetDatabase.LoadAssetAtPath<UnityEngine.Audio.AudioMixer>(AudioAssets.MixerPath);
            ambience.Configure(AssetDatabase.LoadAssetAtPath<AudioClip>(AudioAssets.LoopFolder + "/Amb_Station.wav"),
                AssetDatabase.LoadAssetAtPath<AudioClip>(AudioAssets.LoopFolder + "/Amb_Deep.wav"), AudioAssets.Group(mixer, "Ambience"));

            var uiGo = new GameObject("GameUI");
            uiGo.transform.SetParent(parent, false);
            var doc = uiGo.AddComponent<UIDocument>();
            doc.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PrefabBuilder.PanelSettingsPath);
            var ui = uiGo.AddComponent<GameUI>();
            BuildUtil.Set(ui, "styleSheet", AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/UI/SubGame.uss"));

            var es = new GameObject("EventSystem");
            es.transform.SetParent(parent, false);
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();

            // Camera + listener until the local diver spawns (and the fallback view if networking fails).
            var bootCam = new GameObject("BootCamera");
            bootCam.transform.SetParent(parent, false);
            bootCam.transform.SetPositionAndRotation(new Vector3(-9.5f, 2.2f, 4f), Quaternion.LookRotation(new Vector3(1f, -0.12f, -0.3f)));
            var bc = bootCam.AddComponent<Camera>();
            bc.nearClipPlane = 0.05f;
            bc.farClipPlane = 400f;
            bc.fieldOfView = 70f;
            var bcData = bootCam.AddComponent<UniversalAdditionalCameraData>();
            bcData.renderPostProcessing = true;
            bootCam.AddComponent<AudioListener>();
            bootCam.AddComponent<BootCamera>();

            // Water surfaces
            WaterSurfaces.Place(parent.parent != null ? parent.parent : parent);

            // Scene render settings
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.09f, 0.085f, 0.08f);
            RenderSettings.fogDensity = 0.012f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.16f, 0.14f, 0.12f);
            RenderSettings.skybox = null;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        }

        private static void BuildMarineSnow(Transform parent)
        {
            var go = new GameObject("MarineSnow");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.08f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.045f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.8f, 0.9f, 0.88f, 0.35f), new Color(0.9f, 0.95f, 0.9f, 0.8f));
            main.gravityModifier = 0.0015f;
            main.maxParticles = 1800;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(26f, 16f, 26f);
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.06f;
            noise.frequency = 0.25f;
            noise.scrollSpeed = 0.05f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = fade;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = LookBuilder.MarineSnow;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 0.02f;
            go.AddComponent<MarineSnow>();
        }

        private static void ConfigureLightingSettings()
        {
            const string path = "Assets/Scenes/RestStation_Start_Lighting.lighting";
            var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
            if (settings == null)
            {
                settings = new LightingSettings { name = "RestStation_Start_Lighting" };
                AssetDatabase.CreateAsset(settings, path);
            }

            settings.bakedGI = true;
            settings.realtimeGI = false;
            settings.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            settings.lightmapResolution = 8f;
            settings.lightmapPadding = 4;
            settings.lightmapMaxSize = 1024;
            settings.directSampleCount = 32;
            settings.indirectSampleCount = 256;
            settings.environmentSampleCount = 64;
            settings.maxBounces = 2;
            settings.mixedBakeMode = MixedLightingMode.IndirectOnly;
            settings.directionalityMode = LightmapsMode.NonDirectional;
            settings.lightmapCompression = LightmapCompression.NormalQuality;
            settings.indirectScale = 1.4f;
            settings.albedoBoost = 1.2f;
            settings.ao = true;
            settings.aoMaxDistance = 1.2f;
            settings.filteringMode = LightingSettings.FilterMode.Auto;
            EditorUtility.SetDirty(settings);
            Lightmapping.lightingSettings = settings;
        }

        /// <summary>The build ships the station only (CR-36). The team's earlier test scenes stay in the project, out of
        /// the build: they hold the CC BY-NC Orthoceras model, which a commercial build can't include.</summary>
        private static void AddToBuildSettings()
        {
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }
    }
}
