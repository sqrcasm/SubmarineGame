using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public class SubmarinePassengerCarrier : MonoBehaviour
{
    [SerializeField] private NetworkObject submarineNetworkObject;

    // Maps each passenger to their saved local position inside the submarine
    private readonly Dictionary<Player, Vector3> localPassengerPositions = new Dictionary<Player, Vector3>();

    private void Awake()
    {
        if (submarineNetworkObject == null)
        {
            submarineNetworkObject = GetComponentInParent<NetworkObject>();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.TryGetComponent(out Player player))
        {
            // Record initial local position inside submarine cabin
            localPassengerPositions[player] = transform.InverseTransformPoint(player.transform.position);
            player.inCabin = true;
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                if (other.TryGetComponent(out NetworkObject netObj) && netObj.IsPlayerObject)
                {
                    netObj.TrySetParent(submarineNetworkObject, true);
                }
            }
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.TryGetComponent(out Player player))
        {
            player.inCabin = false;
            localPassengerPositions.Remove(player);

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                if (other.TryGetComponent(out NetworkObject netObj) && netObj.IsPlayerObject)
                {
                    netObj.TrySetParent((Transform)null, true);
                }
            }
        }
    }

    private readonly List<Player> passengerCache = new List<Player>();

    private void LateUpdate()
    {
        if (localPassengerPositions.Count == 0) return;

        // Cache keys to prevent modifying the collection during iteration
        passengerCache.Clear();
        passengerCache.AddRange(localPassengerPositions.Keys);

        foreach (Player p in passengerCache)
        {
            if (p == null || !localPassengerPositions.ContainsKey(p)) continue;
            if (!p.IsOwner) continue;

            if (p.TryGetComponent(out CharacterController cc) && cc.enabled)
            {
                if (p.TryGetComponent(out GameInput gameInput))
                {
                    Vector2 input = gameInput.GetMovementVector();

                    // If player is NOT actively walking, lock them to their saved local cabin position
                    if (input.sqrMagnitude < 0.01f)
                    {
                        Vector3 targetWorldPos = transform.TransformPoint(localPassengerPositions[p]);
                        Vector3 requiredOffset = targetWorldPos - p.transform.position;
                        cc.Move(requiredOffset);
                    }
                    else
                    {
                        // Player is walking: update local stored coordinate to new cabin location
                        localPassengerPositions[p] = transform.InverseTransformPoint(p.transform.position);
                    }
                }
            }
        }
    }
    // Call this or update localPassengerPositions when a player stops driving
    public void RegisterPassenger(Player player)
    {
        if (player != null)
        {
            localPassengerPositions[player] = transform.InverseTransformPoint(player.transform.position);
        }
    }
}