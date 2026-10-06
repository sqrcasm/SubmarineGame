using System.Collections.Generic;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// A docking cradle: the exact pose a docked submarine root sits at (deck flush with the station walkway), plus the
    /// capture window for bringing it back in gently. A guide lamp under the cradle (PT-015) shines down the water
    /// column while a sub that can come home is near: amber on the approach, green in the capture window.
    /// </summary>
    public class DockingPort : MonoBehaviour
    {
        private static readonly List<DockingPort> Ports = new List<DockingPort>();

        [SerializeField] private float captureRadius = 3.5f;
        [SerializeField] private float captureSpeed = 1.2f;
        [SerializeField] private float captureAngle = 30f;

        public Vector3 DockedPosition => transform.position;
        public Quaternion DockedRotation => transform.rotation;

        private static readonly Color Amber = new Color(1f, 0.55f, 0.12f);
        private static readonly Color Green = new Color(0.35f, 1f, 0.5f);
        private const float GuideRange = 70f;
        private Light guide;
        private float guideLevel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Ports.Clear();

        private void OnEnable() => Ports.Add(this);
        private void OnDisable() => Ports.Remove(this);

        private void Start()
        {
            if (!Application.isPlaying) return;
            var go = new GameObject("CradleGuideLight");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, -2.4f, 0f);              // just under the pool surface
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);           // straight down the water column
            guide = go.AddComponent<Light>();
            guide.type = LightType.Spot;
            guide.range = 32f;
            guide.spotAngle = 46f;
            guide.innerSpotAngle = 20f;
            guide.intensity = 0f;
            guide.shadows = LightShadows.None;
            guide.enabled = false;
        }

        private void Update()
        {
            if (guide == null) return;
            SubmarineVessel sub = SubmarineVessel.Main;
            float target = 0f;
            Color color = Amber;
            if (sub != null && !sub.IsDocked && !sub.IsDocking && !sub.IsLaunching && sub.RecoveryArmed)
            {
                Vector3 d = sub.transform.position - transform.position;
                if (new Vector2(d.x, d.z).magnitude < GuideRange && d.y < 0f)
                {
                    bool window = sub.InRecoveryWindow;
                    color = window ? Green : Amber;
                    target = window ? 9f : 5f;
                }
            }

            guideLevel = Mathf.MoveTowards(guideLevel, target, Time.deltaTime * (target > guideLevel ? 30f : 10f));
            guide.color = Color.Lerp(guide.color, color, 1f - Mathf.Exp(-8f * Time.deltaTime));
            guide.intensity = guideLevel;
            guide.enabled = guideLevel > 0.01f;
        }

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
