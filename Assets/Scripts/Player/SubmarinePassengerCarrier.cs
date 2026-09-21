using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public class SubmarinePassengerCarrier : MonoBehaviour
{
    [SerializeField] private NetworkObject submarineNetworkObject;

    private readonly List<Player> activePassengers = new List<Player>();

    private Vector3 lastSubPosition;
    private Quaternion lastSubRotation;

    private void Awake()
    {
        if (submarineNetworkObject == null)
        {
            submarineNetworkObject = GetComponentInParent<NetworkObject>();
        }
    }

    private void Start()
    {
        lastSubPosition = transform.position;
        lastSubRotation = transform.rotation;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.TryGetComponent(out Player player))
        {
            if (!activePassengers.Contains(player))
            {
                activePassengers.Add(player);
            }

            if (player.IsOwner)
            {
                player.SetInCabin(true);
            }

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                if (other.TryGetComponent(out NetworkObject netObj) && netObj.IsPlayerObject)
                {
                    player.SetInCabin(true);
                    netObj.TrySetParent(submarineNetworkObject, true);
                }
            }
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.TryGetComponent(out Player player))
        {
            activePassengers.Remove(player);

            if (player.IsOwner)
            {
                player.SetInCabin(false);
            }

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
            {
                if (other.TryGetComponent(out NetworkObject netObj) && netObj.IsPlayerObject)
                {
                    player.SetInCabin(false);
                    netObj.TrySetParent((Transform)null, true);
                }
            }
        }
    }

    private void LateUpdate()
    {
        // Calculate submarine delta movement and rotation for this frame
        Vector3 subPositionDelta = transform.position - lastSubPosition;
        Quaternion subRotationDelta = transform.rotation * Quaternion.Inverse(lastSubRotation);

        if (activePassengers.Count > 0)
        {
            for (int i = activePassengers.Count - 1; i >= 0; i--)
            {
                Player p = activePassengers[i];
                if (p == null)
                {
                    activePassengers.RemoveAt(i);
                    continue;
                }

                if (!p.IsOwner) continue;

                if (p.TryGetComponent(out CharacterController cc) && cc.enabled)
                {
                    // 1. Rotate player with submarine turning
                    p.transform.rotation = subRotationDelta * p.transform.rotation;

                    // 2. Calculate position offset caused by submarine rotation around center
                    Vector3 playerOffsetFromSub = p.transform.position - transform.position;
                    Vector3 rotatedOffset = subRotationDelta * playerOffsetFromSub;
                    Vector3 rotationVelocityDelta = rotatedOffset - playerOffsetFromSub;

                    // 3. Combine sub translational movement + rotation movement
                    Vector3 totalSubMove = subPositionDelta + rotationVelocityDelta;

                    if (cc.isGrounded)
                    {
                        totalSubMove.y -= 0.02f; // Maintain grounded status for jumping
                    }

                    // Apply the platform's motion directly to the character controller
                    cc.Move(totalSubMove);
                }
            }
        }

        // Store positions for next frame
        lastSubPosition = transform.position;
        lastSubRotation = transform.rotation;
    }
}