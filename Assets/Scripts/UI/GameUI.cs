using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>
    /// Root of the screen-space UI (one UIDocument, playtest pass C): the minimal HUD (reticle, label-tape tag, subtitle
    /// line, Assist mirror) and the pause/settings plates. Station terminals are world-space CRTs (StationTerminal);
    /// while one has the camera it counts as a modal. Escape hangs up a terminal, steps back in the menus, or pauses.
    /// The panel scales with screen height; Text Size multiplies it.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class GameUI : MonoBehaviour
    {
        public static GameUI Instance { get; private set; }

        [SerializeField] private StyleSheet styleSheet;

        private HudView hud;
        private PauseView pause;
        private PanelSettings runtimePanel;
        private float appliedScale = -1f;

        public bool ModalOpen => StationTerminal.Focused != null || (pause != null && pause.IsOpen);
        public bool PauseOpen => pause != null && pause.IsOpen;
        public bool SettingsOpen => pause != null && pause.SettingsOpen;

        private void Awake()
        {
            // A runtime copy, so Text Size never edits the panel asset.
            UIDocument doc = GetComponent<UIDocument>();
            if (doc.panelSettings != null)
            {
                runtimePanel = Instantiate(doc.panelSettings);
                runtimePanel.name = doc.panelSettings.name + " (runtime)";
                runtimePanel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                runtimePanel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                runtimePanel.match = 1f;
                doc.panelSettings = runtimePanel;
            }
        }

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
            pause = new PauseView(container);
        }

        private void OnDisable()
        {
            hud?.Dispose();
            if (StationTerminal.Focused != null) StationTerminal.Focused.End();
            if (pause != null && pause.IsOpen) pause.Close();
            if (Instance == this) Instance = null;
        }

        private void OnDestroy()
        {
            if (runtimePanel != null) Destroy(runtimePanel);
        }

        public void CloseAll()
        {
            if (StationTerminal.Focused != null) StationTerminal.Focused.End();
            if (pause.IsOpen) pause.Close();
        }

        private void Update()
        {
            DeviceGlyphs.Tick();
            bool escape = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                          || (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);
            if (escape)
            {
                if (StationTerminal.Focused != null) StationTerminal.Focused.End();
                else if (pause.IsOpen) pause.Back();
                else pause.Open();
            }

            pause.Tick();
            hud.Tick(pause.IsOpen, StationTerminal.Focused != null);
            if (runtimePanel != null && !Mathf.Approximately(appliedScale, GameSettings.TextScale))
            {
                appliedScale = GameSettings.TextScale;
                runtimePanel.scale = appliedScale;
            }
        }
    }
}
