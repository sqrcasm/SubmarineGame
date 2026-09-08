using System;
using System.IO;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SubmarineGame.Technical.Editor
{
    public static class TechnicalSceneBuilder
    {
        public const string ScenePath = "Assets/Submarine/Scenes/TechnicalDive.unity";
        const string Root = "Assets/Submarine/";
        static Material hull, dark, warm, blue, yellow, rock, light;

        [MenuItem("Submarine/Build or rebuild technical scene")]
        public static void BuildScene()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Exit Play Mode before building the scene.");
            if (SceneManager.GetActiveScene().isDirty) throw new InvalidOperationException("Save the open scene before rebuilding the technical scene.");
            Directory.CreateDirectory(Root + "Scenes"); Directory.CreateDirectory(Root + "Prefabs"); Directory.CreateDirectory(Root + "Materials");
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            hull = MaterialAsset("Paint - sea green", new Color(.16f, .29f, .29f), .45f);
            dark = MaterialAsset("Rubber and dark steel", new Color(.04f, .065f, .07f), .35f);
            warm = MaterialAsset("Cabin enamel", new Color(.48f, .45f, .34f), .2f);
            blue = MaterialAsset("Airlock blue", new Color(.07f, .45f, .55f), .5f);
            yellow = MaterialAsset("Recovery yellow", new Color(.95f, .62f, .13f), .3f);
            rock = MaterialAsset("Seabed stone", new Color(.14f, .23f, .24f), 0);
            light = MaterialAsset("Instrument phosphor", new Color(.25f, .95f, .75f), 0);
            light.EnableKeyword("_EMISSION"); light.SetColor("_EmissionColor", new Color(.18f, .8f, .6f) * 2); EditorUtility.SetDirty(light);

            var worldGo = new GameObject("Technical expedition / authority");
            worldGo.AddComponent<NetworkObject>().SynchronizeTransform = false;
            var world = worldGo.AddComponent<TechnicalWorld>();
            var ship = new GameObject("TERN - moving reference frame").transform;
            ship.position = world.InitialVesselPosition; world.Vessel = ship;
            Box("Deck", ship, new Vector3(0, .05f, -1.3f), new Vector3(5.2f, .2f, 12.8f), dark);
            Box("Cabin ceiling", ship, new Vector3(0, 3.25f, .25f), new Vector3(5.3f, .2f, 9.5f), hull);
            for (int side = -1; side <= 1; side += 2)
            {
                Box("Cabin side", ship, new Vector3(side * 2.6f, 1.6f, .1f), new Vector3(.2f, 3.2f, 9.3f), hull);
                Box("Airlock side", ship, new Vector3(side * 1.2f, 1.6f, -5.8f), new Vector3(.2f, 3.2f, 3.1f), blue);
                Box("Inner bulkhead", ship, new Vector3(side * 1.85f, 1.6f, -4.3f), new Vector3(1.4f, 3.2f, .2f), warm);
                for (int z = -3; z <= 3; z += 2)
                    Box("Hull rib", ship, new Vector3(side * 2.44f, 1.6f, z), new Vector3(.13f, 3, .16f), warm);
            }
            Box("Airlock roof", ship, new Vector3(0, 3.2f, -5.8f), new Vector3(2.6f, .2f, 3.2f), blue);
            world.InnerDoor = Box("Inner pressure hatch", ship, new Vector3(1.8f, 1.6f, -4.3f), new Vector3(1.9f, 3, .18f), yellow).transform;
            world.OuterDoor = Box("Outer pressure hatch", ship, new Vector3(0, 1.6f, -7.3f), new Vector3(2.2f, 3, .18f), blue).transform;
            // Clear forward observation port. Its collider is the closed pressure boundary.
            var port = new GameObject("Observation port / closed glass collider"); port.transform.SetParent(ship, false); port.transform.localPosition = new Vector3(0, 1.6f, 4.8f);
            port.AddComponent<BoxCollider>().size = new Vector3(5.2f, 3.2f, .12f);
            Box("Viewport lower frame", ship, new Vector3(0, .5f, 4.8f), new Vector3(5.2f, 1, .3f), hull);
            Box("Viewport top frame", ship, new Vector3(0, 3f, 4.8f), new Vector3(5.2f, .4f, .3f), hull);
            Box("Viewport mullion", ship, new Vector3(0, 1.85f, 4.8f), new Vector3(.12f, 2, .2f), warm);
            var helm = Station("Helm console", ship, new Vector3(0, 1.0f, 3.5f), new Vector3(1.5f, 1.1f, .6f), dark, StationKind.Helm, "Take helm");
            Box("Helm display", helm.transform, new Vector3(0, .3f, -.32f), new Vector3(1.2f, .35f, .03f), light, false);
            Label("TERN  /  01", ship, new Vector3(-.65f, 2.75f, 4.58f), .12f, Color.white);
            Station("Inner airlock panel", ship, new Vector3(-.82f, 1.2f, -3.95f), new Vector3(.45f, .65f, .25f), blue, StationKind.InnerAirlock, "Cycle out to ocean (3 seconds)");
            Label("AIRLOCK", ship, new Vector3(.5f, 2.8f, -4.12f), .09f, Color.white, 180);
            Station("Outer airlock panel", ship, new Vector3(-.8f, 1.2f, -7.55f), new Vector3(.5f, .7f, .25f), blue, StationKind.OuterAirlock, "Cycle into submarine (3 seconds)");
            Label("TERN  /  RETURN", ship, new Vector3(1, 2.5f, -7.45f), .11f, Color.cyan, 180);
            Station("Cargo rack", ship, new Vector3(1.75f, .72f, -1.6f), new Vector3(.6f, 1.1f, 1.5f), yellow, StationKind.CargoRack, "Store / retrieve survey case");
            world.CargoMount = new GameObject("Cargo storage socket").transform;
            world.CargoMount.SetParent(ship, false); world.CargoMount.localPosition = new Vector3(1.75f, 1.55f, -1.6f);
            Box("Maintenance cabinet", ship, new Vector3(-2.12f, 1.0f, 0), new Vector3(.55f, 1.7f, 1.3f), warm);
            Station("Keel dispatch terminal", ship, new Vector3(-2.15f, 1.2f, 1.8f), new Vector3(.4f, .65f, .75f), light, StationKind.Contract, "Keel dispatch / accept contract or deliver case");
            Label("KEEL DISPATCH", ship, new Vector3(-2.35f, 2.2f, 1.8f), .06f, Color.cyan, 270);
            for (int z = -3; z <= 3; z += 3)
            {
                Box("Ceiling lamp", ship, new Vector3(0, 3.08f, z), new Vector3(.65f, .07f, .35f), light, false);
                PointLight("Warm cabin pool", ship, new Vector3(0, 2.8f, z), new Color(1, .8f, .5f), 3.0f, 6);
            }
            PointLight("Airlock beacon", ship, new Vector3(0, 2, -8), Color.cyan, 4, 10);
            PointLight("Dive chamber", ship, new Vector3(0, 2.7f, -5.8f), new Color(.4f, .9f, 1), 2, 5);

            world.CargoVisual = Station("Survey case / shared salvage", null, world.InitialCargoPosition, new Vector3(.7f, .45f, .5f), yellow, StationKind.Salvage, "Pick up survey case").transform;
            world.CargoCollider = world.CargoVisual.GetComponent<Collider>();
            Box("Case band", world.CargoVisual, Vector3.zero, new Vector3(.2f, 1.02f, 1.02f), dark, false);

            var terrain = new GameObject("Low Lantern test basin").transform;
            Box("Seabed", terrain, new Vector3(0, -24, 0), new Vector3(240, 2, 240), rock);
            Box("Recovery plinth", terrain, new Vector3(0, -12, -14), new Vector3(3, 1.5f, 2.5f), dark);
            PointLight("Survey beacon", terrain, new Vector3(0, -10, -14), new Color(1, .7f, .2f), 5, 10);
            for (int i = 0; i < 14; i++)
            {
                float angle = i * 2.39996f;
                var stone = GameObject.CreatePrimitive(PrimitiveType.Sphere); stone.name = "Shelf stone " + i;
                stone.transform.SetParent(terrain); stone.transform.position = new Vector3(Mathf.Sin(angle) * (28 + i * 2), -22, Mathf.Cos(angle) * (28 + i * 2));
                stone.transform.localScale = new Vector3(5 + i % 3, 5 + i % 4, 8); stone.GetComponent<Renderer>().sharedMaterial = rock;
            }
            Box("Keel outpost pier", terrain, new Vector3(18, -12, 0), new Vector3(12, 1.5f, 20), dark);
            Box("Outpost service block", terrain, new Vector3(21, -7, 3), new Vector3(7, 9, 10), warm);
            Label("KEEL  /  TEST BASIN", terrain, new Vector3(17.7f, -6, -2.1f), .18f, Color.white);
            PointLight("Outpost lamp", terrain, new Vector3(15, -6, -2), new Color(1, .7f, .3f), 8, 22);
            Box("Wreck silhouette", terrain, new Vector3(-12, -21, 43), new Vector3(11, 4, 17), dark);
            Box("Wreck chimney", terrain, new Vector3(-12, -17, 45), new Vector3(2, 6, 3), hull);
            PointLight("Wreck recovery beacon", terrain, world.MissionCargoPosition + Vector3.up, new Color(1, .7f, .2f), 6, 12);
            Label("LANTERN / SURVEY 03", terrain, new Vector3(-14, -18.7f, 34.4f), .12f, Color.yellow, 180);
            for (int i = 0; i < 4; i++)
            { var buoy = Box("Route marker", terrain, new Vector3(7, -14, 12 + i * 9), new Vector3(.4f, 6, .4f), yellow); Box("Route light", buoy.transform, new Vector3(0, .52f, 0), new Vector3(2, .07f, 2), light, false); }

            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogColor = new Color(.025f, .13f, .18f); RenderSettings.fogDensity = .023f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.22f, .34f, .38f); RenderSettings.skybox = null;
            var sun = new GameObject("Filtered daylight").AddComponent<Light>(); sun.type = LightType.Directional; sun.color = new Color(.42f, .7f, .8f); sun.intensity = 1.1f; sun.transform.rotation = Quaternion.Euler(55, -30, 0); sun.shadows = LightShadows.Soft;
            var preview = new GameObject("Menu camera").AddComponent<Camera>(); preview.transform.position = new Vector3(-14, -4, -22); preview.transform.LookAt(ship.position); preview.backgroundColor = RenderSettings.fogColor; preview.clearFlags = CameraClearFlags.SolidColor; preview.gameObject.AddComponent<AudioListener>();
            var player = BuildPlayer();
            var managerGo = new GameObject("LAN transport / no cloud dependency");
            var transport = managerGo.AddComponent<UnityTransport>(); var manager = managerGo.AddComponent<NetworkManager>();
            manager.NetworkConfig.NetworkTransport = transport; manager.NetworkConfig.PlayerPrefab = player.gameObject;
            manager.NetworkConfig.ConnectionApproval = true; manager.NetworkConfig.ProtocolVersion = 1; manager.NetworkConfig.TickRate = 30;
            manager.NetworkConfig.EnableSceneManagement = true;
            var prefabs = ScriptableObject.CreateInstance<NetworkPrefabsList>(); prefabs.name = "TechnicalNetworkPrefabs"; prefabs.Add(new NetworkPrefab { Prefab = player.gameObject });
            string prefabListPath = Root + "Prefabs/TechnicalNetworkPrefabs.asset";
            var existingList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(prefabListPath);
            if (existingList != null) { EditorUtility.CopySerialized(prefabs, existingList); UnityEngine.Object.DestroyImmediate(prefabs); prefabs = existingList; }
            else AssetDatabase.CreateAsset(prefabs, prefabListPath);
            manager.NetworkConfig.Prefabs.NetworkPrefabsLists.Clear(); manager.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(prefabs);
            var session = new GameObject("Session menu and HUD").AddComponent<TechnicalSession>(); session.Manager = manager; session.PlayerPrefab = player; session.PreviewCamera = preview;
            session.gameObject.AddComponent<TechnicalProofDriver>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            // Preserve existing build scenes while making this scene the launchable milestone.
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }.Concat(EditorBuildSettings.scenes.Where(s => s.path != ScenePath)).ToArray();
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = worldGo;
            Debug.Log("Technical scene configured and saved: " + ScenePath);
        }

        static CrewMember BuildPlayer()
        {
            var root = new GameObject("Technical crew"); var net = root.AddComponent<NetworkObject>(); net.SynchronizeTransform = false; net.AutoObjectParentSync = false;
            var member = root.AddComponent<CrewMember>();
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule); body.name = "Diver placeholder"; body.transform.SetParent(root.transform, false); body.transform.localPosition = Vector3.up * .9f; body.transform.localScale = new Vector3(.6f, .9f, .6f); UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());
            member.Body = body.GetComponent<Renderer>(); member.Body.sharedMaterial = yellow;
            var cameraGo = new GameObject("First person view"); cameraGo.transform.SetParent(root.transform, false); cameraGo.transform.localPosition = Vector3.up * SimulationRules.EyeHeight;
            member.ViewCamera = cameraGo.AddComponent<Camera>(); member.ViewCamera.nearClipPlane = .05f; member.ViewCamera.farClipPlane = 200; member.ViewCamera.fieldOfView = 78; member.ViewCamera.clearFlags = CameraClearFlags.SolidColor; member.ViewCamera.backgroundColor = new Color(.025f, .13f, .18f);
            member.Listener = cameraGo.AddComponent<AudioListener>();
            var lamp = cameraGo.AddComponent<Light>(); lamp.type = LightType.Spot; lamp.color = new Color(.68f, .9f, 1); lamp.intensity = 10; lamp.range = 20; lamp.spotAngle = 65; lamp.shadows = LightShadows.None;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "Prefabs/TechnicalCrew.prefab"); UnityEngine.Object.DestroyImmediate(root); return prefab.GetComponent<CrewMember>();
        }
        static Material MaterialAsset(string name, Color color, float metallic)
        {
            string path = Root + "Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(material, path); }
            material.SetColor("_BaseColor", color); material.SetFloat("_Metallic", metallic); material.SetFloat("_Smoothness", .32f); EditorUtility.SetDirty(material); return material;
        }
        static GameObject Box(string name, Transform parent, Vector3 local, Vector3 size, Material material, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, false); go.transform.localPosition = local; go.transform.localScale = size; go.GetComponent<Renderer>().sharedMaterial = material;
            if (!collider) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>()); return go;
        }
        static GameObject Station(string name, Transform parent, Vector3 position, Vector3 size, Material material, StationKind kind, string prompt)
        { var go = Box(name, parent, position, size, material); var station = go.AddComponent<InteractionStation>(); station.Kind = kind; station.Prompt = prompt; return go; }
        static void PointLight(string name, Transform parent, Vector3 position, Color color, float intensity, float range)
        { var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = position; var l = go.AddComponent<Light>(); l.type = LightType.Point; l.color = color; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None; }
        static void Label(string words, Transform parent, Vector3 position, float size, Color color, float yaw = 0)
        { var go = new GameObject(words); go.transform.SetParent(parent, false); go.transform.localPosition = position; go.transform.localRotation = Quaternion.Euler(0, yaw, 0); var t = go.AddComponent<TextMesh>(); t.text = words; t.characterSize = size; t.fontSize = 48; t.color = color; }

        [MenuItem("Submarine/Build Windows technical player")]
        public static void BuildWindows()
        {
            Directory.CreateDirectory("Builds/TechnicalDive"); Directory.CreateDirectory("Logs/TechnicalDive");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { ScenePath }, locationPathName = "Builds/TechnicalDive/TechnicalDive.exe", target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development });
            File.WriteAllText("Logs/TechnicalDive/build-result.txt", report.summary.result + "\nErrors=" + report.summary.totalErrors + "\nWarnings=" + report.summary.totalWarnings + "\nTime=" + report.summary.totalTime);
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("Technical player build failed: " + report.summary.result);
        }
    }
}
