using Unity.Netcode;
using UnityEngine;

public class NetworkDebug : MonoBehaviour
{
    private void Start()
    {
        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
        }
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (NetworkManager.Singleton != null)
        {
            Debug.LogError($"[Netcode Disconnect] Client {clientId} disconnected. Reason: {NetworkManager.Singleton.DisconnectReason}");
        }
    }
}