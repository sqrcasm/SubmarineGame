using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(GameInput))]
public class Player : NetworkBehaviour
{
    [SerializeField] private float walkSpeed = 7f;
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
    {
        if (characterController.isGrounded)
        {
            verticalVelocity = -2;

            if (gameInput.GetJumpPressed())
            {
                verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravityConstant);
            }
        }

        verticalVelocity += gravityConstant * Time.deltaTime;

        Vector2 inputVector = gameInput.GetMovementVector();
        Vector3 horizontalMove = transform.TransformDirection(new Vector3(inputVector.x, 0f, inputVector.y)) * walkSpeed;
        Vector3 velocity = horizontalMove + Vector3.up * verticalVelocity;
        characterController.Move(velocity * Time.deltaTime);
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