using Unity.Netcode;
using UnityEngine;

public class BoxScript : NetworkBehaviour, IInteractable
{
    [SerializeField] private ItemData boxItemData;
    [SerializeField] private int quantity = 1; // Default stack count for world-placed boxes

    // Called by the server when dropping an item stack from inventory
    public void Initialize(ItemData data, int qty)
    {
        boxItemData = data;
        quantity = qty;
    }

    private void PickUp(PlayerInventory targetInventory)
    {
        // Pass the exact quantity of the stack back into the player's inventory
        if (targetInventory.AddItem(boxItemData, quantity))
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
        if (boxItemData != null)
        {
            return $"Pick up {quantity}x {boxItemData.itemName}";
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