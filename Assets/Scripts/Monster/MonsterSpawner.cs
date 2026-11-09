using UnityEngine;
using UnityEngine.AI;

public class MonsterSpawner : MonoBehaviour
{
    public GameObject monsterPrefab;
    public Camera playerCamera;

    [Header("Spawn Parameters")]
    public float minSpawnDistance = 6f;
    public float maxSpawnDistance = 12f;
    public float spawnInterval = 10f;

    [Tooltip("Percentage of FOV width to use. 0.8 keeps it slightly inward from the screen edges.")]
    [Range(0.1f, 1.0f)]
    public float fovCoverage = 0.8f;

    [Header("Raycast Settings")]
    [Tooltip("Layers that block line of sight (e.g. Default, Environment, Walls). EXCLUDE the Player layer!")]
    public LayerMask obstacleMask = ~0;

    private float timer = 0f;
    private GameObject currentMonster;

    private void Update()
    {
        if (playerCamera == null)
        {
            playerCamera = Camera.main;
            if (playerCamera == null)
            {
                playerCamera = FindFirstObjectByType<Camera>();
            }

            if (playerCamera == null) return;
        }

        if (currentMonster != null) return;

        timer += Time.deltaTime;
        if (timer >= spawnInterval)
        {
            timer = 0f;
            TrySpawnMonster();
        }
    }

    private void TrySpawnMonster()
    {
        Vector3 spawnPosition;
        if (GetRandomNavMeshPositionInFOV(out spawnPosition))
        {
            currentMonster = Instantiate(monsterPrefab, spawnPosition, Quaternion.identity);

            GazeMonster monsterScript = currentMonster.GetComponent<GazeMonster>();
            if (monsterScript != null && playerCamera != null)
            {
                // CORRECT:
                monsterScript.playerCamera = playerCamera;
            }
            Debug.Log("Spawned monster successfully at " + spawnPosition);
        }
    }

    private bool GetRandomNavMeshPositionInFOV(out Vector3 result)
    {
        result = Vector3.zero;

        // 1. Calculate direction within camera FOV
        float halfFOV = (playerCamera.fieldOfView * playerCamera.aspect * 0.5f) * fovCoverage;
        float randomAngle = Random.Range(-halfFOV, halfFOV);

        Vector3 cameraForward = playerCamera.transform.forward;
        cameraForward.y = 0f;

        // Fallback if camera is pointing directly up or down
        if (cameraForward.sqrMagnitude < 0.01f)
        {
            cameraForward = playerCamera.transform.up;
            cameraForward.y = 0f;
        }
        cameraForward.Normalize();

        Vector3 spawnDirection = Quaternion.Euler(0f, randomAngle, 0f) * cameraForward;
        float distance = Random.Range(minSpawnDistance, maxSpawnDistance);
        Vector3 candidatePoint = playerCamera.transform.position + (spawnDirection * distance);

        // 2. Validate point on NavMesh
        NavMeshHit hit;
        if (!NavMesh.SamplePosition(candidatePoint, out hit, 5.0f, NavMesh.AllAreas))
        {
            Debug.LogWarning("Monster Spawner: Point fell outside baked NavMesh bounds.");
            return false;
        }

        // 3. Line of Sight Check
        Vector3 rayOrigin = playerCamera.transform.position;
        Vector3 rayDirection = (hit.position - rayOrigin).normalized;
        // Subtract 0.3f distance buffer to prevent raycast from hitting the target ground surface itself
        float rayDistance = Vector3.Distance(rayOrigin, hit.position) - 0.3f;

        if (rayDistance > 0f)
        {
            // Ignore Triggers and check against obstacleMask
            if (Physics.Raycast(rayOrigin, rayDirection, out RaycastHit rayHit, rayDistance, obstacleMask, QueryTriggerInteraction.Ignore))
            {
                Debug.LogWarning($"Monster Spawner: Line of sight blocked by '{rayHit.collider.name}'.");
                return false;
            }
        }

        result = hit.position;
        return true;
    }
}