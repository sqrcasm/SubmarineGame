using UnityEngine;

namespace SubGame
{
    /// <summary>The airlock's flood valve (milestone 2): turning the wheel floods a dry airlock or drains a flooded one,
    /// through <see cref="SubAirlock"/>, which the server runs.</summary>
    public sealed class AirlockValve : MonoBehaviour, IInteractable
    {
        private SubAirlock airlock;

        private void Awake()
        {
            airlock = GetComponentInParent<SubAirlock>();
        }

        public string GetPrompt(DiverController diver) => airlock != null ? airlock.ValvePrompt() : null;

        public void Interact(DiverController diver)
        {
            if (airlock == null) return;
            if (diver.Animation != null) diver.Animation.PlayAction(DiverAction.InteractHeavy);
            airlock.RequestCycle();
        }
    }
}
