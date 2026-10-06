using System;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Player settings (playtest pass C): comfort, controls, audio, display and assist, persisted in PlayerPrefs and
    /// applied live. Systems read the static values (camera bob and shake, look sensitivity, the CRT shader globals,
    /// per-category volume) or listen to <see cref="Changed"/>.
    /// </summary>
    public static class GameSettings
    {
        // Comfort
        public static float HeadBob { get; private set; }          // 0..1
        public static float CameraShake { get; private set; }      // 0..1
        public static float FieldOfView { get; private set; }      // horizontal degrees at 16:9, 70..110
        public static bool CrtScanlines { get; private set; }
        public static bool CrtCurvature { get; private set; }
        public static bool ScreenFlicker { get; private set; }
        public static bool ChromaticAberration { get; private set; }
        public static float TextScale { get; private set; }        // 1..2

        // Controls
        public static float LookSensitivity { get; private set; }  // multiplier 0.25..2
        public static bool InvertY { get; private set; }
        public static float PadLookSpeed { get; private set; }     // multiplier 0.5..2

        // Audio (0..1 each; multiplied into the sources of that category)
        public static float MasterVolume { get; private set; }
        public static float EffectsVolume { get; private set; }
        public static float AmbienceVolume { get; private set; }
        public static float InterfaceVolume { get; private set; }

        // Assist
        public static bool AssistHud { get; private set; }
        public static bool AlarmCaptions { get; private set; }

        public static event Action Changed;

        private const string P = "subgame.";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Changed = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Load()
        {
            HeadBob = PlayerPrefs.GetFloat(P + "comfort.bob", 0.7f);
            CameraShake = PlayerPrefs.GetFloat(P + "comfort.shake", 0.5f);
            FieldOfView = PlayerPrefs.GetFloat(P + "comfort.fov", 90f);
            CrtScanlines = PlayerPrefs.GetInt(P + "comfort.scanlines", 1) == 1;
            CrtCurvature = PlayerPrefs.GetInt(P + "comfort.curvature", 1) == 1;
            ScreenFlicker = PlayerPrefs.GetInt(P + "comfort.flicker", 0) == 1;
            ChromaticAberration = PlayerPrefs.GetInt(P + "comfort.chroma", 0) == 1;
            TextScale = PlayerPrefs.GetFloat(P + "comfort.textscale", 1f);
            LookSensitivity = PlayerPrefs.GetFloat(P + "controls.look", 1f);
            InvertY = PlayerPrefs.GetInt(P + "controls.invert", 0) == 1;
            PadLookSpeed = PlayerPrefs.GetFloat(P + "controls.padlook", 1f);
            MasterVolume = PlayerPrefs.GetFloat(P + "audio.master", 1f);
            EffectsVolume = PlayerPrefs.GetFloat(P + "audio.effects", 1f);
            AmbienceVolume = PlayerPrefs.GetFloat(P + "audio.ambience", 1f);
            InterfaceVolume = PlayerPrefs.GetFloat(P + "audio.interface", 0.8f);
            AssistHud = PlayerPrefs.GetInt(P + "assist.hud", 0) == 1;
            AlarmCaptions = PlayerPrefs.GetInt(P + "assist.captions", 1) == 1;
            Apply();
        }

        public static void SetHeadBob(float v) { HeadBob = Mathf.Clamp01(v); Save(P + "comfort.bob", HeadBob); }
        public static void SetCameraShake(float v) { CameraShake = Mathf.Clamp01(v); Save(P + "comfort.shake", CameraShake); }
        public static void SetFieldOfView(float v) { FieldOfView = Mathf.Clamp(v, 70f, 110f); Save(P + "comfort.fov", FieldOfView); }
        public static void SetCrtScanlines(bool v) { CrtScanlines = v; Save(P + "comfort.scanlines", v); }
        public static void SetCrtCurvature(bool v) { CrtCurvature = v; Save(P + "comfort.curvature", v); }
        public static void SetScreenFlicker(bool v) { ScreenFlicker = v; Save(P + "comfort.flicker", v); }
        public static void SetChromaticAberration(bool v) { ChromaticAberration = v; Save(P + "comfort.chroma", v); }
        public static void SetTextScale(float v) { TextScale = Mathf.Clamp(v, 1f, 2f); Save(P + "comfort.textscale", TextScale); }
        public static void SetLookSensitivity(float v) { LookSensitivity = Mathf.Clamp(v, 0.25f, 2f); Save(P + "controls.look", LookSensitivity); }
        public static void SetInvertY(bool v) { InvertY = v; Save(P + "controls.invert", v); }
        public static void SetPadLookSpeed(float v) { PadLookSpeed = Mathf.Clamp(v, 0.5f, 2f); Save(P + "controls.padlook", PadLookSpeed); }
        public static void SetMasterVolume(float v) { MasterVolume = Mathf.Clamp01(v); Save(P + "audio.master", MasterVolume); }
        public static void SetEffectsVolume(float v) { EffectsVolume = Mathf.Clamp01(v); Save(P + "audio.effects", EffectsVolume); }
        public static void SetAmbienceVolume(float v) { AmbienceVolume = Mathf.Clamp01(v); Save(P + "audio.ambience", AmbienceVolume); }
        public static void SetInterfaceVolume(float v) { InterfaceVolume = Mathf.Clamp01(v); Save(P + "audio.interface", InterfaceVolume); }
        public static void SetAssistHud(bool v) { AssistHud = v; Save(P + "assist.hud", v); }
        public static void SetAlarmCaptions(bool v) { AlarmCaptions = v; Save(P + "assist.captions", v); }

        /// <summary>Vertical field of view (degrees) for a camera of this aspect, from the horizontal setting at 16:9.
        /// Wider screens keep the vertical angle, so they see more at the sides.</summary>
        public static float VerticalFov => 2f * Mathf.Atan(Mathf.Tan(FieldOfView * 0.5f * Mathf.Deg2Rad) * 9f / 16f) * Mathf.Rad2Deg;

        private static void Save(string key, float value)
        {
            PlayerPrefs.SetFloat(key, value);
            Apply();
        }

        private static void Save(string key, bool value)
        {
            PlayerPrefs.SetInt(key, value ? 1 : 0);
            Apply();
        }

        private static void Apply()
        {
            CameraRig.BobScale = HeadBob;
            CameraRig.ShakeScale = CameraShake;
            AudioListener.volume = MasterVolume;
            Shader.SetGlobalFloat(CrtScanlinesId, CrtScanlines ? 1f : 0f);
            Shader.SetGlobalFloat(CrtCurvatureId, CrtCurvature ? 1f : 0f);
            Shader.SetGlobalFloat(CrtFlickerId, ScreenFlicker ? 1f : 0f);
            Shader.SetGlobalFloat(CrtChromaId, ChromaticAberration ? 1f : 0f);
            Changed?.Invoke();
        }

        private static readonly int CrtScanlinesId = Shader.PropertyToID("_CrtScanlines");
        private static readonly int CrtCurvatureId = Shader.PropertyToID("_CrtCurvature");
        private static readonly int CrtFlickerId = Shader.PropertyToID("_CrtFlicker");
        private static readonly int CrtChromaId = Shader.PropertyToID("_CrtChroma");
    }
}
