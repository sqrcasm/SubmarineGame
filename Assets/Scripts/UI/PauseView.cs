using Unity.Netcode;
using UnityEngine;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>
    /// Escape menu. The world keeps running (it's a co-op game); this only frees the mouse. Holds the graphics tier
    /// switch (URP Low/Medium/High quality levels), the host's "new expedition" reset and quitting.
    /// </summary>
    public sealed class PauseView
    {
        private readonly VisualElement shade;
        private readonly VisualElement tierRow;
        private readonly Button resetButton;
        private readonly Label resetHint;
        private bool confirmReset;

        public bool IsOpen { get; private set; }

        public PauseView(VisualElement parent)
        {
            shade = UiBuild.Div(parent, "modal-shade sg-hidden");
            VisualElement panel = UiBuild.Div(shade, "panel panel--narrow");
            UiBuild.Text(panel, "SURFACE INTERVAL", "panel__eyebrow");
            UiBuild.Text(panel, "Paused", "panel__title");
            UiBuild.Text(panel, "The sea doesn't wait. Neither does the rest of your crew.", "panel__flavor");
            UiBuild.Div(panel, "rule");

            UiBuild.Btn(panel, "RESUME", Close, "sg-button--amber sg-button--wide");

            UiBuild.Text(panel, "GRAPHICS TIER", "caption mt-m");
            tierRow = UiBuild.Div(panel, "row mt-s");
            UiBuild.Text(panel, "Low targets integrated graphics (Iris Xe) at 1080p; High needs a discrete GPU.", "hint");

            UiBuild.Div(panel, "rule");
            resetButton = UiBuild.Btn(panel, "START A NEW EXPEDITION", OnReset, "sg-button--ghost sg-button--wide");
            resetHint = UiBuild.Text(panel, string.Empty, "hint sg-hidden");
            UiBuild.Btn(panel, "QUIT TO DESKTOP", Quit, "sg-button--ghost sg-button--wide");
        }

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            confirmReset = false;
            resetButton.text = "START A NEW EXPEDITION";
            UiBuild.Show(resetHint, false);
            bool host = NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;
            resetButton.SetEnabled(host);
            BuildTiers();
            UiBuild.Show(shade, true);
            UIState.PushBlock();
            AudioDirector.PlayUI(SfxId.UiOpen);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            UiBuild.Show(shade, false);
            UIState.PopBlock();
            AudioDirector.PlayUI(SfxId.UiClose);
        }

        private void BuildTiers()
        {
            tierRow.Clear();
            string[] names = QualitySettings.names;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i] != "Low" && names[i] != "Medium" && names[i] != "High") continue;   // hide legacy levels
                int index = i;
                Button chip = UiBuild.Btn(tierRow, names[i].ToUpperInvariant(), () =>
                {
                    QualityTiers.Apply(index);
                    BuildTiers();
                }, "chip");
                chip.EnableInClassList("chip--on", i == current);
            }
        }

        private void OnReset()
        {
            if (!confirmReset)
            {
                confirmReset = true;
                resetButton.text = "CONFIRM: WIPE THE LEDGER";
                resetHint.text = "Money, refits and cargo return to a fresh start.";
                UiBuild.Show(resetHint, true);
                return;
            }

            GameSession session = GameSession.Instance;
            if (session != null) session.RequestResetSave();
            Close();
        }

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
