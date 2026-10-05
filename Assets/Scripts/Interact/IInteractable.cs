namespace SubGame
{
    /// <summary>
    /// Anything the diver can use with the interact key. Implementations run on the interacting player's machine and
    /// forward server-authoritative changes through their own RPCs.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>Prompt text ("Open hatch"), or null when there is nothing to do right now. Must not allocate per call.</summary>
        string GetPrompt(DiverController diver);

        void Interact(DiverController diver);
    }
}
