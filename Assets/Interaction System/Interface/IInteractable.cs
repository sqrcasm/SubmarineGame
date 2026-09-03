using Unity.Netcode;

public interface IInteractable
{
    // The server will execute this logic
    void Interact(ulong playerId);
    string GetInteractionPrompt();
}
