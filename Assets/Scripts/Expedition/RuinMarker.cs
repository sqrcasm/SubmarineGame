using System.Collections.Generic;
using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// A ruin's place on the chart: the course's target, the transponder's source and, with a mooring point, its mooring
    /// collar (milestone 2, GameplayLoop §12). The collar works like the station's cradle: a boat brought slowly alongside
    /// the quay, inside its window, can drop anchor (<see cref="SubmarineVessel.RequestDropAnchor"/>) and is drawn onto the
    /// moored pose, where its outer hatch meets the quay's landing stage. The collar's guide lamp shines while a boat is
    /// near: amber on the approach, green in the window, dim green while one is made fast (a lamp for the divers to walk
    /// back to). Only the selected map's beacon pulses; the ruin itself is always there.
    /// </summary>
    public class RuinMarker : MonoBehaviour
    {
        private static readonly List<RuinMarker> Markers = new List<RuinMarker>();
        private static readonly Color Amber = new Color(1f, 0.55f, 0.12f);
        private static readonly Color Green = new Color(0.35f, 1f, 0.5f);
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private MapDefinition map;
        [SerializeField] private float arrivalRadius = 30f;
        [SerializeField] private Light beacon;
        [SerializeField] private float pulsePeriod = 2.6f;
        [SerializeField] private GameObject visuals;

        [Header("Mooring collar (milestone 2)")]
        [Tooltip("The moored boat's root pose: its outer hatch lines up with the quay's landing stage.")]
        [SerializeField] private Transform mooringPoint;
        [SerializeField] private MooringWindow window = MooringWindow.Default;
        [SerializeField] private Light guideLamp;
        [SerializeField] private Renderer guideLens;
        [SerializeField] private float guideRange = 60f;

        private float beaconBase;
        private bool arrived;
        private float guideLevel;
        private Color guideColor = Amber;
        private float lensShown = -1f;
        private MaterialPropertyBlock block;

        public MapDefinition Map => map;

        /// <summary>The boat has reached the ruin inside this distance (3D, metres).</summary>
        public float ArrivalRadius => arrivalRadius;
        public bool HasCollar => mooringPoint != null;
        public Vector3 MooredPosition => mooringPoint != null ? mooringPoint.position : transform.position;
        public Quaternion MooredRotation => mooringPoint != null ? mooringPoint.rotation : transform.rotation;
        public MooringWindow Window => window;
        public float GuideRange => guideRange;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Markers.Clear();

        public void Configure(MapDefinition newMap, Light newBeacon, GameObject newVisuals)
        {
            map = newMap;
            beacon = newBeacon;
            visuals = newVisuals;
        }

        public void ConfigureCollar(Transform moored, Light lamp, Renderer lens)
        {
            mooringPoint = moored;
            guideLamp = lamp;
            guideLens = lens;
        }

        private void Awake()
        {
            if (beacon != null) beaconBase = beacon.intensity;
            block = new MaterialPropertyBlock();
            if (guideLamp != null)
            {
                guideLamp.intensity = 0f;
                guideLamp.enabled = false;
            }
        }

        private void OnEnable() => Markers.Add(this);
        private void OnDisable() => Markers.Remove(this);

        public static RuinMarker ForSelectedMap()
        {
            GameSession session = GameSession.Instance;
            MapDefinition selected = session != null ? session.SelectedMap : null;
            for (int i = 0; i < Markers.Count; i++)
            {
                if (Markers[i].map == selected) return Markers[i];
            }

            return null;
        }

        /// <summary>The nearest mooring collar whose moored pose is within <paramref name="range"/> metres, or null.</summary>
        public static RuinMarker FindCollar(Vector3 position, float range)
        {
            RuinMarker best = null;
            float bestSq = range * range;
            for (int i = 0; i < Markers.Count; i++)
            {
                RuinMarker m = Markers[i];
                if (!m.HasCollar) continue;
                float d = (m.MooredPosition - position).sqrMagnitude;
                if (d <= bestSq)
                {
                    bestSq = d;
                    best = m;
                }
            }

            return best;
        }

        /// <summary>A boat's position in the collar's frame, from its moored pose: x off the quay, y up, z along.</summary>
        public Vector3 CollarOffset(Vector3 world) => Quaternion.Inverse(MooredRotation) * (world - MooredPosition);

        /// <summary>Degrees the boat's heading is off the moored heading (-180..180, + to starboard).</summary>
        public float HeadingError(Quaternion rotation)
        {
            Vector3 a = rotation * Vector3.forward, b = MooredRotation * Vector3.forward;
            return Vector3.SignedAngle(new Vector3(b.x, 0f, b.z), new Vector3(a.x, 0f, a.z), Vector3.up);
        }

        /// <summary>Is a boat with this pose and velocity in the collar's window? The reason says what to fix first.</summary>
        public bool InWindow(Vector3 position, Quaternion rotation, Vector3 velocity, out string reason) =>
            MooringRules.InWindow(window, CollarOffset(position), HeadingError(rotation), velocity.magnitude, out reason);

        /// <summary>The same check without the words (no garbage: the lamps ask every frame).</summary>
        public MooringFault WindowFault(Vector3 position, Quaternion rotation, Vector3 velocity) =>
            MooringRules.Check(window, CollarOffset(position), HeadingError(rotation), velocity.magnitude, out _);

        private void Update()
        {
            GameSession session = GameSession.Instance;
            bool shown = session != null && session.SelectedMap == map;
            if (visuals != null && visuals.activeSelf != shown) visuals.SetActive(shown);
            TickGuide();
            if (!shown) return;

            if (beacon != null)
            {
                float phase = Mathf.Repeat(Time.time / pulsePeriod, 1f);
                beacon.intensity = beaconBase * (0.15f + 0.85f * Mathf.Exp(-phase * 6f));
            }

            SubmarineVessel sub = SubmarineVessel.Main;
            if (sub == null || sub.IsDocked)
            {
                arrived = false;
                return;
            }

            bool near = (sub.transform.position - transform.position).sqrMagnitude < arrivalRadius * arrivalRadius;
            if (near && !arrived)
            {
                arrived = true;
                if (sub.IsLocalAboard())
                {
                    string name = map != null ? map.DisplayName : "the ruin";
                    Toast.Show(HasCollar ? name + ". The mooring collar's lamp is lit: come alongside the quay, slowly." : "Arrived over " + name + ".", 7f);
                    AudioDirector.PlayOneShot(SfxId.SonarPing, sub.transform.position, 1f, sub.transform);
                }
            }
            else if (!near && arrived && (sub.transform.position - transform.position).sqrMagnitude > arrivalRadius * arrivalRadius * 4f)
            {
                arrived = false;
            }
        }

        /// <summary>The collar's lamp, like the cradle's (PT-015): amber while a boat that could moor is near, green in the
        /// window, dim green while one is made fast here.</summary>
        private void TickGuide()
        {
            if (guideLamp == null && guideLens == null) return;
            SubmarineVessel sub = SubmarineVessel.Main;
            float target = 0f;
            Color color = Amber;
            if (sub != null && !sub.IsDocked && !sub.IsLaunching && !sub.IsDocking)
            {
                if (sub.IsMoored || sub.IsAnchoring)
                {
                    if (sub.Collar == this)
                    {
                        color = Green;
                        target = sub.IsMoored ? 2.5f : 9f;
                    }
                }
                else if ((sub.transform.position - MooredPosition).sqrMagnitude < guideRange * guideRange)
                {
                    bool inWindow = WindowFault(sub.transform.position, sub.transform.rotation, sub.Velocity) == MooringFault.None;
                    color = inWindow ? Green : Amber;
                    target = inWindow ? 9f : 5f;
                }
            }

            guideLevel = Mathf.MoveTowards(guideLevel, target, Time.deltaTime * (target > guideLevel ? 30f : 10f));
            guideColor = Color.Lerp(guideColor, color, 1f - Mathf.Exp(-8f * Time.deltaTime));
            if (guideLamp != null)
            {
                guideLamp.color = guideColor;
                guideLamp.intensity = guideLevel;
                guideLamp.enabled = guideLevel > 0.01f;
            }

            float lens = guideLevel / 9f;
            if (guideLens != null && Mathf.Abs(lens - lensShown) > 0.004f)
            {
                lensShown = lens;
                guideLens.GetPropertyBlock(block);
                block.SetColor(EmissionId, guideColor * (6f * lens));
                guideLens.SetPropertyBlock(block);
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.5f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, arrivalRadius);
            if (mooringPoint == null) return;
            Gizmos.matrix = Matrix4x4.TRS(MooredPosition, MooredRotation, Vector3.one);
            Gizmos.color = new Color(0.35f, 1f, 0.5f, 0.7f);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(5f, 5f, 23.6f));
            MooringWindow w = window;
            Gizmos.color = new Color(1f, 0.75f, 0.2f, 0.5f);
            Gizmos.DrawWireCube(new Vector3((w.lateral.x + w.lateral.y) * 0.5f, 0f, 0f), new Vector3(w.lateral.y - w.lateral.x, w.height * 2f, w.along * 2f));
        }
    }
}
