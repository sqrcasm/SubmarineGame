using System;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Cockpit gauges (depth, fuel, hull, speed) with needle lag and a little mechanical tremble, and the sonar's ping
    /// every few seconds while it transmits (audible aboard). The scope itself is drawn on the dash CRT by
    /// <see cref="HelmDisplay"/>, timed by <see cref="PingPhase"/>. Skips the gauges while the interior is culled.
    /// </summary>
    public class SubInstruments : MonoBehaviour
    {
        [Serializable]
        public class Gauge
        {
            public Transform needle;
            [Tooltip("The dial faces the pilot along its local +Z, so positive angles read clockwise from the seat.")]
            public float minAngle = -135f;
            public float maxAngle = 135f;
            public Vector3 axis = Vector3.forward;
            [NonSerialized] public Quaternion rest;
            [NonSerialized] public float value;
            [NonSerialized] public float velocity;
        }

        [SerializeField] private Gauge depth = new Gauge();
        [SerializeField] private Gauge fuel = new Gauge();
        [SerializeField] private Gauge hull = new Gauge();
        [SerializeField] private Gauge speed = new Gauge();
        [Tooltip("The air banks' pressure, 0-200 bar (milestone 3). It reads the banks whatever the engine does.")]
        [SerializeField] private Gauge air = new Gauge();
        [SerializeField] private float depthFullScale = 300f;   // matches the printed dial (build_gauges.py)
        [SerializeField] private float needleSmoothTime = 0.35f;
        [SerializeField] private float tremble = 0.006f;

        [Header("Sonar")]
        [Tooltip("The dash CRT: the ping plays from it.")]
        [SerializeField] private Renderer sonarScreen;
        [SerializeField] private float pingInterval = 3.2f;

        private SubmarineVessel vessel;
        private InteriorCulling culling;
        private float pingTimer;
        private float sincePing = 10f;

        /// <summary>True while the sonar transmits (switched on, powered, out of the cradle).</summary>
        public bool SonarActive { get; private set; }
        /// <summary>0 at a ping, rising to 1 just before the next: one sweep of the scope per ping.</summary>
        public float PingPhase => pingInterval > 0f ? Mathf.Clamp01(1f - pingTimer / pingInterval) : 0f;
        public float SincePing => sincePing;
        public float PingInterval => pingInterval;

        private void Awake()
        {
            vessel = GetComponentInParent<SubmarineVessel>();
            culling = GetComponentInParent<InteriorCulling>();
            Init(depth);
            Init(fuel);
            Init(hull);
            Init(speed);
            Init(air);
        }

        private static void Init(Gauge g)
        {
            if (g.needle != null) g.rest = g.needle.localRotation;
        }

        private void Update()
        {
            if (vessel == null || !vessel.IsSpawned) return;
            float dt = Time.deltaTime;
            bool visible = culling == null || culling.InteriorVisible;

            // Sonar keeps pinging (it is audible) even when nobody looks at the screen.
            sincePing += dt;
            bool sonarActive = vessel.SonarOn && vessel.HasPower && !vessel.IsDocked && !vessel.IsLaunching;
            SonarActive = sonarActive;
            if (sonarActive)
            {
                pingTimer -= dt;
                if (pingTimer <= 0f)
                {
                    pingTimer = pingInterval;
                    sincePing = 0f;
                    Vector3 at = sonarScreen != null ? sonarScreen.transform.position : transform.position;
                    AudioDirector.PlayOneShot(SfxId.SonarPing, at, 0.8f, vessel.transform);
                }
            }

            if (!visible) return;

            float t = Time.time;
            bool power = vessel.HasPower;
            Drive(depth, Mathf.Clamp01(vessel.Depth / depthFullScale), t, 0f, dt);
            Drive(fuel, power ? vessel.Fuel01 : 0f, t, 1.7f, dt);
            Drive(hull, vessel.Hull01, t, 3.1f, dt);
            Drive(speed, Mathf.Clamp01(Mathf.Abs(vessel.ForwardSpeed) / Mathf.Max(1f, vessel.Stats.maxSpeed * 1.25f)), t, 4.3f, dt);
            Drive(air, vessel.Air01, t, 5.9f, dt);
        }

        /// <summary>Where the air gauge's needle points, 0..1 of its sweep (the playtest bot reads it).</summary>
        public float AirNeedle => air.value;
        public bool HasAirGauge => air.needle != null;

        private void Drive(Gauge g, float target01, float time, float seed, float dt)
        {
            if (g.needle == null) return;
            float jitter = (Mathf.PerlinNoise(time * 3.1f, seed) - 0.5f) * 2f * tremble;
            g.value = Mathf.SmoothDamp(g.value, Mathf.Clamp01(target01 + jitter), ref g.velocity, needleSmoothTime, Mathf.Infinity, dt);
            g.needle.localRotation = g.rest * Quaternion.AngleAxis(Mathf.Lerp(g.minAngle, g.maxAngle, g.value), g.axis);
        }
    }
}
