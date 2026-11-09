using System;
using System.Collections.Generic;
using SubGame.Core;
using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    /// <summary>One carried piece of scrap: index into GameConfig.Items plus its rolled base value.</summary>
    public struct CarriedItem : INetworkSerializable, IEquatable<CarriedItem>
    {
        public int ItemIndex;
        public int Value;

        public CarriedItem(int itemIndex, int value)
        {
            ItemIndex = itemIndex;
            Value = value;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ItemIndex);
            serializer.SerializeValue(ref Value);
        }

        public bool Equals(CarriedItem other) => ItemIndex == other.ItemIndex && Value == other.Value;
        public override bool Equals(object obj) => obj is CarriedItem other && Equals(other);
        public override int GetHashCode() => (ItemIndex * 397) ^ Value;
    }

    /// <summary>
    /// What a diver is carrying by hand (server-authoritative list, replicated to everyone). Scrap is either sold at the
    /// salvage counter directly from the hands or stowed in the submarine's cargo hold. A heavy piece takes both hands and
    /// every slot, and the weight carried slows the diver (milestone 2, <see cref="CarryModel"/>); every peer works both
    /// out from the replicated list, so the animation slows with the walk.
    /// </summary>
    public class PlayerInventory : NetworkBehaviour
    {
        [SerializeField] private float dropDistance = 0.8f;
        [Tooltip("How far below a diver at sea a dropped piece looks for the bottom (it sinks to it).")]
        [SerializeField] private float dropReach = 120f;

        private NetworkList<CarriedItem> items;
        private int usedSlots;
        private float totalKg;
        private float speedFactor = 1f;

        public event Action Changed;

        public int Count => items.Count;
        public CarriedItem this[int index] => items[index];

        public int Capacity
        {
            get
            {
                GameConfig config = GameSession.ActiveConfig;
                return config != null ? config.CarrySlots : 4;
            }
        }

        /// <summary>Slots in use: a two-handed piece takes all of them.</summary>
        public int UsedSlots => usedSlots;
        public bool IsFull => usedSlots >= Capacity;
        /// <summary>Kilograms carried (ItemDefinition.Kg).</summary>
        public float TotalKg => totalKg;
        /// <summary>The share of the diver's speed the load leaves, 1 empty-handed.</summary>
        public float SpeedFactor => speedFactor;

        /// <summary>True when the hands have room for a piece of this item.</summary>
        public bool CanAdd(int itemIndex)
        {
            GameConfig config = GameSession.ActiveConfig;
            if (config == null) return !IsFull;
            return CarryModel.CanAdd(config, usedSlots, ItemAt(config, itemIndex));
        }

        private static ItemDefinition ItemAt(GameConfig config, int index) => config != null && index >= 0 && index < config.Items.Count ? config.Items[index] : null;

        public int TotalValue
        {
            get
            {
                int total = 0;
                for (int i = 0; i < items.Count; i++) total += items[i].Value;
                return total;
            }
        }

        private void Awake()
        {
            items = new NetworkList<CarriedItem>();
        }

        public override void OnNetworkSpawn()
        {
            items.OnListChanged += OnListChanged;
            Recount();
        }

        public override void OnNetworkDespawn()
        {
            items.OnListChanged -= OnListChanged;
        }

        private void OnListChanged(NetworkListEvent<CarriedItem> change)
        {
            Recount();
            Changed?.Invoke();
        }

        /// <summary>Slots, weight and the speed they leave, from the list (on change only, never per frame).</summary>
        private void Recount()
        {
            GameConfig config = GameSession.ActiveConfig;
            usedSlots = 0;
            totalKg = 0f;
            for (int i = 0; i < items.Count; i++)
            {
                ItemDefinition def = ItemAt(config, items[i].ItemIndex);
                usedSlots += config != null ? CarryModel.SlotsFor(config, def) : 1;
                totalKg += def != null ? def.WeightKg : 0f;
            }

            speedFactor = CarryModel.SpeedFactor(config, totalKg);
        }

        // ------------------------------------------------------------------ server API

        public bool ServerTryAdd(CarriedItem item)
        {
            if (!IsServer || !CanAdd(item.ItemIndex)) return false;
            items.Add(item);
            Recount();
            return true;
        }

        public bool ServerTakeLast(out CarriedItem item)
        {
            item = default;
            if (!IsServer || items.Count == 0) return false;
            item = items[items.Count - 1];
            items.RemoveAt(items.Count - 1);
            Recount();
            return true;
        }

        public void ServerTakeAll(List<CarriedItem> into)
        {
            if (!IsServer) return;
            for (int i = 0; i < items.Count; i++) into.Add(items[i]);
            items.Clear();
            Recount();
        }

        // ------------------------------------------------------------------ owner requests

        public void RequestDrop()
        {
            if (!IsOwner || items.Count == 0) return;
            var diver = GetComponent<DiverController>();
            if (diver != null && diver.CurrentInterior != null)
            {
                Toast.Show("Stow scrap in the cargo hold.");
                AudioDirector.PlayUI(SfxId.UiDeny);
                return;
            }

            DropRpc();
        }

        [Rpc(SendTo.Server)]
        private void DropRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
            // Aboard, scrap goes in the hold (the owner's request refuses it; the server holds the same line).
            if (GetComponentInParent<SubmarineVessel>() != null) return;
            GameSession session = GameSession.Instance;
            if (session == null || !ServerTakeLast(out CarriedItem item)) return;

            // Set down a step ahead, on the ground the diver stands on. Where that step is blocked (the moored boat's hull, a
            // wall) or over a drop (the quay's edge beside the boat, a ledge), at the feet instead: the boat isn't in the
            // world-static mask, so a piece set down facing it went through the hull or the gap beside it into the berth,
            // 7 m down (pass 1, R1-2).
            Vector3 chest = transform.position + Vector3.up * 1.0f;
            Vector3 ahead = chest + transform.forward * dropDistance;
            Vector3 start = chest;
            if (!Physics.Linecast(chest, ahead + transform.forward * 0.25f, GameLayers.WorldStaticMask | (1 << GameLayers.Submarine), QueryTriggerInteraction.Ignore)
                && Physics.Raycast(ahead, Vector3.down, out _, 1.6f, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore))
                start = ahead;
            Vector3 spot = start + Vector3.down * 1.0f;
            // On land it lands at the feet; at sea it sinks to whatever is under it (milestone 2: dropped off a ledge or in
            // a hop it used to hang in the water where it left the hands).
            WaterWorld water = WaterWorld.Instance;
            float reach = water != null && water.IsUnderwater(start) && !water.InSwimColumn(start) ? dropReach : 4f;
            if (Physics.Raycast(start, Vector3.down, out RaycastHit hit, reach, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore))
                spot = hit.point;
            session.ServerSpawnScrap(item, spot, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
            DroppedRpc(spot);
        }

        [Rpc(SendTo.Everyone)]
        private void DroppedRpc(Vector3 at) => AudioDirector.PlayOneShot(SfxId.Drop, at);

        /// <summary>A blackout (milestone 3, D-127): everything carried falls where the diver collapsed, sinking to whatever
        /// is under them. Aboard, it lands on the boat's deck, which is the hold's business (scrap is never set down aboard).
        /// Returns the pieces dropped.</summary>
        public int ServerDropAll()
        {
            if (!IsServer || items.Count == 0) return 0;
            GameSession session = GameSession.Instance;
            if (session == null) return 0;
            var taken = new List<CarriedItem>(items.Count);
            ServerTakeAll(taken);
            if (GetComponentInParent<SubmarineVessel>() != null)
            {
                session.ServerStow(taken);
                return taken.Count;
            }

            Vector3 start = transform.position + Vector3.up * 1.0f;
            WaterWorld water = WaterWorld.Instance;
            float reach = water != null && water.IsUnderwater(start) && !water.InSwimColumn(start) ? dropReach : 4f;
            Vector3 spot = transform.position;
            for (int i = 0; i < taken.Count; i++)
            {
                Vector3 from = start + Quaternion.Euler(0f, i * 97f, 0f) * Vector3.forward * (i == 0 ? 0f : 0.35f);
                spot = Physics.Raycast(from, Vector3.down, out RaycastHit hit, reach, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore)
                    ? hit.point : from + Vector3.down;
                session.ServerSpawnScrap(taken[i], spot, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
            }

            DroppedRpc(spot);
            return taken.Count;
        }
    }
}
