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

        private static readonly int WaterLevelId = Shader.PropertyToID("_SubGameWaterLevel");

        [SerializeField] private Light sun;
        [SerializeField] private float sunBaseIntensity = 3f;
        [SerializeField] private Volume interiorVolume;
        [SerializeField] private Volume[] bandVolumes = new Volume[4];
        [SerializeField] private float volumeBlendSpeed = 1.5f;
        [SerializeField] private float fogResponse = 10f;
        [Tooltip("Fog density multiplier inside the sub (the small cabin barely shows it; portholes do).")]
        [SerializeField] private float subInteriorFogScale = 0.6f;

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
            bool underwater = !insideSub && p.y < level;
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

            float k = initialized ? 1f - Mathf.Exp(-fogResponse * dt) : 1f;
            fogColor = Color.Lerp(fogColor, targetFog, k);
            fogDensity = Mathf.Lerp(fogDensity, targetDensity, k);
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
