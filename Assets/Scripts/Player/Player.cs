using Unity.Netcode;
using System.Collections.Generic;
using UnityEngine;
using Unity.Services.Vivox;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(GameInput))]
public class Player : NetworkBehaviour
{
    [SerializeField] private float walkSpeed = 5f;
    [SerializeField] private float mouseSensitivity = .1f;
    [SerializeField] private float maxPitch = 85f;
    [SerializeField] private float minPitch = -85f;
    [SerializeField] private float gravityConstant = -9.8f;
    [SerializeField] private float jumpHeight = 1.2f;

    private float verticalVelocity;
    private CharacterController characterController;
    private GameInput gameInput;

    private Camera playerCamera;
    private AudioListener audioListener;
    private Transform cameraTransform;

    private float cameraPitch;
    private float cameraYaw;

    private bool isDriving;
    private bool isLocalDriver;

    private bool inCabin;
    public bool GetIncabin()
    {
        return inCabin;
    }
    private Transform currentSeatPoint;

    // UNDERWATER ATTRIBUTES

    [SerializeField] private float waterAcceleration = 2f; // How fast you reach top swimming speed
    [SerializeField] private float verticalWaterDrag = 3f;
    [SerializeField] private float horizontalWaterDrag = 3f; // How quickly you coast to a stop

    private Vector3 currentHorizontalMove;
    public bool hasSuit;
    public bool hasRope;
    private bool swimming;


    private readonly HashSet<Collider> activeWaterVolumes = new HashSet<Collider>();
    //tracks how many water colliders the player is in
    private int waterOverlapCount = 0;


