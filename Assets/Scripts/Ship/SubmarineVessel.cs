using System;
using SubGame.Core;
using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The submarine as a networked vehicle. The server owns the physics (<see cref="SubmarineMotor"/>), fuel and hull
    /// (stored in the session's <see cref="ExpeditionState"/>), docking, lights and collision damage; every peer gets the
    /// replicated condition plus locally-derived speed for instruments, audio and the HUD.
    /// </summary>
    [RequireComponent(typeof(SubmarineMotor))]
    public class SubmarineVessel : NetworkBehaviour, ISubmarineProbe
    {
        public static SubmarineVessel Main { get; private set; }

        [SerializeField] private SubDoor outerHatch;
        [SerializeField] private SubmarineInterior interior;
        [SerializeField] private float emergencyHullFraction = 0.25f;
        [SerializeField] private float pilotInputTimeout = 0.6f;
        [SerializeField] private float redockArmDistance = 10f;
        [SerializeField] private float dockingDuration = 4f;
        [SerializeField] private float minImpactInterval = 0.25f;

        private readonly NetworkVariable<float> fuel = new NetworkVariable<float>();
        private readonly NetworkVariable<float> hull = new NetworkVariable<float>(100f);
        private readonly NetworkVariable<bool> docked = new NetworkVariable<bool>(true);
        private readonly NetworkVariable<bool> lightsOn = new NetworkVariable<bool>();
        private readonly NetworkVariable<bool> sonarOn = new NetworkVariable<bool>(true);
        private readonly NetworkVariable<sbyte> throttleVisual = new NetworkVariable<sbyte>();
        private readonly NetworkVariable<sbyte> verticalVisual = new NetworkVariable<sbyte>();
        private readonly NetworkVariable<sbyte> yawVisual = new NetworkVariable<sbyte>();
        private readonly NetworkVariable<sbyte> pitchVisual = new NetworkVariable<sbyte>();

        private SubmarineMotor motor;
        private SubmarineStatsDefinition definition;
        private SubmarineStats stats;
        private DockingPort dock;
        private bool redockArmed;
        private bool docking;
        private float dockingT;
        private Vector3 dockFromPos;
        private Quaternion dockFromRot;
        private PilotInput pilotInput;
        private float lastPilotInputTime = -10f;
        private float lastImpactTime = -10f;
        private float fuelSendTimer;

        private Vector3 lastPosition;
        private Vector3 smoothedVelocity;

        /// <summary>Raised on every peer when the hull takes a hit (intensity 0..1, world point).</summary>
        public event Action<float, Vector3> Impacted;

        public bool IsDocked => docked.Value;
        public bool IsDocking => docking;
        public bool LightsOn => lightsOn.Value;
        public bool SonarOn => sonarOn.Value;
        public float Fuel => fuel.Value;
        public float Hull => hull.Value;
        public float FuelCapacity => Mathf.Max(1f, stats.fuelCapacity);
        public float MaxHull => Mathf.Max(1f, stats.maxHull);
        public float Fuel01 => fuel.Value / FuelCapacity;
        public float Hull01 => hull.Value / MaxHull;
        public bool HasPower => fuel.Value > 0.001f;
        public bool Emergency => Hull01 < emergencyHullFraction || !HasPower;
        public SubmarineStats Stats => stats;
        public SubmarineStatsDefinition Definition => definition;
        public SubmarineInterior Interior => interior;
        public SubDoor OuterHatch => outerHatch;
        public float ThrottleVisual => throttleVisual.Value / 100f;
        public float VerticalVisual => verticalVisual.Value / 100f;
        public float YawVisual => yawVisual.Value / 100f;
        public float PitchVisual => pitchVisual.Value / 100f;
        public float ForwardSpeed => Vector3.Dot(smoothedVelocity, transform.forward);
        public float Depth => WaterWorld.Instance != null ? WaterWorld.Instance.DepthAt(transform.position) : -transform.position.y;

        // ISubmarineProbe
        public Vector3 Position => transform.position;
        public Quaternion Rotation => transform.rotation;
        public Vector3 Velocity => smoothedVelocity;

        public void DebugUndock()
        {
            if (IsServer) ServerUndock(true);
        }

        public void DebugSetPilotInput(float throttle, float yaw, float pitch, float ballast)
        {
            ServerSetPilotInput(new PilotInput(throttle, yaw, pitch, ballast));
        }

        // ------------------------------------------------------------------ lifecycle

        private void Awake()
        {
            motor = GetComponent<SubmarineMotor>();
            if (interior == null) interior = GetComponent<SubmarineInterior>();
        }

        public override void OnNetworkSpawn()
        {
            if (Main == null) Main = this;
            lastPosition = transform.position;
            GameSession.StateChanged += RecomputeStats;
            RecomputeStats();
            motor.Configure(definition);

            if (IsServer)
            {
                GameSession session = GameSession.Instance;
                if (session != null && session.State != null)
                {
                    fuel.Value = session.State.subFuel;
                    hull.Value = session.State.subHull;
                }
                else
                {
                    fuel.Value = stats.fuelCapacity * 0.5f;
                    hull.Value = stats.maxHull;
                }

                dock = DockingPort.FindNearest(transform.position, 6f);
                docked.Value = dock != null;
                if (dock != null) transform.SetPositionAndRotation(dock.DockedPosition, dock.DockedRotation);
                motor.SetKinematic(docked.Value);
            }
            else
            {
                // Clients only render the replicated (already interpolated) transform.
                motor.SetKinematic(true);
                motor.Body.interpolation = RigidbodyInterpolation.None;
            }

            docked.OnValueChanged += OnDockedChanged;
        }

        public override void OnNetworkDespawn()
        {
            GameSession.StateChanged -= RecomputeStats;
            docked.OnValueChanged -= OnDockedChanged;
            if (Main == this) Main = null;
        }

        private void RecomputeStats()
        {
            GameSession session = GameSession.Instance;
            GameConfig config = session != null ? session.Config : null;
            definition = config != null ? config.SubmarineStats : definition;
            stats = session != null && session.State != null && definition != null
                ? SubmarineStats.Compute(definition, session.State, config)
                : SubmarineStats.FromBase(definition);
        }

        private void OnDockedChanged(bool previous, bool current)
        {
            AudioDirector.PlayOneShot(current ? SfxId.ClampsEngage : SfxId.ClampsRelease, transform.position + Vector3.down * 1.5f, 1f, transform);
            if (IsLocalAboard()) CameraRig.Shake(current ? 0.35f : 0.45f);
        }

        // ------------------------------------------------------------------ requests (any peer)

        public bool CanUndock(out string reason)
        {
            reason = null;
            if (!docked.Value) return false;
            if (!HasPower)
            {
                reason = "Tank empty: buy fuel at the pump";
                return false;
            }

            GameSession session = GameSession.Instance;
            if (session != null && session.SelectedMap == null)
            {
                reason = "No destination: set one at the expedition board";
                return false;
            }

            return true;
        }

        public void RequestUndock() => UndockRpc();
        public void RequestToggleLights() => ToggleLightsRpc();
        public void RequestToggleSonar() => ToggleSonarRpc();

        [Rpc(SendTo.Server)]
        private void UndockRpc()
        {
            if (CanUndock(out _)) ServerUndock(false);
        }

        [Rpc(SendTo.Server)]
        private void ToggleLightsRpc()
        {
            lightsOn.Value = !lightsOn.Value;
        }

        [Rpc(SendTo.Server)]
        private void ToggleSonarRpc()
        {
            sonarOn.Value = !sonarOn.Value;
        }

        // ------------------------------------------------------------------ server

        public void ServerSetPilotInput(PilotInput input)
        {
            if (!IsServer) return;
            pilotInput = input;
            lastPilotInputTime = Time.time;
        }

        private void ServerUndock(bool force)
        {
            if (!docked.Value) return;
            if (outerHatch != null) outerHatch.ServerSetOpen(false);
            docked.Value = false;
            docking = false;
            redockArmed = false;
            motor.SetKinematic(false);
            motor.Body.AddForce(Vector3.down * motor.Body.mass * 0.6f, ForceMode.Impulse);
            if (!lightsOn.Value) lightsOn.Value = true;
            GameSession session = GameSession.Instance;
            if (session != null) session.ServerBeginExpedition();
        }

        private void ServerBeginDocking(DockingPort port)
        {
            dock = port;
            docking = true;
            dockingT = 0f;
            dockFromPos = transform.position;
            dockFromRot = transform.rotation;
            motor.SetKinematic(true);
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            float dt = Time.fixedDeltaTime;

            if (docking)
            {
                dockingT += dt / dockingDuration;
                float e = Mathf.SmoothStep(0f, 1f, dockingT);
                motor.HoldPose(Vector3.Lerp(dockFromPos, dock.DockedPosition, e), Quaternion.Slerp(dockFromRot, dock.DockedRotation, e));
                if (dockingT >= 1f)
                {
                    docking = false;
                    docked.Value = true;
                    GameSession session = GameSession.Instance;
                    if (session != null) session.ServerEndExpedition();
                }

                return;
            }

            if (docked.Value)
            {
                if (dock != null) motor.HoldPose(dock.DockedPosition, dock.DockedRotation);
                return;
            }

            if (Time.time - lastPilotInputTime > pilotInputTimeout) pilotInput = default;
            bool power = HasPower;
            motor.Simulate(pilotInput, stats, definition, power, dt);

            // Fuel: the session state is the authority (the pump fills it); this is just the burn.
            GameSession s = GameSession.Instance;
            float current = s != null && s.State != null ? s.State.subFuel : fuel.Value;
            float burn = FuelModel.BurnRate(definition, stats, motor.Throttle, motor.Vertical);
            float next = FuelModel.Consume(current, burn, dt);
            if (s != null && s.State != null) s.State.subFuel = next;
            if (current > 0f && next <= 0f) EngineDiedRpc();

            // Re-dock when gently brought back into a docking cradle.
            if (!redockArmed)
            {
                DockingPort near = DockingPort.FindNearest(transform.position, redockArmDistance);
                if (near == null) redockArmed = true;
            }
            else
            {
                DockingPort port = DockingPort.FindNearest(transform.position, 8f);
                if (port != null && port.CanCapture(transform.position, transform.rotation, motor.Body.linearVelocity)) ServerBeginDocking(port);
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt > 0f)
            {
                Vector3 v = (transform.position - lastPosition) / dt;
                smoothedVelocity = Vector3.Lerp(smoothedVelocity, v, 1f - Mathf.Exp(-6f * dt));
                lastPosition = transform.position;
            }

            if (!IsSpawned || !IsServer) return;
            GameSession s = GameSession.Instance;
            if (s != null && s.State != null)
            {
                fuelSendTimer -= dt;
                float f = s.State.subFuel;
                bool due = fuelSendTimer <= 0f && Mathf.Abs(f - fuel.Value) > 0.01f;
                bool urgent = (f <= 0f && fuel.Value > 0f) || f - fuel.Value > 1f;
                if (due || urgent)
                {
                    fuel.Value = f;
                    fuelSendTimer = 0.2f;
                }

                if (!Mathf.Approximately(s.State.subHull, hull.Value)) hull.Value = s.State.subHull;
            }

            SetVisual(throttleVisual, motor.Throttle);
            SetVisual(verticalVisual, motor.Vertical);
            SetVisual(yawVisual, docked.Value ? 0f : pilotInput.Yaw);
            SetVisual(pitchVisual, docked.Value ? 0f : pilotInput.Pitch);
        }

        private static void SetVisual(NetworkVariable<sbyte> variable, float value)
        {
            sbyte v = (sbyte)Mathf.RoundToInt(Mathf.Clamp(value, -1f, 1f) * 100f);
            if (Mathf.Abs(v - variable.Value) > 2 || (v == 0 && variable.Value != 0)) variable.Value = v;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!IsServer || docked.Value || docking) return;
            if (Time.time - lastImpactTime < minImpactInterval) return;
            if (collision.contactCount == 0) return;
            ContactPoint contact = collision.GetContact(0);
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, contact.normal));
            float safe = definition != null ? definition.SafeImpactSpeed : 1.6f;
            if (speed < safe * 0.4f) return;
            lastImpactTime = Time.time;

            GameSession session = GameSession.Instance;
            float multiplier = session != null && session.Difficulty != null ? session.Difficulty.HullDamageMultiplier : 1f;
            float damage = HullDamageModel.ImpactDamage(speed, safe, stats.damageResistance, multiplier);
            if (damage > 0f && session != null && session.State != null)
            {
                session.State.subHull = Mathf.Max(0f, session.State.subHull - damage);
                hull.Value = session.State.subHull;
            }

            float intensity = Mathf.Clamp01((speed - safe * 0.4f) / (safe * 2.5f));
            ImpactRpc(intensity, contact.point, damage > 0f);
        }

        [Rpc(SendTo.Everyone)]
        private void ImpactRpc(float intensity, Vector3 point, bool damaging)
        {
            AudioDirector.PlayOneShot(intensity > 0.45f || damaging ? SfxId.HullImpactHeavy : SfxId.HullImpactLight, point, 0.5f + 0.5f * intensity, transform);
            if (damaging) AudioDirector.PlayOneShot(SfxId.MetalGroan, transform.position, 0.7f, transform);
            if (IsLocalAboard())
            {
                CameraRig.Shake(0.25f + 0.65f * intensity);
                if (damaging && DiverController.Local != null) DiverController.Local.Flinch(intensity);
            }

            Impacted?.Invoke(intensity, point);
        }

        [Rpc(SendTo.Everyone)]
        private void EngineDiedRpc()
        {
            AudioDirector.PlayOneShot(SfxId.EngineStop, transform.position, 1f, transform);
            if (IsLocalAboard()) Toast.Show("Fuel exhausted. Engines dead, drifting.", 5f);
        }

        public bool IsLocalAboard()
        {
            DiverController local = DiverController.Local;
            return local != null && local.CurrentInterior != null && local.CurrentInterior == interior;
        }
    }
}
