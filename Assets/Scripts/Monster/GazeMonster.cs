using System.Collections;
using UnityEngine;

public class GazeMonster : MonoBehaviour
{
    [Header("Detection Settings")]
    [Tooltip("Target player camera.")]
    public Transform playerCamera;
    [Tooltip("Maximum dot product threshold to consider as 'in vision' (e.g., 0.6 is ~53 degrees).")]
    public float viewAngleThreshold = 0.6f;
    [Tooltip("Layer mask for line of sight raycasting (include walls/environment).")]
    public LayerMask obstacleMask;

    [Header("Behavior Settings")]
    [Tooltip("Distance player must reach while maintaining eye contact to despawn the monster.")]
    public float despawnDistance = 2.5f;
    [Tooltip("Delay in seconds before attacking after the player breaks eye contact.")]
    public float breakGazeGracePeriod = 0.35f;

    [Header("Attack Settings")]
    public float lungeSpeed = 30.0f;
    public float jumpscareDistance = 0.6f;

    [Header("Audio & Effects")]
    public AudioSource audioSource;
    public AudioClip spawnSound;
    public AudioClip lungeSound;

    private enum MonsterState { Active, GracePeriod, Lunging }
    private MonsterState currentState = MonsterState.Active;
    private float graceTimer = 0f;

    private void Start()
    {
        if (playerCamera == null && Camera.main != null)
        {
            playerCamera = Camera.main.transform;
        }

        if (audioSource != null && spawnSound != null)
        {
            audioSource.PlayOneShot(spawnSound);
        }
    }

    private void Update()
    {
        switch (currentState)
        {
            case MonsterState.Active:
                HandleActiveState();
                break;

            case MonsterState.GracePeriod:
                HandleGraceState();
                break;

            case MonsterState.Lunging:
                HandleLungeState();
                break;
        }
    }

    private void HandleActiveState()
    {
        float distanceToPlayer = Vector3.Distance(transform.position, playerCamera.position);
        bool isLookedAt = IsPlayerLookingAtMonster();

        if (isLookedAt)
        {
            // Face the player while being looked at
            Vector3 lookDirection = playerCamera.position - transform.position;
            lookDirection.y = 0; // Keep horizontal
            if (lookDirection != Vector3.zero)
                transform.rotation = Quaternion.LookRotation(lookDirection);

            // Despawn condition
            if (distanceToPlayer <= despawnDistance)
            {
                Despawn();
            }
        }
        else
        {
            // Player looked away -> enter grace period
            currentState = MonsterState.GracePeriod;
            graceTimer = breakGazeGracePeriod;
        }
    }

    private void HandleGraceState()
    {
        // If player looks back in time, return to Active
        if (IsPlayerLookingAtMonster())
        {
            currentState = MonsterState.Active;
            return;
        }

        graceTimer -= Time.deltaTime;
        if (graceTimer <= 0f)
        {
            StartLunge();
        }
    }

    private void HandleLungeState()
    {
        // Move directly to camera face position
        transform.position = Vector3.MoveTowards(transform.position, playerCamera.position, lungeSpeed * Time.deltaTime);

        if (Vector3.Distance(transform.position, playerCamera.position) <= jumpscareDistance)
        {
            TriggerJumpscare();
        }
    }

    private bool IsPlayerLookingAtMonster()
    {
        Vector3 directionToMonster = (transform.position - playerCamera.position).normalized;
        float dot = Vector3.Dot(playerCamera.forward, directionToMonster);

        // Check if inside field of view
        if (dot >= viewAngleThreshold)
        {
            // Check line of sight
            if (Physics.Raycast(playerCamera.position, directionToMonster, out RaycastHit hit, Mathf.Infinity, ~0, QueryTriggerInteraction.Ignore))
            {
                // Verify hit object is this monster (or a child collider of this monster)
                return hit.transform == transform || hit.transform.IsChildOf(transform);
            }
        }

        return false;
    }

    private void StartLunge()
    {
        currentState = MonsterState.Lunging;
        if (audioSource != null && lungeSound != null)
        {
            audioSource.PlayOneShot(lungeSound);
        }
    }

    private void Despawn()
    {
        Destroy(gameObject);
    }

    private void TriggerJumpscare()
    {
        // Disable script to prevent loop
        enabled = false;

        // Execute death UI, full screen effect, or scene reload here
        Debug.Log("JUMPSCARE TRIGGERED!");
    }
}