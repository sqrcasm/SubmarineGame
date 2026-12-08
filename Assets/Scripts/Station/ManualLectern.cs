using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The lectern by the gangway with the diver's manual open on it (D-157). Interact opens the book on this player's
    /// screen only: nothing is networked, so in a crew each diver reads their own copy and the others carry on.
    /// </summary>
    public sealed class ManualLectern : MonoBehaviour, IInteractable
    {
        private const string Prompt = "Read the diver's manual";

        public string GetPrompt(DiverController diver) => GameUI.Instance != null && !GameUI.Instance.ModalOpen ? Prompt : null;

        public void Interact(DiverController diver)
        {
            if (GameUI.Instance != null) GameUI.Instance.OpenBook();
        }
    }
}
