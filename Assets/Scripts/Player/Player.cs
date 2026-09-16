using Unity.Netcode;
using UnityEngine;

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
    private Transform currentSeatPoint;

    // UNDERWATER ATTRIBUTES


    //implemented later in HandleSwim

    [SerializeField] private float waterAcceleration = 2f; // How fast you reach top swimming speed
    [SerializeField] private float verticalWaterDrag = 3f;
    [SerializeField] private float horizontalWaterDrag = 3f; // How quickly you coast to a stop

    private Vector3 currentHorizontalMove;
    public bool hasSuit;
    public bool hasRope;
    private bool swimming;
    public bool inCabin;

    private int swimCount = 0;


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
            if (swimming) { SwimmingMechanics(); }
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

    //change properties when 1st entering
    public void HandleSwimEnter()
    {
        swimming = true;
        gravityConstant = -8f;
        walkSpeed = 3f;
        swimCount++;
    }

    private void HandleMovement()
    {
        // 1. Dry Land Gravity & Jumping
        if (!swimming||inCabin)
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

        if (swimming&&!inCabin)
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
        if (inCabin) return;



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


    //reset properties when out of water
    public void HandleSwimOut()
    {
        swimCount--;
        if (swimCount == 0 || inCabin)
        {
            if(swimCount == 0) swimming = false;


            walkSpeed = 5f;


            mouseSensitivity = .1f;


            gravityConstant = -9.8f;


            jumpHeight = 0.6f;
        }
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

    private void HandleCursor()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        else if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
    }
}