using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SubGame
{
    /// <summary>Per-tier camera settings that live on the camera rather than the URP asset (AA mode, far plane).</summary>
    [RequireComponent(typeof(Camera))]
    public class CameraQuality : MonoBehaviour
    {
        private Camera cam;
        private UniversalAdditionalCameraData data;
        private int applied = -1;

        private void Awake()
        {
            cam = GetComponent<Camera>();
            data = GetComponent<UniversalAdditionalCameraData>();
        }

        private void LateUpdate()
        {
            int level = QualitySettings.GetQualityLevel();
            if (level == applied) return;
            applied = level;
            string tier = QualitySettings.names[level];
            bool low = tier == "Low";
            bool high = tier == "High";
            if (data != null)
            {
                data.antialiasing = high ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.FastApproximateAntialiasing;
                data.antialiasingQuality = high ? AntialiasingQuality.High : AntialiasingQuality.Medium;
                data.renderPostProcessing = true;
            }

            // Underwater fog hides the distance anyway; a shorter far plane culls more on weak GPUs.
            cam.farClipPlane = low ? 260f : high ? 600f : 420f;
        }
    }
}
