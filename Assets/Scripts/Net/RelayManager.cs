using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using TMPro;
using UnityEngine;

public class RelayManager : MonoBehaviour
{
    [Header("UI Elements")]
    [SerializeField] private TMP_Text joinCodeText;
    [SerializeField] private TMP_InputField joinCodeInputField;

    private async void Start()
    {
        // 1. Initialize Unity Gaming Services
        await UnityServices.InitializeAsync();

        // 2. Sign in anonymously to Unity Services
        if (!AuthenticationService.Instance.IsSignedIn)
        {
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }
    }

    public async void StartRelayHost()
    {
        try
        {
            Debug.Log("Requesting Relay allocation...");

            // Allocate a room for up to 4 players max (change as needed)
            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(4);

            // Get the 6-digit Join Code from the allocation
            string joinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);

            // Display the code on your UI for players to copy
            joinCodeText.text = $"Join Code: {joinCode}";
            Debug.Log($"Host started with Join Code: {joinCode}");

            // Configure Unity Transport to route traffic through the Relay server
            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            transport.SetRelayServerData(
                allocation.RelayServer.IpV4,
                (ushort)allocation.RelayServer.Port,
                allocation.AllocationIdBytes,
                allocation.Key,
                allocation.ConnectionData
            );

            // Start Netcode Host
            NetworkManager.Singleton.StartHost();
        }
        catch (RelayServiceException e)
        {
            Debug.LogError($"Relay Host Error: {e.Message}");
        }
    }

    public async void JoinRelayClient()
    {
        try
        {
            string codeText = joinCodeInputField.text.Trim().ToUpper();
            if (string.IsNullOrEmpty(codeText)) return;

            Debug.Log($"Joining Relay with code: {codeText}...");

            // Request client join allocation using the code
            JoinAllocation joinAllocation = await RelayService.Instance.JoinAllocationAsync(codeText);

            // Configure Unity Transport using client allocation data
            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            transport.SetRelayServerData(
                joinAllocation.RelayServer.IpV4,
                (ushort)joinAllocation.RelayServer.Port,
                joinAllocation.AllocationIdBytes,
                joinAllocation.Key,
                joinAllocation.ConnectionData,
                joinAllocation.HostConnectionData
            );

            // Start Netcode Client
            NetworkManager.Singleton.StartClient();
        }
        catch (RelayServiceException e)
        {
            Debug.LogError($"Relay Client Error: {e.Message}");
        }
    }
}
