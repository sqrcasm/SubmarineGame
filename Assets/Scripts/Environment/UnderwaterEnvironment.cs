using System.Collections.Generic;
using SubGame.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace SubGame
{
    /// <summary>
    /// Drives the look of the water from the camera's situation: global Volume weights for the four depth bands
    /// (surface / shallow / deep / abyss) plus an interior volume, exponential-squared fog color and density, flat
    /// ambient, and the sun's strength (off inside the station or the sub). Publishes the state for other effects
    /// (marine snow, god rays, waterline overlay, audio).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class UnderwaterEnvironment : MonoBehaviour, IEnvironmentProbe
    {
        public static bool CameraUnderwater { get; private set; }
        /// <summary>The camera the look was evaluated for this frame (the player's, or a capture/override camera).</summary>
        public static Camera ViewCamera { get; private set; }
        public static float CameraDepth { get; private set; }
        public static float InteriorWeight { get; private set; }
        public static float WaterLevelAtCamera { get; private set; }
        /// <summary>Green-channel extinction of the water at the camera (1/m): how much the water scatters and absorbs.</summary>
        public static float GreenExtinction { get; private set; } = 0.065f;

        private static readonly int WaterLevelId = Shader.PropertyToID("_SubGameWaterLevel");
        private static readonly int SigmaId = Shader.PropertyToID("_UW_SigmaT");
        private static readonly int InscatterId = Shader.PropertyToID("_UW_Inscatter");
        private static readonly int ParamsId = Shader.PropertyToID("_UW_Params");
        private static readonly int SkyId = Shader.PropertyToID("_UW_Sky");
        private static readonly int SkyAboveId = Shader.PropertyToID("_UW_SkyAbove");
        private static readonly int AirBoxId = Shader.PropertyToID("_UW_AirBox");
        private static readonly int AirBoxCountId = Shader.PropertyToID("_UW_AirBoxCount");
        private static readonly int WaterBoxId = Shader.PropertyToID("_UW_WaterBox");
        private static readonly int WaterBoxOnId = Shader.PropertyToID("_UW_WaterBoxOn");

        [SerializeField] private Light sun;
        [SerializeField] private float sunBaseIntensity = 3f;
        [SerializeField] private Volume interiorVolume;
        [SerializeField] private Volume[] bandVolumes = new Volume[4];
        [SerializeField] private float volumeBlendSpeed = 1.5f;
        [SerializeField] private float fogResponse = 10f;
        [Tooltip("Fog density multiplier inside the sub (the small cabin barely shows it; portholes do).")]
        [SerializeField] private float subInteriorFogScale = 0.6f;

        // Underwater volume pass tuning (WaterTechDecision.md). Code constants, not scene data, so the generated scene
        // always matches the docs.
        // Path multiplier: the lamps' light travels out and back, so lit objects lose colour faster than the view ray alone.
        private const float PathScale = 1.0f;
        private const float MeniscusWidth = 0.0035f;
        // In-scatter of the moon pool seen from the hangar (lit from above by the hangar lamps), linear.
        private static readonly Color PoolInscatter = new Color(0.004f, 0.016f, 0.018f);
        // Light just under the sea surface, seen through Snell's window (HDR, linear), and the sky in the sea from above.
        private static readonly Color SurfaceLight = new Color(1.1f, 1.7f, 1.9f);
        private static readonly Color SkyAbove = new Color(0.35f, 0.42f, 0.46f);
        // Green-channel extinction (1/m) by depth below the sea surface: 1 % of light is left after 4.6/sigma metres.
        private static readonly AnimationCurve GreenExtinctionByDepth = new AnimationCurve(
            new Keyframe(0f, 0.05f), new Keyframe(40f, 0.065f), new Keyframe(100f, 0.09f), new Keyframe(200f, 0.12f));

        private readonly Matrix4x4[] airBoxes = new Matrix4x4[4];

        private readonly float[] targetWeights = new float[4];
        private readonly float[] weights = new float[4];
        private float interior;
        private Color fogColor;
        private float fogDensity;
        private Color ambient;
        private Color appliedAmbient = new Color(-1f, -1f, -1f);
        private bool initialized;
        private Camera viewOverride;

        public void SetViewOverride(Camera camera)
        {
            viewOverride = camera;
            initialized = false;   // snap instead of easing
        }

        public void Configure(Light newSun, Volume newInterior, Volume[] bands)
        {
            sun = newSun;
            interiorVolume = newInterior;
            bandVolumes = bands;
        }

        private void OnEnable()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.ambientMode = AmbientMode.Flat;
        }

        private void LateUpdate()
        {
            WaterWorld water = WaterWorld.Instance;
            WaterEnvironmentProfile profile = water != null ? water.Profile : null;
            Camera cam = viewOverride != null ? viewOverride : DiverController.Local != null ? DiverController.Local.PlayerCamera : Camera.main;
            if (water == null || profile == null || cam == null) return;

            float dt = Time.deltaTime;
            Vector3 p = cam.transform.position;
            DiverController local = DiverController.Local;
            bool insideSub = viewOverride == null ? local != null && local.CurrentInterior != null : InsideAnySub(p);
            bool inPocket = water.TryGetPocket(p, out AirPocketVolume pocket);
            float level = water.WaterLevelAt(p);
            // Aboard, the flooded airlock is the sea come in (milestone 2): with the lens under its water the camera is
            // under water, its surface is the waterline, and the cabin's warm look gives way to the water's.
            float lockSurface = 0f;
            bool inLock = insideSub && InAirlockWater(local, p, out lockSurface);
            if (inLock) level = lockSurface;
            bool flooded = inLock && p.y < lockSurface;
            bool underwater = flooded || (!insideSub && p.y < level);
            if (flooded) insideSub = false;
            bool hall = inPocket && !underwater && pocket.IsInterior;
            float depth = Mathf.Max(0f, water.DepthAt(p));

            CameraUnderwater = underwater;
            ViewCamera = cam;
            CameraDepth = depth;
            WaterLevelAtCamera = level;
            Shader.SetGlobalFloat(WaterLevelId, level);

            // Volume weights: interior look in the hall and aboard; depth bands outside.
            float interiorTarget = hall || insideSub ? 1f : 0f;
            interior = initialized ? Mathf.MoveTowards(interior, interiorTarget, dt * volumeBlendSpeed * 2f) : interiorTarget;
            InteriorWeight = interior;
            profile.EvaluateBandWeights(depth, targetWeights);
            float cumulative = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = initialized ? Mathf.MoveTowards(weights[i], targetWeights[i], dt * volumeBlendSpeed) : targetWeights[i];
                // Volumes blend sequentially by priority (lerp(previous, volume, weight)), so convert the normalized
                // band weights into sequential lerp factors: w'_i = w_i / sum(w_0..w_i).
                cumulative += weights[i];
                float sequential = cumulative > 0.0001f ? weights[i] / cumulative : 0f;
                if (i < bandVolumes.Length && bandVolumes[i] != null) bandVolumes[i].weight = sequential;
            }

            // The interior volume has the highest priority, so its weight is a straight crossfade over the water look.
            if (interiorVolume != null) interiorVolume.weight = interior;

            // Fog and ambient.
            Color waterFog = profile.EvaluateFogColor(depth);
            float waterDensity = profile.fogDensityByDepth.Evaluate(depth);
            Color targetFog;
            float targetDensity;
            Color targetAmbient;
            if (hall)
            {
                targetFog = profile.airFogColor;
                targetDensity = profile.airFogDensity;
                targetAmbient = profile.airAmbient;
            }
            else if (insideSub)
            {
                targetFog = waterFog;
                targetDensity = waterDensity * subInteriorFogScale;
                targetAmbient = Color.Lerp(profile.EvaluateAmbient(depth), profile.airAmbient, 0.5f);
            }
            else
            {
                targetFog = waterFog;
                targetDensity = waterDensity;
                targetAmbient = profile.EvaluateAmbient(depth);
            }

            // The water itself is the volume pass now (per-channel absorption along the part of each ray that runs
            // through water); the in-shader fog only keeps the hangar's air haze.
            if (!hall) targetDensity = 0f;

            float k = initialized ? 1f - Mathf.Exp(-fogResponse * dt) : 1f;
            fogColor = Color.Lerp(fogColor, targetFog, k);
            fogDensity = Mathf.Lerp(fogDensity, targetDensity, k);
            // Gradient colours are gamma (like RenderSettings.fogColor, which Unity linearises); the pass wants linear.
            UpdateVolumePass(water, p, level, hall ? PoolInscatter : waterFog.linear, depth);
            ambient = Color.Lerp(ambient, targetAmbient, k);
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = fogDensity;
            // Distant geometry must fade into the background, so the clear color follows the fog (black indoors).
            if (cam.clearFlags != CameraClearFlags.SolidColor) cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = hall ? Color.black : fogColor;
            if (ColorDistance(ambient, appliedAmbient) > 0.002f)
            {
                appliedAmbient = ambient;
                RenderSettings.ambientLight = ambient;
                var sh = new SphericalHarmonicsL2();
                sh.AddAmbientLight(ambient);
                RenderSettings.ambientProbe = sh;
            }

            // Sun: only meaningful in open water; enclosed spaces are lit by their own lamps.
            if (sun != null)
            {
                float target = hall || insideSub ? 0f : sunBaseIntensity * profile.sunIntensityByDepth.Evaluate(depth);
                sun.intensity = Mathf.MoveTowards(sun.intensity, target, dt * 3f);
                bool on = sun.intensity > 0.001f;
                if (sun.enabled != on) sun.enabled = on;
            }

            initialized = true;
        }

        /// <summary>
        /// Globals for SubGame/UnderwaterVolume. Extinction by depth (Jerlov type II water getting murkier with depth): red
        /// loses 0.22 /m more than green, blue 0.02 /m less (pure-water absorption, Pope and Fry, plus coastal matter that
        /// greens the water; GraphicsResearch.md 3.2). Air boxes: every pocket above its water level and every sub cabin.
        /// </summary>
        private void UpdateVolumePass(WaterWorld water, Vector3 cameraPosition, float levelAtCamera, Color inscatter, float depth)
        {
            float green = GreenExtinctionByDepth.Evaluate(depth);
            GreenExtinction = green;
            // Blue keeps 0.03 /m of the pure-water advantage for the greener coastal teal the band colours are painted in.
            Shader.SetGlobalVector(SigmaId, new Vector4(green + 0.223f, green, Mathf.Max(0.03f, green - 0.018f), PathScale));
            Shader.SetGlobalVector(InscatterId, new Vector4(inscatter.r, inscatter.g, inscatter.b, 1f));
            Shader.SetGlobalVector(ParamsId, new Vector4(water.OceanSurfaceY, 600f, levelAtCamera, MeniscusWidth));
            Shader.SetGlobalVector(SkyId, new Vector4(SurfaceLight.r, SurfaceLight.g, SurfaceLight.b, 0.035f));
            Shader.SetGlobalVector(SkyAboveId, new Vector4(SkyAbove.r, SkyAbove.g, SkyAbove.b, 0f));

            int n = 0;
            IReadOnlyList<AirPocketVolume> pockets = water.Pockets;
            for (int i = 0; i < pockets.Count && n < airBoxes.Length; i++)
            {
                if (pockets[i] == null) continue;
                Bounds b = pockets[i].AirBounds;
                airBoxes[n++] = Matrix4x4.TRS(b.center, Quaternion.identity, Vector3.Max(b.size, Vector3.one * 0.001f)).inverse;
            }

            var subs = SubmarineInterior.All;
            for (int i = 0; i < subs.Count && n < airBoxes.Length; i++)
            {
                if (subs[i] == null) continue;
                Matrix4x4 m = subs[i].transform.localToWorldMatrix * Matrix4x4.TRS(subs[i].BoundsCenter, Quaternion.identity, subs[i].BoundsSize);
                airBoxes[n++] = m.inverse;
            }

            for (int i = n; i < airBoxes.Length; i++) airBoxes[i] = Matrix4x4.zero;
            Shader.SetGlobalMatrixArray(AirBoxId, airBoxes);
            Shader.SetGlobalFloat(AirBoxCountId, n);

            // The flooded airlock (milestone 2): its water lies inside the cabin's air box, so the pass counts it again.
            Matrix4x4 waterBox = Matrix4x4.zero;
            bool hasWater = false;
            for (int i = 0; i < subs.Count && !hasWater; i++)
            {
                SubAirlock airlock = subs[i] != null ? subs[i].Airlock : null;
                if (airlock != null) hasWater = airlock.WaterBox(subs[i].BoundsCenter - subs[i].BoundsSize * 0.5f, out waterBox);
            }

            Shader.SetGlobalMatrix(WaterBoxId, waterBox);
            Shader.SetGlobalFloat(WaterBoxOnId, hasWater ? 1f : 0f);
        }

        /// <summary>The camera aboard is in the airlock while it holds water (above the surface or under it).</summary>
        private static bool InAirlockWater(DiverController local, Vector3 camera, out float surfaceY)
        {
            surfaceY = 0f;
            SubAirlock airlock = local != null && local.CurrentInterior != null ? local.CurrentInterior.Airlock : null;
            return airlock != null && airlock.InRoomWorld(camera, out surfaceY);
        }

        private static bool InsideAnySub(Vector3 world)
        {
            var subs = SubmarineInterior.All;
            for (int i = 0; i < subs.Count; i++)
            {
                if (subs[i].ContainsLocal(subs[i].WorldToLocal(world), 0.2f)) return true;
            }

            return false;
        }

        private static float ColorDistance(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
    }
}
