using UnityEngine;

namespace SubGame
{
    public enum TerminalKind
    {
        FuelPump,
        Salvage,
        Supplies,
        Workshop,
        ExpeditionBoard,
    }

    /// <summary>A station service point. Interacting opens its page in the terminal UI.</summary>
    public class StationTerminal : MonoBehaviour, IInteractable
    {
        [SerializeField] private TerminalKind kind;
        [SerializeField] private string displayName = "Fuel Pump";
        [SerializeField] private string eyebrow = "HADAL REST STATION";
        [SerializeField, TextArea] private string flavor;
        [SerializeField] private string prompt = "Use the fuel pump";
        [Tooltip("Optional status lamp that breathes while the terminal is usable.")]
        [SerializeField] private Light statusLamp;

        private float lampBase;

        public TerminalKind Kind => kind;
        public string DisplayName => displayName;
        public string Eyebrow => eyebrow;
        public string Flavor => flavor;

        public void Configure(TerminalKind newKind, string newName, string newEyebrow, string newFlavor, string newPrompt, Light lamp)
        {
            kind = newKind;
            displayName = newName;
            eyebrow = newEyebrow;
            flavor = newFlavor;
            prompt = newPrompt;
            statusLamp = lamp;
        }

        private void Awake()
        {
            if (statusLamp != null) lampBase = statusLamp.intensity;
        }

        private void Update()
        {
            if (statusLamp == null) return;
            statusLamp.intensity = lampBase * (0.75f + 0.25f * Mathf.Sin(Time.time * 1.6f + transform.position.x));
        }

        public string GetPrompt(DiverController diver) => GameUI.Instance != null && !GameUI.Instance.ModalOpen ? prompt : null;

        public void Interact(DiverController diver)
        {
            if (GameUI.Instance == null) return;
            if (diver.Animation != null) diver.Animation.PlayAction(DiverAction.Interact);
            GameUI.Instance.OpenTerminal(this);
        }
    }
}
