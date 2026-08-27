using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.SceneManagement;

public class NetworkUI : MonoBehaviour
{
    private string relayJoinCode = "NOT HOSTED YET";
    private string clientInputCode = "";

    // --- FIX 1: Dedicated variable for local IP so it doesn't get reset ---
    private string localIpInput = "127.0.0.1";

    private bool isServicesInitialized = false;
    private bool useLocalLAN = true;

    private async void Start()
    {
        try
        {
            await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }
            isServicesInitialized = true;
            Debug.Log("Unity Multiplayer Services initialized.");
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"Cloud services unavailable: {e.Message}");
        }
    }

    private void OnGUI()
    {
        // --- THE FIX: Stop executing immediately if NetworkManager is being destroyed ---
        if (NetworkManager.Singleton == null) return;

        GUILayout.BeginArea(new Rect(10, 10, 300, 350));

        // State 1: Disconnected Menu
        if (!NetworkManager.Singleton.IsClient && !NetworkManager.Singleton.IsServer)
        {
            useLocalLAN = GUILayout.Toggle(useLocalLAN, " Test Locally (LAN Mode - Free)");
            GUILayout.Space(10);

            if (useLocalLAN)
            {
                StartLocalButtons();
            }
            else
            {
                StartRelayButtons();
            }
        }
        // State 2: Active Connection Status Menu
        else
        {
            StatusLabels();
        }

        GUILayout.EndArea();
    }


    private void StartLocalButtons()
    {
        GUILayout.Label("=== LOCAL LAN MODE ===");

        if (GUILayout.Button("Host Locally", GUILayout.Height(40)))
        {
            GetTransport().SetConnectionData("0.0.0.0", 7777);
            NetworkManager.Singleton.StartHost();
        }

        GUILayout.Space(10);
        GUILayout.Label("Target Host IP:");

        // --- FIX 1 CONTINUED: Captures typed keys correctly without overriding ---
        localIpInput = GUILayout.TextField(localIpInput, 15, GUILayout.Height(30));

        if (GUILayout.Button("Join Locally", GUILayout.Height(40)))
        {
            GetTransport().SetConnectionData(localIpInput.Trim(), 7777);
            NetworkManager.Singleton.StartClient();
        }
    }

    private void StartRelayButtons()
    {
        GUILayout.Label("=== CLOUD RELAY MODE ===");

        if (!isServicesInitialized)
        {
            GUILayout.Label("Connecting to cloud infrastructure...");
            return;
        }

        if (GUILayout.Button("Host Game via Relay", GUILayout.Height(40)))
        {
            StartRelayHost();
        }

        GUILayout.Space(10);
        GUILayout.Label("Enter 6-Digit Join Code:");
        clientInputCode = GUILayout.TextField(clientInputCode, 6, GUILayout.Height(30)).ToUpper().Trim();

        if (GUILayout.Button("Join Game via Relay", GUILayout.Height(40)))
        {
            JoinRelayClient(clientInputCode);
        }

        if (GUILayout.Button("Paste Code & Join", GUILayout.Height(25)))
        {
            clientInputCode = GUIUtility.systemCopyBuffer.Trim().ToUpper();
            JoinRelayClient(clientInputCode);
        }
    }

    private void StatusLabels()
    {
        string mode = NetworkManager.Singleton.IsHost ? "Host" : "Client";
        string networkType = useLocalLAN ? "Local LAN" : "Unity Relay";

        GUILayout.Label($"Mode: {mode} ({networkType})");

        if (NetworkManager.Singleton.IsHost && !useLocalLAN)
        {
            GUILayout.Label($"Your Join Code: {relayJoinCode}");
            if (GUILayout.Button("Copy Code"))
            {
                GUIUtility.systemCopyBuffer = relayJoinCode;
            }
        }

        // --- FIX 2: Completely shuts down Netcode and reloads the scene state ---
        if (GUILayout.Button("Disconnect & Reset Scene", GUILayout.Height(30)))
        {
            TriggerCleanDisconnect();
        }
    }

    private void TriggerCleanDisconnect()
    {
        if (NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.Shutdown();
        }

        relayJoinCode = "NOT HOSTED YET";

        // Reloading the active scene wipes the spawned players and completely resets the UI state
        Scene activeScene = SceneManager.GetActiveScene();
        SceneManager.LoadScene(activeScene.name);
    }

    private UnityTransport GetTransport()
    {
        return NetworkManager.Singleton.GetComponent<UnityTransport>();
    }

    private async void StartRelayHost()
    {
        try
        {
            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(4);
            relayJoinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
            GUIUtility.systemCopyBuffer = relayJoinCode;

            GetTransport().SetRelayServerData(
                allocation.RelayServer.IpV4,
                (ushort)allocation.RelayServer.Port,
                allocation.AllocationIdBytes,
                allocation.Key,
                allocation.ConnectionData
            );

            NetworkManager.Singleton.StartHost();
        }
        catch (RelayServiceException e)
        {
            Debug.LogError($"Relay Host Error: {e.Message}");
        }
    }

    private async void JoinRelayClient(string code)
    {
        if (string.IsNullOrEmpty(code) || code.Length != 6) return;

        try
        {
            JoinAllocation joinAllocation = await RelayService.Instance.JoinAllocationAsync(code);

            GetTransport().SetRelayServerData(
                joinAllocation.RelayServer.IpV4,
                (ushort)joinAllocation.RelayServer.Port,
                joinAllocation.AllocationIdBytes,
                joinAllocation.Key,
                joinAllocation.ConnectionData,
                joinAllocation.HostConnectionData
            );

            NetworkManager.Singleton.StartClient();
        }
        catch (RelayServiceException e)
        {
            Debug.LogError($"Relay Client Error: {e.Message}");
        }
    }
}
