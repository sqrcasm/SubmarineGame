using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

public class NetcodeMonsterSpawner : NetworkBehaviour
{
    public GameObject monsterPrefab;
    public float spawnInterval = 15f;
    public float minSpawnDistance = 10f;
    public float maxSpawnDistance = 20f;

    private float timer = 0f;
    private GameObject currentMonster;

    private void Update()
    {
        // Spawning must run purely on the Host/Server
        if (!IsServer) return;

        if (currentMonster != null) return;

        timer += Time.deltaTime;
        if (timer >= spawnInterval)
        {
            timer = 0f;
            SpawnMonsterOnNetwork();
        }
    }

    private void SpawnMonsterOnNetwork()
    {
        // Pick a random connected player to spawn near
        var clients = NetworkManager.Singleton.ConnectedClientsList;
        if (clients.Count == 0) return;

        var randomClient = clients[Random.Range(0, clients.Count)];
        if (randomClient.PlayerObject == null) return;

        Vector3 centerPosition = randomClient.PlayerObject.transform.position;
        Vector3 randomPoint = centerPosition + (Random.insideUnitSphere * maxSpawnDistance);

        if (NavMesh.SamplePosition(randomPoint, out NavMeshHit hit, maxSpawnDistance, NavMesh.AllAreas))
        {
            currentMonster = Instantiate(monsterPrefab, hit.position, Quaternion.identity);

            // Synchronize the spawned object across all clients
            NetworkObject netObj = currentMonster.GetComponent<NetworkObject>();
            if (netObj != null)
            {
                netObj.Spawn();
            }
        }
    }
}