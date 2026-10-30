using Unity.Netcode;
using UnityEngine;

public class BottleScript : NetworkBehaviour, IInteractable
{
    [SerializeField] private ItemData bottleItemData;
    [SerializeField] private int quantity = 1; // Default stack count for world-placed boxes

    // Called by the server when dropping an item stack from inventory
    public void Initialize(ItemData data, int qty)
    {
        bottleItemData = data;
        quantity = qty;
    }

    private void PickUp(PlayerInventory targetInventory)
    {
        // Pass the exact quantity of the stack back into the player's inventory
        if (targetInventory.AddItem(bottleItemData, quantity))
        {
            if (TryGetComponent(out NetworkObject netObj) && netObj.IsSpawned)
            {
                netObj.Despawn(true);
            }
        }
    }

    public void Discard(Vector3 discardPosition) { }

    string IInteractable.GetInteractionPrompt()
    {
        if (bottleItemData != null)
        {
            return $"Pick up {quantity}x {bottleItemData.itemName}";
        }
        return "Item not defined";
    }

    void IInteractable.Interact(ulong interactorClientId)
    {
        if (!IsServer) return;

        PlayerInventory inventory = GetPlayerByClientId(interactorClientId);
        if (inventory == null) return;

        PickUp(inventory);
    }

    private PlayerInventory GetPlayerByClientId(ulong clientId)
    {
        if (NetworkManager.Singleton == null || NetworkManager.Singleton.SpawnManager == null) return null;

        foreach (var netObj in NetworkManager.Singleton.SpawnManager.SpawnedObjects.Values)
        {
            if (netObj.IsPlayerObject && netObj.OwnerClientId == clientId)
            {
                if (netObj.TryGetComponent(out PlayerInventory inventory))
                {
                    return inventory;
                }
            }
        }
        return null;
    }
}