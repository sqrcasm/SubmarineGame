using SubGame.Core;
using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The helm. One occupant (server-authoritative); the occupant's machine reads the Submarine action map and streams
    /// the command to the server at a fixed rate. Every peer seats/unseats the occupant's body locally.
    /// </summary>
    public class PilotSeat : NetworkBehaviour, IInteractable
    {
        private const ulong NoOccupant = ulong.MaxValue;

        [Tooltip("Offset from this anchor (seat cushion) to the seated character's root, in sub-local space.")]
        [SerializeField] private Vector3 sitOffset = new Vector3(0f, -0.57f, -0.02f);
        [Tooltip("Where a pilot who stands up is placed (exported from Blender as Anchor_HelmStand, in the walkway behind "
                 + "the seat). The diver first tries to return to where they stood before sitting down.")]
        [SerializeField] private Transform standAnchor;
        [SerializeField] private Vector3 standLocalPosition = new Vector3(0f, -0.8f, 7.15f);
        [SerializeField] private float standLocalYaw;
        [SerializeField] private float inputSendInterval = 0.05f;
        [Tooltip("Seconds the release-clamps control must be held at the helm.")]
        [SerializeField] private float releaseHoldTime = 0.6f;
        [SerializeField] private float clampedNagInterval = 3f;

        private readonly NetworkVariable<ulong> occupant = new NetworkVariable<ulong>(NoOccupant);
        private SubmarineVessel vessel;
        private SubmarineInterior interior;
        private Vector3 sitLocalPosition;
        private Quaternion sitLocalRotation = Quaternion.identity;
        private PilotInput lastSent;
        private float sendTimer;
        private HoldLatch release;
        private float nextClampNag;
        // A warning that asks for a second hold stands for this long (pass 1: an old warning let a later hold launch short
        // of fuel, or leave divers outside, without a word).
        private const float AcknowledgeSeconds = 8f;
        private float lowFuelWarnedAt = -100f;
        private float lowAirWarnedAt = -100f;
        private float leaveWarnedAt = -100f;

        /// <summary>0..1 progress of the held release-clamps control (drawn on the dash CRT).</summary>
        public float ReleaseProgress => releaseHoldTime > 0f ? Mathf.Clamp01(release.Held / releaseHoldTime) : 0f;
        /// <summary>0..1 progress of the held tow-beacon control (three times the release hold).</summary>
        public float TowProgress => releaseHoldTime > 0f ? Mathf.Clamp01(release.Held / (releaseHoldTime * 3f)) : 0f;

        /// <summary>Raised on the pilot's machine when the helm refuses or warns (the dash CRT shows it, the buzzer
        /// sounds). Only when nothing listens, or the Assist HUD is on, does it also go to the subtitle line.</summary>
        public static event System.Action<string> HelmWarning;

        public SubmarineInterior Interior => interior;
        public Vector3 SitLocalPosition => sitLocalPosition;
        public Quaternion SitLocalRotation => sitLocalRotation;
        public Vector3 StandLocalPosition => standLocalPosition;
        public float StandLocalYaw => standLocalYaw;
        public bool IsOccupied => occupant.Value != NoOccupant;
        public ulong Occupant => occupant.Value;
        public SubmarineVessel Vessel => vessel;

        private void Awake()
        {
            vessel = GetComponentInParent<SubmarineVessel>();
            interior = GetComponentInParent<SubmarineInterior>();
            Transform root = interior != null ? interior.transform : transform.root;
            sitLocalPosition = root.InverseTransformPoint(transform.position) + sitOffset;
            Vector3 fwd = root.InverseTransformDirection(transform.forward);
            fwd.y = 0f;
            sitLocalRotation = fwd.sqrMagnitude > 0.001f ? Quaternion.LookRotation(fwd.normalized, Vector3.up) : Quaternion.identity;
            if (standAnchor != null)
            {
                standLocalPosition = root.InverseTransformPoint(standAnchor.position);
                Vector3 f = root.InverseTransformDirection(standAnchor.forward);
                standLocalYaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            }
        }

        /// <summary>Spawned seats, so a diver that spawns later can find the seat it already holds (CR-13).</summary>
        public static readonly System.Collections.Generic.List<PilotSeat> Spawned = new System.Collections.Generic.List<PilotSeat>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Spawned.Clear();

        public override void OnNetworkSpawn()
        {
            Spawned.Add(this);
            occupant.OnValueChanged += OnOccupantChanged;
            if (occupant.Value != NoOccupant) OnOccupantChanged(NoOccupant, occupant.Value);
            if (IsServer) NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
        }

        public override void OnNetworkDespawn()
        {
            Spawned.Remove(this);
            occupant.OnValueChanged -= OnOccupantChanged;
            if (NetworkManager != null) NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        }

        private void OnClientDisconnected(ulong clientId)
        {
            if (occupant.Value == clientId) ServerVacate();
        }

        private void OnOccupantChanged(ulong previous, ulong current)
        {
            if (previous != NoOccupant && DiverController.TryGet(previous, out DiverController oldDiver)) oldDiver.ApplySeat(null);
            if (current != NoOccupant && DiverController.TryGet(current, out DiverController newDiver)) newDiver.ApplySeat(this);
        }

        // ------------------------------------------------------------------ interaction

        public string GetPrompt(DiverController diver)
        {
            if (!IsSpawned || IsOccupied || diver.IsSeated) return null;
            return "Take the helm";
        }

        public void Interact(DiverController diver)
        {
            if (IsOccupied) return;
            SitRpc();
        }

        [Rpc(SendTo.Server)]
        private void SitRpc(RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (IsOccupied || !DiverController.TryGet(sender, out DiverController diver) || diver.IsDead) return;
            // CR-14: a client takes the helm only from beside it (latency slack included); the host is trusted.
            if (sender != NetworkManager.ServerClientId && (diver.transform.position - transform.position).sqrMagnitude > SitReach * SitReach) return;
            occupant.Value = sender;
        }

        private const float SitReach = 3.5f;

        public void RequestStandUp() => StandRpc();

        [Rpc(SendTo.Server)]
        private void StandRpc(RpcParams rpcParams = default)
        {
            if (occupant.Value == rpcParams.Receive.SenderClientId) ServerVacate();
        }

        private void ServerVacate()
        {
            occupant.Value = NoOccupant;
            if (vessel != null) vessel.ServerSetPilotInput(default);
        }

        /// <summary>The server lets go of the helm for a diver who blacked out (milestone 3, pass 1, R1-1): their own machine
        /// also stands them up, but the helm shouldn't wait on a remote client's request to free the seat.</summary>
        public void ServerVacateFor(ulong clientId)
        {
            if (IsServer && occupant.Value == clientId) ServerVacate();
        }

        // ------------------------------------------------------------------ piloting (occupant's machine)

        private void Update()
        {
            if (!IsSpawned || vessel == null || occupant.Value != NetworkManager.LocalClientId) return;
            DiverController diver = DiverController.Local;
            if (diver == null || diver.Seat != this) return;

            DiverInput controls = diver.Controls;
            PilotInput command = UIState.InputBlocked
                ? default
                : new PilotInput(controls.Throttle, controls.Yaw, controls.Pitch, controls.Vertical);

            if (!UIState.InputBlocked)
            {
                if (controls.LightsPressed) vessel.RequestToggleLights();
                if (controls.SonarPressed) vessel.RequestToggleSonar();
                TickClamps(controls, command);
            }
            else
            {
                release.Interrupt();
            }

            if (IsServer)
            {
                vessel.ServerSetPilotInput(command);
                return;
            }

            sendTimer -= Time.deltaTime;
            bool changed = !Same(command, lastSent);
            if (sendTimer > 0f && !changed) return;
            if (sendTimer > 0f && changed && sendTimer > inputSendInterval * 0.5f) return;
            sendTimer = inputSendInterval * (changed ? 1f : 5f);
            lastSent = command;
            InputRpc(Pack(command.Throttle), Pack(command.Yaw), Pack(command.Pitch), Pack(command.Vertical));
        }

        /// <summary>
        /// Docked: holding the release control undocks (after the reasons in <see cref="SubmarineVessel.CanUndock"/>), and
        /// trying to drive warns the pilot instead of silently doing nothing (playtest PT-002).
        /// </summary>
        private void TickClamps(DiverInput controls, PilotInput command)
        {
            // One hold, one action: a hold kept down while the boat is busy with it (the anchor running, the cradle lowering
            // or winching in) is spent until C is let go (pass 2, R2-1: held on through the anchor's lift, the same hold
            // dropped the anchor again, or fired the tow on a dry tank).
            release.Update(controls.ReleaseClampsHeld, vessel.IsAnchoring || vessel.IsLaunching || vessel.IsDocking, Time.deltaTime);

            // At sea with an empty tank the same held control fires the tow beacon (CR-05 soft-lock).
            if (vessel.CanCallTow)
            {
                if (Time.time >= nextClampNag)
                    Warn($"Tank dry. Hold {ReleaseGlyph(controls)} to fire the tow beacon.");
                if (release.Fire(releaseHoldTime * 3f)) vessel.RequestEmergencyTow();
                return;
            }

            if (!vessel.IsDocked && !vessel.IsLaunching && !vessel.IsDocking)
            {
                TickAnchor(controls, command);
                return;
            }

            if (!vessel.IsDocked || vessel.IsLaunching) return;

            if (release.Fire(releaseHoldTime))
            {
                if (!vessel.CanUndock(out string reason))
                {
                    Warn(reason);
                }
                else if (vessel.LowFuelForTrip && Time.time - lowFuelWarnedAt > AcknowledgeSeconds)
                {
                    // Two-step launch when the tank can't make the round trip: warn first, release on the next hold.
                    lowFuelWarnedAt = Time.time;
                    Warn($"Fuel {vessel.Fuel:0} L, trip {vessel.RoundTripFuel:0} L. Hold {ReleaseGlyph(controls)} again to launch.");
                }
                else if (vessel.LowAirForDive && Time.time - lowAirWarnedAt > AcknowledgeSeconds)
                {
                    // Milestone 3: the same for banks that can't give the divers a few minutes on site and the reserve home.
                    lowAirWarnedAt = Time.time;
                    // Short enough for the dash's two rows of 26 with three-digit readings (pass 1, R1-9: "...HOLD C AGAIN TO").
                    Warn($"Air {vessel.AirBar:0} bar, need {vessel.DiveAirNeedBar:0}. Hold {ReleaseGlyph(controls)} again to launch.");
                }
                else
                {
                    vessel.RequestUndock();
                    AudioDirector.PlayOneShot(SfxId.LeverClunk, transform.position, 1f, transform);
                }
            }

            bool tryingToDrive = Mathf.Abs(command.Throttle) > 0.3f || Mathf.Abs(command.Yaw) > 0.3f || Mathf.Abs(command.Pitch) > 0.3f
                                 || Mathf.Abs(command.Vertical) > 0.3f;
            if (tryingToDrive && Time.time >= nextClampNag)
            {
                vessel.CanUndock(out string reason);
                Warn(reason ?? $"Clamped. Hold {ReleaseGlyph(controls)} to release (or pull the red lever).");
            }
        }

        /// <summary>
        /// At sea the same held control works the anchor (milestone 2): beside a ruin's quay, inside its collar's window, it
        /// drops the anchor and the collar draws the boat in; moored, it lifts it. Leaving divers outside takes a second hold,
        /// the way a launch short of fuel does (GameplayLoop §4: leave with whoever is back). Anywhere else it says why not.
        /// </summary>
        private void TickAnchor(DiverInput controls, PilotInput command)
        {
            if (vessel.IsAnchoring || !controls.ReleaseClampsHeld)
            {
                if (vessel.IsMoored && Time.time >= nextClampNag && (Mathf.Abs(command.Throttle) > 0.3f || Mathf.Abs(command.Yaw) > 0.3f
                                                                     || Mathf.Abs(command.Pitch) > 0.3f || Mathf.Abs(command.Vertical) > 0.3f))
                    Warn($"Moored. Hold {ReleaseGlyph(controls)} to lift the anchor.");
                return;
            }

            if (!release.Fire(releaseHoldTime)) return;
            if (vessel.IsMoored)
            {
                if (!vessel.CanLiftAnchor(out string reason))
                {
                    Warn(reason);
                    return;
                }

                int outside = vessel.DiversOutside;
                if (outside > 0 && Time.time - leaveWarnedAt > AcknowledgeSeconds)
                {
                    leaveWarnedAt = Time.time;
                    Warn((outside == 1 ? "A diver is outside." : outside + " divers are outside.") + $" Hold {ReleaseGlyph(controls)} again to leave.");
                    return;
                }

                leaveWarnedAt = -100f;
                vessel.RequestLiftAnchor();
                AudioDirector.PlayOneShot(SfxId.LeverClunk, transform.position, 1f, transform);
            }
            else if (vessel.CanDropAnchor(out string reason))
            {
                vessel.RequestDropAnchor();
                AudioDirector.PlayOneShot(SfxId.LeverClunk, transform.position, 1f, transform);
            }
            else
            {
                Warn(reason);
            }
        }

        /// <summary>The release-clamps control on the device in use ("C", "LB"): warnings print on the dash CRT, 26 columns
        /// by two rows, so they stay short.</summary>
        private static string ReleaseGlyph(DiverInput controls)
        {
            return DeviceGlyphs.For(controls != null && controls.Actions != null ? controls.Actions.FindAction("Submarine/ReleaseClamps") : null);
        }

        /// <summary>The server refused a request the helm made (the boat had left the collar's window by the time it
        /// landed): the reason goes on the dash like any helm warning.</summary>
        public void ShowRefusal(string reason)
        {
            if (!string.IsNullOrEmpty(reason)) Warn(reason);
        }

        private void Warn(string message)
        {
            nextClampNag = Time.time + clampedNagInterval;
            AudioDirector.PlayUI(SfxId.UiDeny);
            HelmWarning?.Invoke(message);
            if (HelmWarning == null || GameSettings.AssistHud) Toast.Show(message, 3.5f);
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable)]
        private void InputRpc(sbyte throttle, sbyte yaw, sbyte pitch, sbyte vertical, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != occupant.Value) return;
            vessel.ServerSetPilotInput(new PilotInput(throttle / 100f, yaw / 100f, pitch / 100f, vertical / 100f));
        }

        private static sbyte Pack(float v) => (sbyte)Mathf.RoundToInt(Mathf.Clamp(v, -1f, 1f) * 100f);

        private static bool Same(in PilotInput a, in PilotInput b)
        {
            return Pack(a.Throttle) == Pack(b.Throttle) && Pack(a.Yaw) == Pack(b.Yaw) && Pack(a.Pitch) == Pack(b.Pitch) && Pack(a.Vertical) == Pack(b.Vertical);
        }
    }
}
