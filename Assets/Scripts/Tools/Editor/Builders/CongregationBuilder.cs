using System.Collections.Generic;
using System.Linq;
using SubGame.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SubGame.EditorTools
{
    /// <summary>
    /// The Congregation (milestone 4, GameplayLoop §7) and its flares: the networked stone figure and the flare prefabs,
    /// their place in the network prefab list, the player's flare pouch, and in the chapel the figures' spots, the walking
    /// mesh they move on and the director that wakes them. <see cref="Upgrade"/> does it all in place, on the built player
    /// and the built chapel (no player rebuild, no chapel rebuild, no lighting re-bake); ChapelBuilder.BuildChapel calls
    /// <see cref="PlaceInChapel"/> so a full rebuild of the chapel ends the same way.
    /// </summary>
    public static class CongregationBuilder
    {
        public const string FigurePath = PrefabBuilder.Folder + "/Ruins/Congregation_Figure.prefab";
        public const string FlarePath = PrefabBuilder.ItemsFolder + "/Flare.prefab";
        public const string WalkingMeshPath = "Assets/Data/NavMesh/NM_SunkenChapel.asset";
        private const string ChapelArt = "Assets/Art/Chapel/";

        /// <summary>
        /// The hooded figures inside the chapel, in its frame (x right facing the altar, z from the west door toward it).
        /// Until milestone 4 they were stone furniture in ChapelBuilder; now every one is a networked figure the server
        /// can make live. The one on the path outside the porch stays stone (ChapelBuilder still lays it).
        /// </summary>
        public static readonly (string name, FigurePose pose, Vector3 pos, float yaw, bool snap)[] Figures =
        {
            ("NaveScreen", FigurePose.Kneeling, new Vector3(1.6f, 0f, 19.0f), 0f, false),     // before the rood screen
            ("NaveTruss", FigurePose.Standing, new Vector3(3.45f, 0f, 10.9f), 90f, false),    // by the fallen truss
            ("Apse", FigurePose.Standing, new Vector3(0f, 0.4f, 31.75f), 180f, false),        // behind the altar
            ("Cloister", FigurePose.Standing, new Vector3(21.4f, 0f, 17.4f), 180f, false),    // the cloister's far corner
            ("Well", FigurePose.Kneeling, new Vector3(12.7f, 0f, 9.9f), 90f, true),           // at the garth's well
            ("Crypt", FigurePose.Standing, new Vector3(-1.1f, -3.1f, 29.9f), 130f, false),    // among the crypt's piers
            ("Vestry", FigurePose.Kneeling, new Vector3(6.0f, 0f, 26.0f), 90f, false),        // in the vestry
        };

        /// <summary>What the walking mesh leaves out: the quay, the porch, the path and the rope along it are outside.</summary>
        private static readonly string[] Outside = { "Quay", "SM_Chapel_Porch", "SM_Chapel_Path", "SM_Chapel_Guideline" };

        // ------------------------------------------------------------------ the whole upgrade, in place

        [MenuItem("SubGame/Build/Upgrade Congregation")]
        public static string Upgrade()
        {
            Scene scene = EditorSceneManager.GetActiveScene();
            if (scene.path != SceneBuilder.ScenePath) scene = EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Single);
            GameObject flare = BuildFlarePrefab();
            GameObject figure = BuildFigurePrefab();
            RegisterNetworkPrefabs(flare, figure);
            string player = UpgradePlayer(flare.GetComponent<Flare>());

            GameObject world = GameObject.Find("OpenWater");
            Transform chapel = world != null ? world.transform.Find(ChapelBuilder.RootName) : null;
            if (chapel == null) return "no chapel in " + scene.path;
            int removed = RemoveStoneFigures(chapel);
            var map = AssetDatabase.LoadAssetAtPath<MapDefinition>($"{DataAssetBuilder.Root}/Maps/{ChapelBuilder.MapId}.asset");
            string placed = PlaceInChapel(chapel, map, figure.GetComponent<CongregationFigure>());
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            string summary = $"congregation: {removed} stone figures replaced; {placed}; {player}; prefabs {FigurePath}, {FlarePath}";
            BuildUtil.Log(summary);
            return summary;
        }

        /// <summary>The stone figures inside the chapel that milestone 2 laid as furniture (the one on the path stays).</summary>
        private static int RemoveStoneFigures(Transform chapel)
        {
            Transform furnishing = chapel.Find("Furnishing");
            if (furnishing == null) return 0;
            int n = 0;
            for (int i = furnishing.childCount - 1; i >= 0; i--)
            {
                Transform t = furnishing.GetChild(i);
                if (!t.name.StartsWith("SM_Chapel_Figure")) continue;
                Vector3 local = chapel.InverseTransformPoint(t.position);
                if (local.z < 0f) continue;     // outside the porch, on the path
                Object.DestroyImmediate(t.gameObject);
                n++;
            }

            return n;
        }

        // ------------------------------------------------------------------ the chapel

        /// <summary>
        /// The figures' spots, the walking mesh and the director, under the chapel's root (replacing an earlier build of
        /// them). The mesh is baked from the chapel's own colliders, inside only, and saved as an asset the director adds
        /// at run time on every peer; spots it doesn't reach can't be live.
        /// </summary>
        public static string PlaceInChapel(Transform chapel, MapDefinition map, CongregationFigure prefab)
        {
            Transform old = chapel.Find("Congregation");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Physics.SyncTransforms();

            var group = new GameObject("Congregation").transform;
            group.SetParent(chapel, false);
            var spots = new List<FigureSpot>();
            foreach ((string name, FigurePose pose, Vector3 pos, float yaw, bool snap) in Figures)
            {
                var go = new GameObject("FigureSpot_" + name);
                go.transform.SetParent(group, false);
                go.transform.localPosition = group.InverseTransformPoint(chapel.TransformPoint(pos));
                go.transform.rotation = chapel.rotation * Quaternion.Euler(0f, yaw, 0f);
                if (snap) SnapDown(go.transform, 2f);
                var spot = go.AddComponent<FigureSpot>();
                spot.Configure(pose, true);
                spots.Add(spot);
            }

            NavMeshData mesh = BakeWalkingMesh(chapel, out int triangles);
            int onMesh = 0;
            NavMeshDataInstance probe = mesh != null ? NavMesh.AddNavMeshData(mesh) : default;
            try
            {
                foreach (FigureSpot spot in spots)
                {
                    bool on = probe.valid && NavMesh.SamplePosition(spot.transform.position, out NavMeshHit hit, 0.6f, NavMesh.AllAreas)
                              && Mathf.Abs(hit.position.y - spot.transform.position.y) < 0.35f;
                    spot.Configure(spot.Pose, on);
                    EditorUtility.SetDirty(spot);
                    if (on) onMesh++;
                    else Debug.LogWarning($"[AGENT] congregation: {spot.name} is off the walking mesh; it stays stone");
                }
            }
            finally
            {
                if (probe.valid) probe.Remove();
            }

            // The fallen bell in the crypt (ChapelBuilder: SM_Chapel_Bell at 1.6, -3.1, 27.6): its toll when they wake.
            var bell = new GameObject("BellToll").transform;
            bell.SetParent(group, false);
            bell.position = chapel.TransformPoint(new Vector3(1.6f, -2.4f, 27.6f));
            var director = group.gameObject.AddComponent<ChapelCongregation>();
            director.Configure(map, prefab, spots.ToArray(), mesh, bell);
            EditorUtility.SetDirty(director);
            return $"{spots.Count} figure spots ({onMesh} on the walking mesh), mesh {triangles} triangles";
        }

        /// <summary>
        /// Bakes the chapel's floors into a walking mesh for a figure: 0.3 m across the shoulders, 1.75 m tall, up the
        /// chancel's steps and down the crypt stair (0.3 m risers, 40 degree slopes), never over a pew. Only the chapel's own
        /// colliders count, so the mesh ends at its walls and doorways: the quay, the porch and the path are outside.
        /// </summary>
        private static NavMeshData BakeWalkingMesh(Transform chapel, out int triangles)
        {
            triangles = 0;
            var markups = new List<NavMeshBuildMarkup>();
            foreach (Transform t in chapel.GetComponentsInChildren<Transform>(true))
            {
                if (!Outside.Contains(t.name)) continue;
                markups.Add(new NavMeshBuildMarkup { root = t, overrideIgnore = true, ignoreFromBuild = true, applyToChildren = true });
            }

            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(chapel, GameLayers.WorldStaticMask, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);
            if (sources.Count == 0) return null;

            var bounds = new Bounds(chapel.position, Vector3.zero);
            foreach (Collider c in chapel.GetComponentsInChildren<Collider>(true))
            {
                if (markups.Any(m => c.transform.IsChildOf(m.root))) continue;
                bounds.Encapsulate(c.bounds);
            }

            bounds.Expand(2f);
            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.3f;
            settings.agentHeight = 1.75f;
            settings.agentSlope = 40f;
            settings.agentClimb = 0.3f;
            settings.minRegionArea = 2f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = 0.1f;
            settings.overrideTileSize = true;
            settings.tileSize = 128;
            settings.buildHeightMesh = true;
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (data == null) return null;
            data.name = "NM_SunkenChapel";

            BuildUtil.EnsureFolder("Assets/Data/NavMesh");
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(WalkingMeshPath) != null) AssetDatabase.DeleteAsset(WalkingMeshPath);
            AssetDatabase.CreateAsset(data, WalkingMeshPath);
            NavMeshDataInstance inst = NavMesh.AddNavMeshData(data);
            triangles = NavMesh.CalculateTriangulation().indices.Length / 3;
            inst.Remove();
            return AssetDatabase.LoadAssetAtPath<NavMeshData>(WalkingMeshPath);
        }

        /// <summary>
        /// Checks the walking mesh in the open scene: which of the chapel's rooms a figure can reach from the nave's west
        /// end, how far it walks to each, and that the porch, the path and the garth are off it. For the milestone log.
        /// </summary>
        public static string ReportWalkingMesh()
        {
            GameObject world = GameObject.Find("OpenWater");
            Transform chapel = world != null ? world.transform.Find(ChapelBuilder.RootName) : null;
            var mesh = AssetDatabase.LoadAssetAtPath<NavMeshData>(WalkingMeshPath);
            if (chapel == null || mesh == null) return "no chapel or no walking mesh";
            (string, Vector3, bool)[] points =
            {
                ("nave east", new Vector3(0f, 0f, 19f), true), ("chancel", new Vector3(0f, 0.4f, 24f), true), ("apse", new Vector3(0f, 0.4f, 31f), true),
                ("vestry", new Vector3(6f, 0f, 27f), true), ("passage", new Vector3(6.4f, 0f, 19.9f), true), ("west walk", new Vector3(6.4f, 0f, 9f), true),
                ("south walk", new Vector3(14f, 0f, 2.4f), true), ("east walk", new Vector3(21.4f, 0f, 10f), true), ("north walk", new Vector3(14f, 0f, 17.4f), true),
                // The porch is the chapel's too (its floor is the nave's): the mesh ends at its outer arch (D-144).
                ("crypt", new Vector3(0f, -3.1f, 28.5f), true), ("porch", new Vector3(0f, 0f, -1.5f), true), ("path", new Vector3(0f, 0f, -8f), false),
                ("garth", new Vector3(13.9f, 0f, 9.9f), false),
            };
            NavMeshDataInstance inst = NavMesh.AddNavMeshData(mesh);
            var sb = new System.Text.StringBuilder();
            int wrong = 0;
            try
            {
                Vector3 start = chapel.TransformPoint(new Vector3(0f, 0f, 2f));
                if (!NavMesh.SamplePosition(start, out NavMeshHit from, 0.6f, NavMesh.AllAreas)) return "the nave's west end is off the mesh";
                var path = new NavMeshPath();
                foreach ((string name, Vector3 local, bool want) in points)
                {
                    Vector3 p = chapel.TransformPoint(local);
                    bool on = NavMesh.SamplePosition(p, out NavMeshHit hit, 0.6f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - p.y) < 0.6f;
                    string walk = "";
                    if (on && NavMesh.CalculatePath(from.position, hit.position, NavMesh.AllAreas, path))
                    {
                        float length = 0f;
                        for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                        walk = path.status == NavMeshPathStatus.PathComplete ? $" {length:0.0} m" : " (cut off)";
                        if (path.status != NavMeshPathStatus.PathComplete) on = false;
                    }

                    if (on != want) wrong++;
                    sb.Append($"{name}: {(on ? "reached" + walk : "off")}{(on != want ? " (WRONG)" : "")}; ");
                }
            }
            finally
            {
                inst.Remove();
            }

            return $"walking mesh, {wrong} wrong: {sb}";
        }

        private static void SnapDown(Transform t, float probe)
        {
            Vector3 from = t.position + Vector3.up * probe;
            if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, probe * 2f + 3f, ~0, QueryTriggerInteraction.Ignore))
                t.position = hit.point;
        }

        // ------------------------------------------------------------------ the figure

        /// <summary>
        /// A stone figure: networked (the server's NetworkTransform, its yaw only), a walking agent the server switches on
        /// for a live one, a capsule a diver can't walk through, and three poses of the chapel's figure (standing,
        /// kneeling, reaching) of which one shows at a time. A grinding loop plays while it moves.
        /// </summary>
        public static GameObject BuildFigurePrefab()
        {
            BuildUtil.EnsureFolder(PrefabBuilder.Folder + "/Ruins");
            var root = new GameObject("Congregation_Figure") { layer = GameLayers.Monster };
            root.AddComponent<NetworkObject>();
            var nt = root.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            nt.SyncRotAngleX = nt.SyncRotAngleZ = false;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.Interpolate = true;

            var agent = root.AddComponent<NavMeshAgent>();
            agent.agentTypeID = 0;
            agent.radius = 0.3f;
            agent.height = 1.75f;
            agent.baseOffset = 0f;
            agent.speed = 1.4f;
            agent.acceleration = 40f;
            agent.angularSpeed = 720f;
            agent.stoppingDistance = 0.45f;
            agent.autoBraking = false;
            agent.autoRepath = true;
            agent.updateRotation = false;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
            agent.enabled = false;

            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, 0.85f, 0f);
            capsule.radius = 0.3f;
            capsule.height = 1.7f;
            // A collider that moves rides a kinematic body (pass 1, R1-9: a static collider moved every frame on every peer).
            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.None;

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            GameObject stand = Pose(visual, "SM_Chapel_Figure", "Standing");
            GameObject kneel = Pose(visual, "SM_Chapel_FigureKneel", "Kneeling");
            GameObject reach = Pose(visual, "SM_Chapel_FigureReach", "Reaching");
            kneel.SetActive(false);
            reach.SetActive(false);

            AudioSource grind = LoopSource(root.transform, "GrindLoop", new Vector3(0f, 0.3f, 0f), 2f, 22f);
            grind.volume = 0.85f;
            AudioAssets.WireRuinLoops(root);

            var figure = root.AddComponent<CongregationFigure>();
            figure.Configure(visual, stand, kneel, reach, agent, nt, grind);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, FigurePath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>One pose: a copy of the chapel's figure model, without its colliders (the capsule is the figure's), lit by
        /// probes and casting shadows, with the chapel's LOD switches.</summary>
        private static GameObject Pose(Transform parent, string asset, string name)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ChapelArt + asset + ".fbx");
            GameObject go = model != null ? Object.Instantiate(model, parent, false) : new GameObject();
            go.name = name;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
                t.gameObject.layer = GameLayers.Default;
            }

            foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.shadowCastingMode = r.name.EndsWith("_LOD1") ? ShadowCastingMode.Off : ShadowCastingMode.On;
                r.receiveGI = ReceiveGI.LightProbes;
            }

            foreach (LODGroup lod in go.GetComponentsInChildren<LODGroup>(true))
            {
                LOD[] lods = lod.GetLODs();
                if (lods.Length < 2) continue;
                lods[0].screenRelativeTransitionHeight = 0.2f;
                lods[1].screenRelativeTransitionHeight = 0.02f;
                lod.SetLODs(lods);
                lod.fadeMode = LODFadeMode.None;
            }

            if (model == null) Debug.LogWarning("[AGENT] missing " + ChapelArt + asset + ".fbx");
            return go;
        }

        // ------------------------------------------------------------------ the flare

        /// <summary>
        /// A struck flare: the stick (its burning end the model's 'Tip'), a red point light hung just off that end, a thin
        /// stream of bubbles and the burning loop. Networked, placed once where it lands: it never moves after.
        /// </summary>
        public static GameObject BuildFlarePrefab()
        {
            BuildUtil.EnsureFolder(PrefabBuilder.ItemsFolder);
            var root = new GameObject("Flare");
            root.AddComponent<NetworkObject>();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Props/SM_Flare.fbx");
            GameObject body = model != null ? Object.Instantiate(model, root.transform, false) : new GameObject();
            body.name = "Body";
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;
            foreach (Collider c in body.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            Renderer tip = body.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "Tip");
            foreach (MeshRenderer r in body.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveGI = ReceiveGI.LightProbes;
            }

            // The light just off the burning end (the stick lies along +Z, 12 cm each way), a hand's width up.
            var glowGo = new GameObject("Glow");
            glowGo.transform.SetParent(body.transform, false);
            glowGo.transform.localPosition = new Vector3(0f, 0.06f, 0.14f);
            var glow = glowGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.16f, 0.06f);
            glow.range = 8f;
            glow.intensity = 0f;
            glow.shadows = LightShadows.None;
            glow.lightmapBakeType = LightmapBakeType.Realtime;
            glow.enabled = false;
            glowGo.AddComponent<UniversalAdditionalLightData>();

            ParticleSystem bubbles = Bubbles(body.transform, new Vector3(0f, 0.02f, 0.125f));
            AudioSource burn = LoopSource(root.transform, "BurnLoop", new Vector3(0f, 0.05f, 0.1f), 1.5f, 18f);
            burn.volume = 0f;
            AudioAssets.WireRuinLoops(root);

            var flare = root.AddComponent<Flare>();
            flare.Configure(body.transform, glow, tip, bubbles, burn);
            if (model == null) Debug.LogWarning("[AGENT] missing Assets/Art/Props/SM_Flare.fbx");
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, FlarePath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>The burning composition's bubbles: a thin stream rising off the lit end, in world space so it streams up
        /// whichever way the stick lies.</summary>
        private static ParticleSystem Bubbles(Transform parent, Vector3 local)
        {
            var go = new GameObject("Bubbles");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.18f, 0.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.032f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.8f, 0.55f), new Color(1f, 1f, 1f, 0.85f));
            main.gravityModifier = -0.04f;
            main.maxParticles = 120;
            var emission = ps.emission;
            emission.rateOverTime = 16f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 10f;
            shape.radius = 0.01f;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.08f;
            noise.frequency = 0.8f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.8f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = fade;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = LookBuilder.MarineSnow != null ? LookBuilder.MarineSnow : AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/FX/M_FX_MarineSnow.mat");
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        private static AudioSource LoopSource(Transform parent, string name, Vector3 local, float minDistance, float maxDistance)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            var src = go.AddComponent<AudioSource>();
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.dopplerLevel = 0f;
            return src;
        }

        // ------------------------------------------------------------------ the network list and the player

        /// <summary>Adds prefabs to the session's network prefab list, once each.</summary>
        public static void RegisterNetworkPrefabs(params GameObject[] prefabs)
        {
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabBuilder.PrefabListPath);
            if (list == null) return;
            foreach (GameObject p in prefabs)
            {
                if (p == null || list.PrefabList.Any(e => e.Prefab == p)) continue;
                list.Add(new NetworkPrefab { Prefab = p });
            }

            EditorUtility.SetDirty(list);
            BuildUtil.Log($"network prefabs: {list.PrefabList.Count}");
        }

        /// <summary>The flare pouch on the built player prefab, in place (a rebuild would rewrite the prefab for one component).</summary>
        public static string UpgradePlayer(Flare flarePrefab)
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(PrefabBuilder.PlayerPath);
            try
            {
                var pouch = contents.GetComponent<DiverFlares>();
                if (pouch == null) pouch = contents.AddComponent<DiverFlares>();
                pouch.Configure(flarePrefab);
                PrefabUtility.SaveAsPrefabAsset(contents, PrefabBuilder.PlayerPath);
                return "player: flare pouch on " + PrefabBuilder.PlayerPath;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }
    }
}
