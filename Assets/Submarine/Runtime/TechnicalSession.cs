using System;
using System.Collections;
using System.Net;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SubmarineGame.Technical
{
    public sealed class TechnicalSession : MonoBehaviour
    {
        public static TechnicalSession Instance { get; private set; }
        public NetworkManager Manager;
        public CrewMember PlayerPrefab;
        public Camera PreviewCamera;
        public bool IsOffline { get; private set; }
        public bool MenuOpen { get; private set; } = true;
        public CrewMember LocalPlayer { get; private set; }
        public float Sensitivity = .12f, FieldOfView = 78f;
        public string Status { get; private set; } = "Ready. Offline requires no account or network connection.";
        string hostAddress = "127.0.0.1", portText = "7777", notice = "";
        float noticeUntil, connectingSince;
        bool started, resetting;
        GUIStyle title, textStyle, small, button;
        public bool Started => started;
        public string Notice => notice;

        void OnEnable()
        {
            Instance = this;
            Manager.ConnectionApprovalCallback = Approve;
            Manager.OnClientDisconnectCallback += OnDisconnect;
            Manager.OnTransportFailure += OnTransportFailure;
            Application.runInBackground = true;
        }
        void OnDisable()
        {
            if (Manager == null) return;
            Manager.ConnectionApprovalCallback = null;
            Manager.OnClientDisconnectCallback -= OnDisconnect;
            Manager.OnTransportFailure -= OnTransportFailure;
        }
        void OnDestroy()
        {
            Time.timeScale = 1;
            if (Instance == this) { Instance = null; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (Manager != null)
            { Manager.ConnectionApprovalCallback = null; Manager.OnClientDisconnectCallback -= OnDisconnect; Manager.OnTransportFailure -= OnTransportFailure; }
        }
        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            bool full = Manager.ConnectedClients.Count >= 4;
            bool underway = TechnicalWorld.Instance != null && TechnicalWorld.Instance.ExpeditionUnderway;
            response.Approved = !IsOffline && !full && !underway;
            response.CreatePlayerObject = response.Approved;
            response.Pending = false;
            response.Reason = full ? "This session is full (4 crew maximum)." : underway ? "Expedition underway. Join the crew before they accept the contract." : "Offline session.";
        }
        public void StartOffline()
        {
            if (started) return;
            IsOffline = true; started = true; TechnicalWorld.Instance.BeginOffline();
            var member = Instantiate(PlayerPrefab); member.BeginOffline(); Status = "OFFLINE / local simulation";
        }
        public bool StartNetwork(bool host, string address = "127.0.0.1", ushort port = 7777)
        {
            if (started) return false;
            if (!IPAddress.TryParse(address, out var parsed) || parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            { Status = "Enter a numeric IPv4 address, such as 192.168.1.20."; return false; }
            var transport = Manager.GetComponent<UnityTransport>();
            transport.SetConnectionData(address, port, host ? "0.0.0.0" : null);
            try
            {
                started = host ? Manager.StartHost() : Manager.StartClient(); connectingSince = Time.unscaledTime;
                Status = started ? (host ? "LAN HOST / UDP " + port : "Connecting to " + address + ":" + port) : "Could not start the transport. Check the port.";
            }
            catch (Exception e) { Status = "Connection failed: " + e.Message; started = false; }
            return started;
        }
        public void TakeControl(CrewMember player)
        {
            LocalPlayer = player; PreviewCamera.gameObject.SetActive(false); MenuOpen = false;
            Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            Status = IsOffline ? "OFFLINE" : Manager.IsHost ? "LAN HOST" : "LAN CLIENT";
        }
        public void ToggleMenu()
        {
            MenuOpen = !MenuOpen; Time.timeScale = IsOffline && MenuOpen ? 0 : 1;
            Cursor.lockState = MenuOpen ? CursorLockMode.None : CursorLockMode.Locked; Cursor.visible = MenuOpen;
        }
        public void SetNotice(string message) { notice = message; noticeUntil = Time.unscaledTime + 6; }
        void OnTransportFailure() { Status = "Transport failed. Return to the menu and try another port/address."; MenuOpen = true; UnlockCursor(); }
        void OnDisconnect(ulong id)
        {
            if (resetting || Manager.IsServer) return;
            if (LocalPlayer == null || id == Manager.LocalClientId)
            {
                Status = "Disconnected. " + (string.IsNullOrEmpty(Manager.DisconnectReason) ? "If the host leaves, the session ends; there is no host migration." : Manager.DisconnectReason);
                MenuOpen = true; UnlockCursor();
            }
        }
        void UnlockCursor() { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        void Update()
        {
            if (started && !IsOffline && LocalPlayer == null && Time.unscaledTime - connectingSince > 12)
            { Status = "No connection. Check the host IPv4 address, UDP port and local firewall; return to menu to retry."; MenuOpen = true; }
        }
        public void ResetSession() { if (!resetting) StartCoroutine(ResetRoutine()); }
        IEnumerator ResetRoutine()
        {
            resetting = true; Time.timeScale = 1; UnlockCursor();
            Manager.Shutdown();
            while (Manager.ShutdownInProgress) yield return null;
            Destroy(Manager.gameObject);
            yield return null;
            SceneManager.LoadScene(SceneManager.GetActiveScene().path);
        }

        void EnsureStyles()
        {
            if (title != null) return;
            title = new GUIStyle(GUI.skin.label) { fontSize = 23, wordWrap = true, fontStyle = FontStyle.Bold, normal = { textColor = new Color(.65f, .91f, .9f) } };
            textStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true };
            small = new GUIStyle(textStyle) { fontSize = 13 };
            button = new GUIStyle(GUI.skin.button) { fontSize = 16, fixedHeight = 40 };
        }
        void OnGUI()
        {
            EnsureStyles();
            float scale = Mathf.Max(.65f, Mathf.Min(Screen.width / 1280f, Screen.height / 800f));
            GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
            float width = Screen.width / scale, height = Screen.height / scale;
            if (!started || MenuOpen)
            {
                GUILayout.BeginArea(new Rect(32, 30, 480, height - 55), GUI.skin.box);
                GUILayout.Label("LOW LANTERN / KEEL RECOVERY", title);
                GUILayout.Label("Basic expedition · Contract, dive & return", small);
                GUILayout.Space(14);
                GUILayout.Label(Status, textStyle);
                if (!started)
                {
                    GUILayout.Space(14);
                    if (GUILayout.Button("Start offline solo", button)) StartOffline();
                    GUILayout.Label("LAN / local test · up to four crew", textStyle);
                    GUILayout.BeginHorizontal(); GUILayout.Label("Host IPv4", small, GUILayout.Width(85)); hostAddress = GUILayout.TextField(hostAddress, 45); GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal(); GUILayout.Label("UDP port", small, GUILayout.Width(85)); portText = GUILayout.TextField(portText, 5); GUILayout.EndHorizontal();
                    bool validPort = ushort.TryParse(portText, out ushort port) && port > 0;
                    GUI.enabled = validPort;
                    if (GUILayout.Button("Host LAN session", button)) StartNetwork(true, "127.0.0.1", port);
                    if (GUILayout.Button("Join LAN session", button)) StartNetwork(false, hostAddress, port);
                    GUI.enabled = true;
                }
                else
                {
                    if (LocalPlayer != null && GUILayout.Button(IsOffline ? "Resume (offline paused)" : "Resume (crew simulation continues)", button)) ToggleMenu();
                    if (GUILayout.Button("Leave and return to menu", button)) ResetSession();
                }
                GUILayout.Space(14);
                GUILayout.Label("Mouse sensitivity  " + Sensitivity.ToString("0.00"), small); Sensitivity = GUILayout.HorizontalSlider(Sensitivity, .03f, .3f);
                GUILayout.Label("Field of view  " + FieldOfView.ToString("0"), small); FieldOfView = GUILayout.HorizontalSlider(FieldOfView, 60, 100);
                GUILayout.Space(14);
                GUILayout.Label("WASD move / steer · Mouse look\nSpace ascend · Left Ctrl descend\nE interact / leave helm · G drop · H stop engines\nEsc menu / offline pause", textStyle);
                GUILayout.Space(12);
                GUILayout.Label("Start aboard TERN at Keel mooring. Accept the contract at the green dispatch terminal, recover the case from Lantern wreck, then return for 100 shared credits. Connect your crew before accepting. Credits last for this session. No oxygen, enemies or saving yet.", small);
                GUILayout.EndArea();
            }
            if (LocalPlayer != null && LocalPlayer.IsReady)
            {
                var world = TechnicalWorld.Instance; var p = LocalPlayer.State;
                GUILayout.BeginArea(new Rect(width - 365, 26, 340, 285), GUI.skin.box);
                GUILayout.Label("TERN / SURVEY SKIFF", textStyle);
                GUILayout.Label(Status + "  ·  CREW " + world.Crew.Count, small);
                GUILayout.Label("DEPTH  " + (-world.Ship.Position.y).ToString("0.0") + " m    SPEED  " + world.Ship.Velocity.magnitude.ToString("0.0") + " m/s", small);
                GUILayout.Label("FRAME  " + p.Frame.ToString().ToUpperInvariant(), small);
                GUILayout.Label("HELM  " + (world.Ship.Pilot == SimulationRules.Nobody ? "station keeping" : "crew " + world.Ship.Pilot), small);
                GUILayout.Label("AIRLOCK  " + world.Lock.Phase + (world.Lock.Remaining > 0 ? "  " + world.Lock.Remaining.ToString("0.0") + "s" : ""), small);
                GUILayout.Label("SURVEY CASE  " + world.Cargo.Location, small);
                GUILayout.Label("HEADING  " + world.Ship.Yaw.ToString("000"), small);
                if (!world.TechnicalSandbox)
                {
                    GUILayout.Label(world.Navigation, small);
                    GUILayout.Label("CONTRACT  " + world.Expedition.Phase + "  /  CREDITS  " + world.Expedition.Credits, small);
                }
                GUILayout.EndArea();
                if (!MenuOpen)
                {
                    GUI.Label(new Rect(width / 2 - 5, height / 2 - 10, 20, 20), "+", textStyle);
                    string prompt = "";
                    if (world.Ship.Pilot == LocalPlayer.CrewId) prompt = "E  Release helm   |   H  Stop engines";
                    else if (Physics.Raycast(LocalPlayer.ViewCamera.transform.position, LocalPlayer.ViewCamera.transform.forward, out var hit, SimulationRules.InteractionRange))
                    { var station = hit.collider.GetComponentInParent<InteractionStation>(); if (station != null) prompt = "E  " + station.Prompt; }
                    GUI.Label(new Rect(width / 2 - 240, height / 2 + 30, 480, 55), prompt, textStyle);
                    GUI.Box(new Rect(25, height - 85, width - 50, 60), "");
                    GUI.Label(new Rect(40, height - 76, width - 80, 55), Time.unscaledTime < noticeUntil ? notice : world.Objective, textStyle);
                }
            }
            GUI.matrix = Matrix4x4.identity;
        }
    }
}
