using JetBrains.Annotations;
using UnityEngine;

public class BoxScript : MonoBehaviour, IInteractable
{
    [SerializeField] ItemData itemData;
    [SerializeField] GameObject boxPrefab;
    string IInteractable.GetInteractionPrompt()
    {
        throw new System.NotImplementedException();
    }

    void IInteractable.Interact(ulong playerId)
    {
        throw new System.NotImplementedException();
    }
}

    
