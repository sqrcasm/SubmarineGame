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
    /// salvage counter directly from the hands or stowed in the submarine's cargo hold.
    /// </summary>
    public class PlayerInventory : NetworkBehaviour
    {
        [SerializeField] private float dropDistance = 0.8f;

        private NetworkList<CarriedItem> items;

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

        public bool IsFull => items.Count >= Capacity;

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
        }

        public override void OnNetworkDespawn()
        {
            items.OnListChanged -= OnListChanged;
        }

        private void OnListChanged(NetworkListEvent<CarriedItem> change) => Changed?.Invoke();

        // ------------------------------------------------------------------ server API

        public bool ServerTryAdd(CarriedItem item)
        {
            if (!IsServer || IsFull) return false;
            items.Add(item);
            return true;
        }

        public bool ServerTakeLast(out CarriedItem item)
        {
            item = default;
            if (!IsServer || items.Count == 0) return false;
            item = items[items.Count - 1];
            items.RemoveAt(items.Count - 1);
            return true;
        }

        public void ServerTakeAll(List<CarriedItem> into)
        {
            if (!IsServer) return;
            for (int i = 0; i < items.Count; i++) into.Add(items[i]);
            items.Clear();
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
            GameSession session = GameSession.Instance;
            if (session == null || !ServerTakeLast(out CarriedItem item)) return;

            Vector3 start = transform.position + transform.forward * dropDistance + Vector3.up * 1.0f;
            Vector3 spot = start + Vector3.down * 1.0f;
            if (Physics.Raycast(start, Vector3.down, out RaycastHit hit, 4f, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore))
                spot = hit.point;
            session.ServerSpawnScrap(item, spot, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f));
            DroppedRpc(spot);
        }

        [Rpc(SendTo.Everyone)]
        private void DroppedRpc(Vector3 at) => AudioDirector.PlayOneShot(SfxId.Drop, at);
    }
}
