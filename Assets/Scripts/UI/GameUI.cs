using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>
    /// Root of the screen-space UI (one UIDocument, playtest pass C): the minimal HUD (reticle, label-tape tag, subtitle
    /// line, Assist mirror) and the pause/settings plates. Station terminals are world-space CRTs (StationTerminal);
    /// while one has the camera it counts as a modal. Escape hangs up a terminal, steps back in the menus, or pauses.
    /// The panel scales with screen height; Text Size multiplies it. The diver's manual (BookView, D-157) opens from the
    /// lectern by the gangway or the pause plate and is this player's alone: in a crew nothing else stops.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class GameUI : MonoBehaviour
    {
        public static GameUI Instance { get; private set; }

        [SerializeField] private StyleSheet styleSheet;

        private HudView hud;
        private PauseView pause;
        private BookView book;
        private PanelSettings runtimePanel;
        private float appliedScale = -1f;

        public bool ModalOpen => StationTerminal.Focused != null || (pause != null && pause.IsOpen) || BookOpen;
        public bool PauseOpen => pause != null && pause.IsOpen;
        public bool SettingsOpen => pause != null && pause.SettingsOpen;
        public bool BookOpen => book != null && book.IsOpen;
        /// <summary>The manual's spread on show (-1 when it is shut), and whether a leaf is turning.</summary>
        public int BookSpread => BookOpen ? book.Spread : -1;
        public bool BookTurning => BookOpen && book.Turning;

        /// <summary>Opens the diver's manual (the lectern, the pause plate), at the spread it was left on.</summary>
        public void OpenBook()
        {
            if (book == null || StationTerminal.Focused != null || book.ClosedThisFrame) return;
            book.Open();
        }

        public void CloseBook() => book?.Close();

        /// <summary>Turns the open manual one spread (+1/-1), as its keys do.</summary>
        public bool TurnBook(int direction) => BookOpen && book.Turn(direction);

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
            book = new BookView(container);
        }

        private void OnDisable()
        {
            hud?.Dispose();
            if (StationTerminal.Focused != null) StationTerminal.Focused.End();
            if (book != null && book.IsOpen) book.Close();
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
            if (book.IsOpen) book.Close();
            if (pause.IsOpen) pause.Close();
        }

        private void Update()
        {
            DeviceGlyphs.Tick();
            bool escape = (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                          || (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);
            if (escape)
            {
                if (book.IsOpen) book.Close();
                else if (StationTerminal.Focused != null) StationTerminal.Focused.End();
                else if (pause.IsOpen) pause.Back();
                else pause.Open();
            }

            // The open book has the keys; the pause plate under it (opened from its MANUAL row) waits.
            if (book.IsOpen) book.Tick();
            else pause.Tick();
            hud.Tick(pause.IsOpen || book.IsOpen, StationTerminal.Focused != null);
            if (runtimePanel != null && !Mathf.Approximately(appliedScale, GameSettings.TextScale))
            {
                appliedScale = GameSettings.TextScale;
                runtimePanel.scale = appliedScale;
            }
        }
    }
}
