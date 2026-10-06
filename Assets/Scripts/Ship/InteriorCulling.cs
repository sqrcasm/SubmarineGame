using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Turns the submarine's interior (renderers and bulbs) off when the local camera is outside and far enough that
    /// portholes and the dome can't show it. Aboard, everything is on. Cheap distance test, state changes only.
    /// </summary>
    public class InteriorCulling : MonoBehaviour
    {
        [SerializeField] private SubmarineInterior interior;
        [SerializeField] private Renderer[] interiorRenderers = new Renderer[0];
        [SerializeField] private Light[] interiorLights = new Light[0];
        [SerializeField] private float renderDistance = 40f;
        [SerializeField] private float lightDistance = 28f;

        private bool renderersOn = true;
        private bool lightsOn = true;
        private bool initialized;

        public bool InteriorVisible => renderersOn;

        public void Configure(SubmarineInterior newInterior, Renderer[] renderers, Light[] lights)
        {
            interior = newInterior;
            interiorRenderers = renderers;
            interiorLights = lights;
        }

        private void LateUpdate()
        {
            DiverController local = DiverController.Local;
            bool aboard = local != null && interior != null && local.CurrentInterior == interior;
            bool showRenderers = true;
            bool showLights = true;
            if (!aboard && local != null)
            {
                float d = Vector3.Distance(local.CameraTransform.position, transform.position);
                showRenderers = d < renderDistance;
                showLights = d < lightDistance;
            }

            if (!initialized || showRenderers != renderersOn)
            {
                renderersOn = showRenderers;
                for (int i = 0; i < interiorRenderers.Length; i++)
                {
                    if (interiorRenderers[i] != null) interiorRenderers[i].forceRenderingOff = !showRenderers;
                }
            }

            if (!initialized || showLights != lightsOn)
            {
                lightsOn = showLights;
                for (int i = 0; i < interiorLights.Length; i++)
                {
                    // Toggle the light, not its GameObject: audio sources live under some light anchors (CR-15).
                    if (interiorLights[i] != null) interiorLights[i].enabled = showLights;
                }
            }

            initialized = true;
        }
    }
}
