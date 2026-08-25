using UnityEngine;

public class Player : MonoBehaviour
{

    [SerializeField] private float walkSpeed = 7f;
    [SerializeField] private GameInput gameInput;

    [SerializeField] private float mouseSensitivity = 1f;

    [SerializeField] private float maxPitch = 85f;

    [SerializeField] private float minPitch = -85f;

    [SerializeField] private float gravityConstant = -9.8f;

    private float verticalVelocity;
    private CharacterController characterController;

    private Transform camera;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
    }

    private void Start()
    {

    }

    private void Update()
    {
        HandleMovement();
        HandleCamera();
    }

    private void HandleMovement()
    {
        Vector2 inputVector = gameInput.GetMovementVector();
        Vector3 moveDir = new Vector3(inputVector.x, 0f, inputVector.y);
        moveDir *= walkSpeed;
        characterController.Move(transform.TransformDirection(moveDir) * Time.deltaTime);
    }

    private void HandleCamera()
    {
        Vector2 inputVector = gameInput.GetCameraVector();
        inputVector *= mouseSensitivity;
        
    }
}
