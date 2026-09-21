using System.Collections;
using UnityEngine;

public class GazeMonster : MonoBehaviour
{
    [Header("Detection Settings")]
    public Camera playerCamera;
    [Tooltip("Layers that block line-of-sight (Walls, Environment). EXCLUDE Player layer!")]
    public LayerMask obstacleMask = ~0;

    [Header("Movement & Despawn Settings")]
    public float stalkSpeed = 6.0f;
    [Tooltip("Ground distance needed to safely despawn while staring at the monster.")]
    public float despawnDistance = 2.5f;

    [Header("Jumpscare Settings")]
    [Tooltip("Distance threshold where monster will attack automatically if unobserved.")]
    public float jumpscareDistance = 1.8f;
    public float jumpscareDuration = 1.5f;

    [Header("Audio")]
    public AudioSource audioSource;
    public AudioClip spawnSound;
    public AudioClip jumpscareSound;

    private enum MonsterState { Stalking, Frozen, Jumpscaring }
    private MonsterState currentState = MonsterState.Stalking;
    private Collider monsterCollider;

    // Tracks if the player spied the monster safely BEFORE it snuck close
    private bool canBeSafelyDespawned = false;

    private void Start()
    {
        if (playerCamera == null)
        {
            playerCamera = Camera.main;
            if (playerCamera == null)
            {
                playerCamera = FindAnyObjectByType<Camera>();
            }
        }

        monsterCollider = GetComponentInChildren<Collider>();

        if (audioSource != null && spawnSound != null)
        {
            audioSource.PlayOneShot(spawnSound);
        }
    }

    private void Update()
    {
        if (currentState == MonsterState.Jumpscaring || playerCamera == null) return;

        // 1. Calculate 2D ground distance
        Vector3 monsterGroundPos = new Vector3(transform.position.x, 0, transform.position.z);
        Vector3 playerGroundPos = new Vector3(playerCamera.transform.position.x, 0, playerCamera.transform.position.z);
        float groundDistance = Vector3.Distance(monsterGroundPos, playerGroundPos);

        // 2. Absolute Jumpscare: If monster touches the player, scare instantly
        if (groundDistance <= jumpscareDistance)
        {
            TriggerJumpscare();
            return;
        }

        bool isLookedAt = IsPlayerLookingAtMonster();

        if (isLookedAt)
        {
            currentState = MonsterState.Frozen;

            // Face the player
            Vector3 lookDirection = playerCamera.transform.position - transform.position;
            lookDirection.y = 0;
            if (lookDirection != Vector3.zero)
            {
                transform.rotation = Quaternion.LookRotation(lookDirection);
            }

            // Spotting check: Player is maintaining gaze from a safe distance outside despawn range
            if (groundDistance > despawnDistance)
            {
                canBeSafelyDespawned = true;
            }

            // Player reached despawn distance while looking at it
            if (groundDistance <= despawnDistance)
            {
                if (canBeSafelyDespawned)
                {
                    // SAFE DESPAWN: Player spotted it from far away and walked up to it
                    Despawn();
                }
                else
                {
                    // PUNISHMENT JUMPSCARE: Monster snuck into despawn range while player was turned away, 
                    // and player turned back fast to look at it!
                    TriggerJumpscare();
                }
            }
        }
        else
        {
            // Player broke eye contact! Reset safe despawn capability
            canBeSafelyDespawned = false;
            currentState = MonsterState.Stalking;

            // Advance toward player
            Vector3 targetPosition = new Vector3(playerCamera.transform.position.x, transform.position.y, playerCamera.transform.position.z);
            transform.position = Vector3.MoveTowards(transform.position, targetPosition, stalkSpeed * Time.deltaTime);

            Vector3 moveDirection = playerCamera.transform.position - transform.position;
            moveDirection.y = 0;
            if (moveDirection != Vector3.zero)
            {
                transform.rotation = Quaternion.LookRotation(moveDirection);
            }
        }
    }

    private bool IsPlayerLookingAtMonster()
    {
        if (monsterCollider == null)
        {
            monsterCollider = GetComponentInChildren<Collider>();
            if (monsterCollider == null) return false;
        }

        if (playerCamera == null) return false;

        Plane[] cameraPlanes = GeometryUtility.CalculateFrustumPlanes(playerCamera);
        if (!GeometryUtility.TestPlanesAABB(cameraPlanes, monsterCollider.bounds))
        {
            return false;
        }

        Vector3 targetPoint = monsterCollider.bounds.center;
        Vector3 originPoint = playerCamera.transform.position + (playerCamera.transform.forward * 0.3f);
        Vector3 direction = (targetPoint - originPoint).normalized;
        float distance = Vector3.Distance(originPoint, targetPoint);

        if (Physics.Raycast(originPoint, direction, out RaycastHit hit, distance + 2.0f, obstacleMask, QueryTriggerInteraction.Collide))
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform))
            {
                return true;
            }
        }

        return false;
    }

    private void TriggerJumpscare()
    {
        currentState = MonsterState.Jumpscaring;
        StartCoroutine(JumpscareRoutine());
    }

    private IEnumerator JumpscareRoutine()
    {
        Vector3 scarePosition = playerCamera.transform.position + (playerCamera.transform.forward * 0.8f);
        scarePosition.y = playerCamera.transform.position.y - 0.4f;
        transform.position = scarePosition;
        transform.LookAt(playerCamera.transform.position);

        if (audioSource != null && jumpscareSound != null)
        {
            audioSource.PlayOneShot(jumpscareSound);
        }

        yield return new WaitForSeconds(jumpscareDuration);

        Despawn();
    }

    private void Despawn()
    {
        Destroy(gameObject);
    }
}