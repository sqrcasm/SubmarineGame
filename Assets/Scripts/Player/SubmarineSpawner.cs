using Unity.Netcode;
using UnityEngine;

public class SubmarineSpawner : NetworkBehaviour
{
    [SerializeField] private GameObject submarinePrefab;

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            GameObject sub = Instantiate(submarinePrefab, Vector3.zero, Quaternion.identity);
            sub.GetComponent<NetworkObject>().Spawn();
        }
    }
}