    //mass in kg
    private float mass = 72f;

   


    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        gameInput = GetComponent<GameInput>();
        playerCamera = GetComponentInChildren<Camera>();
        audioListener = GetComponentInChildren<AudioListener>();
        cameraTransform = playerCamera.transform;
    }

    private void Start()
    {
        if (NetworkManager.Singleton == null)
        {
            TakeLocalControl(true);
        }
    }

    public override void OnNetworkSpawn()
    {
        TakeLocalControl(IsOwner);
    }

    private void TakeLocalControl(bool isOwned)
    {
        // Keep this script component enabled so LateUpdate() runs on remote instances.
        // Update() already guards owner input with "if (!IsOwner) return;".
        gameInput.enabled = isOwned;
        characterController.enabled = isOwned;
        playerCamera.enabled = isOwned;
        if (audioListener != null) audioListener.enabled = isOwned;

        if (isOwned)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    public void SetDrivingMode(bool driving, Transform seatPoint, bool localDriver)
    {
        isDriving = driving;
        isLocalDriver = localDriver;
        currentSeatPoint = seatPoint;

        // Disable CharacterController while seated
        characterController.enabled = !driving;

        // Disable NetworkTransform while driving so it stops fighting the seat position
        if (TryGetComponent(out Unity.Netcode.Components.NetworkTransform netTransform))
        {
            netTransform.enabled = !driving;
        }

        if (driving && seatPoint != null)
        {
            transform.position = seatPoint.position;
            transform.rotation = seatPoint.rotation;
            cameraYaw = 0f;
            cameraPitch = 0f;
        }
    }

    private void Update()
    {
        if (!IsOwner) return;

        if (!isDriving)
        {
            if (swimming && !inCabin) { SwimmingMechanics(); }
            HandleMovement();
            HandleCamera();
        }
        else
        {
            HandleSeatedCamera();
        }

        HandleCursor();

    }


    private void LateUpdate()
    {
        // Pin the player to the submarine seat across all clients
        if (isDriving && currentSeatPoint != null)
        {
            transform.position = currentSeatPoint.position;

            // Remote players orient with the seat; local player looks via HandleSeatedCamera
            if (!IsOwner)
            {
                transform.rotation = currentSeatPoint.rotation;
            }
        }
    }
    private void HandleMovement()
    {        // 1. Dry Land Gravity & Jumping
        if (!swimming)
        {
            if (characterController.isGrounded)
            {
                verticalVelocity = -2f;
                if (gameInput.GetJumpPressed())
                {
                    verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravityConstant);
                }
            }
        }

        // 2. Horizontal Input Calculation
        Vector2 inputVector = gameInput.GetMovementVector();
        Vector3 targetHorizontalMove = transform.TransformDirection(new Vector3(inputVector.x, 0f, inputVector.y)) * walkSpeed;

        if (swimming)
        {
            // Choose acceleration rate: faster ramp-up when pressing keys, smooth glide when coasting
            float lerpRate = (targetHorizontalMove.sqrMagnitude > 0.01f) ? waterAcceleration : horizontalWaterDrag;

            // Smoothly transition current horizontal speed toward the target speed
            currentHorizontalMove = Vector3.Lerp(currentHorizontalMove, targetHorizontalMove, lerpRate * Time.deltaTime);
        }
        else
        {
            // On dry land, movement remains responsive and instant
            currentHorizontalMove = targetHorizontalMove;
        }

        // 3. Combine and Apply Movement
        verticalVelocity += gravityConstant * Time.deltaTime;
        Vector3 velocity = currentHorizontalMove + Vector3.up * verticalVelocity;
        characterController.Move(velocity * Time.deltaTime);
    }





    private void SwimmingMechanics()
    {
        //up has to be greater than gravity constant + drag
        float upRopeConstant = 15f;
        float downRopeConstant = 5f;
        // float gravityMultiplyer;

        if (hasRope)
        {

            float ySpeed = gameInput.GetYAxis();

            if (!(ySpeed == 0f))
            {
                if (characterController.isGrounded)
                {
                    verticalVelocity = 0f;
                }


                if (ySpeed < 0)
                {
                    verticalVelocity += ySpeed * downRopeConstant * Time.deltaTime;
                }
                else
                {
                    verticalVelocity += ySpeed * upRopeConstant * Time.deltaTime;
                }
            }
            else
            {
                if (characterController.isGrounded)
                {
                    verticalVelocity = -2f;
                }
            }
            // This continuously pulls verticalVelocity toward 0 at a rate proportional to current speed, allowing for drag and inertia
            verticalVelocity = Mathf.Lerp(verticalVelocity, 0f, verticalWaterDrag * Time.deltaTime);
        }
    }

    //change properties when 1st entering
    public void HandleSwimEnter(Collider waterCollider)
    {
        if (waterCollider != null)
        {
            activeWaterVolumes.Add(waterCollider);
            waterOverlapCount = activeWaterVolumes.Count;
            EvaluateEnvironmentState();
        }
    }
    //reset properties when out of water
    public void HandleSwimOut(Collider waterCollider)
    {
        if (waterCollider != null)
        {
            activeWaterVolumes.Remove(waterCollider);
            waterOverlapCount = Mathf.Max(0, activeWaterVolumes.Count);
            EvaluateEnvironmentState();
        }
    }
    //used to recheck water collision after exiting driving state
    public void ReevaluateWaterOverlaps()
    {
        activeWaterVolumes.Clear();

        if (TryGetComponent(out CharacterController cc))
        {
            Vector3 point1 = transform.position + cc.center + Vector3.up * (cc.height / 2f - cc.radius);
            Vector3 point2 = transform.position + cc.center - Vector3.up * (cc.height / 2f - cc.radius);

            // ~0 checks ALL layers, and QueryTriggerInteraction.Collide makes sure triggers are included
            Collider[] overlaps = Physics.OverlapCapsule(
                point1,
                point2,
                cc.radius,
                ~0,
                QueryTriggerInteraction.Collide
            );

            foreach (Collider col in overlaps)
            {
                // If the collider has your WaterVolume script attached, add it
                if (col.TryGetComponent(out WaterScript water))
                {
                    activeWaterVolumes.Add(col);
                }
            }
            waterOverlapCount = activeWaterVolumes.Count;
        }
    }

    public void SetInCabin(bool insideCabin)
    {
        inCabin = insideCabin;

        // Reset velocities on transition to avoid PhysX snagging on floor colliders
        if (inCabin)
        {
            verticalVelocity = 0f;
            currentHorizontalMove = Vector3.zero;
        }

        EvaluateEnvironmentState();
    }

    private void EvaluateEnvironmentState()
    {
        // Seated / Driving takes top priority
        if (isDriving)
        {
            ForceExitSwim();
            return;
        }

        // Cabin volume overrides surrounding water triggers
        if (inCabin)
        {
            swimming = false;
            walkSpeed = 5f;
            gravityConstant = -9.8f;
            return;
        }

        // Submerged in water and outside the cabin -> Enable swim physics
        if (waterOverlapCount > 0)
        {
            swimming = true;
            gravityConstant = -8f;
            walkSpeed = 3f;
            return;
        }

        // Default: Dry land
        ForceExitSwim();
    }

    public void ForceExitSwim()
    {
        swimming = false;
        walkSpeed = 5f;
        gravityConstant = -9.8f;
    }
    private void HandleCamera()
    {
        Vector2 inputVector = gameInput.GetCameraVector();
        inputVector *= mouseSensitivity;

        transform.Rotate(Vector3.up * inputVector.x);

        cameraPitch = Mathf.Clamp(cameraPitch - inputVector.y, minPitch, maxPitch);
        cameraTransform.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);
    }

    private void HandleSeatedCamera()
    {
        Vector2 inputVector = gameInput.GetCameraVector();
        inputVector *= mouseSensitivity;

        cameraYaw += inputVector.x;
        cameraPitch = Mathf.Clamp(cameraPitch - inputVector.y, minPitch, maxPitch);

        transform.rotation = currentSeatPoint.rotation * Quaternion.Euler(0f, cameraYaw, 0f);
        cameraTransform.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);
    }

    // Add event subscriptions in Player.cs:
    private void OnEnable()
    {
        InventoryManager.OnInventoryToggle += HandleInventoryToggle;
    }

    private void OnDisable()
    {
        InventoryManager.OnInventoryToggle -= HandleInventoryToggle;
    }

    private void HandleInventoryToggle(bool isInventoryOpen)
    {
        if (!IsOwner) return;

        // Disables/Enables all movement & camera inputs on this player's GameInput
        gameInput.SetGameplayInputsEnabled(!isInventoryOpen);
    }

    private void HandleCursor()
    {
        // Ignore Esc/click cursor toggling while inventory menu is active
        if (InventoryManager.Instance != null && InventoryManager.Instance.IsOpen) return;

        // Esc key unlocks mouse cursor
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        // Left-click re-locks mouse into gameplay (when inventory is closed)
        else if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }
}