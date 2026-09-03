using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
public class Interactable : NetworkBehaviour, IInteractable
{
    private NetworkVariable<Color> networkColor = new NetworkVariable<Color>(
        Color.white,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private Renderer meshRenderer;

    private void Awake()
    {
        meshRenderer = GetComponentInChildren<Renderer>();
    }

    // FIX CS0535: Add the 'ulong playerId' parameter required by the interface
    public void Interact(ulong playerId)
    {
        if (!IsServer) return;

        Color randomColor = new Color(UnityEngine.Random.value, UnityEngine.Random.value, UnityEngine.Random.value);
        networkColor.Value = randomColor;
    }

    // FIX CS0535: Add the required prompt method from the interface
    public string GetInteractionPrompt()
    {
        return "Change Color";
    }

    public override void OnNetworkSpawn()
    {
        if (meshRenderer != null) meshRenderer.material.color = networkColor.Value;
        networkColor.OnValueChanged += OnColorChanged;
    }

    public override void OnNetworkDespawn()
    {
        networkColor.OnValueChanged -= OnColorChanged;
    }

    private void OnColorChanged(Color previousColor, Color newColor)
    {
        if (meshRenderer != null) meshRenderer.material.color = newColor;
    }
}
