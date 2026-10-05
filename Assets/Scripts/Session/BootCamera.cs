using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Scene camera (and audio listener) used until the local diver spawns, or if networking fails to start.
    /// Hands over to the player's camera as soon as it exists.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class BootCamera : MonoBehaviour
    {
        private Camera cam;
        private AudioListener listener;

        private void Awake()
        {
            cam = GetComponent<Camera>();
            listener = GetComponent<AudioListener>();
        }

        private void LateUpdate()
        {
            bool active = DiverController.Local == null;
            if (cam.enabled != active) cam.enabled = active;
            if (listener != null && listener.enabled != active) listener.enabled = active;
        }
    }
}
