using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The floor hatch of the cargo bay: stow everything you carry, or take one piece back out (to sell by hand).
    /// The hold's contents live in the session's ExpeditionState (persisted with the save).
    /// </summary>
    public class CargoHold : MonoBehaviour, IInteractable
    {
        private string takePrompt;
        private int takePromptCount = -1;

        public string GetPrompt(DiverController diver)
        {
            GameSession session = GameSession.Instance;
            if (session == null || session.State == null) return null;
            if (diver.Inventory != null && diver.Inventory.Count > 0) return "Stow scrap in the hold";
            int count = session.State.cargoHold.Count;
            if (count == 0) return "Cargo hold (empty)";
            if (count != takePromptCount)
            {
                takePromptCount = count;
                takePrompt = "Take scrap from the hold (" + count + " stowed)";
            }

            return takePrompt;
        }

        public void Interact(DiverController diver)
        {
            GameSession session = GameSession.Instance;
            if (session == null) return;
            if (diver.Inventory != null && diver.Inventory.Count > 0)
            {
                session.RequestStowCargo();
                if (diver.Animation != null) diver.Animation.PlayAction(DiverAction.PickUp);
            }
            else if (session.State != null && session.State.cargoHold.Count > 0)
            {
                session.RequestTakeCargo();
                if (diver.Animation != null) diver.Animation.PlayAction(DiverAction.PickUp);
            }
        }
    }
}
