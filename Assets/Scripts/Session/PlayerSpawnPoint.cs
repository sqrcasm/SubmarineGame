using System.Collections.Generic;
using UnityEngine;

namespace SubGame
{
    /// <summary>Where players appear when they join. Clients pick deterministically by client id.</summary>
    public class PlayerSpawnPoint : MonoBehaviour
    {
        private static readonly List<PlayerSpawnPoint> Points = new List<PlayerSpawnPoint>();

        [SerializeField] private int order;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Points.Clear();

        private void OnEnable()
        {
            Points.Add(this);
            Points.Sort((a, b) => a.order.CompareTo(b.order));
        }

        private void OnDisable() => Points.Remove(this);

        public static bool TryPick(ulong clientId, out Vector3 position, out Quaternion rotation)
        {
            if (Points.Count == 0)
            {
                position = Vector3.zero;
                rotation = Quaternion.identity;
                return false;
            }

            Transform t = Points[(int)(clientId % (ulong)Points.Count)].transform;
            position = t.position;
            rotation = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
            return true;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.8f);
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.9f, 0.4f);
            Gizmos.DrawLine(transform.position + Vector3.up * 0.9f, transform.position + Vector3.up * 0.9f + transform.forward * 0.8f);
        }
    }
}
