using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// A pressurized air space (station hangar). Inside its box the water surface is at <see cref="WaterLevel"/> instead of
    /// the ocean surface, which is what makes the moon pool a pool. Uses a trigger BoxCollider only for its bounds.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class AirPocketVolume : MonoBehaviour
    {
        [SerializeField] private float waterLevel = -0.4f;
        [Tooltip("Shown on the interior audio snapshot / used for 'inside' checks.")]
        [SerializeField] private bool isInterior = true;

        private BoxCollider box;

        public float WaterLevel => waterLevel;
        public bool IsInterior => isInterior;

        private void Awake()
        {
            box = GetComponent<BoxCollider>();
            box.isTrigger = true;
        }

        public bool Contains(Vector3 worldPoint)
        {
            if (box == null) box = GetComponent<BoxCollider>();
            Vector3 local = transform.InverseTransformPoint(worldPoint) - box.center;
            Vector3 half = box.size * 0.5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
        }
    }
}
