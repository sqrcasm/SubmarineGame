using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>Pilot command, all axes -1..1. Throttle +forward, Yaw +right, Pitch +nose up, Vertical +up.</summary>
    public struct PilotInput
    {
        public float Throttle;
        public float Yaw;
        public float Pitch;
        public float Vertical;

        public PilotInput(float throttle, float yaw, float pitch, float vertical)
        {
            Throttle = Mathf.Clamp(throttle, -1f, 1f);
            Yaw = Mathf.Clamp(yaw, -1f, 1f);
            Pitch = Mathf.Clamp(pitch, -1f, 1f);
            Vertical = Mathf.Clamp(vertical, -1f, 1f);
        }
    }

    /// <summary>
    /// Server-side submarine physics. Neutral buoyancy with a hard "surfaced" ceiling at the local water level, thrust
    /// that spools up slowly, quadratic drag tuned so full throttle settles exactly at the stat's max speed, much higher
    /// sideways/vertical drag (keel), speed-dependent rudder authority, self-righting roll and pitch, and a little bank
    /// into turns. Hydrodynamic added mass makes it feel like 40 tons of brass rather than a drone.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class SubmarineMotor : MonoBehaviour
    {
        [Header("Mass")]
        [Tooltip("Effective mass = hull mass x this (water that has to be pushed along).")]
        [SerializeField] private float addedMassFactor = 1.6f;
        [SerializeField] private Vector3 centerOfMass = new Vector3(0f, -0.4f, 0f);
        [SerializeField] private float hullRadius = 2.5f;
        [SerializeField] private float hullLength = 24f;

        [Header("Engine response (seconds to full)")]
        [SerializeField] private float spoolUp = 1.6f;
        [SerializeField] private float spoolDown = 1.1f;
        [SerializeField] private float ballastResponse = 1.4f;
        [SerializeField] private float reverseThrustFactor = 0.5f;

        [Header("Drag")]
        [SerializeField] private float lateralDragFactor = 6f;
        [SerializeField] private float verticalDragFactor = 4f;
        [Tooltip("Linear water damping (fraction of mass per second) so the sub creeps to a stop.")]
        [SerializeField] private float creepDamping = 0.08f;
        [Tooltip("Depth-keeping trim (per second) while the ballast control is centred and the sub has power. Without it a "
                 + "full-rate dive carried on for about 11 m after release.")]
        [SerializeField] private float depthHold = 0.7f;

        [Header("Rotation")]
        [SerializeField] private float maxYawRate = 0.3f;
        [SerializeField] private float maxPitchRate = 0.22f;
        [SerializeField] private float maxPitchAngle = 30f;
        [Tooltip("Fraction of rudder/plane authority available at zero speed (vectoring thrusters).")]
        [SerializeField] private float lowSpeedAuthority = 0.35f;
        [SerializeField] private float rollPeriod = 1.6f;
        [SerializeField] private float rollDampingRatio = 0.7f;
        [SerializeField] private float bankAngle = 6f;

        [Header("Surface")]
        [Tooltip("Height of the hull axis above the water line when surfaced (docked height relative to the pool).")]
        [SerializeField] private float surfacedAxisHeight = 1.2f;
        [SerializeField] private float idleBob = 0.035f;

        private Rigidbody body;
        private float throttle;
        private float vertical;
        private float rollStiffness;
        private float rollDamping;

        public Rigidbody Body => body;
        public float Throttle => throttle;
        public float Vertical => vertical;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.useGravity = false;
            body.linearDamping = 0f;
            body.angularDamping = 0.05f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.maxAngularVelocity = 2f;
            // A 67 t hull that starts overlapping something must not be launched out of it (playtest PT-004).
            body.maxDepenetrationVelocity = 1f;
        }

        public void Configure(SubmarineStatsDefinition definition)
        {
            float mass = (definition != null ? definition.MassKg : 42000f) * addedMassFactor;
            body.mass = mass;
            body.centerOfMass = centerOfMass;
            float r2 = hullRadius * hullRadius;
            float side = mass * (3f * r2 + hullLength * hullLength) / 12f;
            float axial = mass * r2 * 0.5f;
            body.inertiaTensor = new Vector3(side, side, axial);
            body.inertiaTensorRotation = Quaternion.identity;
            float omega = 2f * Mathf.PI / Mathf.Max(0.2f, rollPeriod);
            rollStiffness = axial * omega * omega;
            rollDamping = 2f * rollDampingRatio * Mathf.Sqrt(rollStiffness * axial);
        }

        public void SetKinematic(bool kinematic)
        {
            if (body.isKinematic == kinematic) return;
            if (!kinematic)
            {
                body.isKinematic = false;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            else
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }

            throttle = 0f;
            vertical = 0f;
        }

        public void HoldPose(Vector3 position, Quaternion rotation)
        {
            body.MovePosition(position);
            body.MoveRotation(rotation);
        }

        /// <summary>Call from FixedUpdate on the server while undocked.</summary>
        public void Simulate(in PilotInput input, in SubmarineStats stats, SubmarineStatsDefinition definition, bool hasPower, float dt)
        {
            if (body.isKinematic) return;

            // Spool the engine and ballast pumps toward the command.
            float throttleTarget = hasPower ? input.Throttle : 0f;
            float rate = Mathf.Abs(throttleTarget) > Mathf.Abs(throttle) ? spoolUp : spoolDown;
            throttle = Mathf.MoveTowards(throttle, throttleTarget, dt / Mathf.Max(0.05f, rate));
            float verticalTarget = hasPower ? input.Vertical : 0f;
            vertical = Mathf.MoveTowards(vertical, verticalTarget, dt / Mathf.Max(0.05f, ballastResponse));

            float mass = body.mass;
            float thrust = Mathf.Max(0f, stats.engineThrust);
            float vMax = Mathf.Max(0.5f, stats.maxSpeed);
            // Quadratic drag sized so thrust = drag + creep damping at exactly vMax. Leaving the creep term out made full
            // throttle settle about 12% short of the stat (upgrades under-delivered; the speed gauge never reached FULL).
            float creep = mass * creepDamping;
            float kf = Mathf.Max(0f, thrust - creep * vMax) / (vMax * vMax);
            Vector3 v = body.linearVelocity;
            Vector3 lv = transform.InverseTransformDirection(v);

            Vector3 local = Vector3.zero;
            local.z += throttle * thrust * (throttle < 0f ? reverseThrustFactor : 1f);
            local.z -= kf * lv.z * Mathf.Abs(lv.z);
            local.x -= kf * lateralDragFactor * lv.x * Mathf.Abs(lv.x);
            local.y -= kf * verticalDragFactor * lv.y * Mathf.Abs(lv.y);
            local -= lv * creep;
            Vector3 force = transform.TransformDirection(local);

            float verticalForce = definition != null ? definition.VerticalForce : 70000f;
            force.y += vertical * verticalForce;
            // The trim pumps hold depth when the pilot lets go of the ballast control (fades in over the centre 20%).
            float hold = hasPower ? 1f - Mathf.Clamp01(Mathf.Abs(input.Vertical) / 0.2f) : 0f;
            force.y -= v.y * mass * depthHold * hold;
            force.y += Mathf.Sin(Time.time * 0.37f) * mass * idleBob * 0.1f;

            // Surfaced ceiling: above the waterline the hull loses buoyancy and settles back.
            WaterWorld water = WaterWorld.Instance;
            if (water != null)
            {
                float surface = water.WaterLevelAt(body.position) + surfacedAxisHeight;
                float excess = body.position.y - surface;
                if (excess > -0.3f)
                {
                    float k = Mathf.Clamp01((excess + 0.3f) / 1.1f);
                    force.y -= mass * 9.81f * k;
                    force.y -= mass * 1.2f * Mathf.Max(0f, v.y) * k;
                    if (vertical > 0f) force.y -= vertical * verticalForce * k;
                }
            }

            body.AddForce(force);

            // Torques in local space.
            Vector3 lw = transform.InverseTransformDirection(body.angularVelocity);
            Vector3 inertia = body.inertiaTensor;
            float authority = Mathf.Lerp(lowSpeedAuthority, 1f, Mathf.Clamp01(Mathf.Abs(lv.z) / vMax));
            float yawTorque = (definition != null ? definition.YawTorque : 900000f) * authority;
            float pitchTorque = (definition != null ? definition.PitchTorque : 600000f) * authority;
            float yawDamping = yawTorque / Mathf.Max(0.05f, maxYawRate * authority);
            float pitchDamping = pitchTorque / Mathf.Max(0.05f, maxPitchRate * authority);

            Vector3 fwd = transform.forward;
            float pitchAngle = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f));                    // + nose up (radians)
            float rollAngle = Mathf.Asin(Mathf.Clamp(transform.right.y, -1f, 1f));         // + right side up
            // Self-righting comes from buoyancy vs ballast, not from the planes: it must not fade at low speed (CR-19).
            float basePitchTorque = definition != null ? definition.PitchTorque : 600000f;
            float pitchStiffness = basePitchTorque / (maxPitchAngle * Mathf.Deg2Rad);

            Vector3 torque;
            float pitchCommand = hasPower || Mathf.Abs(lv.z) > 0.5f ? input.Pitch : 0f;
            torque.x = -pitchCommand * pitchTorque + pitchAngle * pitchStiffness - lw.x * pitchDamping;
            float yawCommand = hasPower || Mathf.Abs(lv.z) > 0.5f ? input.Yaw : 0f;
            torque.y = yawCommand * yawTorque - lw.y * yawDamping;
            float bankTarget = -Mathf.Clamp(lw.y / Mathf.Max(0.05f, maxYawRate), -1f, 1f) * bankAngle * Mathf.Deg2Rad;
            torque.z = -(rollAngle - bankTarget) * rollStiffness - lw.z * rollDamping;
            body.AddRelativeTorque(torque);

            // Hard safety clamp (collisions can kick it beyond what drag would allow).
            float limit = vMax * 1.6f;
            if (v.sqrMagnitude > limit * limit) body.linearVelocity = v.normalized * limit;
        }
    }
}
