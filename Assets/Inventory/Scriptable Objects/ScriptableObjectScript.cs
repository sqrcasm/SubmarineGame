using JetBrains.Annotations;
using UnityEngine;

public class ScriptableObjectScript : MonoBehaviour, IInteractable
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    public ItemData itemdata;

    public void Interact(ulong playerId)
    {

    }
    public string GetInteractionPrompt()
    {

    }
    public void OnPickup(PlayerInventory inventory)
    {
        inventory.AddItem(itemdata);
        Destroy(gameObject);
    }

    public void OnDrop()
    {

    }
}
