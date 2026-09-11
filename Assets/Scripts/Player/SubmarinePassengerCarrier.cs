using Unity.Netcode;
using UnityEngine;

public class SubmarinePassengerCarrier : MonoBehaviour
{
    [SerializeField] private NetworkObject submarineNetworkObject;

    private void Awake()
    {
        if (submarineNetworkObject == null)
        {
            submarineNetworkObject = GetComponentInParent<NetworkObject>();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        // Only the Server/Host should re-parent NetworkObjects
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;

        if (other.TryGetComponent(out NetworkObject playerNetObj) && playerNetObj.IsPlayerObject)
        {
            // Native NGO parenting syncs local passenger coordinates to every client
            playerNetObj.TrySetParent(submarineNetworkObject, true);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;

        if (other.TryGetComponent(out NetworkObject playerNetObj) && playerNetObj.IsPlayerObject)
        {
            // Unparents the player on all clients while maintaining world position
            playerNetObj.TrySetParent((Transform)null, true);
        }
    }
}