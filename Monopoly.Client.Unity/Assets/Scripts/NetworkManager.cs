using UnityEngine;
using TMPro;
using UnityEngine.UI;
using System.Net.Sockets;
using System.Threading.Tasks;
using System;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;

// ============================================================
// NetworkManager.cs
// Quản lý kết nối TCP giữa Unity Client và Server.
// Lưu ý:
// - AuthManager hiện tại vẫn tự đọc response Login/Register dạng SUCCESS|uid|token.
// - NetworkManager chỉ bắt đầu listen sau khi vào LobbyScene,
//   thông qua LobbyManager.Start() gọi StartListeningToServer().
// ============================================================

public class NetworkManager : MonoBehaviour
{
    public static NetworkManager Instance { get; private set; }

    [SerializeField] private TextMeshProUGUI txtStatus;
    [SerializeField] private GameObject splashPanel;
    [SerializeField] private GameObject authPanel;
    [SerializeField] private GameObject introPanel;

    private RectTransform serverConnectionRoot;
    private TMP_InputField inpServerHost;
    private TMP_InputField inpServerPort;
    private Button btnConnectLocal;
    private Button btnJoinLan;
    private bool isConnectingToServer;
    
    public static TcpClient ClientSocket;
    public static NetworkStream ServerStream;

    private bool isListening = false;
    private readonly byte[] buffer = new byte[4096];
    private string pendingData = "";
    private TextMeshProUGUI gameStateOverlayText;
    private TextMeshProUGUI gameActionLogText;
    private TextMeshProUGUI gameErrorText;
    private Button rollButton;
    private Button buyButton;
    private Button endTurnButton;
    private string lastGameActionError = "";
    private string lastClientActionStatus = "";
    private long serverClockOffsetTicks = 0;
    public long EstimatedServerNowTicks => System.DateTime.UtcNow.Ticks + serverClockOffsetTicks;
    private const int MaxChatMessages = 30;
    private readonly List<ChatMessageData> gameChatMessages = new List<ChatMessageData>();

    public event Action<ChatMessageData> GameChatMessageReceived;
    public event Action<GameOverData> GameOverReceived;
    public event Action<LeaderboardData> LeaderboardReceived;

    private void Awake()
    {
        Application.runInBackground = true;
        AudioManager.EnsureExists();

        if (Instance != null)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Start()
    {
        if (authPanel != null)
            authPanel.SetActive(false);

        if (splashPanel != null)
            splashPanel.SetActive(true);

        if (introPanel != null)
            introPanel.SetActive(false);

        if (txtStatus != null)
        {
            txtStatus.color = Color.white;
            txtStatus.text = "";
        }

        BuildServerConnectionUi();
    }

    private void Update()
    {
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "GameScene")
        {
            return;
        }

        UpdateGameStateOverlayText();
        UpdateGameplayButtons();

        if (Input.GetKeyDown(KeyCode.R) && rollButton != null && rollButton.gameObject.activeInHierarchy && rollButton.interactable)
        {
            SendDiceRollRequest();
        }

        if (Input.GetKeyDown(KeyCode.E) && endTurnButton != null && endTurnButton.interactable)
        {
            SendEndTurnRequest();
        }

        if (Input.GetKeyDown(KeyCode.B) && buyButton != null && buyButton.gameObject.activeInHierarchy && buyButton.interactable)
        {
            SendBuyPropertyRequest();
        }
    }

    private void OnGUI()
    {
        // Runtime IMGUI overlay is disabled. GameScene UI is bound through GameSceneUIBinder.
    }

    public void RegisterGameplayUi(
        Button roll,
        Button buy,
        Button endTurn,
        TextMeshProUGUI stateText,
        TextMeshProUGUI actionLogText,
        TextMeshProUGUI errorText)
    {
        rollButton = roll;
        buyButton = buy;
        endTurnButton = endTurn;
        gameStateOverlayText = stateText;
        gameActionLogText = actionLogText;
        gameErrorText = errorText;

        ConfigureGameplayText(gameStateOverlayText, 22f);
        ConfigureGameplayText(gameActionLogText, 18f);
        ConfigureGameplayText(gameErrorText, 18f);

        BindButton(rollButton, SendDiceRollRequest);
        BindButton(buyButton, SendBuyPropertyRequest);
        BindButton(endTurnButton, SendEndTurnRequest);

        UpdateGameStateOverlayText();
        UpdateGameplayButtons();
    }

    public void UnregisterGameplayUi()
    {
        rollButton = null;
        buyButton = null;
        endTurnButton = null;
        gameStateOverlayText = null;
        gameActionLogText = null;
        gameErrorText = null;
    }

    public IReadOnlyList<ChatMessageData> GetGameChatMessages()
    {
        return gameChatMessages.AsReadOnly();
    }

