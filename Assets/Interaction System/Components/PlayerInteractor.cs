using Unity.VisualScripting;
using UnityEngine;
using System;
using UnityEngine.InputSystem;

public class PlayerInteractor : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    [SerializeField] private Transform playerCamera;
    [SerializeField] private float interationDistance;
    [SerializeField] private InputActionReference interactionReference;

    private void Awake()
    {
        // Automatically find the camera if it isn't assigned
        if (playerCamera == null)
        {
            // Case 1: Camera is a child object inside the Player Prefab
            Camera childCam = GetComponentInChildren<Camera>();
            if (childCam != null)
            {
                playerCamera = childCam.transform;
            }
            // Case 2: Camera is a standalone object in the Scene tagged "MainCamera"
            else if (Camera.main != null)
            {
                playerCamera = Camera.main.transform;
            }
        }
    }
    private void OnEnable()
    {
        interactionReference.action.Enable();
        interactionReference.action.started += PlayerInteracted;
    }

    private void OnDisable()
    {
        interactionReference.action.started -= PlayerInteracted;
        interactionReference.action.Disable();
    }
    private void PlayerInteracted(InputAction.CallbackContext context)
    {
        if (context.started)
        {
            Ray ray = new Ray(playerCamera.position, playerCamera.forward);
            if (!Physics.Raycast(ray, out RaycastHit hitInfo, interationDistance)) return;
            if(hitInfo.collider.gameObject.TryGetComponent(out IInteractable interactableObject))
            {
                interactableObject.Interact();
            }
        }
    }
}
