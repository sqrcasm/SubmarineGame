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
        [SerializeField] private Vector3 standLocalPosition = new Vector3(1.05f, -0.8f, 7.95f);
        [SerializeField] private float standLocalYaw = -35f;
        [SerializeField] private float inputSendInterval = 0.05f;

        private readonly NetworkVariable<ulong> occupant = new NetworkVariable<ulong>(NoOccupant);
        private SubmarineVessel vessel;
        private SubmarineInterior interior;
        private Vector3 sitLocalPosition;
        private Quaternion sitLocalRotation = Quaternion.identity;
        private PilotInput lastSent;
        private float sendTimer;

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
        }

        public override void OnNetworkSpawn()
        {
            occupant.OnValueChanged += OnOccupantChanged;
            if (occupant.Value != NoOccupant) OnOccupantChanged(NoOccupant, occupant.Value);
            if (IsServer) NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
        }

        public override void OnNetworkDespawn()
        {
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
            occupant.Value = sender;
        }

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
