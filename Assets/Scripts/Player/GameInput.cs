using UnityEngine;
using UnityEngine.InputSystem;

public class GameInput : MonoBehaviour
{
    private InputSystem_Actions playerInputActions;


    private void Awake()
    {
        playerInputActions = new InputSystem_Actions();
        playerInputActions.Player.Enable();
    }
    public Vector2 GetMovementVector()
    {
        Vector2 inputVector = playerInputActions.Player.Move.ReadValue<Vector2>();
        inputVector = inputVector.normalized;
        return inputVector;
    }

    public Vector2 GetCameraVector()
    {
        Vector2 inputVector = playerInputActions.Player.Look.ReadValue<Vector2>();
        return inputVector;
    }

    public bool GetJumpPressed()
    {
        return playerInputActions.Player.Jump.WasPressedThisFrame();
    }
}
