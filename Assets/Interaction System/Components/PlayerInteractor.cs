using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

// 1. Inherit from NetworkBehaviour instead of MonoBehaviour
public class PlayerInteractor : NetworkBehaviour
{
    [SerializeField] private Transform playerCamera;
    [SerializeField] private float interationDistance;
    [SerializeField] private InputActionReference interactionReference;

    private void Awake()
    {
        if (playerCamera == null)
        {
            Camera childCam = GetComponentInChildren<Camera>();
            if (childCam != null)
            {
                playerCamera = childCam.transform;
            }
            else if (Camera.main != null)
            {
                playerCamera = Camera.main.transform;
            }
        }
    }

    // 2. Use OnNetworkSpawn to safely enable inputs for the local owner
    public override void OnNetworkSpawn()
    {
        if (!IsOwner) return; // Exit if this instance belongs to a remote player
        interactionReference.action.Enable();
        interactionReference.action.started += PlayerInteracted;
        Debug.Log("Subsribed");
    }

    // 3. Use OnNetworkDespawn to clean up events
    public override void OnNetworkDespawn()
    {
        if (!IsOwner) return;

        interactionReference.action.started -= PlayerInteracted;
        interactionReference.action.Disable();
    }

    // Removing standard OnEnable/OnDisable to let Netcode handle the lifecycle cleanly
    private void OnDisable()
    {
        // Safety cleanup if the object is destroyed before despawning
        if (IsOwner && interactionReference != null && interactionReference.action != null)
        {
            interactionReference.action.started -= PlayerInteracted;
        }
    }

    private void PlayerInteracted(InputAction.CallbackContext context)
    {
        if (!IsOwner) return;



        if (context.started)
        {
            Ray ray = new Ray(playerCamera.position, playerCamera.forward);
            if (!Physics.Raycast(ray, out RaycastHit hitInfo, interationDistance)) return;
            if (hitInfo.collider.GetComponentInParent<IInteractable>() != null)
            {

                NetworkObject targetNetObject = hitInfo.collider.GetComponentInParent<NetworkObject>();

                if (targetNetObject != null)
                {
                    Debug.Log("Hit " + targetNetObject);
                    RequestInteractionServerRpc(targetNetObject.NetworkObjectId);
                }
            }
            
        }
    }


    [ServerRpc]
    private void RequestInteractionServerRpc(ulong targetObjectId, ServerRpcParams rpcParams = default)
    {
        // 1. Verify the object exists in Netcode's registry
        if (!NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(targetObjectId, out NetworkObject netObject))
        {
            Debug.LogError($"[ServerRpc Error] Submarine with Network ID {targetObjectId} is NOT spawned on the network!");
            return;
        }

        // 2. Search both the root object and child hierarchy for IInteractable
        IInteractable interactable = netObject.GetComponent<IInteractable>() ?? netObject.GetComponentInChildren<IInteractable>();

        if (interactable != null)
        {
            interactable.Interact(rpcParams.Receive.SenderClientId);
        }
        else
        {
            Debug.LogError($"[ServerRpc Error] Found NetworkObject '{netObject.name}', but could not find an IInteractable script on it or its children!");
        }
    }

}
