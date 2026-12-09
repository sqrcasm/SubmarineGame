using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace SubThreeSimple
{
    public class CoopConnection : MonoBehaviour
    {
        public int maxPlayers = 4;
        public string joinCode;

        async Task SignIn()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                await UnityServices.InitializeAsync();
            }

            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }
        }

        public async void Host()
        {
            await SignIn();
            Allocation room = await RelayService.Instance.CreateAllocationAsync(maxPlayers - 1);
            joinCode = await RelayService.Instance.GetJoinCodeAsync(room.AllocationId);

            UnityTransport transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            transport.SetRelayServerData(room.RelayServer.IpV4, (ushort)room.RelayServer.Port, room.AllocationIdBytes, room.Key, room.ConnectionData);
            NetworkManager.Singleton.StartHost();
        }

        public async void Join(string code)
        {
            await SignIn();
            JoinAllocation room = await RelayService.Instance.JoinAllocationAsync(code.Trim().ToUpper());

            UnityTransport transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            transport.SetRelayServerData(room.RelayServer.IpV4, (ushort)room.RelayServer.Port, room.AllocationIdBytes, room.Key, room.ConnectionData, room.HostConnectionData);
            NetworkManager.Singleton.StartClient();
        }
    }
}
