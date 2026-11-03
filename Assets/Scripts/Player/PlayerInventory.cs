using Unity.Netcode;
using UnityEngine;

public class PlayerInventory : NetworkBehaviour
{
    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        if (IsOwner && InventoryManager.Instance != null)
        {
            InventoryManager.Instance.SetLocalPlayerInventory(this);
        }
    }

    // Called by BottleScript / BoxScript ON THE SERVER when picking up an item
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
    Debug.Log($"[ClientRpc] Received AddItemClientRpc for Item ID: '{itemId}', Qty: {quantity}. IsOwner: {IsOwner}");

    if (!IsOwner) return;

    if (ItemDatabase.Instance == null)
    {
        Debug.LogError("[ClientRpc] ItemDatabase.Instance is NULL on this client!");
        return;
    }

    ItemData itemData = ItemDatabase.Instance.GetItemById(itemId);
    if (itemData == null)
    {
        Debug.LogError($"[ClientRpc] ItemDatabase could not find an ItemData asset with ID: '{itemId}'!");
        return;
    }

    if (InventoryManager.Instance == null)
    {
        Debug.LogError("[ClientRpc] InventoryManager.Instance is NULL on this client!");
        return;
    }

    bool added = InventoryManager.Instance.AddItem(itemData, quantity);
    Debug.Log($"[ClientRpc] InventoryManager.AddItem result: {added}");
}
    // ServerRpc executed on the server when dropping an item from UI
    [ServerRpc]
    public void RequestDropItemServerRpc(string itemId, int quantity)
    {
        ItemData itemData = ItemDatabase.Instance.GetItemById(itemId);
        
        // Ensure you match your ItemData variable name here: itemData.worldItemPrefab or itemData.prefab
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

            // FIX: Initialize the BottleScript (instead of BoxScript) with a quantity of 1
            if (droppedItem.TryGetComponent(out BottleScript bottle))
            {
                bottle.Initialize(itemData, 1);
            }
            else if (droppedItem.TryGetComponent(out BoxScript box))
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