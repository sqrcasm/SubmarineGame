using System.Collections.Generic;
using System.Linq;
using SubGame.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SubGame.EditorTools
{
    /// <summary>
    /// The Sunken Chapel (milestone 2, GameplayLoop §12): lays the chapel kit (Art/BlenderSource/scripts/build_chapel.py)
    /// out on its terrace in RestStation_Start, turns the chapel's ruin marker into the mooring collar at the quay, places
    /// the loot points, the bioluminescence and the beacon, and re-runs the route lights to the new marker. It rebuilds the
    /// chapel on its own, without SceneBuilder.Build or a lighting re-bake (D-108): nothing here is static or lightmapped.
    ///
    /// Frames. The chapel's own frame (build_chapel.py): x to the right facing the altar, y up from the floors' top, z from
    /// the west door toward the altar. Its origin sits at <see cref="Site.Origin"/>, turned <see cref="Site.Yaw"/> so the
    /// altar is to the west and the door faces the quay and the open sea. The quay pieces use the quay's frame (x out over
    /// the berth, z along the quay), which is the world's.
    /// </summary>
    public static class ChapelBuilder
    {
        private const string Art = "Assets/Art/Chapel/";
        public const string MapId = "map_chapel";
        public const string RootName = "SunkenChapel";
        private const string ChapelBioPath = FxBuilder.MatFolder + "/M_FX_BioluminescenceChapel.mat";

        /// <summary>The site, matching build_seabed.py's CHAPEL_* numbers: the terrace at y -61 (floors 0.25 above it), the
        /// crypt's hole in the seabed under the chancel, the quay's berth edge at x 62.</summary>
        public static class Site
        {
            public static readonly Vector3 Origin = new Vector3(38f, -60.75f, 416f);
            public const float Yaw = 270f;
            /// <summary>The quay's frame: on the deck's top at the berth's edge, opposite the moored hatch.</summary>
            public static readonly Vector3 Quay = new Vector3(62f, -60.75f, 416f);
            /// <summary>The moored boat's root: heading north with its port hatch (local x -2.5, z 0.3) on the landing stage
            /// and its floor (local y -0.8) level with the deck.</summary>
            public static readonly Vector3 Moored = new Vector3(65.05f, -59.95f, 416f);
            public const float MooredYaw = 0f;
            /// <summary>The collar's stone on the quay (quay frame) and its lamp mast 6.5 m south of it.</summary>
            public static readonly Vector3 Collar = new Vector3(0f, 0f, 10f);
        }

        private struct Piece
        {
            public string Asset;
            public Vector3 Pos;
            public Vector3 Rot;
            public bool Snap;
            public bool Shadows;

            public Piece(string asset, Vector3 pos, float yaw = 0f, bool snap = false, bool shadows = true, Vector3? rot = null)
            {
                Asset = asset;
                Pos = pos;
                Rot = rot ?? new Vector3(0f, yaw, 0f);
                Snap = snap;
                Shadows = shadows;
            }
        }

        private struct Loot
        {
            public Vector3 Pos;
            public int Tier;
            public bool Heavy;
            public bool Snap;

            public Loot(float x, float y, float z, int tier, bool heavy = false, bool snap = true)
            {
                Pos = new Vector3(x, y, z);
                Tier = tier;
                Heavy = heavy;
                Snap = snap;
            }
        }

        // ------------------------------------------------------------------ the layout (chapel frame)

        private static readonly string[] Rooms =
        {
            "SM_Chapel_NaveWalls", "SM_Chapel_ChancelWalls", "SM_Chapel_VestryWalls", "SM_Chapel_CloisterWalls", "SM_Chapel_CloisterRoofs",
            "SM_Chapel_Floors", "SM_Chapel_ChancelArch", "SM_Chapel_Apse", "SM_Chapel_Crypt", "SM_Chapel_Porch", "SM_Chapel_Path", "SM_Chapel_Guideline"
        };

        private static IEnumerable<Piece> Structure()
        {
            // The cloister's arcades round the garth (x 7.9..19.9, z 3.9..15.9), their walk side outward; the west side's
            // middle bay has come down (a way into the garth), its stones heaped where it stood.
            foreach (float z in new[] { 5.9f, 9.9f, 13.9f })
            {
                yield return new Piece("SM_Chapel_Arcade_4", new Vector3(7.9f, 0f, z), -90f);
                yield return new Piece("SM_Chapel_Arcade_4", new Vector3(19.9f, 0f, z), 90f);
            }

            foreach (float x in new[] { 9.9f, 17.9f }) yield return new Piece("SM_Chapel_Arcade_4", new Vector3(x, 0f, 3.9f), 180f);
            foreach (float x in new[] { 9.9f, 13.9f, 17.9f }) yield return new Piece("SM_Chapel_Arcade_4", new Vector3(x, 0f, 15.9f));
            foreach (Vector2 c in new[] { new Vector2(7.9f, 3.9f), new Vector2(19.9f, 3.9f), new Vector2(7.9f, 15.9f), new Vector2(19.9f, 15.9f) })
                yield return new Piece("SM_Chapel_ArcadePier", new Vector3(c.x, 0f, c.y));
            // Trusses on the wall tops; one over the broken stretch of the south wall has come down across the nave, its
            // north foot slid down the north wall to lean on it 6.8 m up, its south foot in the rubble between the south
            // pews (the aisle passes under it).
            yield return new Piece("SM_Chapel_Truss", new Vector3(0f, 8f, 4.9f));
            yield return new Piece("SM_Chapel_Truss", new Vector3(0f, 8f, 16.9f));
            yield return new Piece("SM_Chapel_TrussFallen", new Vector3(0.803f, 3.444f, 10.9f), rot: new Vector3(0f, 0f, 45.6f));
            // Buttresses: the south side's standing two (the middle ones fell with the wall top), the west front's pair.
            yield return new Piece("SM_Chapel_Buttress", new Vector3(-4.9f, 0f, 4.9f), 90f);
            yield return new Piece("SM_Chapel_Buttress", new Vector3(-4.9f, 0f, 16.9f), 90f);
            yield return new Piece("SM_Chapel_Buttress", new Vector3(-3.2f, 0f, 0f));
            yield return new Piece("SM_Chapel_Buttress", new Vector3(3.2f, 0f, 0f));
        }

        private static IEnumerable<Piece> Furnishing()
        {
            yield return new Piece("SM_Chapel_Altar", new Vector3(0f, 0.4f, 30.4f), 180f);
            yield return new Piece("SM_Chapel_RoodScreen", new Vector3(0f, 0f, 20.55f), 180f);
            yield return new Piece("SM_Chapel_Lectern", new Vector3(-0.9f, 0.4f, 22.8f), shadows: false);
            yield return new Piece("SM_Chapel_Font", new Vector3(2.4f, 0f, 2.6f), 22.5f);
            yield return new Piece("SM_Chapel_Bell", new Vector3(1.6f, -3.1f, 27.6f), 20f);
            yield return new Piece("SM_Chapel_Tomb", new Vector3(3.15f, 0f, 18.3f));
            yield return new Piece("SM_Chapel_Tomb", new Vector3(0f, -3.1f, 31.0f), 90f);
            yield return new Piece("SM_Chapel_Press", new Vector3(7.58f, 0f, 24.5f), -90f);
            yield return new Piece("SM_Chapel_Chest", new Vector3(5.2f, 0f, 29.45f), 180f, shadows: false);
            yield return new Piece("SM_Chapel_Well", new Vector3(13.9f, 0f, 9.9f), snap: true);
            // Pews face the altar, two blocks either side of the aisle (x -0.7..0.7); the fallen truss and the heap under
            // the broken wall took the rows between z 9 and 13.
            float[] rows = { 5.0f, 6.2f, 7.4f, 8.6f, 13.6f, 14.8f, 16.0f };
            for (int i = 0; i < rows.Length; i++)
            {
                float z = rows[i];
                if (i != 3) yield return new Piece("SM_Chapel_Pew", new Vector3(i == 5 ? -2.45f : -2.3f, 0f, z + (i == 5 ? 0.15f : 0f)), i == 5 ? 14f : 0f, shadows: false);
                bool broken = i == 2 || i == 6;
                yield return new Piece(broken ? "SM_Chapel_PewBroken" : "SM_Chapel_Pew", new Vector3(2.3f, 0f, z), i == 6 ? -8f : 0f, shadows: false);
            }

            // The congregation in stone: hooded figures standing and kneeling where no one would put a statue.
            yield return new Piece("SM_Chapel_FigureKneel", new Vector3(1.6f, 0f, 19.0f));
            yield return new Piece("SM_Chapel_Figure", new Vector3(3.45f, 0f, 10.9f), 90f);
            yield return new Piece("SM_Chapel_Figure", new Vector3(0f, 0.4f, 31.75f), 180f);
            yield return new Piece("SM_Chapel_Figure", new Vector3(21.4f, 0f, 17.4f), 180f);
            yield return new Piece("SM_Chapel_FigureKneel", new Vector3(12.7f, 0f, 9.9f), 90f, snap: true);
            yield return new Piece("SM_Chapel_Figure", new Vector3(-1.1f, -3.1f, 29.9f), 130f);
            yield return new Piece("SM_Chapel_FigureKneel", new Vector3(6.0f, 0f, 26.0f), 90f);
            yield return new Piece("SM_Chapel_Figure", new Vector3(1.4f, 0f, -6.5f), snap: true);
            // Fallen stone.
            yield return new Piece("SM_Chapel_Rubble_1", new Vector3(-2.9f, 0f, 11.4f));
            yield return new Piece("SM_Chapel_Rubble_1", new Vector3(-6.6f, 0f, 11.2f), 70f, snap: true);
            yield return new Piece("SM_Chapel_Rubble_0", new Vector3(13.9f, 0f, 4.5f), 30f, snap: true);
            yield return new Piece("SM_Chapel_Rubble_0", new Vector3(21.3f, 0f, 8.5f), 160f);
            yield return new Piece("SM_Chapel_Rubble_2", new Vector3(1.2f, 0f, -0.95f), 45f);
            yield return new Piece("SM_Chapel_Rubble_2", new Vector3(-2.3f, 0.4f, 29.0f), 200f);
            yield return new Piece("SM_Chapel_Rubble_2", new Vector3(7.3f, 0f, 19.6f), 100f);
            // Silt banked against the walls (no collider: boots sink into it), inside and out.
            foreach ((Vector3 p, float yaw) in new[]
                     {
                         (new Vector3(-4.0f, 0f, 6.0f), 90f), (new Vector3(-4.0f, 0f, 17.6f), 90f), (new Vector3(4.0f, 0f, 3.5f), -90f),
                         (new Vector3(4.0f, 0f, 7.5f), -90f), (new Vector3(-3.0f, 0.4f, 28.2f), 90f), (new Vector3(3.0f, -3.1f, 28.0f), -90f),
                         (new Vector3(-4.14f, -0.3f, 24.4f), -90f), (new Vector3(-4.14f, -0.3f, 28.2f), -90f), (new Vector3(23.94f, -0.3f, 6.0f), 90f),
                         (new Vector3(10.0f, -0.3f, -0.14f), 180f)
                     })
                yield return new Piece("SM_Chapel_SiltDrift", p, yaw, shadows: false);
        }

        /// <summary>The loot points: tier 0 the porch and the nave's west end, 1 the nave's east end, the cloister and the
        /// garth, 2 the chancel (the heavy point by the lectern's stump, where the eagle fell), the vestry and the passage,
        /// 3 the crypt. Snapped down onto whatever is under them, except the crypt's niche shelves (no colliders).</summary>
        private static readonly Loot[] LootPoints =
        {
            new Loot(-1.48f, 0.44f, -1.5f, 0), new Loot(1.1f, 0f, -2.2f, 0), new Loot(1.4f, 0f, 3.4f, 0), new Loot(-3.4f, 0f, 2.2f, 0),
            new Loot(-2.0f, 0f, 4.3f, 0), new Loot(3.4f, 0f, 4.0f, 0),
            new Loot(0.5f, 0f, 12.0f, 1), new Loot(-3.2f, 0f, 19.6f, 1), new Loot(3.3f, 0f, 16.6f, 1), new Loot(6.4f, 0f, 7.5f, 1),
            new Loot(6.6f, 0f, 15.6f, 1), new Loot(21.4f, 0f, 5.0f, 1), new Loot(16.0f, 0f, 17.4f, 1), new Loot(11.6f, 0f, 2.4f, 1),
            new Loot(15.0f, 0f, 11.0f, 1),
            new Loot(-0.2f, 0.4f, 23.7f, 2, heavy: true), new Loot(1.2f, 0.56f, 29.65f, 2), new Loot(-0.5f, 1.56f, 30.4f, 2),
            new Loot(-2.2f, 0.4f, 28.3f, 2), new Loot(6.6f, 0f, 24.2f, 2), new Loot(5.6f, 0f, 28.6f, 2), new Loot(6.2f, 0f, 19.9f, 2),
            new Loot(7.2f, 0f, 22.5f, 2),
            new Loot(0.2f, -3.1f, 28.7f, 3), new Loot(2.88f, -2.62f, 23.0f, 3, snap: false), new Loot(2.88f, -2.62f, 25.8f, 3, snap: false),
            new Loot(-1.6f, -3.1f, 31.6f, 3), new Loot(-2.88f, -2.62f, 28.6f, 3, snap: false), new Loot(-1.2f, -3.1f, 27.2f, 3),
        };

        /// <summary>Glowing clumps: teal along the path and round the outside (the same anemones as on the way out), a few
        /// violet ones inside, where nothing should grow.</summary>
        private static readonly (Vector3 c, int n, float r, bool inside)[] BioClusters =
        {
            (new Vector3(-2.5f, 0f, -14f), 4, 1.4f, false), (new Vector3(2.6f, 0f, -9f), 3, 1.2f, false), (new Vector3(-2.4f, 0f, -5.5f), 3, 1.0f, false),
            (new Vector3(-6f, 0f, 6f), 4, 1.6f, false), (new Vector3(12f, 0f, -2f), 3, 1.4f, false), (new Vector3(26f, 0f, 10f), 4, 1.8f, false),
            (new Vector3(2f, 0f, 36f), 4, 1.6f, false),
            (new Vector3(2.4f, 0f, 2.6f), 3, 1.0f, true), (new Vector3(-3.6f, 0f, 14f), 3, 0.5f, true), (new Vector3(0f, 0.4f, 29.6f), 3, 0.7f, true),
            (new Vector3(14.6f, 0f, 10.6f), 4, 1.3f, true), (new Vector3(1.0f, -3.1f, 26.3f), 3, 0.7f, true), (new Vector3(-2.0f, -3.1f, 30.8f), 3, 0.6f, true),
            (new Vector3(6.8f, 0f, 27.0f), 2, 0.5f, true),
        };

        // ------------------------------------------------------------------ build

        /// <summary>Rebuilds the chapel in the station scene on its own, then the route lights to its new marker, and saves.</summary>
        [MenuItem("SubGame/Build/Rebuild Sunken Chapel")]
        public static string Build()
        {
            Scene scene = EnsureScene();
            GameObject world = GameObject.Find("OpenWater");
            if (world == null) return "no OpenWater in " + scene.path;
            string chapel = BuildChapel(world.transform);
            string routes = SceneBuilder.UpgradeRouteLights();   // saves the scene
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            string summary = chapel + "; " + routes;
            BuildUtil.Log(summary);
            return summary;
        }

        /// <summary>Lays the chapel out under OpenWater and turns its marker into the collar (SceneBuilder.Build calls this
        /// before the route lights; it saves nothing).</summary>
        public static string BuildChapel(Transform world)
        {
            var map = AssetDatabase.LoadAssetAtPath<MapDefinition>($"{DataAssetBuilder.Root}/Maps/{MapId}.asset");
            if (map == null) return "missing " + MapId;
            RuinMarker marker = Object.FindObjectsByType<RuinMarker>(FindObjectsInactive.Include).FirstOrDefault(m => m.Map == map);
            if (marker == null) return "no ruin marker for " + MapId;

            // Clear the last build, the placeholder ruin and the open-water glow that stood where the chapel is now.
            Transform old = world.Find(RootName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            for (int i = marker.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(marker.transform.GetChild(i).gameObject);
            int bioCleared = ClearOpenWaterGlow(world);
            Physics.SyncTransforms();

            var root = new GameObject(RootName).transform;
            root.SetParent(world, false);
            root.SetPositionAndRotation(Site.Origin, Quaternion.Euler(0f, Site.Yaw, 0f));
            Transform structure = Child(root, "Structure");
            Transform furnishing = Child(root, "Furnishing");
            int pieces = 0, tris = 0;
            foreach (string room in Rooms)
            {
                GameObject go = Place(room, structure, Vector3.zero, Vector3.zero, true);
                if (go != null) pieces++;
            }

            foreach (Piece p in Structure())
            {
                if (Place(p.Asset, structure, p.Pos, p.Rot, p.Shadows) != null) pieces++;
            }

            Physics.SyncTransforms();
            foreach (Piece p in Furnishing())
            {
                GameObject go = Place(p.Asset, furnishing, p.Pos, p.Rot, p.Shadows);
                if (go == null) continue;
                pieces++;
                if (p.Snap) SnapDown(go.transform, 2f);
            }

            // The quay and the collar, in the quay's frame (the world's).
            Transform quay = Child(root, "Quay");
            quay.SetPositionAndRotation(Site.Quay, Quaternion.identity);
            Place("SM_Chapel_Quay", quay, Vector3.zero, Vector3.zero, true);
            GameObject collar = Place("SM_Chapel_Collar", quay, Site.Collar, Vector3.zero, true);
            pieces += 2;
            Renderer lens = collar != null ? collar.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "GuideLens") : null;
            if (lens != null) lens.shadowCastingMode = ShadowCastingMode.Off;

            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.name.EndsWith("_LOD1")) continue;
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) tris += (int)mf.sharedMesh.GetIndexCount(s) / 3;
            }

            ChapelLods(root);
            Physics.SyncTransforms();

            // The marker becomes the collar: its own transform at the moored pose (the arrival radius, the course and the
            // route lights all aim there), the guide lamp at the lens, and a beacon on the mast's head shown while the
            // chapel is the selected map.
            marker.transform.SetPositionAndRotation(Site.Moored, Quaternion.Euler(0f, Site.MooredYaw, 0f));
            var mooring = new GameObject("MooringPoint").transform;
            mooring.SetParent(marker.transform, false);
            Vector3 lensAt = lens != null ? lens.transform.position : Site.Quay + new Vector3(0.15f, 4.98f, Site.Collar.z - 6.5f);
            Light guide = PointLight(marker.transform, "GuideLamp", lensAt + new Vector3(0.12f, -0.12f, 0f), new Color(1f, 0.55f, 0.12f), 22f, 0f);
            var visuals = new GameObject("Visuals");
            visuals.transform.SetParent(marker.transform, false);
            Vector3 mastHead = Site.Quay + new Vector3(-0.45f, 5.3f, Site.Collar.z - 6.5f);
            var beaconMesh = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Kit/SM_Kit_Beacon.fbx");
            if (beaconMesh != null)
            {
                var b = (GameObject)PrefabUtility.InstantiatePrefab(beaconMesh, visuals.transform);
                b.transform.SetPositionAndRotation(mastHead, Quaternion.identity);
                Dress(b, false);
            }

            Light beacon = PointLight(visuals.transform, "Beacon", mastHead + Vector3.up * 0.6f, new Color(1f, 0.55f, 0.2f), 30f, 40f);
            marker.Configure(map, beacon, visuals);
            marker.ConfigureCollar(mooring, guide, lens);
            EditorUtility.SetDirty(marker);

            int loot = PlaceLoot(root, map);
            int bio = PlaceGlow(root);
            return $"chapel: {pieces} pieces, {tris} tris at LOD0, {loot} loot points, {bio} glow cards ({bioCleared} open-water cards cleared), " +
                   $"marker at {Site.Moored}";
        }

        private static Scene EnsureScene()
        {
            Scene scene = EditorSceneManager.GetActiveScene();
            if (scene.path == SceneBuilder.ScenePath) return scene;
            return EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
        }

        // ------------------------------------------------------------------ helpers

        private static Transform Child(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        /// <summary>Instantiates a chapel model at a local pose under parent: not static, not lightmapped, lit by probes;
        /// structure casts shadows (the boat's headlights rake it), small furniture does not.</summary>
        private static GameObject Place(string asset, Transform parent, Vector3 localPos, Vector3 localEuler, bool shadows)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Art + asset + ".fbx");
            if (model == null)
            {
                Debug.LogWarning("[AGENT] missing " + Art + asset + ".fbx");
                return null;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            Dress(go, shadows);
            return go;
        }

        private static void Dress(GameObject go, bool shadows)
        {
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.shadowCastingMode = shadows && !r.name.EndsWith("_LOD1") ? ShadowCastingMode.On : ShadowCastingMode.Off;
                r.receiveGI = ReceiveGI.LightProbes;
            }
        }

        /// <summary>Lowers a piece onto the first collider under it that is not its own (the garth's silt, the slope by the
        /// path), sinking it 3 cm so it sits in the silt.</summary>
        private static void SnapDown(Transform t, float probe)
        {
            var own = new HashSet<Collider>(t.GetComponentsInChildren<Collider>(true));
            Vector3 from = t.position + Vector3.up * probe;
            float best = float.PositiveInfinity;
            foreach (RaycastHit h in Physics.RaycastAll(from, Vector3.down, probe * 2f + 3f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!own.Contains(h.collider) && h.distance < best) best = h.distance;
            }

            if (!float.IsPositiveInfinity(best)) t.position = from + Vector3.down * (best + 0.03f);
        }

        /// <summary>The chapel's LOD switches: the full mesh while a piece is more than a fifth of the screen tall, the
        /// stripped one down to 2 % (a pew about 25 m off, through water that has swallowed it by then); structure is
        /// never culled.</summary>
        private static void ChapelLods(Transform root)
        {
            foreach (LODGroup group in root.GetComponentsInChildren<LODGroup>(true))
            {
                LOD[] lods = group.GetLODs();
                if (lods.Length < 2) continue;
                bool structure = Rooms.Any(r => group.name.StartsWith(r)) || group.name.StartsWith("SM_Chapel_Quay") || group.name.StartsWith("SM_Chapel_Arcade") ||
                                 group.name.StartsWith("SM_Chapel_Truss") || group.name.StartsWith("SM_Chapel_Buttress");
                lods[0].screenRelativeTransitionHeight = 0.2f;
                lods[1].screenRelativeTransitionHeight = structure ? 0f : 0.02f;
                group.SetLODs(lods);
                group.fadeMode = LODFadeMode.None;
            }
        }

        private static Light PointLight(Transform parent, string name, Vector3 pos, Color color, float range, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            l.shadows = LightShadows.None;
            go.AddComponent<UniversalAdditionalLightData>();
            return l;
        }

        private static int PlaceLoot(Transform root, MapDefinition map)
        {
            Transform parent = Child(root, "Loot");
            for (int i = 0; i < LootPoints.Length; i++)
            {
                Loot p = LootPoints[i];
                var go = new GameObject($"Loot_T{p.Tier}_{i:00}" + (p.Heavy ? "_Heavy" : ""));
                go.transform.SetParent(parent, false);
                go.transform.localPosition = p.Pos;
                go.transform.localRotation = Quaternion.Euler(0f, i * 47f % 360f, 0f);
                if (p.Snap)
                {
                    SnapDown(go.transform, 0.5f);
                    go.transform.position += Vector3.up * 0.05f;   // SnapDown sinks 3 cm; scrap sits 2 cm proud
                }

                go.AddComponent<ScrapSpawnPoint>().ConfigureLoot(map, p.Tier, p.Heavy);
            }

            return LootPoints.Length;
        }

        private static int ClearOpenWaterGlow(Transform world)
        {
            Transform bio = world.Find("Bioluminescence");
            if (bio == null) return 0;
            var centre = new Vector2(30f, 420f);
            int n = 0;
            for (int i = bio.childCount - 1; i >= 0; i--)
            {
                Transform c = bio.GetChild(i);
                if ((new Vector2(c.position.x, c.position.z) - centre).sqrMagnitude > 70f * 70f) continue;
                Object.DestroyImmediate(c.gameObject);
                n++;
            }

            return n;
        }

        private static int PlaceGlow(Transform root)
        {
            var card = AssetDatabase.LoadAssetAtPath<Mesh>(FxBuilder.Folder + "/SM_FX_BioCard.asset");
            var teal = AssetDatabase.LoadAssetAtPath<Material>(FxBuilder.MatFolder + "/M_FX_Bioluminescence.mat");
            if (card == null || teal == null) return 0;
            Material violet = ChapelGlowMaterial(teal);
            Transform parent = Child(root, "Bioluminescence");
            var rng = new System.Random(416);
            int n = 0;
            foreach ((Vector3 c, int count, float r, bool inside) in BioClusters)
            {
                for (int k = 0; k < count; k++)
                {
                    double a = rng.NextDouble() * System.Math.PI * 2, d = System.Math.Sqrt(rng.NextDouble()) * r;
                    var local = c + new Vector3((float)(System.Math.Cos(a) * d), 0f, (float)(System.Math.Sin(a) * d));
                    float s = (inside ? 0.45f : 0.6f) + (float)rng.NextDouble() * (inside ? 0.5f : 0.9f);
                    MeshRenderer m = FxBuilder.FxObject("Bio", parent, card, inside ? violet : teal, local, Quaternion.Euler(0f, rng.Next(360), 0f), Vector3.one * s);
                    SnapDown(m.transform, 0.6f);
                    m.transform.position += Vector3.up * 0.03f;
                    n++;
                }
            }

            // The congregation: small glows sitting on the whole pews two to a pew, at seat spacing, where people sat (too
            // evenly spaced to have grown there), and one on each of the altar's five consecration crosses. They line the
            // aisle down to the chancel in the dark.
            foreach (Transform pew in root.GetComponentsInChildren<Transform>(true).Where(t => t.name == "SM_Chapel_Pew").OrderBy(t => t.position.x).ThenBy(t => t.position.z))
            {
                int skip = rng.Next(4), skip2 = (skip + 1 + rng.Next(3)) % 4;
                for (int seat = 0; seat < 4; seat++)
                {
                    if (seat == skip || seat == skip2) continue;
                    Vector3 at = pew.TransformPoint(new Vector3(-1.2f + seat * 0.8f, 0.48f, 0.02f));
                    Glow(parent, violet, card, at, 0.36f + (float)rng.NextDouble() * 0.12f, rng);
                    n++;
                }
            }

            // A pair on each of the nave's window sills (the south lancets at 2.6 m, the north's high ones at 4.7 m), in the
            // middle of the wall's depth: from the door the two rows run away down the nave and draw its length in the dark.
            foreach ((float x, float sill, float[] zs) in new[] { (-4.45f, 2.6f, new[] { 2.9f, 6.9f, 10.9f, 14.9f, 18.9f }), (4.45f, 4.7f, new[] { 2.9f, 6.9f, 18.9f }) })
            {
                foreach (float z in zs)
                {
                    foreach (float dz in new[] { -0.22f, 0.2f })
                    {
                        Glow(parent, violet, card, root.TransformPoint(new Vector3(x, sill + 0.01f, z + dz)), 0.32f + (float)rng.NextDouble() * 0.14f, rng);
                        n++;
                    }
                }
            }

            Transform altar = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "SM_Chapel_Altar");
            if (altar != null)
            {
                foreach (Vector2 cross in new[] { new Vector2(0f, 0f), new Vector2(-0.9f, -0.3f), new Vector2(0.9f, -0.3f), new Vector2(-0.9f, 0.3f), new Vector2(0.9f, 0.3f) })
                {
                    Glow(parent, violet, card, altar.TransformPoint(new Vector3(cross.x, 1.17f, cross.y)), 0.22f + (float)rng.NextDouble() * 0.06f, rng);
                    n++;
                }
            }

            return n;
        }

        private static void Glow(Transform parent, Material mat, Mesh card, Vector3 world, float scale, System.Random rng)
        {
            FxBuilder.FxObject("Bio", parent, card, mat, parent.InverseTransformPoint(world), Quaternion.Euler(0f, rng.Next(360), 0f), Vector3.one * scale);
        }

        /// <summary>The chapel's own glow: the open-water anemone material in a cold violet.</summary>
        private static Material ChapelGlowMaterial(Material teal)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(ChapelBioPath);
            if (mat == null)
            {
                mat = new Material(teal);
                AssetDatabase.CreateAsset(mat, ChapelBioPath);
            }
            else
            {
                mat.CopyPropertiesFromMaterial(teal);
            }

            mat.SetColor("_Tint", new Color(0.55f, 0.38f, 1f, 1f));
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssetIfDirty(mat);
            return mat;
        }
    }
}
