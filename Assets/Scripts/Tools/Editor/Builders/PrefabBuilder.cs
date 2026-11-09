using System.Collections.Generic;
using System.Linq;
using SubGame.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Builds the runtime prefabs from the generated art: the player diver, the Explorer submarine (a variant of the
    /// imported FBX, so re-exporting the model flows through), scrap pickups, the GameSession, the network prefab list
    /// and the UI panel settings.
    /// </summary>
    public static class PrefabBuilder
    {
        public const string Folder = "Assets/Prefabs";
        public const string PlayerPath = Folder + "/Player/Player_Diver.prefab";
        public const string SubPath = Folder + "/Submarine/Sub_Explorer.prefab";
        public const string SessionPath = Folder + "/Systems/GameSession.prefab";
        public const string ItemsFolder = Folder + "/Items";
        public const string PrefabListPath = "Assets/Settings/Network/SubGameNetworkPrefabs.asset";
        public const string PanelSettingsPath = "Assets/UI/SubGamePanelSettings.asset";
        public const string SubModelPath = "Assets/Art/Submarine/Explorer/SM_Sub_Explorer.fbx";
        public const string InputPath = "Assets/Settings/Input/SubGameControls.inputactions";
        public const string WristGaugePath = "Assets/Art/Props/SM_WristGauge.fbx";

        public static void BuildAll()
        {
            // The FX statics (beam/sonar materials, cone meshes) only exist after FxBuilder.Build() in this domain; run on
            // its own, this builder used to save null cone materials into the sub prefab (HeadlightCones then threw).
            if (FxBuilder.Beam == null || FxBuilder.HeadCone == null) FxBuilder.Build();
            Dictionary<string, GameObject> scrap = BuildScrap();
            DataAssetBuilder.LinkPrefabs(scrap);
            // Milestone 4: the flare and the Congregation's figure, and the player's flare pouch.
            GameObject flare = CongregationBuilder.BuildFlarePrefab();
            GameObject figure = CongregationBuilder.BuildFigurePrefab();
            GameObject player = BuildPlayer();
            CongregationBuilder.UpgradePlayer(flare.GetComponent<Flare>());
            GameObject sub = BuildSubmarine();
            GameObject session = BuildSession(sub, scrap.Count > 0 ? scrap[DataAssetBuilder.ScrapMeshes[0].id] : null);
            BuildPrefabList(player, sub, session, scrap.Values.Concat(new[] { flare, figure }));
            BuildPanelSettings();
            AssetDatabase.SaveAssets();
        }

        /// <summary>Rebuilds the sub prefab alone, from the re-exported model (milestone 3: the air gauge, its reserve lamp and
        /// the annunciators' new row). Same path, so the session prefab and the network list keep pointing at it; the player,
        /// the scrap and the session are left as they are (BuildAll rewrites them all).</summary>
        [MenuItem("SubGame/Build/Rebuild Sub Prefab")]
        public static string RebuildSubmarine()
        {
            if (FxBuilder.Beam == null || FxBuilder.HeadCone == null) FxBuilder.Build();
            GameObject sub = BuildSubmarine();
            AssetDatabase.SaveAssets();
            return "rebuilt " + AssetDatabase.GetAssetPath(sub);
        }

        /// <summary>Milestone 3 on the built player prefab, in place: the bottle and laboured breathing loops, and the wrist
        /// gauge. (A rebuild would rewrite the prefab and its network hashes for two components.)</summary>
        [MenuItem("SubGame/Build/Upgrade Player Air")]
        public static string UpgradePlayerAir()
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(PlayerPath);
            try
            {
                var breathing = contents.GetComponent<BreathingAudio>();
                if (breathing != null) AudioAssets.WireBreathing(breathing);
                var wrist = contents.GetComponent<DiverWristGauge>();
                if (wrist == null) wrist = contents.AddComponent<DiverWristGauge>();
                wrist.Configure(BuildUtil.Load<GameObject>(WristGaugePath));
                PrefabUtility.SaveAsPrefabAsset(contents, PlayerPath);
                return $"player: breathing loops {(breathing != null ? "wired" : "missing")}, wrist gauge on " + PlayerPath;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        /// <summary>Adds the navigation aids (SubNavigation) to the built sub prefab without a rebuild.</summary>
        [MenuItem("SubGame/Build/Upgrade Sub Navigation")]
        public static string UpgradeSubNavigation()
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(SubPath);
            try
            {
                if (contents.GetComponent<SubNavigation>() != null) return "SubNavigation already on " + SubPath;
                contents.AddComponent<SubNavigation>();
                PrefabUtility.SaveAsPrefabAsset(contents, SubPath);
                return "added SubNavigation to " + SubPath;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        // ------------------------------------------------------------------ player

        private static GameObject BuildPlayer()
        {
            BuildUtil.EnsureFolder(Folder + "/Player");
            var model = BuildUtil.Load<GameObject>(DiverImportSetup.ModelPath);
            var controller = BuildUtil.Load<RuntimeAnimatorController>(AnimatorBuilder.ControllerPath);
            var material = BuildUtil.Load<Material>(DiverImportSetup.MaterialPath);
            var glass = BuildUtil.Load<Material>(DiverImportSetup.GlassMaterialPath);
            var actions = BuildUtil.Load<InputActionAsset>(InputPath);

            var root = new GameObject("Player_Diver") { layer = GameLayers.Player };
            var no = root.AddComponent<NetworkObject>();
            no.AutoObjectParentSync = true;
            no.AllowOwnerToParent = true;
            no.SyncOwnerTransformWhenParented = false;
            no.DontDestroyWithOwner = false;

            var nt = root.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
            nt.SyncRotAngleX = false;
            nt.SyncRotAngleZ = false;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.SwitchTransformSpaceWhenParented = true;
            nt.Interpolate = true;

            var cc = root.AddComponent<CharacterController>();
            cc.height = 1.9f;
            cc.radius = 0.38f;
            cc.center = new Vector3(0f, 0.95f, 0f);
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.04f;
            cc.minMoveDistance = 0f;

            var input = root.AddComponent<DiverInput>();
            BuildUtil.Set(input, "actions", actions);
            input.enabled = false;
            // DiverController first: DiverInteractor [RequireComponent]s it and would otherwise auto-add a duplicate.
            var diver = root.AddComponent<DiverController>();
            root.AddComponent<PlayerInventory>();
            root.AddComponent<CarryVisual>();   // carried scrap in the hands (AN-007)
            var anim = root.AddComponent<DiverAnimator>();
            // Helmet breathing (playtest AU-004): DiverController enables it for the owner only.
            AudioAssets.WireBreathing(root.AddComponent<BreathingAudio>());
            // The bail-out bottle's wrist gauge (milestone 3), strapped to the left hand at runtime.
            root.AddComponent<DiverWristGauge>().Configure(BuildUtil.Load<GameObject>(WristGaugePath));
            var interactor = root.AddComponent<DiverInteractor>();
            interactor.enabled = false;
            Debug.Assert(root.GetComponents<DiverController>().Length == 1, "duplicate DiverController");

            var body = (GameObject)PrefabUtility.InstantiatePrefab(model);
            body.name = "Model";
            body.transform.SetParent(root.transform, false);
            BuildUtil.SetLayerRecursive(body, GameLayers.Player);
            var animator = body.GetComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            // HD diver (playtest pass D2/B2): LOD0-2 body meshes plus the first-person arms (owner only).
            var bodyRenderers = new List<Renderer>();
            SkinnedMeshRenderer arms = null;
            foreach (SkinnedMeshRenderer smr in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                int subs = smr.sharedMesh != null ? smr.sharedMesh.subMeshCount : 1;
                smr.sharedMaterials = subs > 1 ? new[] { material, glass } : new[] { material };
                smr.updateWhenOffscreen = false;
                smr.skinnedMotionVectors = false;
                if (smr.name.EndsWith("ArmsFP"))
                {
                    arms = smr;
                    smr.enabled = false;
                }
                else
                {
                    bodyRenderers.Add(smr);
                }
            }

            var ik = body.AddComponent<DiverIK>();
            // Belt lamp on a lanyard (animation review: secondary motion), swung by DiverBeltLamp.
            root.AddComponent<DiverBeltLamp>().Configure(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Props/SM_Diver_BeltLamp.fbx"));
            var lods = body.GetComponent<LODGroup>();
            if (lods != null)
            {
                LOD[] l = lods.GetLODs();
                float[] heights = { 0.45f, 0.18f, 0.03f };
                for (int i = 0; i < l.Length && i < heights.Length; i++) l[i].screenRelativeTransitionHeight = heights[i];
                lods.SetLODs(l);
            }

            var pivot = new GameObject("CameraPivot");
            pivot.transform.SetParent(root.transform, false);
            pivot.transform.localPosition = new Vector3(0f, 1.72f, 0.06f);

            var camGo = new GameObject("PlayerCamera") { tag = "MainCamera" };
            camGo.transform.SetParent(pivot.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 450f;
            cam.fieldOfView = 72f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.enabled = false;
            var urp = camGo.AddComponent<UniversalAdditionalCameraData>();
            urp.renderPostProcessing = true;
            urp.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            // Dark blue-green gradients band at 8 bits (StyleGuide 7): dither before quantisation.
            urp.dithering = true;
            urp.renderShadows = true;
            var listener = camGo.AddComponent<AudioListener>();
            listener.enabled = false;
            var rig = camGo.AddComponent<CameraRig>();
            rig.enabled = false;
            camGo.AddComponent<CameraQuality>();
            // The waterline is drawn by the underwater volume pass now (per pixel, with the meniscus): no overlay quad.

            var lampGo = new GameObject("HelmetLamp");
            lampGo.transform.SetParent(pivot.transform, false);
            lampGo.transform.localPosition = new Vector3(0.12f, 0.12f, 0.1f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.range = 14f;
            lamp.spotAngle = 62f;
            lamp.innerSpotAngle = 30f;
            lamp.color = new Color(1f, 0.9f, 0.75f);
            lamp.intensity = 40f;
            lamp.shadows = LightShadows.None;
            lamp.lightmapBakeType = LightmapBakeType.Realtime;
            var helmet = lampGo.AddComponent<HelmetLamp>();
            BuildUtil.Set(helmet, "diver", diver);

            BuildUtil.Set(diver, "cameraPivot", pivot.transform);
            BuildUtil.Set(diver, "playerCamera", cam);
            BuildUtil.Set(diver, "audioListener", listener);
            BuildUtil.Set(diver, "cameraRig", rig);
            BuildUtil.Set(diver, "diverAnimator", anim);
            BuildUtil.Set(diver, "interactor", interactor);
            BuildUtil.Set(anim, "animator", animator);
            BuildUtil.Set(anim, "controller", diver);
            BuildUtil.Set(anim, "ik", ik);
            BuildUtil.Set(anim, "armsRenderer", arms);
            BuildUtil.SetArray(anim, "bodyRenderers", bodyRenderers.Cast<Object>().ToArray());
            BuildUtil.Set(ik, "diverAnimator", anim);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPath);
            Object.DestroyImmediate(root);
            BuildUtil.Log("prefab: " + PlayerPath);
            return prefab;
        }

        // ------------------------------------------------------------------ scrap

        private static Dictionary<string, GameObject> BuildScrap()
        {
            BuildUtil.EnsureFolder(ItemsFolder);
            var result = new Dictionary<string, GameObject>();
            foreach ((string id, string mesh) in DataAssetBuilder.ScrapMeshes)
            {
                var model = BuildUtil.Load<GameObject>($"Assets/Art/Props/{mesh}.fbx");
                var item = BuildUtil.Load<ItemDefinition>($"{DataAssetBuilder.Root}/Items/{id}.asset");
                if (model == null || item == null) continue;

                var root = new GameObject(mesh.Replace("SM_Scrap_", "Scrap_")) { layer = GameLayers.Interactable };
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
                visual.transform.SetParent(root.transform, false);
                BuildUtil.SetLayerRecursive(visual, 0);
                Bounds b = RendererBounds(visual);
                var box = root.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.center = b.center;
                box.size = Vector3.Max(b.size + Vector3.one * 0.12f, Vector3.one * 0.3f);
                root.AddComponent<NetworkObject>();
                var pickup = root.AddComponent<ScrapPickup>();
                BuildUtil.Set(pickup, "item", item);
                foreach (Renderer r in visual.GetComponentsInChildren<Renderer>())
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.staticShadowCaster = false;
                }

                string path = $"{ItemsFolder}/{root.name}.prefab";
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                Object.DestroyImmediate(root);
                result[id] = prefab;
            }

            BuildUtil.Log($"prefabs: {result.Count} scrap pickups");
            return result;
        }

        private static Bounds RendererBounds(GameObject go)
        {
            Renderer[] rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(Vector3.up * 0.15f, Vector3.one * 0.3f);
            Bounds b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            b.center -= go.transform.position;
            return b;
        }

        // ------------------------------------------------------------------ submarine

        private static GameObject BuildSubmarine()
        {
            BuildUtil.EnsureFolder(Folder + "/Submarine");
            var model = BuildUtil.Load<GameObject>(SubModelPath);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            inst.name = "Sub_Explorer";
            Transform root = inst.transform;
            BuildUtil.SetLayerRecursive(inst, GameLayers.Submarine);

            // Physics body (kinematic until the clamps release; the motor configures mass and inertia).
            var body = inst.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var hullMat = BuildPhysicsMaterial();
            AddCapsule(inst, new Vector3(0f, 0f, -0.33f), 2.5f, 22.55f, hullMat);
            AddCapsule(inst, new Vector3(-2.35f, -1.55f, -0.75f), 0.6f, 11.7f, hullMat);
            AddCapsule(inst, new Vector3(2.35f, -1.55f, -0.75f), 0.6f, 11.7f, hullMat);
            var sail = inst.AddComponent<BoxCollider>();
            sail.center = new Vector3(0f, 3.4f, 3.35f);
            sail.size = new Vector3(1.5f, 2.5f, 3.7f);
            sail.sharedMaterial = hullMat;

            var no = inst.AddComponent<NetworkObject>();
            no.AutoObjectParentSync = true;
            var nt = inst.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.UseQuaternionSynchronization = true;
            nt.Interpolate = true;

            var motor = inst.AddComponent<SubmarineMotor>();
            var interior = inst.AddComponent<SubmarineInterior>();
            var vessel = inst.AddComponent<SubmarineVessel>();
            var culling = inst.AddComponent<InteriorCulling>();
            var lights = inst.AddComponent<SubLights>();
            var audio = inst.AddComponent<SubAudio>();
            var instruments = inst.AddComponent<SubInstruments>();
            inst.AddComponent<SubNavigation>();
            var surfaces = inst.AddComponent<SubControlSurfaces>();
            surfaces.Configure(BuildUtil.Require(root, "Propeller"), BuildUtil.Require(root, "BowPlanes"), BuildUtil.Require(root, "Rudder"));

            // Interior collision sources stay disabled on the hull (non-convex on a dynamic body); the proxy clones them.
            var collision = new List<Collider>();
            foreach (MeshCollider mc in inst.GetComponentsInChildren<MeshCollider>(true))
            {
                if (!mc.name.EndsWith("_COL")) continue;
                mc.enabled = false;
                collision.Add(mc);
            }

            // Doors
            Transform hatchT = BuildUtil.Require(root, "Hatch_Outer");
            BoxCollider hatchBox = BuildUtil.FitBox(hatchT.gameObject);
            var hatch = hatchT.gameObject.AddComponent<SubDoor>();
            ConfigureDoor(hatch, SubDoor.Motion.Rotate, Vector3.forward, -100f, 1.4f, "Open the hatch", "Close the hatch", true, false, SfxId.HatchOpen, SfxId.HatchClose);

            Transform airlockT = BuildUtil.Require(root, "Door_AirlockInner");
            BoxCollider airlockBox = BuildUtil.FitBox(airlockT.gameObject);
            var airlock = airlockT.gameObject.AddComponent<SubDoor>();
            // Slides 1.5 m: the 1.54 m leaf clears the opening and stops at bulkhead B2 (1.62 drove it 18 cm into it).
            ConfigureDoor(airlock, SubDoor.Motion.Slide, Vector3.forward, 1.5f, 1.1f, "Open the airlock door", "Close the airlock door", false, true, SfxId.DoorSlideOpen, SfxId.DoorSlideClose);
            // Milestone 2: the open leaf slides along the cabin side of the bulkhead, out of reach from inside the airlock,
            // where the lockout starts by shutting it. The doorway's airlock side works it from there.
            var handleGo = new GameObject("Handle_AirlockInner") { layer = GameLayers.Submarine };
            handleGo.transform.SetParent(root, false);
            handleGo.transform.localPosition = new Vector3(-0.72f, 0.4f, 0.3f);
            var handleBox = handleGo.AddComponent<BoxCollider>();
            handleBox.isTrigger = true;
            handleBox.size = new Vector3(0.1f, 1.9f, 1.3f);
            handleGo.AddComponent<SubDoorHandle>().Configure(airlock);

            Transform engineT = BuildUtil.Require(root, "Door_Engine");
            BoxCollider engineBox = BuildUtil.FitBox(engineT.gameObject);
            var engineDoor = engineT.gameObject.AddComponent<SubDoor>();
            ConfigureDoor(engineDoor, SubDoor.Motion.Rotate, Vector3.up, -95f, 1.2f, "Open the engine room", "Close the engine room", false, false, SfxId.DoorSlideOpen, SfxId.DoorSlideClose);

            // The airlock at sea (milestone 2): the flood valve (an interactable, mirrored into the proxy like the levers),
            // the two status lamps over the inner door, the water's surface, the status lamp's glow, and the flood and pump
            // loops. SubAirlock runs it; the two doors ask it before they open.
            Transform valveT = BuildUtil.Require(root, "Valve_Flood");
            BoxCollider valveBox = null;
            if (valveT != null)
            {
                valveBox = BuildUtil.FitBox(valveT.gameObject, 0.04f, 0.16f);
                valveT.gameObject.AddComponent<AirlockValve>();
            }

            var waterRoot = new GameObject("Water_Airlock");
            waterRoot.transform.SetParent(root, false);
            var waterQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(waterQuad.GetComponent<Collider>());
            waterQuad.name = "Surface";
            waterQuad.transform.SetParent(waterRoot.transform, false);
            waterQuad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);   // the quad faces up, on the XZ plane
            var waterRenderer = waterQuad.GetComponent<MeshRenderer>();
            waterRenderer.sharedMaterial = FxBuilder.Water;
            waterRenderer.shadowCastingMode = ShadowCastingMode.Off;
            waterRenderer.receiveShadows = false;
            Light airlockGlow = Point(root, "Light_AirlockStatus", 2.6f, 1.2f, new Color(1f, 0.5f, 0.09f));
            Transform airlockAnchor = BuildUtil.Require(root, "Light_Airlock");
            AudioSource floodLoop = Loop(airlockAnchor, "AirlockFloodLoop", 1.5f, 16f);
            AudioSource pumpLoop = Loop(airlockAnchor, "AirlockPumpLoop", 1.5f, 16f);
            var airlockSystem = inst.AddComponent<SubAirlock>();
            Transform lampIn = BuildUtil.FindDeep(root, "Lamp_AirlockIn"), lampOut = BuildUtil.FindDeep(root, "Lamp_AirlockOut");
            airlockSystem.Configure(airlock, hatch, valveT, waterRoot.transform, lampIn != null ? lampIn.GetComponent<Renderer>() : null,
                lampOut != null ? lampOut.GetComponent<Renderer>() : null, airlockGlow, floodLoop, pumpLoop);

            // Levers and switches
            AddLever(root, "Lever_Throttle", SubLever.Kind.Throttle, -28f, 28f, false);
            AddLever(root, "Lever_Ballast", SubLever.Kind.Ballast, -28f, 28f, false);
            BoxCollider clampsBox = AddLever(root, "Lever_Clamps", SubLever.Kind.Clamps, -35f, 25f, true);
            BoxCollider lightsBox = AddLever(root, "Switch_Lights", SubLever.Kind.Lights, -30f, 30f, true);
            BoxCollider hatchLeverBox = AddLever(root, "Lever_Hatch", SubLever.Kind.Hatch, -30f, 30f, true);

            // Seat and cargo hold
            Transform seatT = BuildUtil.Require(root, "Seat_Pilot");
            seatT.gameObject.layer = GameLayers.Submarine;
            var seatBox = seatT.gameObject.AddComponent<BoxCollider>();
            seatBox.isTrigger = true;
            seatBox.center = new Vector3(0f, 0.05f, -0.05f);
            seatBox.size = new Vector3(0.66f, 0.75f, 0.66f);
            var pilotSeat = seatT.gameObject.AddComponent<PilotSeat>();
            BuildUtil.Set(pilotSeat, "standAnchor", BuildUtil.Require(root, "Anchor_HelmStand"));

            Transform holdT = BuildUtil.Require(root, "Anchor_CargoHold");
            var holdBox = holdT.gameObject.AddComponent<BoxCollider>();
            holdBox.isTrigger = true;
            holdBox.center = new Vector3(0f, 0.12f, 0f);
            holdBox.size = new Vector3(1.3f, 0.4f, 1.3f);
            holdT.gameObject.AddComponent<CargoHold>();

            var interactables = new List<Collider> { hatchBox, airlockBox, handleBox, engineBox, clampsBox, lightsBox, hatchLeverBox, seatBox, holdBox };
            if (valveBox != null) interactables.Add(valveBox);
            interior.Configure(collision,
                new List<Collider> { hatchBox, airlockBox, engineBox },
                interactables,
                new List<EntryZone> { new EntryZone { door = hatch } },
                new Vector3(0.8f, -0.8f, 1.6f));
            BuildUtil.Set(vessel, "outerHatch", hatch);
            BuildUtil.Set(vessel, "interior", interior);

            // Lights
            Texture cookie = BuildUtil.Load<Texture>("Assets/Art/Textures/FX/T_FX_HeadlightCookie.png");
            Light headL = Spot(root, "Light_Head_L", 32f, 58f, 22f, new Color(1f, 0.93f, 0.8f), LightShadows.Soft, cookie);
            Light headR = Spot(root, "Light_Head_R", 32f, 58f, 22f, new Color(1f, 0.93f, 0.8f), LightShadows.Soft, cookie);
            Light search = Spot(root, "Light_Spot", 40f, 26f, 12f, new Color(1f, 0.96f, 0.88f), LightShadows.None, cookie);
            var warm = new Color(1f, 0.84f, 0.64f);
            var interiorLights = new List<Light>
            {
                Point(root, "Light_Cockpit", 5.5f, 8f, warm),
                Point(root, "Light_Crew_A", 5f, 8f, warm),
                Point(root, "Light_Crew_B", 5f, 8f, warm),
                Point(root, "Light_Mid", 5.5f, 9f, warm),
                Point(root, "Light_Airlock", 4f, 6f, new Color(0.85f, 0.9f, 1f)),
                Point(root, "Light_Cargo_A", 5.5f, 8f, warm),
                Point(root, "Light_Cargo_B", 5.5f, 8f, warm),
                // The dash CRT's glow on the console: amber phosphor since playtest pass C (it was the teal placeholder sonar).
                Point(root, "Light_Instruments", 1.8f, 1.5f, new Color(1f, 0.74f, 0.45f)),
            };
            Light flicker = Point(root, "Light_Engine", 5.5f, 9f, warm);
            flicker.shadows = LightShadows.Hard;
            BuildUtil.SetInt(flicker.GetComponent<UniversalAdditionalLightData>(), "m_AdditionalLightsShadowResolutionTier", UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow);
            flicker.shadowStrength = 0.8f;
            interiorLights.Add(flicker);
            var red = new Color(1f, 0.12f, 0.06f);
            Light emA = Point(root, "Light_Emergency_Mid", 5.5f, 9f, red);
            Light emB = Point(root, "Light_Emergency_Engine", 5.5f, 9f, red);
            emA.enabled = false;
            emB.enabled = false;
            var lensRenderers = new List<Renderer>();
            foreach (string n in new[] { "Exterior_LOD0", "Exterior_LOD1", "Exterior_LOD2", "Spotlight" })
            {
                Transform t = BuildUtil.FindDeep(root, n);
                if (t != null && t.GetComponent<Renderer>() != null) lensRenderers.Add(t.GetComponent<Renderer>());
            }

            lights.Configure(new[] { headL, headR }, search, lensRenderers.ToArray(),
                BuildUtil.Load<Material>("Assets/Art/Materials/M_Sub_HeadlightLens.mat"),
                BuildUtil.Load<Material>("Assets/Art/Materials/M_Sub_HeadlightLens_Off.mat"),
                interiorLights.ToArray(), new[] { emA, emB }, flicker);

            // Fake volumetric beams on the lamps (scattering in the water).
            var beams = new[]
            {
                FxBuilder.FxObject("Beam", headL.transform, FxBuilder.HeadCone, FxBuilder.Beam, new Vector3(0f, 0f, 0.2f), Quaternion.identity, Vector3.one),
                FxBuilder.FxObject("Beam", headR.transform, FxBuilder.HeadCone, FxBuilder.Beam, new Vector3(0f, 0f, 0.2f), Quaternion.identity, Vector3.one),
                FxBuilder.FxObject("Beam", search.transform, FxBuilder.SpotCone, FxBuilder.Beam, new Vector3(0f, 0f, 0.2f), Quaternion.identity, Vector3.one),
            };
            foreach (MeshRenderer b in beams) b.gameObject.layer = GameLayers.Submarine;
            inst.AddComponent<HeadlightCones>().Configure(new[] { headL, headR, search }, beams);
            // The dash CRT (playtest pass C): a 28 x 9 Company text screen that also draws the sonar scope. The CRT
            // material asset shows in the editor; at runtime CrtDisplay swaps in its own instance.
            Transform sonarScreen = BuildUtil.FindDeep(root, "Screen_Sonar");
            Material crtMaterial = AssetDatabase.LoadAssetAtPath<Material>(UiAssetBuilder.CrtMaterialPath);
            if (sonarScreen != null && sonarScreen.GetComponent<Renderer>() != null)
                sonarScreen.GetComponent<Renderer>().sharedMaterial = crtMaterial != null ? crtMaterial : FxBuilder.Sonar;

            // Storytelling: a torn page from the last crew's log, left on the chart table. "Int_" so it culls with the
            // interior.
            var logPage = BuildUtil.Load<GameObject>("Assets/Art/Props/SM_Notice_LogPage.fbx");
            if (logPage != null)
            {
                var page = (GameObject)PrefabUtility.InstantiatePrefab(logPage);
                page.name = "Int_LogPage";
                page.transform.SetParent(root, false);
                page.transform.localPosition = new Vector3(-1.33f, 0.071f, 5.75f);
                // Flat on the table, face up, top pointing outboard so it reads from the aisle; slightly askew.
                page.transform.localRotation = Quaternion.Euler(0f, 101f, 0f) * Quaternion.Euler(-90f, 0f, 0f);
                BuildUtil.SetLayerRecursive(page, GameLayers.Submarine);
                foreach (MeshRenderer r in page.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // Interior culling
            var interiorRenderers = new List<Renderer>();
            foreach (Transform child in root)
            {
                string n = child.name;
                if (n.StartsWith("Int_") || n.StartsWith("Door_") || n.StartsWith("Needle_") || n.StartsWith("Lever_") || n.StartsWith("Lamp_")
                    || n.StartsWith("Valve_") || n.StartsWith("Water_") || n == "Switch_Lights" || n == "Screen_Sonar")
                    interiorRenderers.AddRange(child.GetComponentsInChildren<Renderer>(true));
            }

            var cullLights = new List<Light>(interiorLights) { emA, emB, airlockGlow };
            culling.Configure(interior, interiorRenderers.ToArray(), cullLights.ToArray());

            // Instruments
            SetGauge(instruments, "depth", BuildUtil.FindDeep(root, "Needle_Depth"));
            SetGauge(instruments, "fuel", BuildUtil.FindDeep(root, "Needle_Fuel"));
            SetGauge(instruments, "hull", BuildUtil.FindDeep(root, "Needle_Hull"));
            SetGauge(instruments, "speed", BuildUtil.FindDeep(root, "Needle_Speed"));
            SetGauge(instruments, "air", BuildUtil.FindDeep(root, "Needle_Air"));   // milestone 3: the air banks
            Transform sonar = BuildUtil.FindDeep(root, "Screen_Sonar");
            if (sonar != null) BuildUtil.Set(instruments, "sonarScreen", sonar.GetComponent<Renderer>());

            // The dashboard as the HUD: dash CRT pages and scope, annunciator lamps (HelmDisplay).
            var helm = inst.AddComponent<HelmDisplay>();
            CrtDisplay dashCrt = null;
            if (sonar != null)
            {
                dashCrt = sonar.gameObject.AddComponent<CrtDisplay>();
                dashCrt.Configure(sonar.GetComponent<Renderer>(), new Vector2Int(1024, 800), 28, 9);
            }

            Renderer LampRenderer(string name)
            {
                Transform t = BuildUtil.FindDeep(root, name);
                if (t == null) Debug.LogWarning($"[AGENT] sub: {name} missing (re-export SM_Sub_Explorer)");
                return t != null ? t.GetComponent<Renderer>() : null;
            }

            helm.Configure(dashCrt, LampRenderer("Lamp_Clamped"), LampRenderer("Lamp_Clear"), LampRenderer("Lamp_Hull"), LampRenderer("Lamp_Fuel"),
                LampRenderer("Lamp_AirReserve"));

            // Audio loops
            Transform engineAnchor = BuildUtil.Require(root, "Anchor_EngineAudio");
            Transform propAnchor = BuildUtil.Require(root, "Anchor_PropAudio");
            BuildUtil.Set(audio, "engineLoop", Loop(engineAnchor, "EngineLoop", 3f, 30f));
            BuildUtil.Set(audio, "humLoop", Loop(BuildUtil.Require(root, "Light_Mid"), "HumLoop", 1.5f, 12f));
            BuildUtil.Set(audio, "propLoop", Loop(propAnchor, "PropLoop", 4f, 70f));
            BuildUtil.Set(audio, "flowLoop", Loop(root, "FlowLoop", 4f, 50f));
            BuildUtil.Set(audio, "dripAnchor", BuildUtil.Require(root, "Anchor_Drip"));
            AudioAssets.WireSubmarineLoops(inst);

            // Static flags off: everything here moves.
            foreach (Transform t in inst.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
            {
                bool inside = interiorRenderers.Contains(r);
                r.shadowCastingMode = inside ? ShadowCastingMode.Off : ShadowCastingMode.On;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
                r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(inst, SubPath);
            Object.DestroyImmediate(inst);
            BuildUtil.Log($"prefab: {SubPath} (collision {collision.Count}, interior renderers {interiorRenderers.Count}, lights {cullLights.Count + 3})");
            return prefab;
        }

        private static PhysicsMaterial BuildPhysicsMaterial()
        {
            const string path = "Assets/Settings/Physics/PM_SubHull.physicMaterial";
            var mat = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (mat == null)
            {
                BuildUtil.EnsureFolder("Assets/Settings/Physics");
                mat = new PhysicsMaterial("PM_SubHull");
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.dynamicFriction = 0.15f;
            mat.staticFriction = 0.2f;
            mat.bounciness = 0.05f;
            mat.frictionCombine = PhysicsMaterialCombine.Minimum;
            mat.bounceCombine = PhysicsMaterialCombine.Minimum;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void AddCapsule(GameObject go, Vector3 center, float radius, float height, PhysicsMaterial mat)
        {
            var c = go.AddComponent<CapsuleCollider>();
            c.direction = 2;
            c.center = center;
            c.radius = radius;
            c.height = height;
            c.sharedMaterial = mat;
        }

        private static void ConfigureDoor(SubDoor door, SubDoor.Motion motion, Vector3 axis, float amount, float duration, string openPrompt, string closePrompt,
            bool requiresDocked, bool startOpen, SfxId openSound, SfxId closeSound)
        {
            var so = new SerializedObject(door);
            so.FindProperty("motion").enumValueIndex = (int)motion;
            so.FindProperty("axis").vector3Value = axis;
            so.FindProperty("openAmount").floatValue = amount;
            so.FindProperty("duration").floatValue = duration;
            so.FindProperty("openPrompt").stringValue = openPrompt;
            so.FindProperty("closePrompt").stringValue = closePrompt;
            so.FindProperty("requiresDocked").boolValue = requiresDocked;
            so.FindProperty("startOpen").boolValue = startOpen;
            so.FindProperty("openSound").intValue = (int)openSound;
            so.FindProperty("closeSound").intValue = (int)closeSound;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static BoxCollider AddLever(Transform root, string name, SubLever.Kind kind, float min, float max, bool interactive)
        {
            Transform t = BuildUtil.Require(root, name);
            if (t == null) return null;
            var lever = t.gameObject.AddComponent<SubLever>();
            var so = new SerializedObject(lever);
            so.FindProperty("kind").enumValueIndex = (int)kind;
            so.FindProperty("minAngle").floatValue = min;
            so.FindProperty("maxAngle").floatValue = max;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (!interactive) return null;
            BoxCollider box = BuildUtil.FitBox(t.gameObject, 0.05f, 0.16f);
            box.isTrigger = true;
            return box;
        }

        private static Light Spot(Transform root, string anchor, float range, float angle, float inner, Color color, LightShadows shadows, Texture cookie)
        {
            Transform t = BuildUtil.Require(root, anchor);
            var l = t.gameObject.AddComponent<Light>();
            l.type = LightType.Spot;
            l.range = range;
            l.spotAngle = angle;
            l.innerSpotAngle = inner;
            l.color = color;
            l.intensity = 0f;
            l.enabled = false;
            l.shadows = shadows;
            l.shadowStrength = 0.9f;
            l.cookie = cookie;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            var data = t.gameObject.AddComponent<UniversalAdditionalLightData>();
            data.usePipelineSettings = true;
            return l;
        }

        private static Light Point(Transform root, string anchor, float range, float intensity, Color color)
        {
            Transform t = BuildUtil.Require(root, anchor);
            var l = t.gameObject.AddComponent<Light>();
            l.type = LightType.Point;
            l.range = range;
            l.intensity = intensity;
            l.color = color;
            l.shadows = LightShadows.None;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            t.gameObject.AddComponent<UniversalAdditionalLightData>();
            return l;
        }

        private static AudioSource Loop(Transform parent, string name, float minDistance, float maxDistance)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var src = go.AddComponent<AudioSource>();
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.minDistance = minDistance;
            src.maxDistance = maxDistance;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.dopplerLevel = 0f;
            src.volume = 0f;
            return src;
        }

        private static void SetGauge(SubInstruments instruments, string field, Transform needle)
        {
            if (needle == null) return;
            var so = new SerializedObject(instruments);
            so.FindProperty(field + ".needle").objectReferenceValue = needle;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------ session, prefab list, UI

        private static GameObject BuildSession(GameObject sub, GameObject genericScrap)
        {
            BuildUtil.EnsureFolder(Folder + "/Systems");
            var root = new GameObject("GameSession");
            var no = root.AddComponent<NetworkObject>();
            no.DontDestroyWithOwner = true;
            var session = root.AddComponent<GameSession>();
            BuildUtil.Set(session, "config", BuildUtil.Load<GameConfig>(DataAssetBuilder.ConfigPath));
            BuildUtil.Set(session, "submarinePrefab", sub);
            BuildUtil.Set(session, "genericScrapPrefab", genericScrap);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, SessionPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void BuildPrefabList(GameObject player, GameObject sub, GameObject session, IEnumerable<GameObject> scrap)
        {
            var list = BuildUtil.LoadOrCreate<NetworkPrefabsList>(PrefabListPath);
            var so = new SerializedObject(list);
            SerializedProperty entries = so.FindProperty("List");
            entries.ClearArray();
            so.ApplyModifiedPropertiesWithoutUndo();
            list.Add(new NetworkPrefab { Prefab = player });
            list.Add(new NetworkPrefab { Prefab = sub });
            list.Add(new NetworkPrefab { Prefab = session });
            foreach (GameObject s in scrap) list.Add(new NetworkPrefab { Prefab = s });
            EditorUtility.SetDirty(list);
            BuildUtil.Log($"network prefabs: {list.PrefabList.Count}");
        }

        private static void BuildPanelSettings()
        {
            var panel = BuildUtil.LoadOrCreate<PanelSettings>(PanelSettingsPath);
            panel.themeStyleSheet = BuildUtil.Load<ThemeStyleSheet>("Assets/UI/SubGameTheme.tss");
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 1f;   // scale with screen height (pass C, UI-003): text keeps its size relative to the view
            panel.sortingOrder = 10;
            EditorUtility.SetDirty(panel);
        }
    }
}
