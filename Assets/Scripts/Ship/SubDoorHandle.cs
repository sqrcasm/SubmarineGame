using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// A second place to work a door from (milestone 2): the airlock's inner door slides along the cabin side of its
    /// bulkhead, so from inside the airlock its open leaf is out of sight and reach, yet the lockout starts by shutting it
    /// behind you. This trigger in the doorway's airlock side passes the prompt and the press to the door, interlock and all.
    /// </summary>
    public sealed class SubDoorHandle : MonoBehaviour, IInteractable
    {
        [SerializeField] private SubDoor door;

        public SubDoor Door => door;

        public void Configure(SubDoor target) => door = target;

        public string GetPrompt(DiverController diver) => door != null ? door.GetPrompt(diver) : null;

        public void Interact(DiverController diver)
        {
            if (door != null) door.Interact(diver);
        }
    }
}
