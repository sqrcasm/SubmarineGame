using Unity.Netcode;
using UnityEngine;

public class PlayerInventory : NetworkBehaviour
{
    // Called by BoxScript ON THE SERVER when picking up an item
    public bool AddItem(ItemData itemData)
    {
        if (!IsServer) return false;
        if (itemData == null) return false;

        AddItemClientRpc(itemData.id);
        return true;
    }

    [ClientRpc]
    private void AddItemClientRpc(string itemId)
    {
        if (!IsOwner) return;

        ItemData itemData = ItemDatabase.Instance.GetItemById(itemId);
        if (itemData != null)
        {
            InventoryManager.Instance.AddItem(itemData);
        }
    }

    // ServerRpc executed on the server when dropping an item from UI
    [ServerRpc]
    public void RequestDropItemServerRpc(string itemId, int quantity)
    {
        ItemData itemData = ItemDatabase.Instance.GetItemById(itemId);
        if (itemData == null || itemData.worldItemPrefab == null) return;

        // Calculate drop position slightly in front of the player
        Vector3 dropPosition = transform.position + transform.forward * 1.5f + Vector3.up * 0.5f;

        // Instantiate the physical world pickup prefab on the server
        GameObject droppedItem = Instantiate(itemData.worldItemPrefab, dropPosition, Quaternion.identity);

        // Spawn it across the network using Netcode
        if (droppedItem.TryGetComponent(out NetworkObject netObj))
        {
            netObj.Spawn();
        }

        // Pass the quantity to the world pickup component
        if (droppedItem.TryGetComponent(out WorldItemPickup pickup))
        {
            pickup.SetQuantity(quantity);
        }
    }
}