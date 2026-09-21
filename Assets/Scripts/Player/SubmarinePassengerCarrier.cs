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
            
            // FIX 1: Run SetInCabin on the local client so physics update properly
            if (player.IsOwner)
            {
                player.SetInCabin(true);
            }

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                if (other.TryGetComponent(out NetworkObject netObj) && netObj.IsPlayerObject)
                {
                    player.SetInCabin(true); // Keep for server-side state
                    netObj.TrySetParent(submarineNetworkObject, true);
                }
            }
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.TryGetComponent(out Player player))
        {
            localPassengerPositions.Remove(player);

            // FIX 1: Release the local client from the cabin
            if (player.IsOwner)
            {
                player.SetInCabin(false);
            }

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                if (other.TryGetComponent(out NetworkObject netObj) && netObj.IsPlayerObject)
                {
                    player.SetInCabin(false); // Keep for server-side state
                    netObj.TrySetParent((Transform)null, true);
                }
            }
        }
    }

    private readonly List<Player> passengerCache = new List<Player>();

    private void LateUpdate()
    {
        if (localPassengerPositions.Count == 0) return;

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

                    if (input.sqrMagnitude < 0.01f)
                    {
                        Vector3 currentLocalPos = transform.InverseTransformPoint(p.transform.position);
                        localPassengerPositions[p] = new Vector3(localPassengerPositions[p].x, currentLocalPos.y, localPassengerPositions[p].z);

                        Vector3 targetWorldPos = transform.TransformPoint(localPassengerPositions[p]);
                        Vector3 requiredOffset = targetWorldPos - p.transform.position;

                        // THE FIX: Preserve ground contact!
                        // If the player hit the floor during Player.Update(), apply a tiny downward 
                        // nudge so this second Move() call doesn't wipe the isGrounded state to false.
                        if (cc.isGrounded)
                        {
                            requiredOffset.y -= 0.02f;
                        }

                        cc.Move(requiredOffset);
                    }
                    else
                    {
                        localPassengerPositions[p] = transform.InverseTransformPoint(p.transform.position);
                    }
                }
            }
        }
    }
    
    public void RegisterPassenger(Player player)
    {
        if (player != null)
        {
            localPassengerPositions[player] = transform.InverseTransformPoint(player.transform.position);
        }
    }
}