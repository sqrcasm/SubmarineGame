using UnityEngine;

public class Interactable : MonoBehaviour, IInteractable
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    public void Interact()
    {
        Debug.Log("Interacting...");
        gameObject.GetComponent<MeshRenderer>().material.color = Random.ColorHSV();
    }
    
}
