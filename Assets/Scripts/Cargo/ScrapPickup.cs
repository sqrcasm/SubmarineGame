using SubGame.Core;
using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// A piece of salvage lying in the world. Server spawns it with an item index and a rolled value; any diver with a
    /// free hand can pick it up.
    /// </summary>
    public class ScrapPickup : NetworkBehaviour, IInteractable
    {
        [SerializeField] private ItemDefinition item;
        [Tooltip("Fixed base value; 0 rolls one from the item's value range when spawned.")]
        [SerializeField] private int presetValue;
        [SerializeField] private float maxPickupDistance = 3.2f;

        private readonly NetworkVariable<int> itemIndex = new NetworkVariable<int>(-1);
        private readonly NetworkVariable<int> value = new NetworkVariable<int>(0);
        private bool initialized;
        private int pendingIndex = -1;
        private int pendingValue;
        private string prompt;
        private int promptValue = int.MinValue;

        public ItemDefinition Item => item;
        public int Value => value.Value;

        /// <summary>Call before Spawn(); the values are applied to the network variables when the object spawns.</summary>
        public void ServerInit(int newItemIndex, int newValue)
        {
            pendingIndex = newItemIndex;
            pendingValue = newValue;
            initialized = true;
        }

        public override void OnNetworkSpawn()
        {
            GameConfig config = GameSession.ActiveConfig;
            if (IsServer)
            {
                if (initialized)
                {
                    itemIndex.Value = pendingIndex;
                    value.Value = pendingValue;
                }
                else if (config != null && item != null)
                {
                    itemIndex.Value = config.IndexOfItem(item);
                    value.Value = presetValue > 0 ? presetValue : item.RollValue(GameSession.Random);
                    initialized = true;
                }
            }

            if (item == null && config != null && itemIndex.Value >= 0 && itemIndex.Value < config.Items.Count)
                item = config.Items[itemIndex.Value];
        }

        /// <summary>Server only: the spawn point this pickup came from (null for dropped or salvaged scrap).</summary>
        public string ServerSpawnId { get; set; }

        public string GetPrompt(DiverController diver)
        {
            if (!IsSpawned) return null;
            if (diver.Inventory != null && !diver.Inventory.CanAdd(itemIndex.Value))
                return item != null && item.TwoHanded && diver.Inventory.Count > 0 ? "Needs both hands (G to drop)" : "Hands full (G to drop)";
            int v = value.Value;
            if (v != promptValue || prompt == null)
            {
                promptValue = v;
                GameConfig config = GameSession.ActiveConfig;
                string money = config != null ? config.FormatMoney(v) : v.ToString();
                prompt = item != null && item.TwoHanded
                    ? "Lift " + item.DisplayName + ", both hands  (" + money + ")"
                    : "Pick up " + (item != null ? item.DisplayName : "scrap") + "  (" + money + ")";
            }

            return prompt;
        }

        public void Interact(DiverController diver)
        {
            if (diver.Inventory == null || !diver.Inventory.CanAdd(itemIndex.Value))
            {
                AudioDirector.PlayUI(SfxId.UiDeny);
                return;
            }

            if (diver.Animation != null) diver.Animation.PlayAction(DiverAction.PickUp);
            PickUpRpc();
        }

        [Rpc(SendTo.Server)]
        private void PickUpRpc(RpcParams rpcParams = default)
        {
            if (!IsSpawned || !DiverController.TryGet(rpcParams.Receive.SenderClientId, out DiverController diver)) return;
            if ((diver.transform.position - transform.position).sqrMagnitude > maxPickupDistance * maxPickupDistance) return;
            if (diver.Inventory == null || !diver.Inventory.ServerTryAdd(new CarriedItem(itemIndex.Value, value.Value))) return;
            if (GameSession.Instance != null) GameSession.Instance.ServerMarkCollected(ServerSpawnId);
            PickedUpRpc(transform.position);
            NetworkObject.Despawn(true);
        }

        [Rpc(SendTo.Everyone)]
        private void PickedUpRpc(Vector3 at) => AudioDirector.PlayOneShot(SfxId.PickUp, at);
    }
}
