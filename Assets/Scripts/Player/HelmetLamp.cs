using UnityEngine;

namespace SubGame
{
    /// <summary>The diver's helmet lamp: comes on (with a short warm-up) whenever the diver is in the water.</summary>
    [RequireComponent(typeof(Light))]
    public class HelmetLamp : MonoBehaviour
    {
        [SerializeField] private DiverController diver;
        [SerializeField] private float intensity = 40f;
        [SerializeField] private float warmUp = 0.6f;

        private Light lamp;
        private float level;

        private void Awake()
        {
            lamp = GetComponent<Light>();
            if (diver == null) diver = GetComponentInParent<DiverController>();
            lamp.enabled = false;
        }

        private void Update()
        {
            bool on = diver != null && diver.IsSwimming && !diver.IsDead;
            level = Mathf.MoveTowards(level, on ? 1f : 0f, Time.deltaTime / warmUp);
            bool visible = level > 0.001f;
            if (lamp.enabled != visible) lamp.enabled = visible;
            if (visible) lamp.intensity = intensity * level * level * (0.97f + 0.03f * Mathf.PerlinNoise(Time.time * 7f, 0.3f));
        }
    }
}
