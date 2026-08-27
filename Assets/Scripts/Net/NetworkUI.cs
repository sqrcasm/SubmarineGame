using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Builds the connect UI from code at runtime so the scene needs no hand wired
// Canvas. Drop this on an empty GameObject alongside the NetworkManager.
public class NetworkUI : MonoBehaviour
{
    [SerializeField] private string defaultAddress = "127.0.0.1";
    [SerializeField] private ushort defaultPort = 7777;

    private Font font;
    private GameObject connectPanel;
    private GameObject sessionPanel;
    private InputField addressField;
    private Text connectStatus;
    private Text sessionStatus;

    private void Awake()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        EnsureEventSystem();
        BuildCanvas();
    }

    private void Start()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null)
        {
            connectStatus.text = "No NetworkManager in this scene.";
            Refresh();
            return;
        }

        networkManager.OnClientStarted += HandleStateChanged;
        networkManager.OnServerStarted += HandleStateChanged;
        networkManager.OnClientStopped += HandleStateChanged;
        networkManager.OnServerStopped += HandleStateChanged;
        networkManager.OnClientConnectedCallback += HandleClientChanged;
        networkManager.OnClientDisconnectCallback += HandleClientChanged;

        Refresh();
    }

    private void OnDestroy()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null) return;

        networkManager.OnClientStarted -= HandleStateChanged;
        networkManager.OnServerStarted -= HandleStateChanged;
        networkManager.OnClientStopped -= HandleStateChanged;
        networkManager.OnServerStopped -= HandleStateChanged;
        networkManager.OnClientConnectedCallback -= HandleClientChanged;
        networkManager.OnClientDisconnectCallback -= HandleClientChanged;
    }

    private void HandleStateChanged() => Refresh();
    private void HandleStateChanged(bool _) => Refresh();
    private void HandleClientChanged(ulong _) => Refresh();

    // --- actions -----------------------------------------------------------

    private void StartHost() => StartWith(networkManager => networkManager.StartHost(), "host");
    private void StartClient() => StartWith(networkManager => networkManager.StartClient(), "client");
    private void StartServer() => StartWith(networkManager => networkManager.StartServer(), "server");

    private void StartWith(System.Func<NetworkManager, bool> start, string role)
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null) return;

        ApplyConnectionData(networkManager);

        connectStatus.text = start(networkManager)
            ? "Starting " + role + "..."
            : "Could not start " + role + ". Check the console.";

        Refresh();
    }

    private void ApplyConnectionData(NetworkManager networkManager)
    {
        UnityTransport transport = networkManager.GetComponent<UnityTransport>();
        if (transport == null) return;

        string address = string.IsNullOrWhiteSpace(addressField.text) ? defaultAddress : addressField.text.Trim();
        transport.SetConnectionData(address, defaultPort);
    }

    private void Disconnect()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager != null) networkManager.Shutdown();
        Refresh();
    }

    // --- state -------------------------------------------------------------

    private void Refresh()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        bool live = networkManager != null && networkManager.IsListening;

        connectPanel.SetActive(!live);
        sessionPanel.SetActive(live);

        if (live)
        {
            string role = networkManager.IsHost ? "Host" : networkManager.IsServer ? "Server" : "Client";
            sessionStatus.text = networkManager.IsServer
                ? role + " - " + networkManager.ConnectedClientsIds.Count + " connected"
                : role;
        }
    }

    // While the connect panel is up the pointer has to stay free. A Player in
    // the scene re-locks it from its own Update, so this runs afterwards to win.
    // Once the player is spawned by the NetworkManager instead, the panel is
    // already hidden and the player keeps the cursor locked as normal.
    private void LateUpdate()
    {
        if (!connectPanel.activeSelf || Cursor.lockState == CursorLockMode.None) return;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    // --- construction ------------------------------------------------------

    private void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null) return;

        GameObject eventSystem = new GameObject("EventSystem", typeof(EventSystem));
        eventSystem.transform.SetParent(transform, false);
        eventSystem.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
    }

    private void BuildCanvas()
    {
        GameObject canvasObject = new GameObject("NetworkUI Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        BuildConnectPanel(canvasObject.transform);
        BuildSessionPanel(canvasObject.transform);
    }

    private void BuildConnectPanel(Transform parent)
    {
        connectPanel = CreatePanel("Connect Panel", parent, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(460f, 400f));

        CreateLabel("Title", connectPanel.transform, "Submarine Game", 40, TextAnchor.MiddleCenter);
        addressField = CreateAddressField(connectPanel.transform);
        CreateButton("Host", connectPanel.transform, StartHost);
        CreateButton("Client", connectPanel.transform, StartClient);
        CreateButton("Server", connectPanel.transform, StartServer);
        connectStatus = CreateLabel("Status", connectPanel.transform, string.Empty, 20, TextAnchor.MiddleCenter);
    }

    private void BuildSessionPanel(Transform parent)
    {
        sessionPanel = CreatePanel("Session Panel", parent, new Vector2(0f, 1f), new Vector2(150f, -70f), new Vector2(260f, 140f));

        sessionStatus = CreateLabel("Status", sessionPanel.transform, string.Empty, 22, TextAnchor.MiddleLeft);
        CreateButton("Disconnect", sessionPanel.transform, Disconnect);
        sessionPanel.SetActive(false);
    }

    private GameObject CreatePanel(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
    {
        GameObject panel = new GameObject(name, typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        panel.transform.SetParent(parent, false);

        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        panel.GetComponent<Image>().color = new Color(0.06f, 0.09f, 0.13f, 0.88f);

        VerticalLayoutGroup layout = panel.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(24, 24, 24, 24);
        layout.spacing = 12f;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        panel.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        return panel;
    }

    private Text CreateLabel(string name, Transform parent, string content, int size, TextAnchor alignment)
    {
        GameObject labelObject = new GameObject(name, typeof(Text), typeof(LayoutElement));
        labelObject.transform.SetParent(parent, false);

        Text label = labelObject.GetComponent<Text>();
        label.font = font;
        label.fontSize = size;
        label.alignment = alignment;
        label.color = new Color(0.88f, 0.93f, 0.97f);
        label.text = content;

        labelObject.GetComponent<LayoutElement>().minHeight = size + 12;

        return label;
    }

    private InputField CreateAddressField(Transform parent)
    {
        GameObject fieldObject = new GameObject("Address", typeof(Image), typeof(InputField), typeof(LayoutElement));
        fieldObject.transform.SetParent(parent, false);
        fieldObject.GetComponent<Image>().color = new Color(0.14f, 0.18f, 0.24f);
        fieldObject.GetComponent<LayoutElement>().minHeight = 48f;

        Text text = CreateStretchedText(fieldObject.transform, defaultAddress, 22, TextAnchor.MiddleLeft, 12f);
        text.supportRichText = false;

        InputField field = fieldObject.GetComponent<InputField>();
        field.textComponent = text;
        field.text = defaultAddress;
        field.lineType = InputField.LineType.SingleLine;

        return field;
    }

    private Button CreateButton(string label, Transform parent, UnityEngine.Events.UnityAction onClick)
    {
        GameObject buttonObject = new GameObject(label + " Button", typeof(Image), typeof(Button), typeof(LayoutElement));
        buttonObject.transform.SetParent(parent, false);
        buttonObject.GetComponent<Image>().color = new Color(0.16f, 0.34f, 0.54f);
        buttonObject.GetComponent<LayoutElement>().minHeight = 52f;

        CreateStretchedText(buttonObject.transform, label, 24, TextAnchor.MiddleCenter, 0f);

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = buttonObject.GetComponent<Image>();
        button.onClick.AddListener(onClick);

        return button;
    }

    // Child text inside a button or input field is positioned by its own anchors,
    // not by the panel layout, so it gets no LayoutElement.
    private Text CreateStretchedText(Transform parent, string content, int size, TextAnchor alignment, float inset)
    {
        GameObject textObject = new GameObject("Text", typeof(Text));
        textObject.transform.SetParent(parent, false);

        Text text = textObject.GetComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.alignment = alignment;
        text.color = new Color(0.94f, 0.96f, 0.99f);
        text.text = content;

        RectTransform rect = text.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(inset, 0f);
        rect.offsetMax = new Vector2(-inset, 0f);

        return text;
    }
}
