using System.Collections.Generic;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// A docking cradle: the exact pose a docked submarine root sits at (deck flush with the station walkway), plus the
    /// capture window for bringing it back in gently.
    /// </summary>
    public class DockingPort : MonoBehaviour
    {
        private static readonly List<DockingPort> Ports = new List<DockingPort>();

        [SerializeField] private float captureRadius = 3.5f;
        [SerializeField] private float captureSpeed = 1.2f;
        [SerializeField] private float captureAngle = 30f;

        public Vector3 DockedPosition => transform.position;
        public Quaternion DockedRotation => transform.rotation;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Ports.Clear();

        private void OnEnable() => Ports.Add(this);
        private void OnDisable() => Ports.Remove(this);

        public static DockingPort FindNearest(Vector3 position, float maxDistance)
        {
            DockingPort best = null;
            float bestSq = maxDistance * maxDistance;
            for (int i = 0; i < Ports.Count; i++)
            {
                float d = (Ports[i].transform.position - position).sqrMagnitude;
                if (d <= bestSq)
                {
                    bestSq = d;
                    best = Ports[i];
                }
            }

            return best;
        }

        public bool CanCapture(Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            if ((position - transform.position).sqrMagnitude > captureRadius * captureRadius) return false;
            if (velocity.sqrMagnitude > captureSpeed * captureSpeed) return false;
            Vector3 a = rotation * Vector3.forward;
            Vector3 b = transform.forward;
            a.y = 0f;
            b.y = 0f;
            return Vector3.Angle(a, b) <= captureAngle;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.75f, 0.2f, 0.7f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(new Vector3(0f, 0f, 0f), new Vector3(5f, 5f, 24f));
            Gizmos.DrawLine(Vector3.zero, Vector3.forward * 14f);
        }
    }
}