    private void BindButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button == null)
            return;

        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() => AudioManager.EnsureExists().PlayUiClick());
        button.onClick.AddListener(action);
    }

    private void ConfigureGameplayText(TextMeshProUGUI text, float fontSize)
    {
        if (text == null)
            return;

        text.fontSize = fontSize;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Ellipsis;
    }

    private void UpdateGameStateOverlayText()
    {
        if (gameStateOverlayText == null && gameActionLogText == null && gameErrorText == null)
            return;

        GameStateData state = GameSession.CurrentState;

        if (state == null)
        {
            if (gameStateOverlayText != null)
                gameStateOverlayText.text = "Dang cho trang thai game...";
            if (gameActionLogText != null)
                gameActionLogText.text = "";
            if (gameErrorText != null)
                gameErrorText.text = "";
            return;
        }

        if (gameStateOverlayText != null)
            gameStateOverlayText.text = BuildGameStateOverlayText(state);

        if (gameActionLogText != null)
            gameActionLogText.text = BuildActionLogText(state);

        if (gameErrorText != null)
            gameErrorText.text = lastGameActionError;
    }

    private string BuildGameStateOverlayText(GameStateData state)
    {
        StringBuilder builder = new StringBuilder();

        builder.AppendLine($"Room {state.RoomId} | Turn {state.TurnNumber} | {GetRemainingTurnSeconds(state)}s");

        if (state.IsFinished)
        {
            builder.AppendLine($"Game Over | Winner: {ShortName(state.WinnerUsername)}");
        }
        else
        {
            builder.AppendLine($"Turn: {ShortName(state.CurrentTurnUsername)} | {(state.HasRolledThisTurn ? "Rolled" : "Need roll")}");
        }

        if (state.LastDiceTotal > 0)
        {
            builder.AppendLine($"Dice: {state.LastDice1} + {state.LastDice2} = {state.LastDiceTotal}");
        }

        if (state.Players != null)
        {
            foreach (GamePlayerStateData player in state.Players)
            {
                string status = player.IsBankrupt ? "BANKRUPT" : (player.IsConnected ? "ACTIVE" : "DISCONNECTED");
                builder.AppendLine($"{ShortName(player.Username)} P{player.Position} ${player.Money:N0} {status}");
            }
        }

        builder.Append(GetOwnedPropertiesLine(state));

        return builder.ToString();
    }

    private string BuildActionLogText(GameStateData state)
    {
        StringBuilder builder = new StringBuilder();
        builder.AppendLine("Log:");

        if (!string.IsNullOrWhiteSpace(state.LastActionMessage))
        {
            builder.AppendLine($"Now: {CompactLine(state.LastActionMessage, 56)}");
        }
        else if (!string.IsNullOrWhiteSpace(lastClientActionStatus))
        {
            builder.AppendLine(lastClientActionStatus);
        }

        if (state.ActionLog == null || state.ActionLog.Count == 0)
        {
            if (string.IsNullOrWhiteSpace(state.LastActionMessage) &&
                string.IsNullOrWhiteSpace(lastClientActionStatus))
            {
                builder.AppendLine("No actions.");
            }

            return builder.ToString();
        }

        int startIndex = Math.Max(0, state.ActionLog.Count - 2);

        for (int i = startIndex; i < state.ActionLog.Count; i++)
        {
            builder.AppendLine(CompactLine(state.ActionLog[i], 56));
        }

        return builder.ToString();
    }

    private string GetOwnedPropertiesLine(GameStateData state)
    {
        if (state.Properties == null || state.Players == null)
            return "Owned: None";

        StringBuilder builder = new StringBuilder("Owned: ");
        int count = 0;

        foreach (KeyValuePair<int, GamePropertyStateData> propertyPair in state.Properties)
        {
            GamePropertyStateData property = propertyPair.Value;

            if (property == null || property.OwnerPlayerIndex < 0)
                continue;

            string ownerName = GetPlayerNameByIndex(state, property.OwnerPlayerIndex);
            builder.Append($"{property.PositionIndex}->{ShortName(ownerName)} ");
            count++;

            if (count >= 3)
                break;
        }

        if (count == 0)
            builder.Append("None");

        return builder.ToString();
    }

    private string GetPlayerNameByIndex(GameStateData state, int playerIndex)
    {
        if (state.Players == null)
            return $"P{playerIndex}";

        foreach (GamePlayerStateData player in state.Players)
        {
            if (player.PlayerIndex == playerIndex)
                return player.Username;
        }

        return $"P{playerIndex}";
    }

    private string ShortName(string username)
    {
        if (string.IsNullOrWhiteSpace(username))
            return "Player";

        int atIndex = username.IndexOf("@", StringComparison.Ordinal);

        if (atIndex > 0)
            username = username.Substring(0, atIndex);

        if (username.Length > 12)
            return username.Substring(0, 12);

        return username;
    }

    private string CompactLine(string text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";

        string compact = text.Replace("\r", " ").Replace("\n", " ").Trim();

        while (compact.Contains("  "))
            compact = compact.Replace("  ", " ");

        if (compact.Length <= maxLength)
            return compact;

        return compact.Substring(0, maxLength) + "...";
    }

    private void UpdateGameplayButtons()
    {
        if (rollButton == null || endTurnButton == null)
            return;

        GameStateData state = GameSession.CurrentState;
        GamePlayerStateData localPlayer = GetLocalPlayer(state);

        if (state == null || localPlayer == null)
        {
            rollButton.gameObject.SetActive(false);
            rollButton.interactable = false;
            if (buyButton != null)
            {
                buyButton.gameObject.SetActive(false);
                buyButton.interactable = false;
            }
            endTurnButton.interactable = false;
            return;
        }

        bool isMyTurn = !state.IsFinished &&
            localPlayer.IsConnected &&
            !localPlayer.IsBankrupt &&
            !state.IsWaitingForCardChoice &&
            !state.IsWaitingForPropertySale &&
            localPlayer.PlayerIndex == state.CurrentTurnPlayerIndex;

        bool canRoll = isMyTurn && !state.HasRolledThisTurn;
        rollButton.gameObject.SetActive(canRoll);
        rollButton.interactable = canRoll;

        if (buyButton != null)
        {
            buyButton.gameObject.SetActive(false);
            buyButton.interactable = false;
        }

        endTurnButton.interactable = isMyTurn && state.HasRolledThisTurn;
    }

    private GamePlayerStateData GetLocalPlayer(GameStateData state)
    {
        if (state == null || state.Players == null)
            return null;

        string username = PlayerSession.Instance?.Username ?? "";

        foreach (GamePlayerStateData player in state.Players)
        {
            if (player.Username == username)
                return player;
        }

        return null;
    }

    private bool CanLocalPlayerBuyCurrentProperty(GameStateData state, GamePlayerStateData localPlayer)
    {
        if (state.Properties == null || localPlayer == null)
            return false;

        if (!state.Properties.TryGetValue(localPlayer.Position, out GamePropertyStateData property))
            return false;

        if (property == null || property.OwnerPlayerIndex >= 0 || property.BuyPrice <= 0)
            return false;

        if (property.Type != "City" && property.Type != "Resort")
            return false;




        return localPlayer.Money >= property.BuyPrice;
    }

    private int GetRemainingTurnSeconds(GameStateData state)
    {
        if (state == null || state.IsFinished || state.TurnEndsAtUtcTicks <= 0)
            return 0;

        long estimatedServerNowTicks = DateTime.UtcNow.Ticks + serverClockOffsetTicks;
        long remainingTicks = state.TurnEndsAtUtcTicks - estimatedServerNowTicks;

        if (remainingTicks <= 0)
            return 0;

        return Math.Max(0, (int)Math.Ceiling(TimeSpan.FromTicks(remainingTicks).TotalSeconds));
    }

    private void SyncServerClock(GameStateData state)
    {
        if (state == null || state.ServerUtcTicks <= 0)
            return;

        serverClockOffsetTicks = state.ServerUtcTicks - DateTime.UtcNow.Ticks;
    }

    private void BuildServerConnectionUi()
    {
        if (serverConnectionRoot != null)
        {
            serverConnectionRoot.gameObject.SetActive(true);
            serverConnectionRoot.SetAsLastSibling();
            return;
        }

        Canvas canvas = FindObjectOfType<Canvas>();
        if (canvas == null)
        {
            Debug.LogWarning("[NetworkManager] Canvas not found; connecting with saved endpoint.");
            BeginServerConnection(ServerConnectionConfig.Current);
            return;
        }

        EnsureEventSystem();

        ServerConnectionConfigData endpoint = ServerConnectionConfig.Current;

        GameObject rootObject = new GameObject("Panel_ServerConnection", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        serverConnectionRoot = rootObject.GetComponent<RectTransform>();
        serverConnectionRoot.SetParent(canvas.transform, false);
        serverConnectionRoot.anchorMin = Vector2.zero;
        serverConnectionRoot.anchorMax = Vector2.one;
        serverConnectionRoot.offsetMin = Vector2.zero;
        serverConnectionRoot.offsetMax = Vector2.zero;
        serverConnectionRoot.SetAsLastSibling();

        Image overlay = rootObject.GetComponent<Image>();
        overlay.color = new Color(0.02f, 0.03f, 0.05f, 0.64f);
        overlay.raycastTarget = true;

        GameObject cardObject = new GameObject("Card_ServerConnection", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform card = cardObject.GetComponent<RectTransform>();
        card.SetParent(serverConnectionRoot, false);
        SetServerConnectionRect(card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(590f, 480f));

        Image cardImage = cardObject.GetComponent<Image>();
        cardImage.color = new Color(0.07f, 0.10f, 0.15f, 0.96f);
        cardImage.raycastTarget = true;

        TextMeshProUGUI title = CreateServerConnectionText("Txt_ServerTitle", card, "Ket noi server", 34f, FontStyles.Bold, Color.white);
        title.alignment = TextAlignmentOptions.Center;
        SetServerConnectionRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(-64f, 48f));

        TextMeshProUGUI subtitle = CreateServerConnectionText("Txt_ServerSubtitle", card, "Host: Connect Local\nMay khac: nhap IP roi Join LAN", 16f, FontStyles.Normal, new Color(0.82f, 0.88f, 0.94f, 1f));
        subtitle.alignment = TextAlignmentOptions.Center;
        subtitle.enableWordWrapping = true;
        subtitle.overflowMode = TextOverflowModes.Overflow;
        subtitle.lineSpacing = 2f;
        SetServerConnectionRect(subtitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -88f), new Vector2(-100f, 58f));

        TextMeshProUGUI hostLabel = CreateServerConnectionText("Txt_ServerHostLabel", card, "Server IP", 18f, FontStyles.Bold, new Color(0.82f, 0.88f, 0.94f, 1f));
        SetServerConnectionRect(hostLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(84f, -150f), new Vector2(160f, 28f));

        inpServerHost = CreateServerConnectionInput("Inp_ServerHost", card, endpoint.Host, "192.168.1.4");
        SetServerConnectionRect(inpServerHost.GetComponent<RectTransform>(), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(84f, -184f), new Vector2(-230f, 48f));

        TextMeshProUGUI portLabel = CreateServerConnectionText("Txt_ServerPortLabel", card, "Port", 18f, FontStyles.Bold, new Color(0.82f, 0.88f, 0.94f, 1f));
        SetServerConnectionRect(portLabel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-84f, -150f), new Vector2(120f, 28f));

        inpServerPort = CreateServerConnectionInput("Inp_ServerPort", card, endpoint.Port.ToString(), "8080");
        inpServerPort.contentType = TMP_InputField.ContentType.IntegerNumber;
        SetServerConnectionRect(inpServerPort.GetComponent<RectTransform>(), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-84f, -184f), new Vector2(130f, 48f));

        BuildServerDisplayControls(card);

        btnConnectLocal = CreateServerConnectionButton("Btn_ConnectLocal", card, "Connect Local", new Color(0.16f, 0.50f, 0.92f, 1f));
        SetServerConnectionRect(btnConnectLocal.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(84f, 78f), new Vector2(190f, 54f));
        btnConnectLocal.onClick.AddListener(() =>
        {
            AudioManager.EnsureExists().PlayUiClick();
            BeginServerConnection(BuildEndpoint("127.0.0.1"));
        });

        btnJoinLan = CreateServerConnectionButton("Btn_JoinLan", card, "Join LAN", new Color(0.12f, 0.62f, 0.32f, 1f));
        SetServerConnectionRect(btnJoinLan.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-84f, 78f), new Vector2(190f, 54f));
        btnJoinLan.onClick.AddListener(() =>
        {
            AudioManager.EnsureExists().PlayUiClick();
            BeginServerConnection(BuildEndpoint(inpServerHost != null ? inpServerHost.text : ""));
        });

        TextMeshProUGUI hint = CreateServerConnectionText("Txt_ServerHint", card, "IP se duoc luu lai, lan sau game tu dien san.", 16f, FontStyles.Normal, new Color(0.65f, 0.74f, 0.82f, 1f));
        hint.alignment = TextAlignmentOptions.Center;
        SetServerConnectionRect(hint.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(-84f, 34f));
    }

    private void BuildServerDisplayControls(Transform card)
    {
        TextMeshProUGUI displayLabel = CreateServerConnectionText("Txt_DisplayLabel", card, "Do phan giai", 17f, FontStyles.Bold, new Color(0.82f, 0.88f, 0.94f, 1f));
        displayLabel.alignment = TextAlignmentOptions.Left;
        SetServerConnectionRect(displayLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(84f, -252f), new Vector2(180f, 26f));

        DisplaySettingsManager.DisplayPreset[] presets = DisplaySettingsManager.Presets;
        for (int i = 0; i < presets.Length; i++)
        {
            int index = i;
            Button button = CreateServerConnectionButton("Btn_Display_" + presets[i].Label, card, presets[i].Label, new Color(0.20f, 0.27f, 0.35f, 1f));
            TextMeshProUGUI label = button.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null)
                label.fontSize = 15f;

            SetServerConnectionRect(
                button.GetComponent<RectTransform>(),
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(84f + i * 112f, -286f),
                new Vector2(102f, 42f));

            button.onClick.AddListener(() =>
            {
                AudioManager.EnsureExists().PlayUiClick();
                DisplaySettingsManager.ApplyPreset(index, fullscreen: false);
            });
        }

        Button fullscreenButton = CreateServerConnectionButton("Btn_DisplayFullscreen", card, "FULL", new Color(0.42f, 0.34f, 0.66f, 1f));
        TextMeshProUGUI fullscreenLabel = fullscreenButton.GetComponentInChildren<TextMeshProUGUI>();
        if (fullscreenLabel != null)
            fullscreenLabel.fontSize = 15f;

        SetServerConnectionRect(
            fullscreenButton.GetComponent<RectTransform>(),
            new Vector2(1f, 1f),
            new Vector2(1f, 1f),
            new Vector2(1f, 1f),
            new Vector2(-84f, -286f),
            new Vector2(82f, 42f));

        fullscreenButton.onClick.AddListener(() =>
        {
            AudioManager.EnsureExists().PlayUiClick();
            DisplaySettingsManager.SetFullscreen(!DisplaySettingsManager.IsFullscreen);
        });
    }

    private ServerConnectionConfigData BuildEndpoint(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
            host = ServerConnectionConfig.Current.Host;

        int port = ServerConnectionConfig.Current.Port;
        if (inpServerPort != null && int.TryParse(inpServerPort.text, out int parsedPort))
            port = parsedPort;

        return ServerConnectionConfig.CreateEndpoint(host, port, ServerConnectionConfig.Current.ConnectTimeoutSeconds);
    }

    private async void BeginServerConnection(ServerConnectionConfigData endpoint)
    {
        if (isConnectingToServer || endpoint == null)
            return;

        if (string.IsNullOrWhiteSpace(endpoint.Host))
        {
            if (txtStatus != null)
            {
                txtStatus.color = Color.red;
                txtStatus.text = "Nhap IP server truoc khi ket noi.";
            }
            return;
        }

        isConnectingToServer = true;
        SetServerConnectionInteractable(false);

        bool connected = await ConnectToServerAsync(endpoint);
        if (connected)
        {
            ServerConnectionConfig.Save(endpoint);
            if (serverConnectionRoot != null)
                serverConnectionRoot.gameObject.SetActive(false);
        }
        else
        {
            SetServerConnectionInteractable(true);
            if (serverConnectionRoot != null)
            {
                serverConnectionRoot.gameObject.SetActive(true);
                serverConnectionRoot.SetAsLastSibling();
            }
        }

        isConnectingToServer = false;
    }

    private void SetServerConnectionInteractable(bool interactable)
    {
        if (inpServerHost != null)
            inpServerHost.interactable = interactable;
        if (inpServerPort != null)
            inpServerPort.interactable = interactable;
        if (btnConnectLocal != null)
            btnConnectLocal.interactable = interactable;
        if (btnJoinLan != null)
            btnJoinLan.interactable = interactable;
    }

    private static void EnsureEventSystem()
    {
        if (FindObjectOfType<UnityEngine.EventSystems.EventSystem>() != null)
            return;

        new GameObject(
            "EventSystem",
            typeof(UnityEngine.EventSystems.EventSystem),
            typeof(UnityEngine.EventSystems.StandaloneInputModule));
    }

    private TextMeshProUGUI CreateServerConnectionText(string name, Transform parent, string content, float fontSize, FontStyles style, Color color)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);

        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        text.text = content;
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.color = color;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
        return text;
    }

    private TMP_InputField CreateServerConnectionInput(string name, Transform parent, string value, string placeholderText)
    {
        GameObject inputObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(TMP_InputField));
        RectTransform rect = inputObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);

        Image image = inputObject.GetComponent<Image>();
        image.color = new Color(0.94f, 0.97f, 1f, 0.98f);
        image.raycastTarget = true;

        TMP_InputField input = inputObject.GetComponent<TMP_InputField>();
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.selectionColor = new Color(0.12f, 0.62f, 0.32f, 0.35f);

        TextMeshProUGUI text = CreateServerConnectionText("Text", rect, "", 22f, FontStyles.Bold, new Color(0.06f, 0.08f, 0.11f, 1f));
        text.alignment = TextAlignmentOptions.MidlineLeft;
        SetServerConnectionRect(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        SetServerConnectionOffsets(text.rectTransform, 14f, 8f, 14f, 8f);

        TextMeshProUGUI placeholder = CreateServerConnectionText("Placeholder", rect, placeholderText, 22f, FontStyles.Normal, new Color(0.35f, 0.42f, 0.48f, 0.75f));
        placeholder.alignment = TextAlignmentOptions.MidlineLeft;
        SetServerConnectionRect(placeholder.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        SetServerConnectionOffsets(placeholder.rectTransform, 14f, 8f, 14f, 8f);

        input.textComponent = text;
        input.placeholder = placeholder;
        input.text = value ?? "";
        input.ForceLabelUpdate();
        return input;
    }

    private Button CreateServerConnectionButton(string name, Transform parent, string label, Color color)
    {
        GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);

        Image image = buttonObject.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = true;

        Button button = buttonObject.GetComponent<Button>();
        ColorBlock colors = button.colors;
        colors.normalColor = color;
        colors.highlightedColor = Color.Lerp(color, Color.white, 0.14f);
        colors.pressedColor = Color.Lerp(color, Color.black, 0.16f);
        colors.disabledColor = new Color(0.24f, 0.28f, 0.34f, 0.75f);
        button.colors = colors;

        TextMeshProUGUI text = CreateServerConnectionText("Text", rect, label, 21f, FontStyles.Bold, Color.white);
        text.alignment = TextAlignmentOptions.Center;
        SetServerConnectionRect(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        return button;
    }

    private static void SetServerConnectionRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPosition, Vector2 sizeDelta)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = sizeDelta;
    }

    private static void SetServerConnectionOffsets(RectTransform rect, float left, float top, float right, float bottom)
    {
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }

    private async Task<bool> ConnectToServerAsync(ServerConnectionConfigData endpoint)
    {
        try
        {
            ServerStream = null;
            ClientSocket?.Close();
            ClientSocket = new TcpClient();
            ClientSocket.NoDelay = true;

            // Endpoint comes from StreamingAssets/server-config.json or command-line overrides.
            if (txtStatus != null)
            {
                txtStatus.color = Color.white;
                txtStatus.text = $"Dang ket noi {endpoint.Host}:{endpoint.Port}...";
            }

            Task connectTask = ClientSocket.ConnectAsync(endpoint.Host, endpoint.Port);
            Task timeoutTask = Task.Delay(TimeSpan.FromSeconds(endpoint.ConnectTimeoutSeconds));
            Task completedTask = await Task.WhenAny(connectTask, timeoutTask);

            if (completedTask != connectTask)
                throw new TimeoutException($"Connection timeout after {endpoint.ConnectTimeoutSeconds}s.");

            await connectTask;

            ServerStream = ClientSocket.GetStream();

            if (txtStatus != null)
            {
                txtStatus.color = Color.green;
                txtStatus.text = "Kết nối thành công!";
            }

            await Task.Delay(1000);

            if (splashPanel != null)
                splashPanel.SetActive(false);

            if (introPanel != null)
                introPanel.SetActive(true);

            if (authPanel != null)
                authPanel.SetActive(false);

            Debug.Log("[NetworkManager] Kết nối TCP thành công.");

            // KHÔNG gọi StartListeningToServer() ở đây.
            // Vì AuthManager hiện tại vẫn tự đọc response login/register.
            // LobbyManager.Start() sẽ gọi StartListeningToServer() sau khi vào LobbyScene.
            return true;
        }
        catch (Exception ex)
        {
            ServerStream = null;
            ClientSocket?.Close();
            ClientSocket = null;

            if (txtStatus != null)
            {
                txtStatus.color = Color.red;
                txtStatus.text = $"Không thể kết nối {endpoint.Host}:{endpoint.Port}";
            }

            Debug.LogError($"[NetworkManager] TCP {endpoint.Host}:{endpoint.Port} error: {ex.Message}");
            return false;
        }
    }

    // ============================================================
    // GỬI PACKET DÙNG CHUNG
    // Có thể dùng dần để thay thế SendPacketToServer trong LobbyManager.
    // ============================================================
    public async void SendPacket(object packetObject)
    {
        if (ServerStream == null)
        {
            Debug.LogWarning("[NetworkManager] ServerStream null, không thể gửi packet.");
            return;
        }

        try
        {
            string json = JsonConvert.SerializeObject(packetObject);
            string message = json + "<EOF>";
            byte[] data = Encoding.UTF8.GetBytes(message);

            await ServerStream.WriteAsync(data, 0, data.Length);
            await ServerStream.FlushAsync();

            Debug.Log($"[NetworkManager] Đã gửi: {json}");
        }
        catch (Exception ex)
        {
            Debug.LogError($"[NetworkManager] Lỗi gửi packet: {ex.Message}");
        }
    }

    // ============================================================
    // VÒNG LẶP LẮNG NGHE SERVER
    // Gọi từ LobbyManager.Start()
    // ============================================================
    private void SendDiceRollRequest()
    {
        var packet = new
        {
            Type = "ROLL_DICE",
            Payload = new
            {
                RoomId = GameSession.RoomId,
                Username = PlayerSession.Instance?.Username
            }
        };

        SendPacket(packet);
        lastClientActionStatus = "Sent: Roll";
        UpdateGameStateOverlayText();
        Debug.Log("[NetworkManager] Đã gửi yêu cầu DiceRoll bằng phím R.");
    }

    private void SendEndTurnRequest()
    {
        var packet = new
        {
            Type = "END_TURN",
            Payload = new
            {
                RoomId = GameSession.RoomId,
                Username = PlayerSession.Instance?.Username
            }
        };

        SendPacket(packet);
        lastClientActionStatus = "Sent: End turn";
        UpdateGameStateOverlayText();
        Debug.Log("[NetworkManager] Đã gửi yêu cầu END_TURN bằng phím E.");
    }

    public void SendBuyPropertyRequest()
    {
        var packet = new
        {
            Type = "BUY_PROPERTY",
            Payload = new
            {
                RoomId = GameSession.RoomId,
                Username = PlayerSession.Instance?.Username
            }
        };

        SendPacket(packet);
        AudioManager.EnsureExists().PlaySfx("buy");
        lastClientActionStatus = "Sent: Buy";
        UpdateGameStateOverlayText();
        Debug.Log("[NetworkManager] Đã gửi yêu cầu BUY_PROPERTY bằng phím B.");
    }

    public void SendBuyoutPropertyRequest(int positionIndex)
    {
        var packet = new
        {
            Type = "BUYOUT_PROPERTY",
            Payload = new
            {
                RoomId = GameSession.RoomId,
                Username = PlayerSession.Instance?.Username,
                PositionIndex = positionIndex
            }
        };

        SendPacket(packet);
        AudioManager.EnsureExists().PlaySfx("buy");
        lastClientActionStatus = "Sent: Buyout";
        UpdateGameStateOverlayText();
        Debug.Log($"[NetworkManager] Sent BUYOUT_PROPERTY for position {positionIndex}.");
    }

    public void SendBuildPropertyRequest(int positionIndex)
    {
        var packet = new
        {
            Type = "BUILD_PROPERTY",
            Payload = new
            {
                RoomId = GameSession.RoomId,
                Username = PlayerSession.Instance?.Username,
                PositionIndex = positionIndex
            }
        };

        SendPacket(packet);
        AudioManager.EnsureExists().PlaySfx("build");
        lastClientActionStatus = "Sent: Build";
        UpdateGameStateOverlayText();
        Debug.Log($"[NetworkManager] Sent BUILD_PROPERTY for position {positionIndex}.");
    }

    public void SendUseCardRequest(string cardEffectCode)
    {
        if (string.IsNullOrWhiteSpace(cardEffectCode))
            return;

        var packet = new
        {
            Type = "USE_CARD",
            Payload = new
            {
                RoomId = GameSession.RoomId,
                Username = PlayerSession.Instance?.Username,
                CardId = cardEffectCode
            }
        };

        SendPacket(packet);
        lastClientActionStatus = $"Sent: Use {cardEffectCode}";
        UpdateGameStateOverlayText();
        Debug.Log($"[NetworkManager] Sent USE_CARD {cardEffectCode}.");
    }

    public void SendCardChoiceMade(string cardEffectCode, int positionIndex)
    {
        if (string.IsNullOrWhiteSpace(cardEffectCode))
            return;

        var packet = new
        {
            Type = "CARD_CHOICE_MADE",
            Payload = new
            {
                RoomId = GameSession.RoomId,
                Username = PlayerSession.Instance?.Username,
                EffectCode = cardEffectCode,
                PositionIndex = positionIndex
            }
        };

        SendPacket(packet);
        lastClientActionStatus = $"Sent: {cardEffectCode} target {positionIndex}";
        UpdateGameStateOverlayText();
        Debug.Log($"[NetworkManager] Sent CARD_CHOICE_MADE {cardEffectCode} -> {positionIndex}.");
    }

    public void SendCardChoiceCancel(string cardEffectCode)
    {
        var packet = new
        {
            Type = "CARD_CHOICE_MADE",
            Payload = new
            {
                RoomId = GameSession.RoomId,
                Username = PlayerSession.Instance?.Username,
                EffectCode = cardEffectCode,
                Cancel = true
            }
        };

        SendPacket(packet);
        lastClientActionStatus = $"Sent: Cancel {cardEffectCode}";
        UpdateGameStateOverlayText();
    }

    public void SendResumeGameRequest()
    {
        if (PlayerSession.Instance == null)
            return;

        var packet = new
        {
            Type = "RESUME_GAME",
            Payload = new
            {
                Username = PlayerSession.Instance.Username
            }
        };

        SendPacket(packet);
        Debug.Log("[NetworkManager] Sent RESUME_GAME.");
    }

    public void SendGameChatMessage(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        string trimmedMessage = message.Replace("\r", " ").Replace("\n", " ").Trim();

        if (trimmedMessage.Length > 160)
            trimmedMessage = trimmedMessage.Substring(0, 160);

        var packet = new
        {
            Type = "CHAT_MESSAGE",
            Payload = new
            {
                RoomId = GameSession.RoomId,
                Username = PlayerSession.Instance?.Username,
                Message = trimmedMessage
            }
        };

        SendPacket(packet);
    }

    public void SendLeaveRoomRequest()
    {
        var packet = new
        {
            Type = "LEAVE_ROOM",
            Payload = new
            {
                RoomId = GameSession.RoomId,
                Username = PlayerSession.Instance?.Username
            }
        };

        SendPacket(packet);
    }

    public void SendPauseRequest()
    {
        SendPacket(new
        {
            Type = "REQUEST_PAUSE",
            Payload = new { RoomId = GameSession.RoomId }
        });
    }

    public void SendPauseVote(bool accept)
    {
        SendPacket(new
        {
            Type = "PAUSE_VOTE",
            Payload = new { RoomId = GameSession.RoomId, Accept = accept }
        });
    }

    public void SendResumeGameplayRequest()
    {
        SendPacket(new
        {
            Type = "RESUME_GAMEPLAY",
            Payload = new { RoomId = GameSession.RoomId }
        });
    }

    public void SendSurrenderRequest()
    {
        SendPacket(new
        {
            Type = "SURRENDER_GAME",
            Payload = new { RoomId = GameSession.RoomId }
        });
    }

    public void RequestLeaderboard()
    {
        var packet = new
        {
            Type = "GET_LEADERBOARD",
            Payload = new { }
        };

        SendPacket(packet);
    }

    public void SendSellPropertyForDebtRequest(int positionIndex)
    {
        var packet = new
        {
            Type = "SELL_PROPERTY_FOR_DEBT",
            Payload = new
            {
                RoomId = GameSession.RoomId,
                Username = PlayerSession.Instance?.Username,
                PositionIndex = positionIndex
            }
        };

        SendPacket(packet);
        Debug.Log($"[NetworkManager] Sent SELL_PROPERTY_FOR_DEBT Position={positionIndex}.");
    }

    private void AddGameChatMessage(ChatMessageData chatMessage)
    {
        if (chatMessage == null || string.IsNullOrWhiteSpace(chatMessage.Message))
            return;

        if (string.IsNullOrWhiteSpace(chatMessage.Username))
            chatMessage.Username = "Player";

        gameChatMessages.Add(chatMessage);

        while (gameChatMessages.Count > MaxChatMessages)
            gameChatMessages.RemoveAt(0);

        GameChatMessageReceived?.Invoke(chatMessage);
    }

    public async void StartListeningToServer()
    {
        if (isListening)
        {
            Debug.Log("[NetworkManager] Đã listen rồi, bỏ qua.");
            return;
        }

        if (ServerStream == null || ClientSocket == null)
        {
            Debug.LogWarning("[NetworkManager] Chưa có kết nối server để listen.");
            return;
        }

        isListening = true;
        pendingData = "";

        Debug.Log("[NetworkManager] Bắt đầu lắng nghe server.");

        try
        {
            while (ClientSocket != null && ClientSocket.Connected && ServerStream != null)
            {
                int bytesRead = await ServerStream.ReadAsync(buffer, 0, buffer.Length);

                if (bytesRead <= 0)
                {
                    break;
                }

                pendingData += Encoding.UTF8.GetString(buffer, 0, bytesRead);

                while (pendingData.Contains("<EOF>"))
                {
                    int eofIndex = pendingData.IndexOf("<EOF>", StringComparison.Ordinal);
                    string packet = pendingData.Substring(0, eofIndex).Trim();

                    pendingData = pendingData.Substring(eofIndex + "<EOF>".Length);

                    if (!string.IsNullOrWhiteSpace(packet))
                    {
                        ProcessServerMessage(packet);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[NetworkManager] Vòng lặp lắng nghe kết thúc: {ex.Message}");
        }
        finally
        {
            isListening = false;
        }
    }

    // ============================================================
    // XỬ LÝ GÓI TIN TỪ SERVER
    // ============================================================
    private void ProcessServerMessage(string serverMessage)
    {
        if (string.IsNullOrWhiteSpace(serverMessage))
            return;

        Debug.Log($"[NetworkManager] Nhận: {serverMessage}");

        // Server login hiện tại trả legacy dạng SUCCESS|uid|token.
        // Trong flow hiện tại AuthManager đã đọc phần này trước khi vào Lobby,
        // nên nếu NetworkManager có lỡ nhận thì bỏ qua để tránh parse JSON lỗi.
        if (serverMessage.StartsWith("SUCCESS") || serverMessage.StartsWith("FAIL"))
        {
            Debug.Log($"[NetworkManager] Nhận legacy auth response, bỏ qua: {serverMessage}");
            return;
        }

        try
        {
            JObject data = JObject.Parse(serverMessage);
            string type = data["Type"]?.ToString() ?? "";

            switch (type)
            {
                // ====================================================
                // ROOM CREATED
                // ====================================================
                case "ROOM_CREATED":
                    {
                        string roomId = data["Payload"]?["RoomId"]?.ToString() ?? "";
                        string mapName = data["Payload"]?["MapName"]?.ToString() ?? "";

                        FindObjectOfType<LobbyManager>()?.OnRoomCreatedSuccess(roomId, mapName);
                        break;
                    }

                case "CREATE_ROOM_FAILED":
                    {
                        string message = data["Payload"]?["Message"]?.ToString() ?? "Tạo phòng thất bại.";
                        Debug.LogWarning($"[NetworkManager] CREATE_ROOM_FAILED: {message}");

                        FindObjectOfType<LobbyManager>()?.OnCreateRoomFailed(message);
                        break;
                    }

                // ====================================================
                // ROOM UPDATE
                // ====================================================
                case "ROOM_UPDATE":
                    {
                        List<PlayerSlotData> players = data["Payload"]?["Players"]
                            ?.ToObject<List<PlayerSlotData>>();

                        if (players != null)
                        {
                            FindObjectOfType<LobbyManager>()?.RefreshPlayerList(players);
                        }

                        break;
                    }

                // ====================================================
                // ROOM LIST
                // ====================================================
                case "ROOM_LIST_RESPONSE":
                    {
                        List<RoomSummaryData> rooms = data["Payload"]?["Rooms"]
                            ?.ToObject<List<RoomSummaryData>>();

                        FindObjectOfType<LobbyManager>()?.RefreshRoomList(rooms);
                        break;
                    }

                // ====================================================
                // JOIN ROOM
                // ====================================================
                case "JOIN_ROOM_SUCCESS":
                    {
                        string roomId = data["Payload"]?["RoomId"]?.ToString() ?? "";
                        string mapName = data["Payload"]?["MapName"]?.ToString() ?? "";

                        FindObjectOfType<LobbyManager>()?.OnJoinRoomSuccess(roomId, mapName);
                        break;
                    }

                case "JOIN_ROOM_FAILED":
                    {
                        string message = data["Payload"]?["Message"]?.ToString() ?? "Không thể vào phòng.";
                        FindObjectOfType<LobbyManager>()?.OnJoinRoomFailed(message);
                        break;
                    }

                // ====================================================
                // START GAME
                // ====================================================
                case "START_GAME_FAILED":
                    {
                        string message = data["Payload"]?["Message"]?.ToString() ?? "Không thể bắt đầu game.";
                        FindObjectOfType<LobbyManager>()?.OnStartGameFailed(message);
                        break;
                    }

                case "GAME_STARTING":
                    {
                        string roomId = data["Payload"]?["RoomId"]?.ToString() ?? "";
                        string mapName = data["Payload"]?["MapName"]?.ToString() ?? "";

                        List<PlayerSlotData> players = data["Payload"]?["Players"]
                            ?.ToObject<List<PlayerSlotData>>();

                        GameStateData gameState = data["Payload"]?["GameState"]
                            ?.ToObject<GameStateData>();

                        SyncServerClock(gameState);
                        GameSession.Initialize(roomId, mapName, players, gameState);
                        gameChatMessages.Clear();

                        Debug.Log(
                            $"[NetworkManager] GAME_STARTING Room={roomId}, Map={mapName}, " +
                            $"Players={players?.Count ?? 0}, CurrentTurn={gameState?.CurrentTurnUsername ?? "N/A"}"
                        );

                        UnityEngine.SceneManagement.SceneManager.LoadScene("GameScene");
                        break;
                    }

                case "GAME_STATE_UPDATE":
                    {
                        string message = data["Payload"]?["Message"]?.ToString() ?? "";
                        GameStateData gameState = data["Payload"]?["GameState"]
                            ?.ToObject<GameStateData>();

                        SyncServerClock(gameState);
                        GameSession.UpdateState(gameState);
                        lastGameActionError = "";
                        lastClientActionStatus = "";
                        UpdateGameStateOverlayText();
                        UpdateGameplayButtons();
                        DiceVisualUI.EnsureExists().NotifyStateUpdate(gameState);

                        BoardTokenManager tokenManager = FindObjectOfType<BoardTokenManager>();

                        if (tokenManager != null)
                        {
                            tokenManager.NotifyStateUpdate(gameState);
                        }

                        PlayerHandUI.EnsureExists().Refresh(gameState);
                        BoardTileInfoUI.EnsureExists().SyncCardChoiceState(gameState);
                        GameEventPopupUI.EnsureExists().ProcessGameStateUpdate(gameState, message);
                        PropertySaleUI.EnsureExists().Refresh(gameState);
                        GameSettingsUI.EnsureExists().Refresh(gameState);
                        MoneyFlowUI.EnsureExists().NotifyStateUpdate(gameState);

                        Debug.Log(
                            $"[NetworkManager] GAME_STATE_UPDATE Room={gameState?.RoomId ?? "N/A"}, " +
                            $"Turn={gameState?.TurnNumber ?? 0}, CurrentTurn={gameState?.CurrentTurnUsername ?? "N/A"}, " +
                            $"Message={message}"
                        );

                        break;
                    }

                case "RESUME_GAME_NONE":
                    {
                        string message = data["Payload"]?["Message"]?.ToString() ?? "No resumable game.";
                        FindObjectOfType<LobbyManager>()?.OnResumeGameNone(message);
                        Debug.Log($"[NetworkManager] RESUME_GAME_NONE: {message}");
                        break;
                    }

                case "REQUEST_CARD_CHOICE":
                    {
                        string effectCode = data["Payload"]?["EffectCode"]?.ToString() ?? "";
                        List<int> validTargets = data["Payload"]?["ValidTargetPositions"]?.ToObject<List<int>>() ??
                            new List<int>();

                        BoardTileInfoUI.EnsureExists().BeginCardTargetSelection(effectCode, validTargets);
                        lastClientActionStatus = $"Choose target for {effectCode}";
                        UpdateGameStateOverlayText();
                        Debug.Log($"[NetworkManager] REQUEST_CARD_CHOICE {effectCode}, Targets={validTargets.Count}");
                        break;
                    }

                case "CHAT_MESSAGE":
                    {
                        ChatMessageData chatMessage = data["Payload"]?.ToObject<ChatMessageData>();
                        AddGameChatMessage(chatMessage);
                        break;
                    }

                case "CARD_DRAWN":
                    {
                        string drawnByUsername = data["Payload"]?["DrawnByUsername"]?.ToString() ?? "";
                        string cardId = data["Payload"]?["CardId"]?.ToString() ?? "";
                        string cardName = data["Payload"]?["CardName"]?.ToString() ?? "";
                        string cardType = data["Payload"]?["CardType"]?.ToString() ?? "";
                        string detailEffect = data["Payload"]?["DetailEffect"]?.ToString() ?? "";

                        ChanceCardUI.EnsureExists()
                            .ShowCard(drawnByUsername, cardId, cardName, cardType, detailEffect);
                        AudioManager.EnsureExists().PlaySfx(GetCardDrawSoundKey(cardType));

                        Debug.Log(
                            $"[NetworkManager] CARD_DRAWN By={drawnByUsername}, " +
                            $"Card={cardName}, Type={cardType}, Effect={detailEffect}"
                        );
                        break;
                    }

                case "GAME_OVER":
                    {
                        GameOverData gameOver = data["Payload"]?.ToObject<GameOverData>();
                        GameOverReceived?.Invoke(gameOver);
                        
                        if (gameOver?.Rankings != null && PlayerSession.Instance != null)
                        {
                            var myRank = gameOver.Rankings.Find(r => r.UserId == PlayerSession.Instance.Uid);
                            if (myRank != null)
                            {
                                PlayerSession.Instance.AddPoints(myRank.ScoreEarned);
                            }
                        }
                        
                        GameEventPopupUI.EnsureExists().ShowGameOver(
                            gameOver,
                            () => GameOverUI.EnsureExists().Show(gameOver)
                        );
                        AudioManager.EnsureExists().PlaySfx(IsLocalWinner(gameOver) ? "winning" : "gameover");
                        Debug.Log($"[NetworkManager] GAME_OVER MatchId={gameOver?.MatchId ?? "N/A"}");
                        break;
                    }

                case "LEADERBOARD_DATA":
                    {
                        LeaderboardData leaderboard = data["Payload"]?.ToObject<LeaderboardData>();
                        LeaderboardReceived?.Invoke(leaderboard);
                        GameOverUI.EnsureExists().ShowLeaderboard(leaderboard);
                        Debug.Log($"[NetworkManager] LEADERBOARD_DATA Entries={leaderboard?.Entries?.Count ?? 0}");
                        break;
                    }

                case "GAME_ACTION_FAILED":
                    {
                        string message = data["Payload"]?["Message"]?.ToString() ?? "Hành động không hợp lệ.";
                        lastGameActionError = message;
                        lastClientActionStatus = "";
                        UpdateGameStateOverlayText();
                        UpdateGameplayButtons();
                        GameEventPopupUI.EnsureExists().ShowActionFailed(message);
                        Debug.LogWarning($"[NetworkManager] GAME_ACTION_FAILED: {message}");
                        break;
                    }

                // ====================================================
                // LEAVE / ROOM CLOSED
                // ====================================================
                case "LEAVE_ROOM_SUCCESS":
                    {
                        FindObjectOfType<LobbyManager>()?.OnLeaveRoomSuccess();
                        break;
                    }

                case "ROOM_CLOSED":
                    {
                        string message = data["Payload"]?["Message"]?.ToString() ?? "Phòng đã bị đóng.";
                        FindObjectOfType<LobbyManager>()?.OnRoomClosed(message);
                        break;
                    }

                // ====================================================
                // PROFILE
                // ====================================================
                case "SUCCESS_PROFILE":
                    {
                        string newUsername = data["Payload"]?["NewUsername"]?.ToString() ?? "";
                        string newAvatarId = data["Payload"]?["NewAvatarId"]?.ToString() ?? "";

                        FindObjectOfType<LobbyManager>()?.OnProfileUpdateSuccess(newUsername, newAvatarId);
                        break;
                    }

                case "FAIL_PROFILE":
                    {
                        string errorMsg = data["Payload"]?["Message"]?.ToString() ?? "Lỗi không xác định";
                        FindObjectOfType<LobbyManager>()?.OnProfileUpdateFailed(errorMsg);
                        break;
                    }

                default:
                    {
                        Debug.Log($"[NetworkManager] Gói tin chưa xử lý: {type}");
                        break;
                    }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[NetworkManager] Lỗi parse JSON: {ex.Message}\nNội dung: {serverMessage}");
        }
    }

    private string GetCardDrawSoundKey(string cardType)
    {
        string normalized = (cardType ?? "").Trim().ToLowerInvariant();

        if (normalized.Contains("wood"))
            return "woodcard";

        return "goldencard";
    }

    private bool IsLocalWinner(GameOverData gameOver)
    {
        string localUsername = PlayerSession.Instance?.Username ?? "";

        if (string.IsNullOrWhiteSpace(localUsername))
            return false;

        if (gameOver?.Rankings != null)
        {
            foreach (RankingEntryData entry in gameOver.Rankings)
            {
                if (entry == null || entry.Rank != 1)
                    continue;

                if (string.Equals(entry.DisplayName, localUsername, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(entry.UserId, localUsername, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        GameStateData state = GameSession.CurrentState;
        return state != null &&
            string.Equals(state.WinnerUsername, localUsername, StringComparison.OrdinalIgnoreCase);
    }

    // ============================================================
    // NGẮT KẾT NỐI
    // ============================================================
    public void Disconnect()
    {
        try
        {
            isListening = false;

            ServerStream?.Close();
            ClientSocket?.Close();

            ServerStream = null;
            ClientSocket = null;

            Debug.Log("[NetworkManager] Đã ngắt kết nối.");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[NetworkManager] Lỗi Disconnect: {ex.Message}");
        }
    }

    private void OnApplicationQuit()
    {
        Disconnect();
    }
}
