using Unity.Netcode;
using UnityEngine;

public class PlayerInventory : NetworkBehaviour
{
    // Called by BoxScript ON THE SERVER when picking up an item
    public bool AddItem(ItemData itemData, int quantity = 1)
    {
        if (!IsServer) return false;
        if (itemData == null) return false;

        AddItemClientRpc(itemData.id, quantity);
        return true;
    }

    [ClientRpc]
    private void AddItemClientRpc(string itemId, int quantity)
    {
        if (!IsOwner) return;

        ItemData itemData = ItemDatabase.Instance.GetItemById(itemId);
        if (itemData != null)
        {
            InventoryManager.Instance.AddItem(itemData, quantity);
        }
    }

    // ServerRpc executed on the server when dropping an item from UI
    [ServerRpc]
    public void RequestDropItemServerRpc(string itemId, int quantity)
    {
        ItemData itemData = ItemDatabase.Instance.GetItemById(itemId);
        if (itemData == null || itemData.prefab == null) return;

        // Loop through the stack quantity and spawn individual world items
        for (int i = 0; i < quantity; i++)
        {
            // Add a small random offset so they don't occupy the exact same coordinate
            Vector3 randomOffset = Random.insideUnitSphere * 0.4f;
            randomOffset.y = Mathf.Abs(randomOffset.y) * 0.2f; // Keep vertical offset low

            Vector3 dropPosition = transform.position + transform.forward * 1.5f + Vector3.up * 0.5f + randomOffset;

            // Instantiate the physical world prefab on the server
            GameObject droppedItem = Instantiate(itemData.prefab, dropPosition, Quaternion.identity);

            // Initialize the box script with a quantity of 1 for this individual item
            if (droppedItem.TryGetComponent(out BoxScript box))
            {
                box.Initialize(itemData, 1);
            }

            // Spawn it across the network using Netcode
            if (droppedItem.TryGetComponent(out NetworkObject netObj))
            {
                netObj.Spawn();
            }

            // Optional: Give it a tiny physical pop/impulse so they scatter slightly
            if (droppedItem.TryGetComponent(out Rigidbody rb))
            {
                Vector3 scatterDir = (transform.forward + Random.insideUnitSphere * 0.5f).normalized;
                rb.AddForce(scatterDir * 2f, ForceMode.Impulse);
            }
        }
    }
}