using UnityEngine;
using UnityEngine.InputSystem;

namespace SubGame
{
    /// <summary>
    /// Reads the SubGameControls action asset for the local player. Values are polled by the controllers each frame;
    /// "pressed this frame" helpers use WasPressedThisFrame so nothing allocates. Tests can inject values via Override*.
    /// </summary>
    public class DiverInput : MonoBehaviour
    {
        [SerializeField] private InputActionAsset actions;

        private InputAction move, look, jump, sprint, interact, drop, ascend, descend, pause, wrist, flare;
        private InputAction throttle, yaw, pitch, vertical, lights, exitSeat, sonar, releaseClamps;

        public Vector2? OverrideMove { get; set; }

        public Vector2 Move => OverrideMove ?? Read2(move);
        public Vector2 Look => Read2(look);
        public bool JumpPressed => Pressed(jump);
        public bool SprintHeld => Held(sprint);
        public bool InteractPressed => Pressed(interact);
        public bool DropPressed => Pressed(drop);
        public bool AscendHeld => Held(ascend);
        public bool DescendHeld => Held(descend);
        public bool PausePressed => Pressed(pause);
        /// <summary>Held to raise the left forearm and read the bail-out bottle's wrist gauge (milestone 3).</summary>
        public bool WristHeld => Held(wrist);
        /// <summary>Milestone 4: strike a flare from the pouch.</summary>
        public bool FlarePressed => Pressed(flare);

        public float Throttle => Read1(throttle);
        public float Yaw => Read1(yaw);
        public float Pitch => Read1(pitch);
        public float Vertical => Read1(vertical);
        public bool LightsPressed => Pressed(lights);
        public bool ExitSeatPressed => Pressed(exitSeat);
        public bool SonarPressed => Pressed(sonar);
        public bool ReleaseClampsHeld => Held(releaseClamps);
        public bool ReleaseClampsPressed => Pressed(releaseClamps);

        public InputActionAsset Actions => actions;

        /// <summary>True when the last look input came from a gamepad stick (scaled per second instead of per pixel).</summary>
        public bool LookIsGamepad => look != null && look.activeControl != null && look.activeControl.device is Gamepad;

        private void Awake()
        {
            if (actions == null) return;
            // Each player owns its own copy so enabling/disabling never affects another local player or a UI module.
            actions = Instantiate(actions);
            move = actions.FindAction("Player/Move", true);
            look = actions.FindAction("Player/Look", true);
            jump = actions.FindAction("Player/Jump", true);
            sprint = actions.FindAction("Player/Sprint", true);
            interact = actions.FindAction("Player/Interact", true);
            drop = actions.FindAction("Player/Drop", true);
            ascend = actions.FindAction("Player/Ascend", true);
            descend = actions.FindAction("Player/Descend", true);
            pause = actions.FindAction("Player/Pause", true);
            wrist = actions.FindAction("Player/Wrist", false);
            flare = actions.FindAction("Player/Flare", false);
            throttle = actions.FindAction("Submarine/Throttle", true);
            yaw = actions.FindAction("Submarine/Yaw", true);
            pitch = actions.FindAction("Submarine/Pitch", true);
            vertical = actions.FindAction("Submarine/Vertical", true);
            lights = actions.FindAction("Submarine/Lights", true);
            exitSeat = actions.FindAction("Submarine/Exit", true);
            sonar = actions.FindAction("Submarine/Sonar", true);
            releaseClamps = actions.FindAction("Submarine/ReleaseClamps", true);
        }

        private void OnEnable()
        {
            if (actions != null) actions.Enable();
        }

        private void OnDisable()
        {
            if (actions != null) actions.Disable();
        }

        private void OnDestroy()
        {
            if (actions != null) Destroy(actions);
        }

        private static Vector2 Read2(InputAction a) => a != null ? a.ReadValue<Vector2>() : Vector2.zero;
        private static float Read1(InputAction a) => a != null ? a.ReadValue<float>() : 0f;
        private static bool Pressed(InputAction a) => a != null && a.WasPressedThisFrame();
        private static bool Held(InputAction a) => a != null && a.IsPressed();

        public static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
