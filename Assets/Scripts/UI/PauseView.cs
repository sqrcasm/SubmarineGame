using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>
    /// Escape menu as a stamped iron plate over the dimmed world (playtest pass C, PT-016, UI-001). Solo play really
    /// pauses (time and audio stop); in co-op the crew keeps diving. Settings: Comfort, Controls, Audio, Display and
    /// Assist pages. One focus model for mouse, keys and pad (<see cref="PlateMenu"/>).
    /// </summary>
    public sealed class PauseView
    {
        private enum Page { Pause, Settings }

        private static readonly string[] Tabs = { "COMFORT", "CONTROLS", "AUDIO", "DISPLAY", "ASSIST" };

        private readonly VisualElement shade;
        private readonly VisualElement pausePlate, settingsPlate;
        private readonly Label pauseMode, pauseHint, settingsHint, settingsDescription;
        private readonly PlateMenu pauseMenu, settingsMenu;
        private readonly Label[] tabLabels = new Label[Tabs.Length];
        private Page page;
        private int tab;
        private bool confirmReset;
        private float confirmResetAt;
        /// <summary>The wait between arming and confirming NEW EXPEDITION, as at the terminals (D-94).</summary>
        private const float ConfirmMinGap = 0.5f;
        private bool pausedTime;
        private float savedTimeScale = 1f;
        private float repeatAt;
        private int repeatDir;

        public bool IsOpen { get; private set; }
        public bool SettingsOpen => IsOpen && page == Page.Settings;

        public PauseView(VisualElement parent)
        {
            shade = UiBuild.Div(parent, "shade sg-hidden");

            pausePlate = Plate(shade, 640f);
            UiBuild.Text(pausePlate, "SURFACE INTERVAL", "eyebrow");
            UiBuild.Text(pausePlate, "PAUSED", "title");
            UiBuild.Div(pausePlate, "rule");
            VisualElement pauseRows = UiBuild.Div(pausePlate);
            UiBuild.Div(pausePlate, "rule");
            pauseMode = UiBuild.Text(pausePlate, string.Empty, "hint");
            pauseHint = UiBuild.Text(pausePlate, string.Empty, "hint");
            pauseMenu = new PlateMenu(pauseRows, null);

            settingsPlate = Plate(shade, 1180f);
            UiBuild.Text(settingsPlate, "SETTINGS", "eyebrow");
            VisualElement tabs = UiBuild.Div(settingsPlate, "tabs");
            for (int i = 0; i < Tabs.Length; i++)
            {
                int index = i;
                tabLabels[i] = UiBuild.Text(tabs, Tabs[i], "tab");
                tabLabels[i].RegisterCallback<PointerDownEvent>(_ => SetTab(index));
            }

            UiBuild.Div(settingsPlate, "rule");
            VisualElement settingsRows = UiBuild.Div(settingsPlate);
            UiBuild.Div(settingsPlate, "rule");
            settingsDescription = UiBuild.Text(settingsPlate, string.Empty, "body");
            settingsHint = UiBuild.Text(settingsPlate, string.Empty, "hint");
            settingsMenu = new PlateMenu(settingsRows, settingsDescription);
            UiBuild.Show(settingsPlate, false);
        }

        private static VisualElement Plate(VisualElement parent, float width)
        {
            VisualElement p = UiBuild.Div(parent, "plate");
            p.style.width = width;
            foreach (string corner in new[] { "tl", "tr", "bl", "br" }) UiBuild.Div(p, "rivet rivet--" + corner);
            return p;
        }

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            confirmReset = false;
            ShowPage(Page.Pause);
            UiBuild.Show(shade, true);
            UIState.PushBlock();
            AudioDirector.PlayUI(SfxId.UiOpen);
            bool solo = Solo();
            if (solo)
            {
                savedTimeScale = Time.timeScale;
                Time.timeScale = 0f;
                AudioListener.pause = true;
                pausedTime = true;
            }

            pauseMode.text = solo ? "SOLO: THE WORLD IS PAUSED." : "CO-OP: YOUR CREW KEEPS DIVING.";
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            UiBuild.Show(shade, false);
            UIState.PopBlock();
            if (pausedTime)
            {
                Time.timeScale = savedTimeScale <= 0f ? 1f : savedTimeScale;
                AudioListener.pause = false;
                pausedTime = false;
            }

            AudioDirector.PlayUI(SfxId.UiClose);
        }

        /// <summary>Escape: settings go back to the pause plate, the pause plate closes.</summary>
        public void Back()
        {
            if (page == Page.Settings) ShowPage(Page.Pause);
            else Close();
        }

        private static bool Solo()
        {
            NetworkManager nm = NetworkManager.Singleton;
            return nm == null || !nm.IsListening || (nm.IsHost && nm.ConnectedClientsIds.Count <= 1);
        }

        private void ShowPage(Page p)
        {
            page = p;
            UiBuild.Show(pausePlate, p == Page.Pause);
            UiBuild.Show(settingsPlate, p == Page.Settings);
            if (p == Page.Pause) BuildPause();
            else SetTab(tab);
            RefreshHints();
        }

        private void RefreshHints()
        {
            pauseHint.text = $"[{DeviceGlyphs.Move}] MOVE    [{DeviceGlyphs.Confirm}] SELECT    [{DeviceGlyphs.Back}] RESUME";
            settingsHint.text = $"[{DeviceGlyphs.Tabs}] TAB    [{DeviceGlyphs.Move}] MOVE    [{DeviceGlyphs.Adjust}] ADJUST    [{DeviceGlyphs.Back}] BACK";
        }

        private void BuildPause()
        {
            bool host = NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;
            pauseMenu.SetRows(new List<PlateMenu.Row>
            {
                new PlateMenu.ActionRow { Label = "RESUME", OnSelect = Close },
                new PlateMenu.ActionRow { Label = "SETTINGS", OnSelect = () => ShowPage(Page.Settings) },
                // The diver's manual opens over the plate; closing it comes back here (D-157).
                new PlateMenu.ActionRow { Label = "MANUAL", OnSelect = () => { if (GameUI.Instance != null) GameUI.Instance.OpenBook(); } },
                new PlateMenu.ActionRow
                {
                    Label = confirmReset ? "CONFIRM: WIPE THE LEDGER" : "NEW EXPEDITION", Enabled = () => host,
                    OnSelect = () =>
                    {
                        if (!confirmReset)
                        {
                            confirmReset = true;
                            confirmResetAt = Time.unscaledTime;
                            BuildPause();
                            return;
                        }

                        // A double-click's second click lands on the rebuilt row: like the terminals' confirmations (D-94),
                        // the confirming press must come a moment after the arming one (milestone 1, pass 3).
                        if (Time.unscaledTime - confirmResetAt < ConfirmMinGap) return;
                        GameSession session = GameSession.Instance;
                        if (session != null) session.RequestResetSave();
                        Close();
                    },
                },
                new PlateMenu.ActionRow { Label = "QUIT TO DESKTOP", OnSelect = Quit },
            }, confirmReset ? 3 : 0);
        }

        private void SetTab(int index)
        {
            tab = (index + Tabs.Length) % Tabs.Length;
            for (int i = 0; i < tabLabels.Length; i++) tabLabels[i].EnableInClassList("tab--on", i == tab);
            settingsMenu.SetRows(TabRows(tab));
        }

        private static string Percent(float v) => Mathf.RoundToInt(v * 100f).ToString("000") + " %";

        private static IEnumerable<PlateMenu.Row> TabRows(int tab)
        {
            switch (tab)
            {
                case 0:
                    yield return new PlateMenu.SliderRow { Label = "HEAD BOB", Get = () => GameSettings.HeadBob, Set = GameSettings.SetHeadBob, Format = Percent,
                        Description = "HEAD BOB  Follows your footsteps, lowest at heel strike. 0 % keeps the camera level." };
                    yield return new PlateMenu.SliderRow { Label = "CAMERA SHAKE", Get = () => GameSettings.CameraShake, Set = GameSettings.SetCameraShake, Format = Percent,
                        Description = "CAMERA SHAKE  Impacts, engine rumble and landings. 0 % turns them off." };
                    yield return new PlateMenu.SliderRow { Label = "FIELD OF VIEW", Get = () => GameSettings.FieldOfView, Set = GameSettings.SetFieldOfView, Min = 70f, Max = 110f, Step = 0.125f,
                        Format = v => Mathf.RoundToInt(v).ToString("000") + " °", Description = "FIELD OF VIEW  Horizontal, at 16:9. Wider screens keep the vertical angle and see more at the sides." };
                    yield return new PlateMenu.ToggleRow { Label = "CRT SCANLINES", Get = () => GameSettings.CrtScanlines, Set = GameSettings.SetCrtScanlines,
                        Description = "CRT SCANLINES  The dark lines across terminal screens." };
                    yield return new PlateMenu.ToggleRow { Label = "CRT CURVATURE", Get = () => GameSettings.CrtCurvature, Set = GameSettings.SetCrtCurvature,
                        Description = "CRT CURVATURE  Bends the terminal image like curved glass." };
                    yield return new PlateMenu.ToggleRow { Label = "SCREEN FLICKER", Get = () => GameSettings.ScreenFlicker, Set = GameSettings.SetScreenFlicker,
                        Description = "SCREEN FLICKER  A faint brightness flutter on terminal screens. Off by default." };
                    yield return new PlateMenu.ToggleRow { Label = "CHROMATIC ABERRATION", Get = () => GameSettings.ChromaticAberration, Set = GameSettings.SetChromaticAberration,
                        Description = "CHROMATIC ABERRATION  Colour fringes at the edges of terminal screens. Off by default." };
                    yield return new PlateMenu.SliderRow { Label = "TEXT SIZE", Get = () => GameSettings.TextScale, Set = GameSettings.SetTextScale, Min = 1f, Max = 2f, Step = 0.1f,
                        Format = v => Mathf.RoundToInt(v * 100f).ToString("000") + " %", Description = "TEXT SIZE  Scales prompts, subtitles and these menus up to 200 %." };
                    break;
                case 1:
                    yield return new PlateMenu.SliderRow { Label = "LOOK SENSITIVITY", Get = () => GameSettings.LookSensitivity, Set = GameSettings.SetLookSensitivity, Min = 0.25f, Max = 2f, Step = 0.05f,
                        Format = v => (v * 100f).ToString("000") + " %", Description = "LOOK SENSITIVITY  Mouse look speed." };
                    yield return new PlateMenu.ToggleRow { Label = "INVERT LOOK Y", Get = () => GameSettings.InvertY, Set = GameSettings.SetInvertY,
                        Description = "INVERT LOOK Y  Push forward to look down, for mouse and pad." };
                    yield return new PlateMenu.SliderRow { Label = "PAD LOOK SPEED", Get = () => GameSettings.PadLookSpeed, Set = GameSettings.SetPadLookSpeed, Min = 0.5f, Max = 2f, Step = 0.05f,
                        Format = v => (v * 100f).ToString("000") + " %", Description = "PAD LOOK SPEED  Right-stick turn rate." };
                    break;
                case 2:
                    yield return new PlateMenu.SliderRow { Label = "MASTER", Get = () => GameSettings.MasterVolume, Set = GameSettings.SetMasterVolume, Format = Percent };
                    yield return new PlateMenu.SliderRow { Label = "EFFECTS", Get = () => GameSettings.EffectsVolume, Set = GameSettings.SetEffectsVolume, Format = Percent,
                        Description = "EFFECTS  Machinery, footsteps, impacts, sonar." };
                    yield return new PlateMenu.SliderRow { Label = "AMBIENCE", Get = () => GameSettings.AmbienceVolume, Set = GameSettings.SetAmbienceVolume, Format = Percent,
                        Description = "AMBIENCE  The station hum and the deep." };
                    yield return new PlateMenu.SliderRow { Label = "INTERFACE", Get = () => GameSettings.InterfaceVolume, Set = GameSettings.SetInterfaceVolume, Format = Percent,
                        Description = "INTERFACE  Terminal keys, relays, menus." };
                    break;
                case 3:
                    yield return new PlateMenu.ChoiceRow
                    {
                        Label = "GRAPHICS TIER", Options = new[] { "LOW", "MEDIUM", "HIGH" },
                        Get = TierIndex,
                        Set = SetTier,
                        Description = "GRAPHICS TIER  Low targets integrated graphics (Iris Xe) at 1080p; High needs a discrete GPU.",
                    };
                    break;
                default:
                    yield return new PlateMenu.ToggleRow { Label = "ASSIST MIRROR", Get = () => GameSettings.AssistHud, Set = GameSettings.SetAssistHud,
                        Description = "ASSIST MIRROR  One strip in the corner that repeats hull, fuel, depth and the current alarm in plain text." };
                    yield return new PlateMenu.ToggleRow { Label = "ALARM CAPTIONS", Get = () => GameSettings.AlarmCaptions, Set = GameSettings.SetAlarmCaptions,
                        Description = "ALARM CAPTIONS  Subtitles for alarms and the hydrophone." };
                    break;
            }
        }

        private static int TierIndex()
        {
            string current = QualitySettings.names[QualitySettings.GetQualityLevel()];
            return current == "Low" ? 0 : current == "Medium" ? 1 : 2;
        }

        private static void SetTier(int choice)
        {
            string want = choice == 0 ? "Low" : choice == 1 ? "Medium" : "High";
            int index = System.Array.IndexOf(QualitySettings.names, want);
            if (index >= 0) QualityTiers.Apply(index);
        }

        /// <summary>Keys and pad while the menu is open (GameUI calls this each frame).</summary>
        public void Tick()
        {
            if (!IsOpen) return;
            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;
            PlateMenu menu = page == Page.Pause ? pauseMenu : settingsMenu;
            int vertical = 0, horizontal = 0;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) vertical = -1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) vertical = 1;
                if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) horizontal = -1;
                if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) horizontal = 1;
                if (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || (page == Page.Pause && kb.eKey.wasPressedThisFrame)) menu.Activate();
                if (page == Page.Settings && kb.qKey.wasPressedThisFrame) SetTab(tab - 1);
                if (page == Page.Settings && kb.eKey.wasPressedThisFrame) SetTab(tab + 1);
            }

            if (pad != null)
            {
                Vector2 stick = pad.leftStick.ReadValue();
                if (pad.dpad.up.isPressed || stick.y > 0.6f) vertical = -1;
                if (pad.dpad.down.isPressed || stick.y < -0.6f) vertical = 1;
                if (pad.dpad.left.wasPressedThisFrame) horizontal = -1;
                if (pad.dpad.right.wasPressedThisFrame) horizontal = 1;
                if (pad.buttonSouth.wasPressedThisFrame) menu.Activate();
                if (pad.buttonEast.wasPressedThisFrame) Back();
                if (page == Page.Settings && pad.leftShoulder.wasPressedThisFrame) SetTab(tab - 1);
                if (page == Page.Settings && pad.rightShoulder.wasPressedThisFrame) SetTab(tab + 1);
            }

            // Held up/down repeats after 0.35 s, every 0.08 s.
            float now = Time.unscaledTime;
            if (vertical != 0)
            {
                if (vertical != repeatDir)
                {
                    menu.Move(vertical);
                    repeatDir = vertical;
                    repeatAt = now + 0.35f;
                }
                else if (now >= repeatAt)
                {
                    menu.Move(vertical);
                    repeatAt = now + 0.08f;
                }
            }
            else
            {
                repeatDir = 0;
            }

            if (horizontal != 0) menu.Adjust(horizontal);
            if (DeviceGlyphs.UsingGamepad != hintsForGamepad)
            {
                hintsForGamepad = DeviceGlyphs.UsingGamepad;
                RefreshHints();
            }
        }

        private bool hintsForGamepad;

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
