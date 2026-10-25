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

        /// <summary>The air part of the pocket (above its water level) as a world-space box, for the underwater pass.</summary>
        public Bounds AirBounds
        {
            get
            {
                if (box == null) box = GetComponent<BoxCollider>();
                Vector3 c = transform.TransformPoint(box.center);
                Vector3 size = Vector3.Scale(box.size, transform.lossyScale);
                Vector3 min = c - size * 0.5f, max = c + size * 0.5f;
                min.y = Mathf.Max(min.y, waterLevel);
                var b = new Bounds();
                b.SetMinMax(min, Vector3.Max(min, max));
                return b;
            }
        }

        public bool Contains(Vector3 worldPoint)
        {
            if (box == null) box = GetComponent<BoxCollider>();
            Vector3 local = transform.InverseTransformPoint(worldPoint) - box.center;
            Vector3 half = box.size * 0.5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
        }

        /// <summary>Under the pocket's water, at any depth inside its footprint: the moon pool and the water column below
        /// the station, where divers swim (milestone 2, D-109).</summary>
        public bool InColumn(Vector3 worldPoint)
        {
            if (box == null) box = GetComponent<BoxCollider>();
            if (worldPoint.y >= waterLevel) return false;
            Vector3 local = transform.InverseTransformPoint(worldPoint) - box.center;
            Vector3 half = box.size * 0.5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.z;
        }
    }
}
