using System;
using SubGame.Core;
using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The submarine as a networked vehicle. The server owns the physics (<see cref="SubmarineMotor"/>), fuel and hull
    /// (stored in the session's <see cref="ExpeditionState"/>), docking, mooring at a ruin's collar, lights and collision
    /// damage; every peer gets the replicated condition plus locally-derived speed for instruments, audio and the HUD.
    /// </summary>
    [RequireComponent(typeof(SubmarineMotor))]
    public partial class SubmarineVessel : NetworkBehaviour, ISubmarineProbe
    {
        /// <summary>The anchor (milestone 2). Dropping: the collar's winch is drawing the boat onto the quay. Moored: made
        /// fast and held still, the outer hatch may open. Sealing: the anchor is wanted up and the outer hatch is closing
        /// first. Lifting: the anchor is coming up.</summary>
        public enum AnchorState : byte
        {
            Free,
            Dropping,
            Moored,
            Sealing,
            Lifting,
        }

        public static SubmarineVessel Main { get; private set; }

        [SerializeField] private SubDoor outerHatch;
        [SerializeField] private SubmarineInterior interior;
        [SerializeField] private float emergencyHullFraction = 0.25f;
        [SerializeField] private float pilotInputTimeout = 0.6f;
        [SerializeField] private float dockingDuration = 4f;
        [SerializeField] private float minImpactInterval = 0.25f;
        [Header("Launch and recovery (playtest PT-003/PT-004)")]
        [Tooltip("The cradle lowers the released sub this far straight down, kinematically, before handing it to physics, "
                 + "so the sail clears the moon-pool lip (the hull axis must be about 6.4 m under the dock before going ahead).")]
        [SerializeField] private float launchDepth = 9f;
        [SerializeField] private float launchDuration = 6f;
        [Tooltip("Recovery: a sub hovering under the pool within this radius (and 3-14 m down) is captured and winched up.")]
        [SerializeField] private float recoveryRadius = 5f;
        [SerializeField] private float recoveryMinDepth = 3f;
        [SerializeField] private float recoveryMaxDepth = 14f;
        [SerializeField] private float recoverySpeed = 1.6f;
        [SerializeField] private float recoveryAngle = 40f;
        [SerializeField] private float recoveryArmDistance = 18f;
        [Header("Mooring (milestone 2)")]
        [Tooltip("The collar's winch draws the boat onto the quay at about this speed (m/s), in no less than the minimum time.")]
        [SerializeField] private float mooringSpeed = 1.2f;
        [SerializeField] private float mooringMinTime = 3.5f;
        [Tooltip("Seconds the anchor takes to come up before the boat is free.")]
        [SerializeField] private float anchorLiftTime = 2.4f;
        [Tooltip("A collar this close (metres from its moored pose) can take the boat; the dash shows its row from here.")]
        [SerializeField] private float collarRange = 60f;

        private readonly NetworkVariable<float> fuel = new NetworkVariable<float>();
        private readonly NetworkVariable<float> hull = new NetworkVariable<float>(100f);
        private readonly NetworkVariable<bool> docked = new NetworkVariable<bool>(true);
        private readonly NetworkVariable<bool> launching = new NetworkVariable<bool>();
        private readonly NetworkVariable<bool> lightsOn = new NetworkVariable<bool>();
        private readonly NetworkVariable<bool> sonarOn = new NetworkVariable<bool>(true);
        private readonly NetworkVariable<sbyte> throttleVisual = new NetworkVariable<sbyte>();
        private readonly NetworkVariable<sbyte> verticalVisual = new NetworkVariable<sbyte>();
        private readonly NetworkVariable<sbyte> yawVisual = new NetworkVariable<sbyte>();
        private readonly NetworkVariable<sbyte> pitchVisual = new NetworkVariable<sbyte>();
        private readonly NetworkVariable<byte> anchor = new NetworkVariable<byte>();

        private SubmarineMotor motor;
        private SubmarineStatsDefinition definition;
        private SubmarineStats stats;
        private DockingPort dock;
        private bool redockArmed;
        // Replicated (pass 2, R2-5): a remote pilot's dash offered the tow beacon during the breach alarm and the tow's winch.
        private readonly NetworkVariable<bool> docking = new NetworkVariable<bool>();
        private float dockingT;
        private Vector3 dockFromPos;
        private Quaternion dockFromRot;
        private bool releasePending;
        private float dockTime = 4f;
        private float launchT;
        private Vector3 launchFrom;
        private Quaternion launchRot;
        private PilotInput pilotInput;
        private float lastPilotInputTime = -10f;
        private float lastImpactTime = -10f;
        private float fuelSendTimer;

        private Vector3 lastPosition;
        private Vector3 smoothedVelocity;
        private PilotSeat pilotSeat;
        // The breach alarm, replicated like `docking` (pass 2, R2-5).
        private readonly NetworkVariable<bool> breached = new NetworkVariable<bool>();
        private bool peerArmed;
        private RuinMarker collar;          // server: the collar the boat is made fast to (or being drawn onto)
        private float anchorT;
        private float winchTime;
        private Vector3 winchFromPos;
        private Quaternion winchFromRot;

        /// <summary>Raised on every peer when the hull takes a hit (intensity 0..1, world point).</summary>
        public event Action<float, Vector3> Impacted;

        public bool IsDocked => docked.Value;
        public bool IsDocking => docking.Value;
        /// <summary>The cradle is lowering the sub out of the moon pool (kinematic, no pilot control yet).</summary>
        public bool IsLaunching => launching.Value;
        /// <summary>Clamps released, waiting for the outer hatch to finish closing.</summary>
        public bool IsReleasePending => releasePending;
        public bool LightsOn => lightsOn.Value;
        public bool SonarOn => sonarOn.Value;
        public float Fuel => fuel.Value;
        public float Hull => hull.Value;
        public float FuelCapacity => Mathf.Max(1f, stats.fuelCapacity);
        public float MaxHull => Mathf.Max(1f, stats.maxHull);
        public float Fuel01 => fuel.Value / FuelCapacity;
        public float Hull01 => hull.Value / MaxHull;
        public bool HasPower => fuel.Value > FuelModel.DryTank;
        public bool Emergency => Hull01 < emergencyHullFraction || !HasPower;
        public SubmarineStats Stats => stats;
        public SubmarineStatsDefinition Definition => definition;
        public SubmarineInterior Interior => interior;
        public SubDoor OuterHatch => outerHatch;
        public PilotSeat Seat => pilotSeat != null ? pilotSeat : pilotSeat = GetComponentInChildren<PilotSeat>(true);
        /// <summary>How far from every cradle the sub must get before a cradle will take it back ("clear of the pool").</summary>
        public float RecoveryArmDistance => recoveryArmDistance;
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

                ServerInitAir();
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

        /// <summary>Fuel needed for a round trip to the plotted destination (0 when nothing is plotted).</summary>
        public float RoundTripFuel
        {
            get
            {
                GameSession session = GameSession.Instance;
                MapDefinition map = session != null ? session.SelectedMap : null;
                return map != null && definition != null ? FuelModel.RoundTrip(definition, stats, map.DistanceMeters) : 0f;
            }
        }

        /// <summary>True when the tank holds less than the round trip: the helm asks for a second confirmation.</summary>
        public bool LowFuelForTrip => RoundTripFuel > 0f && fuel.Value < RoundTripFuel;

        /// <summary>How long a launch warning stands: a second try inside it launches.</summary>
        public const float LaunchAcknowledgeSeconds = 8f;
        private float lowFuelWarnedAt = -100f, lowAirWarnedAt = -100f;

        /// <summary>
        /// The launch's second confirmations, on this machine: a tank short of the round trip (milestone 1) or banks short of
        /// the dive (milestone 3) warn on the first try and launch on the next one inside <see cref="LaunchAcknowledgeSeconds"/>.
        /// The helm's held control and the cabin's red release lever both ask here, so a warning at one is acknowledged at the
        /// other (milestone 3 follow-up, R1-10: the lever launched short without a word). Returns the warning to show, or null
        /// to launch. <paramref name="again"/> says how to try again ("Hold C again to launch.").
        /// </summary>
        public string LaunchCaution(string again)
        {
            float now = Time.time;
            if (LowFuelForTrip && now - lowFuelWarnedAt > LaunchAcknowledgeSeconds)
            {
                lowFuelWarnedAt = now;
                return $"Fuel {Fuel:0} L, trip {RoundTripFuel:0} L. {again}";
            }

            if (LowAirForDive && now - lowAirWarnedAt > LaunchAcknowledgeSeconds)
            {
                lowAirWarnedAt = now;
                // Short enough for the dash's two rows of 26 with three-digit readings (pass 1, R1-9: "...HOLD C AGAIN TO").
                return $"Air {AirBar:0} bar, need {DiveAirNeedBar:0}. {again}";
            }

            return null;
        }

        public bool CanUndock(out string reason)
        {
            reason = null;
            if (!docked.Value || launching.Value) return false;
            if (releasePending)
            {
                reason = "Releasing: waiting for the outer hatch to seal";
                return false;
            }

            // Milestone 1: after the cycle's last dive the Company wants its audit before anything else leaves the
            // cradle. Checked first, because fuel wouldn't help. Runs on the server too (UndockRpc), so it holds in co-op.
            GameSession session = GameSession.Instance;
            if (session != null && session.State != null && session.State.auditDay)
            {
                reason = "Audit day: close the audit at the expedition board";
                return false;
            }

            if (!HasPower)
            {
                reason = "Tank empty: buy fuel at the pump";
                return false;
            }

            if (session != null && session.SelectedMap == null)
            {
                reason = "No destination: set one at the expedition board";
                return false;
            }

            return true;
        }

        public void RequestUndock() => UndockRpc();
        public void RequestEmergencyTow() => TowRpc();

        /// <summary>Out of fuel at sea there is no other way home (CR-05): the station winches the sub back for a fee. Not
        /// during a breach, whose own tow is already coming (milestone 1, pass 3: the beacon fired in the alarm towed
        /// twice). Not at a collar either: the anchor comes up first, which seals the hatch and warns of divers outside
        /// (pass 1, R1-1: a dry tank at the quay fired the beacon and towed the boat home, hatch open, a diver left out).</summary>
        public bool CanCallTow => !docked.Value && !docking.Value && !launching.Value && !HasPower && !breached.Value && !IsHeldByCollar;

        [Rpc(SendTo.Server)]
        private void TowRpc(RpcParams rpcParams = default)
        {
            if (!FromHelm(rpcParams) || !CanCallTow) return;
            ServerTow();
        }

        /// <summary>The helm's own controls (the anchor, the tow beacon, the sonar) answer only the diver in the seat. The
        /// host's tools (the demo and the playtest bots) run on the server and may always ask.</summary>
        private bool FromHelm(RpcParams rpcParams)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (sender == NetworkManager.ServerClientId) return true;
            PilotSeat seat = Seat;
            return seat != null && seat.IsOccupied && seat.Occupant == sender;
        }

        /// <summary>The cabin's levers (the release lever, the lights switch) and the helm answer a diver aboard.</summary>
        private bool FromAboard(RpcParams rpcParams)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (sender == NetworkManager.ServerClientId) return true;
            return DiverController.TryGet(sender, out DiverController diver) && diver.transform.IsChildOf(transform);
        }

        private void ServerTow()
        {
            DockingPort port = DockingPort.FindNearest(transform.position, float.MaxValue);
            if (port == null) return;
            GameSession session = GameSession.Instance;
            int fee = session != null ? session.ServerChargeTow() : 0;
            ServerClearMooring();   // a tow line on a moored boat cuts its anchor free
            // ...and shuts her outer hatch: the boat never moves with the sea door open (D-110), and the station's pumps drain
            // a flooded airlock only behind a shut hatch. Only the whole crew's tow (D-127) takes a boat from a quay with it open,
            // and nobody standing is left to be in the doorway (milestone 3, pass 1: she came home flooded, the inner door locked).
            if (outerHatch != null) outerHatch.ServerSetOpen(false);
            motor.SetKinematic(true);
            transform.SetPositionAndRotation(port.DockedPosition + Vector3.down * 10f, port.DockedRotation);
            motor.Body.position = transform.position;
            motor.Body.rotation = transform.rotation;
            ServerBeginDocking(port);
            TowedRpc(fee);
        }

        // ------------------------------------------------------------------ the anchor (milestone 2)

        public AnchorState Anchor => (AnchorState)anchor.Value;
        /// <summary>Made fast at a collar and held still: the outer hatch may open (the airlock's rules).</summary>
        public bool IsMoored => Anchor == AnchorState.Moored;
        /// <summary>The anchor is running: going down (the winch drawing the boat in), the hatch sealing before it comes up,
        /// or coming up.</summary>
        public bool IsAnchoring => Anchor == AnchorState.Dropping || Anchor == AnchorState.Sealing || Anchor == AnchorState.Lifting;
        /// <summary>Held by a collar (moored or anchoring): the server keeps the boat on its pose and ignores the helm.</summary>
        public bool IsHeldByCollar => Anchor != AnchorState.Free;

        /// <summary>The collar the boat is moored to or being drawn onto (every peer).</summary>
        public RuinMarker Collar => !IsHeldByCollar ? null : IsServer && collar != null ? collar : RuinMarker.FindCollar(transform.position, collarRange);

        /// <summary>The nearest collar close enough to take the boat (every peer: the dash's row and the guide lamp).</summary>
        public RuinMarker CollarInReach => RuinMarker.FindCollar(transform.position, collarRange);

        /// <summary>Dropping the anchor: at sea, inside a collar's window (see <see cref="MooringRules"/>). Every peer can ask;
        /// the server asks again when the request lands.</summary>
        public bool CanDropAnchor(out string reason)
        {
            RuinMarker c = CollarInReach;
            string window = null;
            bool inWindow = c != null && c.InWindow(transform.position, transform.rotation, WindowVelocity, out window);
            bool busy = launching.Value || docking.Value || releasePending || IsAnchoring;
            // Not in the breach alarm either: its tow is coming and would cut the anchor (pass 2, R2-3).
            return MooringRules.CanDropAnchor(docked.Value, breached.Value, busy, IsHeldByCollar && !IsAnchoring, c != null, inWindow, window, out reason);
        }

        public bool CanLiftAnchor(out string reason) => MooringRules.CanLiftAnchor(IsHeldByCollar, IsAnchoring, out reason);

        /// <summary>True while the boat could drop anchor now (no garbage: the dash lamps ask every frame).</summary>
        public bool InCollarWindow
        {
            get
            {
                if (docked.Value || launching.Value || docking.Value || releasePending || IsHeldByCollar) return false;
                RuinMarker c = CollarInReach;
                return c != null && c.WindowFault(transform.position, transform.rotation, WindowVelocity) == MooringFault.None;
            }
        }

        /// <summary>What keeps the boat out of a collar's window now (the dash's guidance, the anchor's own check).</summary>
        public MooringFault CollarFault(RuinMarker c) => c == null ? MooringFault.Position : c.WindowFault(transform.position, transform.rotation, WindowVelocity);

        /// <summary>The boat's velocity as the window measures it: the body's on the server, the smoothed replica elsewhere.</summary>
        private Vector3 WindowVelocity => IsServer && !motor.Body.isKinematic ? motor.Body.linearVelocity : smoothedVelocity;

        /// <summary>Divers out in the water, not aboard: lifting the anchor would leave them (the helm asks for a second
        /// hold). Crew in the station's air or its pool are home, not outside (pass 1, R1-4: every lift warned for them).</summary>
        public int DiversOutside
        {
            get
            {
                WaterWorld water = WaterWorld.Instance;
                int n = 0;
                foreach (DiverController d in DiverController.All)
                {
                    if (d == null || d.IsDead || d.transform.IsChildOf(transform)) continue;
                    Vector3 p = d.transform.position;
                    if (water == null || (water.IsUnderwater(p) && !water.InSwimColumn(p))) n++;
                }

                return n;
            }
        }

        public void RequestDropAnchor() => DropAnchorRpc();
        public void RequestLiftAnchor() => LiftAnchorRpc();

        [Rpc(SendTo.Server)]
        private void DropAnchorRpc(RpcParams rpcParams = default)
        {
            if (!FromHelm(rpcParams)) return;
            if (!CanDropAnchor(out string reason))
            {
                // The pilot's replica thought it was in the window: say why on the dash (pass 1, R1-7).
                Debug.Log("[Anchor] refused: " + reason);
                AnchorRefusedRpc(reason ?? string.Empty, RpcTarget.Single(rpcParams.Receive.SenderClientId, RpcTargetUse.Temp));
                return;
            }

            ServerBeginMooring(CollarInReach);
        }

        [Rpc(SendTo.Server)]
        private void LiftAnchorRpc(RpcParams rpcParams = default)
        {
            if (!FromHelm(rpcParams) || !CanLiftAnchor(out _)) return;
            // The outer hatch is shut and sealed before the boat leaves the quay (as at the cradle, PT-004); the doorway
            // interlock holds it open while someone stands in it.
            anchor.Value = (byte)AnchorState.Sealing;
            if (outerHatch != null) outerHatch.ServerSetOpen(false);
            Debug.Log("[Anchor] lifting: sealing the outer hatch");
        }

        /// <summary>The anchor goes down and the collar's winch draws the boat onto the moored pose, kinematically (no
        /// knocks against the quay on the way in).</summary>
        private void ServerBeginMooring(RuinMarker c)
        {
            if (c == null) return;
            collar = c;
            anchorT = 0f;
            winchFromPos = transform.position;
            winchFromRot = transform.rotation;
            winchTime = Mathf.Clamp(Vector3.Distance(winchFromPos, c.MooredPosition) / Mathf.Max(0.1f, mooringSpeed) + 1.5f, mooringMinTime, 12f);
            motor.SetKinematic(true);
            anchor.Value = (byte)AnchorState.Dropping;
            AnchorRpc(true);
            Debug.Log($"[Anchor] dropped at {c.name}: winching {Vector3.Distance(winchFromPos, c.MooredPosition):0.0} m in {winchTime:0.0} s");
        }

        /// <summary>The tow or the cradle took the boat: whatever the anchor was doing is over.</summary>
        private void ServerClearMooring()
        {
            collar = null;
            if (anchor.Value != (byte)AnchorState.Free) anchor.Value = (byte)AnchorState.Free;
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void AnchorRefusedRpc(string reason, RpcParams rpcParams)
        {
            if (Seat != null) Seat.ShowRefusal(reason);
        }

        [Rpc(SendTo.Everyone)]
        private void AnchorRpc(bool down)
        {
            AudioDirector.PlayOneShot(SfxId.AnchorChain, transform.position + transform.forward * 9f + Vector3.down * 2f, 1f, transform);
            if (IsLocalAboard()) CameraRig.Shake(down ? 0.3f : 0.25f);
        }

        [Rpc(SendTo.Everyone)]
        private void MooredRpc()
        {
            AudioDirector.PlayOneShot(SfxId.CollarLatch, transform.position + Vector3.left * 3f, 1f, transform);
            if (IsLocalAboard()) CameraRig.Shake(0.35f);
        }

        // ------------------------------------------------------------------ hull breach (PT-017)

        /// <summary>True from the moment the hull gives way until the tow has the sub back in the cradle.</summary>
        public bool Breached => breached.Value;

        public void DebugBreach()
        {
            if (!IsServer) return;
            GameSession session = GameSession.Instance;
            if (session != null && session.State != null) session.State.subHull = 0f;
            hull.Value = 0f;
            ServerCheckBreach();
        }

        /// <summary>At 0 % hull at sea the boat floods: alarms, the hold's salvage is lost, and the station tows what is
        /// left back for the fee, hull patched to 10 % for the workshop. (Before, 0 % did nothing: PT-017, CR-18.)</summary>
        private void ServerCheckBreach()
        {
            if (breached.Value || docked.Value || docking.Value || launching.Value || hull.Value > EconomyService.BreachedHull) return;
            breached.Value = true;
            BreachRpc();
            StartCoroutine(ServerBreachTow());
        }

        private System.Collections.IEnumerator ServerBreachTow()
        {
            yield return new WaitForSeconds(4f);
            GameSession session = GameSession.Instance;
            int lost = 0;
            if (session != null && session.State != null)
            {
                // The rule lives in the economy (EconomyService.Breach), so a session closed during the alarm floods the
                // hold the same way when it is loaded again.
                lost = session.ServerBreach();
                hull.Value = session.State.subHull;
            }

            // A cradle that caught the sub during the alarm is already bringing it home: no tow, and no second winch.
            if (!docking.Value) ServerTow();
            BreachTowedRpc(lost);
            breached.Value = false;
        }

        [Rpc(SendTo.Everyone)]
        private void BreachRpc()
        {
            AudioDirector.PlayOneShot(SfxId.Alarm, transform.position, 1f, transform);
            AudioDirector.PlayOneShot(SfxId.MetalGroan, transform.position, 1f, transform);
            if (IsLocalAboard())
            {
                CameraRig.Shake(1f);
                Toast.Show("HULL BREACHED. Blowing ballast. The station is sending the tow.", 5f);
            }
        }

        [Rpc(SendTo.Everyone)]
        private void BreachTowedRpc(int lost)
        {
            if (IsLocalAboard() && lost > 0) Toast.Show(lost == 1 ? "The flooded hold lost 1 piece of salvage." : $"The flooded hold lost {lost} pieces of salvage.", 6f);
        }

        [Rpc(SendTo.Everyone)]
        private void TowedRpc(int fee)
        {
            GameSession session = GameSession.Instance;
            string money = session != null ? session.FormatMoney(fee) : "$" + fee;
            if (IsLocalAboard()) Toast.Show($"Tow line attached. Hauled back to Hadal Rest. Tow fee {money}.", 6f);
            AudioDirector.PlayOneShot(SfxId.ClampsEngage, transform.position, 1f, transform);
        }
        public void RequestToggleLights() => ToggleLightsRpc(lightsOn.Value);
        public void RequestToggleSonar() => ToggleSonarRpc();

        [Rpc(SendTo.Server)]
        private void UndockRpc(RpcParams rpcParams = default)
        {
            if (FromAboard(rpcParams) && CanUndock(out _)) ServerUndock(false);
        }

        /// <summary>A press carries what its sender saw, so the pilot's L and the cabin's switch pressed together don't cancel
        /// out (pass 2, R2-5; the doors do the same since pass 1).</summary>
        [Rpc(SendTo.Server)]
        private void ToggleLightsRpc(bool sawOn, RpcParams rpcParams = default)
        {
            if (FromAboard(rpcParams) && sawOn == lightsOn.Value) lightsOn.Value = !sawOn;
        }

        [Rpc(SendTo.Server)]
        private void ToggleSonarRpc(RpcParams rpcParams = default)
        {
            if (FromHelm(rpcParams)) sonarOn.Value = !sonarOn.Value;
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
            if (!docked.Value || launching.Value || releasePending) return;
            // Hatch interlock (PT-004): the outer hatch is closed and fully sealed before the sub leaves the cradle. Its leaf
            // used to sweep through the gangway rails while the body was already dynamic, and PhysX shoved the sub around.
            releasePending = true;
            if (outerHatch != null) outerHatch.ServerSetOpen(false);
            if (force) BeginLaunch(true);
        }

        private void BeginLaunch(bool instant)
        {
            ServerWakeTheDown();
            releasePending = false;
            docked.Value = false;
            docking.Value = false;
            redockArmed = false;
            launchFrom = dock != null ? dock.DockedPosition : transform.position;
            launchRot = dock != null ? dock.DockedRotation : transform.rotation;
            launchT = instant ? 1f : 0f;
            launching.Value = true;
            if (!lightsOn.Value) lightsOn.Value = true;
            GameSession session = GameSession.Instance;
            if (session != null) session.ServerBeginExpedition();
            if (instant) EndLaunch();
        }

        private void EndLaunch()
        {
            // Place the body at the end of the lowering directly: a kinematic MovePosition issued in the same step the
            // body turns dynamic is discarded, which left an instantly launched sub stuck in the cradle.
            Vector3 end = launchFrom + Vector3.down * launchDepth;
            motor.Body.position = end;
            motor.Body.rotation = launchRot;
            transform.SetPositionAndRotation(end, launchRot);
            launching.Value = false;
            motor.SetKinematic(false);
            // A gentle settling drift instead of the old shove; the pilot takes over from here.
            motor.Body.linearVelocity = Vector3.down * 0.25f;
            LaunchCompleted?.Invoke();
        }

        /// <summary>Raised on the server when the sub is clear of the moon pool and under pilot control.</summary>
        public event Action LaunchCompleted;

        private bool CanRecover(DockingPort port) => CanRecover(port, motor.Body.linearVelocity);

        private bool CanRecover(DockingPort port, Vector3 velocity)
        {
            Vector3 d = transform.position - port.DockedPosition;
            float below = -d.y;
            if (below < recoveryMinDepth || below > recoveryMaxDepth) return false;
            if (new Vector2(d.x, d.z).magnitude > recoveryRadius) return false;
            if (velocity.magnitude > recoverySpeed) return false;
            Vector3 a = transform.forward;
            Vector3 b = port.DockedRotation * Vector3.forward;
            a.y = 0f;
            b.y = 0f;
            return Vector3.Angle(a, b) <= recoveryAngle || Vector3.Angle(a, -b) <= recoveryAngle;
        }

        /// <summary>For guidance lamps and the HUD: true while the sub is inside the recovery window under a cradle.</summary>
        public bool InRecoveryWindow
        {
            get
            {
                if (docked.Value || docking.Value || launching.Value) return false;
                DockingPort port = DockingPort.FindNearest(transform.position, recoveryMaxDepth + recoveryRadius);
                // Clients (a co-op pilot) judge the window from the observed motion: their body is not simulated.
                return port != null && RecoveryArmed && CanRecover(port, IsServer ? motor.Body.linearVelocity : smoothedVelocity);
            }
        }

        /// <summary>The cradle takes the sub back only after it has been well away (PT-015: every peer knows, so the
        /// helm cue and the guide lamps work for a co-op pilot too).</summary>
        public bool RecoveryArmed => IsServer ? redockArmed : peerArmed;
        public float RecoveryRadius => recoveryRadius;
        public float RecoveryMinDepth => recoveryMinDepth;
        public float RecoveryMaxDepth => recoveryMaxDepth;

        private void ServerBeginDocking(DockingPort port)
        {
            dock = port;
            docking.Value = true;
            dockingT = 0f;
            dockFromPos = transform.position;
            dockFromRot = transform.rotation;
            // Winch speed ~1.6 m/s however deep the capture happened (a fixed 4 s yanked it up at 6 m/s).
            dockTime = Mathf.Clamp(Vector3.Distance(dockFromPos, port.DockedPosition) / 1.6f + 1.5f, dockingDuration, 12f);
            motor.SetKinematic(true);
            // The save knows she is home from here (milestone 3, pass 2, R2-1).
            GameSession session = GameSession.Instance;
            if (session != null) session.ServerCradleHasHer();
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            float dt = Time.fixedDeltaTime;
            // The air banks run whatever the boat is doing (milestone 3, SubmarineVessel.Air.cs).
            ServerBreathe(dt);

            if (releasePending)
            {
                if (dock != null) motor.HoldPose(dock.DockedPosition, dock.DockedRotation);
                if (outerHatch == null || outerHatch.OpenFraction <= 0.001f) BeginLaunch(false);
                return;
            }

            if (launching.Value)
            {
                // Straight down out of the pool on the cradle (kinematic), easing in and out.
                launchT += dt / Mathf.Max(0.1f, launchDuration);
                float t = Mathf.Clamp01(launchT);
                float e = t * t * t * (t * (t * 6f - 15f) + 10f);
                motor.HoldPose(launchFrom + Vector3.down * (launchDepth * e), launchRot);
                if (launchT >= 1f) EndLaunch();
                return;
            }

            if (docking.Value)
            {
                // Recovery from below: line up under the cradle at the current depth first, then winch straight up.
                dockingT += dt / Mathf.Max(0.1f, dockTime);
                float t = Mathf.Clamp01(dockingT);
                Vector3 below = new Vector3(dock.DockedPosition.x, dockFromPos.y, dock.DockedPosition.z);
                Vector3 pos;
                Quaternion rot;
                if (t < 0.4f)
                {
                    float a = Mathf.SmoothStep(0f, 1f, t / 0.4f);
                    pos = Vector3.Lerp(dockFromPos, below, a);
                    rot = Quaternion.Slerp(dockFromRot, dock.DockedRotation, a);
                }
                else
                {
                    float b = Mathf.SmoothStep(0f, 1f, (t - 0.4f) / 0.6f);
                    pos = Vector3.Lerp(below, dock.DockedPosition, b);
                    rot = dock.DockedRotation;
                }

                motor.HoldPose(pos, rot);
                if (dockingT >= 1f)
                {
                    docking.Value = false;
                    docked.Value = true;
                    redockArmed = false;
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

            if (IsHeldByCollar)
            {
                ServerHoldAtCollar(dt);
                return;
            }

            if (Time.time - lastPilotInputTime > pilotInputTimeout) pilotInput = default;
            bool power = HasPower;
            motor.Simulate(pilotInput, stats, definition, power, dt);
            ServerBurn(motor.Throttle, motor.Vertical, dt);

            // Recovery: once the sub has been well away from the station, hovering slowly under a cradle captures it.
            if (!redockArmed)
            {
                DockingPort near = DockingPort.FindNearest(transform.position, recoveryArmDistance);
                if (near == null) redockArmed = true;
            }
            else
            {
                DockingPort port = DockingPort.FindNearest(transform.position, recoveryMaxDepth + recoveryRadius);
                if (port != null && CanRecover(port)) ServerBeginDocking(port);
            }
        }

        /// <summary>Fuel: the session state is the authority (the pump fills it); this is just the burn.</summary>
        private void ServerBurn(float throttle, float vertical, float dt)
        {
            GameSession s = GameSession.Instance;
            float current = s != null && s.State != null ? s.State.subFuel : fuel.Value;
            float burn = FuelModel.BurnRate(definition, stats, throttle, vertical);
            float next = FuelModel.Consume(current, burn, dt);
            if (s != null && s.State != null) s.State.subFuel = next;
            if (current > 0f && next <= 0f) EngineDiedRpc();
        }

        /// <summary>Held by a collar (milestone 2): drawn onto the moored pose, held there still whatever the helm says,
        /// and let go once the anchor is up. The engine idles all the while (the lamps and pumps run off it), as the balance
        /// simulation's time on site assumes.</summary>
        private void ServerHoldAtCollar(float dt)
        {
            if (collar == null)
            {
                // The collar went away under it (a rebuilt scene): let the boat go rather than hold it nowhere.
                anchor.Value = (byte)AnchorState.Free;
                motor.SetKinematic(false);
                return;
            }

            ServerBurn(0f, 0f, dt);
            switch (Anchor)
            {
                case AnchorState.Dropping:
                {
                    anchorT += dt / Mathf.Max(0.1f, winchTime);
                    float t = Mathf.Clamp01(anchorT);
                    float e = t * t * t * (t * (t * 6f - 15f) + 10f);
                    motor.HoldPose(Vector3.Lerp(winchFromPos, collar.MooredPosition, e), Quaternion.Slerp(winchFromRot, collar.MooredRotation, e));
                    if (anchorT >= 1f)
                    {
                        anchor.Value = (byte)AnchorState.Moored;
                        MooredRpc();
                        Debug.Log("[Anchor] moored at " + collar.name);
                    }

                    return;
                }
                case AnchorState.Sealing:
                case AnchorState.Lifting:
                    motor.HoldPose(collar.MooredPosition, collar.MooredRotation);
                    if (Seat == null || !Seat.IsOccupied)
                    {
                        // The anchor comes up only with someone at the helm (D-122). Left alone while the hatch seals or the
                        // anchor comes up (the pilot stood up, or their game dropped), it stays down, and a diver outside
                        // can open the hatch again (pass 2, R2-2: they were left with a sealed, empty boat, free of the quay).
                        bool lifting = Anchor == AnchorState.Lifting;
                        anchor.Value = (byte)AnchorState.Moored;
                        if (lifting) AnchorRpc(true);
                        Debug.Log("[Anchor] nobody at the helm: the anchor stays down");
                        return;
                    }

                    if (Anchor == AnchorState.Sealing)
                    {
                        if (outerHatch == null || outerHatch.OpenFraction <= 0.001f)
                        {
                            anchor.Value = (byte)AnchorState.Lifting;
                            anchorT = 0f;
                            AnchorRpc(false);
                        }

                        return;
                    }

                    anchorT += dt;
                    if (anchorT >= anchorLiftTime)
                    {
                        Debug.Log("[Anchor] up: the boat is free of " + collar.name);
                        ServerClearMooring();
                        motor.SetKinematic(false);
                    }

                    return;
                default:
                    motor.HoldPose(collar.MooredPosition, collar.MooredRotation);
                    return;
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

            if (IsSpawned)
            {
                if (docked.Value || launching.Value) peerArmed = false;
                else if (!peerArmed && DockingPort.FindNearest(transform.position, recoveryArmDistance) == null) peerArmed = true;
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
                ServerSendAir(dt);
            }

            // While clamped (or moored) the throttle lever and gauges still follow the pilot, so input visibly registers
            // (PT-002).
            bool fresh = Time.time - lastPilotInputTime <= pilotInputTimeout;
            bool held = docked.Value || IsHeldByCollar;
            SetVisual(throttleVisual, held ? (fresh ? pilotInput.Throttle : 0f) : motor.Throttle);
            SetVisual(verticalVisual, held ? (fresh ? pilotInput.Vertical : 0f) : motor.Vertical);
            SetVisual(yawVisual, held ? 0f : pilotInput.Yaw);
            SetVisual(pitchVisual, held ? 0f : pilotInput.Pitch);
        }

        private static void SetVisual(NetworkVariable<sbyte> variable, float value)
        {
            sbyte v = (sbyte)Mathf.RoundToInt(Mathf.Clamp(value, -1f, 1f) * 100f);
            if (Mathf.Abs(v - variable.Value) > 2 || (v == 0 && variable.Value != 0)) variable.Value = v;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!IsServer || docked.Value || docking.Value || launching.Value || releasePending || IsHeldByCollar) return;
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
                // CR-22: a Hull Patch Kit in the stores goes on as soon as the hull falls below 30 % at sea.
                float before = session.State.subHull;
                if (PatchKit.Apply(session.State, stats.maxHull) > before) PatchedRpc();
                hull.Value = session.State.subHull;
                ServerCheckBreach();
            }

            float intensity = Mathf.Clamp01((speed - safe * 0.4f) / (safe * 2.5f));
            ImpactRpc(intensity, contact.point, damage > 0f);
        }

        [Rpc(SendTo.Everyone)]
        private void PatchedRpc()
        {
            AudioDirector.PlayOneShot(SfxId.Repair, transform.position, 0.8f, transform);
            if (IsLocalAboard()) Toast.Show("Patch kit used: hull +25 %.", 4f);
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
            if (IsLocalAboard())
                Toast.Show(IsHeldByCollar ? "Fuel exhausted. The collar holds her: lift the anchor, then fire the tow beacon." : "Fuel exhausted. Engines dead, drifting.", 5f);
        }

        public bool IsLocalAboard()
        {
            DiverController local = DiverController.Local;
            return local != null && local.CurrentInterior != null && local.CurrentInterior == interior;
        }
    }
}
