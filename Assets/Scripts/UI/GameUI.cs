using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>
    /// Root of the in-game UI (one UIDocument): HUD, station terminals and the pause menu. Escape closes the top-most
    /// modal or opens the pause menu.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class GameUI : MonoBehaviour
    {
        public static GameUI Instance { get; private set; }

        [SerializeField] private StyleSheet styleSheet;

        private HudView hud;
        private TerminalView terminal;
        private PauseView pause;

        public bool ModalOpen => (terminal != null && terminal.IsOpen) || (pause != null && pause.IsOpen);

        private void OnEnable()
        {
            Instance = this;
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            if (styleSheet != null) root.styleSheets.Add(styleSheet);
            var container = new VisualElement { pickingMode = PickingMode.Ignore };
            container.AddToClassList("sg-root");
            container.AddToClassList("sg-vars");
            root.Add(container);
            hud = new HudView(container);
            terminal = new TerminalView(container);
            pause = new PauseView(container);
        }

        private void OnDisable()
        {
            hud?.Dispose();
            terminal?.Dispose();
            if (pause != null && pause.IsOpen) pause.Close();
            if (Instance == this) Instance = null;
        }

        public void CloseAll()
        {
            if (terminal.IsOpen) terminal.Close();
            if (pause.IsOpen) pause.Close();
        }

        public void OpenTerminal(StationTerminal station)
        {
            if (pause.IsOpen) return;
            terminal.Open(station);
        }

        private void Update()
        {
            bool escape = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                          || (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);
            if (escape)
            {
                if (terminal.IsOpen) terminal.Close();
                else if (pause.IsOpen) pause.Close();
                else pause.Open();
            }

            terminal.Tick();
            hud.Tick(ModalOpen);
        }
    }
}
