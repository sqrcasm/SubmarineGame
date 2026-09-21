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

    private float timer = 0f;
    private GameObject currentMonster;

    private void Start()
    {
        if (playerCamera == null)
        {
            playerCamera = Camera.main;
        }
    }
    private void Update()
    {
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
            if (monsterScript != null)
            {
                monsterScript.playerCamera = playerCamera.transform;
            }
        }
    }

    private bool GetRandomNavMeshPositionInFOV(out Vector3 result)
    {
        // Calculate max horizontal angle based on camera FOV
        float halfFOV = (playerCamera.fieldOfView * playerCamera.aspect * 0.5f) * fovCoverage;
        float randomAngle = Random.Range(-halfFOV, halfFOV);

        // Get horizontal forward vector
        Vector3 cameraForward = playerCamera.transform.forward;
        cameraForward.y = 0f;
        cameraForward.Normalize();

        // Rotate the direction vector by the random angle
        Vector3 spawnDirection = Quaternion.Euler(0f, randomAngle, 0f) * cameraForward;
        float distance = Random.Range(minSpawnDistance, maxSpawnDistance);

        Vector3 candidatePoint = playerCamera.transform.position + (spawnDirection * distance);

        // Validate point on NavMesh
        NavMeshHit hit;
        if (NavMesh.SamplePosition(candidatePoint, out hit, 4.0f, NavMesh.AllAreas))
        {
            // Verify line of sight from camera to point (prevents spawning behind walls inside FOV)
            Vector3 rayOrigin = playerCamera.transform.position;
            Vector3 rayDirection = (hit.position - rayOrigin).normalized;

            if (!Physics.Raycast(rayOrigin, rayDirection, Vector3.Distance(rayOrigin, hit.position)))
            {
                result = hit.position;
                return true;
            }
        }

        result = Vector3.zero;
        return false;
    }
}