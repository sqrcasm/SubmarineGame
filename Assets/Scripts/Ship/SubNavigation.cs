using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The boat's navigation aids (2026-10 playtest: the open water was too hard to find a way through). All of it is the
    /// boat's own equipment: nothing is drawn on the screen and none of it lights the dark.
    /// - The course: the plotted ruin until the boat has really reached it (inside the marker's arrival radius, depth
    ///   included), then home to the cradle. Passing high over a deep ruin no longer turns the course for home.
    /// - The course's bearing, how far off the bow it lies, its range, and its depth against the boat's.
    /// - The echo sounder: the water under the keel, and ahead along the boat's motion.
    /// - The hydrophone: the ruin's transponder pips from its true bearing, quicker and louder as the boat closes in. On
    ///   the way back the station's homing bell does the same.
    /// - The proximity sounder: a dry tick from the dash that quickens as the seabed or a wall closes in.
    /// HelmDisplay prints it on the dash CRT and the scope, and the Assist HUD mirrors the course. Every peer works it out
    /// from the replicated pose; the sounds play only for a local player aboard.
    /// </summary>
    public sealed class SubNavigation : MonoBehaviour
    {
        /// <summary>The echo sounder's reach under the keel, metres.</summary>
        public const float EchoRange = 150f;
        private const float AheadRange = 45f;
        private const int Solid = 1 << GameLayers.Default;

        [Header("Hydrophone")]
        [Tooltip("Range (3D, metres) at which the transponder and the bell are at their slowest and quietest.")]
        [SerializeField] private float pingFar = 1600f;
        [SerializeField] private float pingNear = 40f;
        [Tooltip("Seconds between transponder pips: close in, far out.")]
        [SerializeField] private Vector2 pingInterval = new Vector2(1.6f, 7f);
        [Tooltip("Seconds between strokes of the homing bell: close in, far out.")]
        [SerializeField] private Vector2 bellInterval = new Vector2(2.6f, 8f);
        [Tooltip("Volume: close in, far out.")]
        [SerializeField] private Vector2 pingVolume = new Vector2(1f, 0.35f);
        [Tooltip("The hydrophone plays each sound this far out along its true bearing (the clips' min distance).")]
        [SerializeField] private float soundOffset = 30f;

        [Header("Proximity sounder")]
        [SerializeField] private float aheadWarn = 25f;
        [SerializeField] private float bottomWarn = 8f;
        [Tooltip("Seconds between ticks: at contact, at the warning range.")]
        [SerializeField] private Vector2 tickInterval = new Vector2(0.1f, 0.85f);
        [Tooltip("Quiet this close to a cradle: the cradle row and its guide lamp take the approach.")]
        [SerializeField] private float quietNearCradle = 60f;

        private SubmarineVessel vessel;
        private Transform dash;
        private Vector3 hullMin = new Vector3(-2.5f, -2.5f, -11.5f), hullMax = new Vector3(2.5f, 2.5f, 11.5f);
        private bool visitedRuin;
        private bool wasHomeward;
        private float pingTimer = 4f;
        private float tickTimer;
        private float probeTimer;
        private bool toldPing, toldBell;

        public bool HasCourse { get; private set; }
        /// <summary>The ruin has been reached on this dive: the course leads home.</summary>
        public bool Homeward => visitedRuin;
        public Vector3 CourseTarget { get; private set; }
        /// <summary>Degrees clockwise from world +Z (the charts' north), 0..360.</summary>
        public float CourseBearing { get; private set; }
        /// <summary>How far the course lies off the bow, -180..180; positive is to starboard (turn right).</summary>
        public float CourseOffBow { get; private set; }
        /// <summary>Horizontal range to the course target, metres.</summary>
        public float CourseRange { get; private set; }
        public float TargetDepth { get; private set; }
        /// <summary>Metres to dive (positive) or rise (negative) to come to the target's depth.</summary>
        public float DepthToGo { get; private set; }
        /// <summary>Water under the keel, metres (infinity beyond the echo sounder's range).</summary>
        public float BottomClearance { get; private set; } = float.PositiveInfinity;
        /// <summary>Water ahead along the boat's motion before something solid, metres (infinity when clear).</summary>
        public float AheadClearance { get; private set; } = float.PositiveInfinity;
        /// <summary>0 with nothing close, 1 at contact: the proximity ticks' rate.</summary>
        public float Proximity { get; private set; }

        /// <summary>Review counters and the last cue (PlaytestBot "nav").</summary>
        public int PingsPlayed { get; private set; }
        public int TicksPlayed { get; private set; }
        public float LastPingInterval { get; private set; }
        public SfxId LastPing { get; private set; }

        private void Awake()
        {
            vessel = GetComponent<SubmarineVessel>();
            Transform screen = FindDeep(transform, "Screen_Sonar");
            dash = screen != null ? screen : transform;
            MeasureHull();
        }

        private void Update()
        {
            if (vessel == null || !vessel.IsSpawned) return;
            float dt = Time.deltaTime;
            if (vessel.IsDocked)
            {
                visitedRuin = false;
                toldPing = toldBell = false;
            }

            UpdateCourse();
            probeTimer -= dt;
            if (probeTimer <= 0f)
            {
                probeTimer = 0.1f;
                Probe();
            }

            bool listening = vessel.IsLocalAboard() && vessel.HasPower && !vessel.IsDocked && !vessel.IsLaunching;
            Hydrophone(listening, dt);
            Sounder(listening, dt);
        }

        // ------------------------------------------------------------------ course

        private void UpdateCourse()
        {
            Vector3 pos = transform.position;
            RuinMarker marker = RuinMarker.ForSelectedMap();
            if (!visitedRuin && marker != null && !vessel.IsDocked && (marker.transform.position - pos).sqrMagnitude < marker.ArrivalRadius * marker.ArrivalRadius)
                visitedRuin = true;

            Vector3? target = null;
            if (visitedRuin)
            {
                DockingPort port = DockingPort.FindNearest(pos, float.MaxValue);
                if (port != null) target = port.DockedPosition;
            }
            else if (marker != null)
            {
                target = marker.transform.position;
            }

            HasCourse = target.HasValue;
            if (!HasCourse) return;
            CourseTarget = target.Value;
            Vector3 d = CourseTarget - pos;
            CourseRange = new Vector2(d.x, d.z).magnitude;
            CourseBearing = Bearing(d);
            CourseOffBow = Mathf.DeltaAngle(Bearing(transform.forward), CourseBearing);
            TargetDepth = DepthAt(CourseTarget);
            DepthToGo = TargetDepth - vessel.Depth;
        }

        // ------------------------------------------------------------------ echo sounder

        /// <summary>Two casts ten times a second: straight down from the keel, and a hull-wide sweep ahead along the
        /// boat's motion (its bow when it is still). Only the static world (seabed, rocks, the station) answers.</summary>
        private void Probe()
        {
            Vector3 pos = transform.position;
            float keel = Reach(Vector3.down);
            BottomClearance = Physics.Raycast(pos, Vector3.down, out RaycastHit hit, keel + EchoRange, Solid, QueryTriggerInteraction.Ignore)
                ? Mathf.Max(0f, hit.distance - keel)
                : float.PositiveInfinity;

            Vector3 v = vessel.Velocity;
            Vector3 dir = v.sqrMagnitude > 0.16f ? v.normalized : transform.forward;
            float reach = Reach(dir);
            float radius = Mathf.Min(hullMax.x - hullMin.x, hullMax.y - hullMin.y) * 0.4f;
            AheadClearance = Physics.SphereCast(pos, radius, dir, out hit, reach + AheadRange, Solid, QueryTriggerInteraction.Ignore)
                ? Mathf.Max(0f, hit.distance + radius - reach)
                : float.PositiveInfinity;

            // Only what the boat is closing on counts: lying on the bottom at a ruin stays quiet.
            float closing = Vector3.Dot(v, dir);
            float ahead = closing > 0.4f && AheadClearance < aheadWarn ? Mathf.InverseLerp(aheadWarn, 1.5f, AheadClearance) : 0f;
            float bottom = -v.y > 0.2f && BottomClearance < bottomWarn ? Mathf.InverseLerp(bottomWarn, 1f, BottomClearance) : 0f;
            bool quiet = vessel.IsDocked || vessel.IsLaunching || vessel.IsDocking || DockingPort.FindNearest(pos, quietNearCradle) != null;
            Proximity = quiet ? 0f : Mathf.Max(ahead, bottom);
        }

        private void Sounder(bool listening, float dt)
        {
            if (!listening || Proximity <= 0f)
            {
                tickTimer = 0f;
                return;
            }

            tickTimer -= dt;
            if (tickTimer > 0f) return;
            tickTimer = Mathf.Lerp(tickInterval.y, tickInterval.x, Proximity);
            AudioDirector.PlayOneShot(SfxId.EchoTick, dash.position, Mathf.Lerp(0.6f, 1f, Proximity), dash);
            TicksPlayed++;
        }

        // ------------------------------------------------------------------ hydrophone

        private void Hydrophone(bool listening, float dt)
        {
            if (!listening || !HasCourse)
            {
                pingTimer = 4f;
                wasHomeward = Homeward;
                return;
            }

            // The arrival line holds the subtitle for 7 s: the bell starts after it.
            if (Homeward && !wasHomeward) pingTimer = Mathf.Max(pingTimer, 8f);
            wasHomeward = Homeward;
            pingTimer -= dt;
            if (pingTimer > 0f) return;

            DiverController local = DiverController.Local;
            Vector3 ear = local != null ? local.CameraTransform.position : transform.position;
            Vector3 to = CourseTarget - ear;
            float distance = to.magnitude;
            float near01 = Mathf.InverseLerp(pingFar, pingNear, distance);
            Vector2 span = Homeward ? bellInterval : pingInterval;
            pingTimer = LastPingInterval = Mathf.Lerp(span.y, span.x, near01);
            LastPing = Homeward ? SfxId.HomingBell : SfxId.TransponderPing;
            Vector3 dir = distance > 0.01f ? to / distance : transform.forward;
            AudioDirector.PlayOneShot(LastPing, ear + dir * soundOffset, Mathf.Lerp(pingVolume.y, pingVolume.x, near01));
            PingsPlayed++;

            // The first time on each leg, a line from the boat's equipment says what the sound is.
            if (Homeward && !toldBell)
            {
                toldBell = true;
                Toast.Show("Hydrophone: Hadal Rest's homing bell. Steer for it.", 5f);
            }
            else if (!Homeward && !toldPing)
            {
                toldPing = true;
                Toast.Show("Hydrophone: a transponder on the ruin, bearing " + (Mathf.RoundToInt(CourseBearing) % 360).ToString("000") + ". It quickens as you close.", 6f);
            }
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>The hull's local bounds from the boat's own colliders (capsules and the sail box).</summary>
        private void MeasureHull()
        {
            bool any = false;
            Vector3 min = Vector3.zero, max = Vector3.zero;
            foreach (Collider c in GetComponents<Collider>())
            {
                Vector3 lo, hi;
                if (c.isTrigger) continue;
                if (c is CapsuleCollider cap)
                {
                    Vector3 half = Vector3.one * cap.radius;
                    half[cap.direction] = Mathf.Max(cap.radius, cap.height * 0.5f);
                    lo = cap.center - half;
                    hi = cap.center + half;
                }
                else if (c is BoxCollider box)
                {
                    lo = box.center - box.size * 0.5f;
                    hi = box.center + box.size * 0.5f;
                }
                else
                {
                    continue;
                }

                min = any ? Vector3.Min(min, lo) : lo;
                max = any ? Vector3.Max(max, hi) : hi;
                any = true;
            }

            if (!any) return;
            hullMin = min;
            hullMax = max;
        }

        /// <summary>How far the hull reaches from the boat's origin along a world direction.</summary>
        private float Reach(Vector3 worldDirection)
        {
            Vector3 u = transform.InverseTransformDirection(worldDirection);
            return Mathf.Max(hullMin.x * u.x, hullMax.x * u.x) + Mathf.Max(hullMin.y * u.y, hullMax.y * u.y) + Mathf.Max(hullMin.z * u.z, hullMax.z * u.z);
        }

        /// <summary>Degrees clockwise from world +Z (the charts' north), 0..360.</summary>
        public static float Bearing(Vector3 d) => Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f);

        private static float DepthAt(Vector3 p) => WaterWorld.Instance != null ? WaterWorld.Instance.DepthAt(p) : -p.y;

        private static Transform FindDeep(Transform parent, string name)
        {
            foreach (Transform child in parent)
            {
                if (child.name == name) return child;
                Transform found = FindDeep(child, name);
                if (found != null) return found;
            }

            return null;
        }
    }
}
