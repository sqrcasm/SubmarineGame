using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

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
        // No NetworkManager means we are running the scene single player, so
        // OnNetworkSpawn never fires and this player is always ours.
        if (NetworkManager.Singleton == null)
        {
            TakeLocalControl(true);
        }
    }

    public override void OnNetworkSpawn()
    {
        TakeLocalControl(IsOwner);
    }

    // Only the player we own reads input, drives the camera or hears the world.
    // Everyone else's avatar is a puppet moved by the network transform.
    private void TakeLocalControl(bool isOwned)
    {
        enabled = isOwned;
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

    private void Update()
    {
        HandleMovement();
        HandleCamera();
        HandleCursor();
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

    private void HandleCursor()
    {
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        else if (Mouse.current?.leftButton.wasPressedThisFrame == true && Cursor.lockState != CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
    }
}
