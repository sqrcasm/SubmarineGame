using UnityEngine;

public class Player : MonoBehaviour
{

    [SerializeField] private float walkSpeed = 7f;
    [SerializeField] private GameInput gameInput;

    [SerializeField] private float mouseSensitivity = .1f;

    [SerializeField] private float maxPitch = 85f;

    [SerializeField] private float minPitch = -85f;

    [SerializeField] private float gravityConstant = -9.8f;

    [SerializeField] private float jumpHeight = 1.2f;  

    private float verticalVelocity;
    private CharacterController characterController;

    private Transform camera;

    private float cameraPitch;


    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
        camera = GetComponentInChildren<Camera>().transform;
    }

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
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
        camera.localRotation = Quaternion.Euler(cameraPitch, 0f, 0f);

    }

    private void HandleCursor()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        else if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
    }
}
