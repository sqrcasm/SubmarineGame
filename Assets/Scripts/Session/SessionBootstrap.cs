using System;
using System.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Starts networking for the scene. Single-player is simply a host. Command line: "-client [-ip 1.2.3.4] [-port 7777]"
    /// joins a running host instead (multiplayer testing with two builds). The server then spawns the GameSession.
    /// </summary>
    public class SessionBootstrap : MonoBehaviour
    {
        [SerializeField] private NetworkManager networkManager;
        [SerializeField] private GameSession sessionPrefab;
        [SerializeField] private bool autoStart = true;

        private IEnumerator Start()
        {
            yield return null;   // let every scene object finish Awake/OnEnable first
            NetworkManager nm = networkManager != null ? networkManager : NetworkManager.Singleton;
            if (nm == null)
            {
                Debug.LogError("[SessionBootstrap] No NetworkManager in the scene.");
                yield break;
            }

            if (autoStart && !nm.IsListening)
            {
                string[] args = Environment.GetCommandLineArgs();
                bool client = HasArg(args, "-client");
                var transport = nm.NetworkConfig.NetworkTransport as UnityTransport;
                if (transport != null)
                {
                    string ip = ArgValue(args, "-ip");
                    string port = ArgValue(args, "-port");
                    ushort p = transport.ConnectionData.Port;
                    if (port != null) ushort.TryParse(port, out p);
                    // Solo play listens on loopback only (no firewall prompt, no exposed port); co-op hosting is opt-in.
                    bool coopHost = HasArg(args, "-host");
                    string listen = coopHost ? "0.0.0.0" : "127.0.0.1";
                    // Nobody else connects to a solo session, so its port only has to be free: if another program (or
                    // another copy of the game) holds the configured one, take the next free one instead of failing.
                    if (!client && !coopHost && port == null) p = FreeLoopbackPort(p);
                    // Forced: these are the command line's -ip and -port already. Unforced, the transport reads them again
                    // when it starts, and Netcode's own reader takes -ip's value for the port ("The port (127.0.0.1) is not a
                    // valid unsigned short value!" on every co-op client; found by the milestone 3 follow-up's two-process run).
                    transport.SetConnectionData(true, ip ?? transport.ConnectionData.Address, p, client ? null : listen);
                }

                bool ok = client ? nm.StartClient() : nm.StartHost();
                if (!ok)
                {
                    Debug.LogError("[SessionBootstrap] Failed to start " + (client ? "client" : "host") + ".");
                    Toast.Show("Could not open the session (the port may be in use by another copy of the game).", 30f);
                }
            }

            if (nm.IsServer && GameSession.Instance == null && sessionPrefab != null)
            {
                GameSession session = Instantiate(sessionPrefab);
                session.NetworkObject.Spawn(true);
            }
        }

        /// <summary>The first port from `preferred` up that a loopback UDP socket can bind (the preferred one if none of
        /// the next 16 can).</summary>
        private static ushort FreeLoopbackPort(ushort preferred)
        {
            for (int i = 0; i < 16 && preferred + i <= ushort.MaxValue; i++)
            {
                ushort candidate = (ushort)(preferred + i);
                try
                {
                    using (new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, candidate)))
                    {
                    }

                    if (i > 0) Debug.Log($"[SessionBootstrap] port {preferred} is in use; solo session on {candidate}.");
                    return candidate;
                }
                catch (System.Net.Sockets.SocketException)
                {
                }
            }

            return preferred;
        }

        private static bool HasArg(string[] args, string name)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return true;
            }

            return false;
        }

        private static string ArgValue(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            }

            return null;
        }
    }
}
