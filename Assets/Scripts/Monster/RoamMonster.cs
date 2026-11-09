using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(NetworkObject))]
public class NetcodeMonster : NetworkBehaviour
{
    public enum AIState { Patrol, Chase, Searching, Jumpscaring }

    [Header("Network State")]
    // Automatically synchronizes the AI state from server to all clients
    private NetworkVariable<AIState> currentState = new NetworkVariable<AIState>(
        AIState.Patrol,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    [Header("Detection Settings")]
    public float viewDistance = 15.0f;
    public float viewAngle = 110.0f;
    public LayerMask obstacleMask = ~0;
    public float loseSightTimeout = 3.0f;

    [Header("Patrol & Chase Speeds")]
    public float patrolSpeed = 3.5f;
    public float chaseSpeed = 6.5f;
    public float patrolRadius = 20.0f;
    public float catchDistance = 1.8f;
    public float jumpscareDuration = 2.0f;

    [Header("Audio & Effects")]
    public AudioSource audioSource;
    public AudioClip spotSound;
    public AudioClip jumpscareSound;

    private NavMeshAgent agent;
    private Transform currentTargetPlayer;
    private Vector3 lastKnownPlayerPos;
    private float waitTimer = 0f;
    private float lostSightTimer = 0f;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
    }

    public override void OnNetworkSpawn()
    {
        // Only the server manages AI pathfinding and target tracking
        if (IsServer)
        {
            agent.speed = patrolSpeed;
            SetNewPatrolDestination();
        }
    }

    private void Update()
    {
        // SERVER-AUTHORITATIVE: Clients do not execute AI decision loops
        if (!IsServer) return;

        if (currentState.Value == AIState.Jumpscaring) return;

        // Check vision for the current target or find the closest player
        Transform visiblePlayer = FindClosestVisiblePlayer();

        switch (currentState.Value)
        {
            case AIState.Patrol:
                HandlePatrolState(visiblePlayer);
                break;

            case AIState.Chase:
                HandleChaseState(visiblePlayer);
                break;

            case AIState.Searching:
                HandleSearchingState(visiblePlayer);
                break;
        }
    }

    #region Server AI Logic

    private void HandlePatrolState(Transform visiblePlayer)
    {
        if (visiblePlayer != null)
        {
            StartChase(visiblePlayer);
            return;
        }

        if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance)
        {
            waitTimer += Time.deltaTime;
            if (waitTimer >= 2.0f)
            {
                waitTimer = 0f;
                SetNewPatrolDestination();
            }
        }
    }

    private void HandleChaseState(Transform visiblePlayer)
    {
        if (currentTargetPlayer == null)
        {
            currentState.Value = AIState.Patrol;
            agent.speed = patrolSpeed;
            return;
        }

        float distanceToTarget = Vector3.Distance(transform.position, currentTargetPlayer.position);

        // Catch condition
        if (distanceToTarget <= catchDistance)
        {
            ulong victimClientId = GetPlayerClientId(currentTargetPlayer);
            TriggerJumpscare(victimClientId);
            return;
        }

        if (visiblePlayer != null)
        {
            lostSightTimer = 0f;
            lastKnownPlayerPos = currentTargetPlayer.position;
            agent.SetDestination(lastKnownPlayerPos);
        }
        else
        {
            lostSightTimer += Time.deltaTime;
            agent.SetDestination(lastKnownPlayerPos);

            if (lostSightTimer >= loseSightTimeout)
            {
                currentState.Value = AIState.Searching;
                waitTimer = 0f;
            }
        }
    }

    private void HandleSearchingState(Transform visiblePlayer)
    {
        if (visiblePlayer != null)
        {
            StartChase(visiblePlayer);
            return;
        }

        if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance)
        {
            waitTimer += Time.deltaTime;
            if (waitTimer >= 3.0f)
            {
                currentState.Value = AIState.Patrol;
                agent.speed = patrolSpeed;
                SetNewPatrolDestination();
            }
        }
    }

    private void StartChase(Transform player)
    {
        currentTargetPlayer = player;
        currentState.Value = AIState.Chase;
        agent.speed = chaseSpeed;

        // Play spot sound across all clients
        PlaySpotSoundClientRpc();
    }

    private void SetNewPatrolDestination()
    {
        Vector3 randomDirection = Random.insideUnitSphere * patrolRadius + transform.position;
        if (NavMesh.SamplePosition(randomDirection, out NavMeshHit navHit, patrolRadius, NavMesh.AllAreas))
        {
            agent.SetDestination(navHit.position);
        }
    }

    #endregion

    #region Vision & Player Search

    private Transform FindClosestVisiblePlayer()
    {
        Transform closestPlayer = null;
        float shortestDistance = float.MaxValue;

        // Search through all connected network clients
        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;

            Transform playerTransform = client.PlayerObject.transform;
            Vector3 rayOrigin = transform.position + Vector3.up * 1.5f;
            Vector3 targetPoint = playerTransform.position + Vector3.up * 1.5f;

            float distance = Vector3.Distance(rayOrigin, targetPoint);
            if (distance > viewDistance || distance >= shortestDistance) continue;

            Vector3 directionToTarget = (targetPoint - rayOrigin).normalized;
            if (Vector3.Angle(transform.forward, directionToTarget) > viewAngle * 0.5f) continue;

            if (Physics.Raycast(rayOrigin, directionToTarget, out RaycastHit hit, viewDistance, obstacleMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform == playerTransform || hit.transform.IsChildOf(playerTransform))
                {
                    shortestDistance = distance;
                    closestPlayer = playerTransform;
                }
            }
        }

        return closestPlayer;
    }

    private ulong GetPlayerClientId(Transform playerTransform)
    {
        NetworkObject netObj = playerTransform.GetComponent<NetworkObject>();
        return netObj != null ? netObj.OwnerClientId : 0;
    }

    #endregion

    #region RPCs & Client Synchronization

    [ClientRpc]
    private void PlaySpotSoundClientRpc()
    {
        if (audioSource != null && spotSound != null)
        {
            audioSource.PlayOneShot(spotSound);
        }
    }

    private void TriggerJumpscare(ulong victimClientId)
    {
        currentState.Value = AIState.Jumpscaring;
        agent.isStopped = true;
        agent.enabled = false;

        // Notify clients to play jumpscare locally
        ExecuteJumpscareClientRpc(victimClientId);

        StartCoroutine(ServerDespawnRoutine());
    }

    [ClientRpc]
    private void ExecuteJumpscareClientRpc(ulong victimClientId)
    {
        // Play jumpscare audio for everyone
        if (audioSource != null && jumpscareSound != null)
        {
            audioSource.PlayOneShot(jumpscareSound);
        }

        // Check if THIS client is the victim being jumpscared
        if (NetworkManager.Singleton.LocalClientId == victimClientId)
        {
            // Lock local player movement / Trigger UI overlay here
            Debug.Log("YOU WERE CAUGHT BY THE MONSTER!");
        }
    }

    private IEnumerator ServerDespawnRoutine()
    {
        yield return new WaitForSeconds(jumpscareDuration);

        // Server despawns the NetworkObject across all connected clients
        if (NetworkObject != null && NetworkObject.IsSpawned)
        {
            NetworkObject.Despawn();
        }
    }

    #endregion
}