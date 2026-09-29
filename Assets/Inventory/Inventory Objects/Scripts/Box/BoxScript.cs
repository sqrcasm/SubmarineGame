using JetBrains.Annotations;
using NUnit.Framework.Interfaces;
using Unity.Netcode;
using UnityEngine;

public class BoxScript : NetworkBehaviour, IInteractable
{
    [SerializeField] ItemData boxItemData;

    private bool stored = false; 

    private void PickUp(PlayerInventory targetInventory)
    {
        if (targetInventory.AddItem(boxItemData))
        {
            // Despawn and destroy this box across all clients on the network
            if (TryGetComponent(out NetworkObject netObj) && netObj.IsSpawned)
            {
                netObj.Despawn(true);
            }
        }
    }
    public void Discard(Vector3 discardPostion)
    {

    }
    string IInteractable.GetInteractionPrompt()
    {
        if (boxItemData != null) {
            return $"Pick up {boxItemData.itemName}";
        }
        return "box scriptable object not defined";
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

    
