using UnityEngine;

public class GameInput : MonoBehaviour
{
    private InputSystem_Actions playerInputActions;

    private void Awake()
    {
        EnsureInputInitialized();
    }

    private void OnEnable()
    {
        EnsureInputInitialized();
        playerInputActions.Enable();
    }

    private void OnDisable()
    {
        playerInputActions?.Disable();
    }

    private void EnsureInputInitialized()
    {
        if (playerInputActions == null)
        {
            playerInputActions = new InputSystem_Actions();
        }
    }

    public Vector2 GetMovementVector()
    {
        EnsureInputInitialized();
        return playerInputActions.Player.Move.ReadValue<Vector2>();
    }

    public Vector2 GetCameraVector()
    {
        EnsureInputInitialized();
        return playerInputActions.Player.Look.ReadValue<Vector2>();
    }

    public bool GetJumpPressed()
    {
        EnsureInputInitialized();
        return playerInputActions.Player.Jump.triggered;
    }


    public float GetYAxis()
    {
        EnsureInputInitialized();
        return playerInputActions.Player.AscendDescend.ReadValue<float>();
    }

    public bool GetInventorytoggled()
    {
        EnsureInputInitialized();
        return playerInputActions.Player.Inventory.triggered;
    }

}