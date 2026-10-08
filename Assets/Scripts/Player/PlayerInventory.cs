using Unity.Netcode;
using UnityEngine;

public class PlayerInventory : NetworkBehaviour
{
    // Called by BoxScript ON THE SERVER
    public bool AddItem(ItemData itemData)
    {
        if (!IsServer) return false;

        if (itemData == null) return false;

        // Tell the client who owns this player to update their UI
        AddItemClientRpc(itemData.id);
        return true;
    }

    [ClientRpc]
    private void AddItemClientRpc(string itemId)
    {
        // Only run UI logic for the player who owns this character
        if (!IsOwner) return;

        ItemData itemData = ItemDatabase.Instance.GetItemById(itemId);
        if (itemData != null)
        {
            // Find the local UI manager and add the item
            InventoryManager.Instance.AddItem(itemData);
        }
    }
}