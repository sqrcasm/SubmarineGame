using System.Collections.Generic;
using SubGame.Core;
using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The flare pouch on the diver's belt (milestone 4, D-145). It fills from the boat's stores, up to
    /// <see cref="GameConfig.FlarePouch"/>, whenever the diver is dry in good air (aboard, or at the station), the way the
    /// bail-out bottle recharges. In the water, F (pad: Y) strikes one and tosses it a couple of metres ahead, where it
    /// lands and burns (<see cref="Flare"/>). The server keeps the count and does the striking; the owner only asks.
    /// </summary>
    public sealed class DiverFlares : NetworkBehaviour
    {
        public static readonly List<DiverFlares> All = new List<DiverFlares>();

        [SerializeField] private Flare flarePrefab;
        [Tooltip("How far ahead a flare is tossed (m), short of a wall.")]
        [SerializeField] private float toss = 2.2f;
        [Tooltip("Between two flares from one diver (s): a strike, a toss.")]
        [SerializeField] private float strikeInterval = 1.2f;

        private readonly NetworkVariable<byte> pouch = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private DiverController diver;
        private float nextStrike;
        private float nextTopUp;
        private float nextRefusal;

        public int Pouch => pouch.Value;

        public void Configure(Flare prefab) => flarePrefab = prefab;

        /// <summary>Flares in every diver's pouch (the save puts them back in the stores; the requisition page counts them).</summary>
        public static int TotalPouched()
        {
            int n = 0;
            for (int i = 0; i < All.Count; i++)
                if (All[i] != null && All[i].IsSpawned) n += All[i].Pouch;
            return n;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => All.Clear();

        private void Awake() => diver = GetComponent<DiverController>();

        public override void OnNetworkSpawn() => All.Add(this);

        public override void OnNetworkDespawn() => All.Remove(this);

        private void Update()
        {
            if (!IsSpawned || diver == null) return;
            if (IsOwner && !UIState.InputBlocked && diver.Controls != null && diver.Controls.FlarePressed && !diver.IsSeated && !diver.IsDead)
                RequestStrike();
            if (IsServer && Time.time >= nextTopUp)
            {
                nextTopUp = Time.time + 0.5f;
                ServerTopUp();
            }
        }

        // ------------------------------------------------------------------ owner

        private void RequestStrike()
        {
            if (Time.time < nextRefusal) return;
            string refusal = pouch.Value == 0 ? "No flares in the pouch. The boat's stores fill it." : !InOpenWater() ? "Strike flares outside, in the water." : null;
            if (refusal != null)
            {
                nextRefusal = Time.time + 0.6f;
                Toast.Show(refusal, 2.5f);
                AudioDirector.PlayUI(SfxId.UiDeny);
                return;
            }

            StrikeRpc();
        }

        /// <summary>In open water, outside the boat and the station's pool: a flare lies where it lands there.</summary>
        private bool InOpenWater()
        {
            if (diver.CurrentInterior != null) return false;
            SubmarineVessel boat = SubmarineVessel.Main;
            if (boat != null && transform.IsChildOf(boat.transform)) return false;
            WaterWorld water = WaterWorld.Instance;
            Vector3 chest = transform.position + Vector3.up * diver.ChestHeight;
            return water != null && water.IsUnderwater(chest) && !water.InSwimColumn(chest);
        }

        // ------------------------------------------------------------------ server

        [Rpc(SendTo.Server)]
        private void StrikeRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
            if (diver == null || diver.IsDead || pouch.Value == 0 || Time.time < nextStrike || flarePrefab == null || !InOpenWater()) return;
            GameSession session = GameSession.Instance;
            if (session == null) return;
            nextStrike = Time.time + strikeInterval;

            // Tossed underhand from the right hand, a couple of metres along the view's heading; short of a wall, then down
            // to whatever is under it.
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.5f) forward = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 chest = transform.position + Vector3.up * 1.1f;
            Vector3 hand = chest + forward * 0.35f + right * 0.25f - Vector3.up * 0.2f;
            Vector3 target = chest + forward * toss;
            if (Physics.Linecast(chest, target, out RaycastHit wall, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore))
                target = wall.point - forward * 0.3f;
            Vector3 land = Physics.Raycast(target + Vector3.up * 0.3f, Vector3.down, out RaycastHit floor, 12f, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore)
                ? floor.point + Vector3.up * 0.02f
                : transform.position + forward * 0.6f;
            Quaternion lying = Quaternion.LookRotation(forward) * Quaternion.Euler(0f, Random.Range(-35f, 35f), 0f);

            Flare flare = Instantiate(flarePrefab, land, lying);
            flare.PrepareLit(hand, NetworkManager.ServerTime.Time);
            flare.GetComponent<NetworkObject>().Spawn(true);
            pouch.Value = (byte)(pouch.Value - 1);
            StruckRpc(pouch.Value);
            Debug.Log($"[Flare] diver {OwnerClientId} struck a flare at {land} ({pouch.Value} left in the pouch)");
        }

        [Rpc(SendTo.Owner)]
        private void StruckRpc(byte left, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return;
            Toast.Show(left == 0 ? "That was the last flare in the pouch." : left == 1 ? "One flare left in the pouch." : $"{left} flares left in the pouch.", 2.5f);
        }

        /// <summary>Dry in good air: the pouch takes what it can from the stores.</summary>
        private void ServerTopUp()
        {
            GameSession session = GameSession.Instance;
            GameConfig config = GameSession.ActiveConfig;
            if (session == null || config == null || diver.IsDead || diver.ServerSource == BreathSource.Water) return;
            int have = pouch.Value;
            if (have >= config.FlarePouch) return;
            int now = session.ServerDrawFlares(have, config.FlarePouch);
            if (now != have) pouch.Value = (byte)Mathf.Clamp(now, 0, 255);
        }

        /// <summary>A new ledger (firing, or the host's new expedition): the pouches are emptied with the stores.</summary>
        public void ServerEmpty()
        {
            if (IsServer) pouch.Value = 0;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>The co-op playtest: the owner strikes a flare as F does (DiverController.DebugAct.StrikeFlare).</summary>
        public void DebugStrike()
        {
            if (IsOwner) RequestStrike();
        }
#endif

        /// <summary>Playtest setup: fill the pouch without the stores.</summary>
        public void DebugFill(int count)
        {
            if (IsServer) pouch.Value = (byte)Mathf.Clamp(count, 0, 255);
        }
    }
}
