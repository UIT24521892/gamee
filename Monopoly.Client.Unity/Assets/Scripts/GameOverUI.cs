using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameOverUI : MonoBehaviour
{
    private static GameOverUI instance;

    private GameObject root;
    private TextMeshProUGUI titleText;
    private TextMeshProUGUI matchText;
    private TextMeshProUGUI contentText;
    private ScrollRect contentScrollRect;

    private static string ShortName(string username, int maxLength = 18)
    {
        if (string.IsNullOrWhiteSpace(username))
            return "Player";

        int atIndex = username.IndexOf("@", StringComparison.Ordinal);
        if (atIndex > 0)
            username = username.Substring(0, atIndex);

        if (username.Length <= maxLength)
            return username;

        return username.Substring(0, maxLength - 3) + "...";
    }

    public static GameOverUI EnsureExists()
    {
        if (instance != null)
            return instance;

        GameObject go = new GameObject("GameOverUI");
        instance = go.AddComponent<GameOverUI>();
        return instance;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        BuildUi();
        Hide();
    }

    public void Show(GameOverData gameOver)
    {
        if (root == null)
            BuildUi();

        titleText.text = "Kết thúc trận";
        matchText.text = string.IsNullOrWhiteSpace(gameOver?.Reason)
            ? (string.IsNullOrWhiteSpace(gameOver?.MatchId) ? "Trận đấu kết thúc" : $"Match: {gameOver.MatchId}")
            : gameOver.Reason;
        contentText.text = BuildRankingText(gameOver?.Rankings);
        ResetContentScroll();
        root.transform.SetAsLastSibling();
        root.SetActive(true);
    }

    public void ShowLeaderboard(LeaderboardData leaderboard)
    {
        if (root == null)
            BuildUi();

        titleText.text = "Bảng xếp hạng";
        matchText.text = "Top người chơi trên server";
        contentText.text = BuildLeaderboardText(leaderboard?.Entries);
        ResetContentScroll();
        root.transform.SetAsLastSibling();
        root.SetActive(true);
    }

    private string BuildRankingText(List<RankingEntryData> rankings)
    {
        if (rankings == null || rankings.Count == 0)
            return "Chưa có dữ liệu xếp hạng.";

        StringBuilder builder = new StringBuilder();

        builder.AppendLine("<b><pos=0>Hạng<pos=90>Tên người chơi<pos=500>Điểm nhận</b>");

        foreach (RankingEntryData entry in rankings)
        {
            if (entry == null)
                continue;

            string name = string.IsNullOrWhiteSpace(entry.DisplayName)
                ? entry.UserId
                : entry.DisplayName;

            builder.Append("<pos=0>#")
                .Append(entry.Rank)
                .Append("<pos=90>")
                .Append(ShortName(name, 26))
                .Append("<pos=500>+")
                .Append(entry.ScoreEarned)
                .Append("đ")
                .AppendLine();
        }

        return builder.ToString();
    }

    private string BuildLeaderboardText(List<LeaderboardEntryData> entries)
    {
        if (entries == null || entries.Count == 0)
            return "Chưa có dữ liệu bảng xếp hạng.";

        StringBuilder builder = new StringBuilder();

        builder.AppendLine("<b><pos=0>Hạng<pos=90>Tên người chơi<pos=470>Điểm<pos=610>Thắng</b>");

        foreach (LeaderboardEntryData entry in entries)
        {
            if (entry == null)
                continue;

            string name = string.IsNullOrWhiteSpace(entry.DisplayName)
                ? entry.UserId
                : entry.DisplayName;

            builder.Append("<pos=0>#")
                .Append(entry.Rank)
                .Append("<pos=90>")
                .Append(ShortName(name, 24))
                .Append("<pos=470>")
                .Append(entry.Score)
                .Append("đ")
                .Append("<pos=610>")
                .Append(entry.Wins)
                .Append("/")
                .Append(entry.TotalMatches)
                .AppendLine();
        }

        return builder.ToString();
    }

    private void Hide()
    {
        if (root != null)
            root.SetActive(false);
    }

    private void RequestLeaderboard()
    {
        if (NetworkManager.Instance == null)
        {
            ShowLeaderboard(null);
            return;
        }

        titleText.text = "Bảng xếp hạng";
        matchText.text = "Đang tải...";
        contentText.text = "";
        NetworkManager.Instance.RequestLeaderboard();
    }

    private void ReturnToLobby()
    {
        NetworkManager.Instance?.SendLeaveRoomRequest();
        SceneManager.LoadScene("LobbyScene");
    }

    private void BuildUi()
    {
        Canvas canvas = FindObjectOfType<Canvas>();

        if (canvas == null)
        {
            GameObject canvasObject = new GameObject("Canvas");
            canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasObject.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            canvasObject.AddComponent<GraphicRaycaster>();
        }

        root = new GameObject("Panel_GameOver", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        root.transform.SetParent(canvas.transform, false);

        Image overlay = root.GetComponent<Image>();
        overlay.color = new Color(0.02f, 0.04f, 0.05f, 0.62f);
        overlay.raycastTarget = true;

        RectTransform rootRect = root.GetComponent<RectTransform>();
        rootRect.anchorMin = Vector2.zero;
        rootRect.anchorMax = Vector2.one;
        rootRect.offsetMin = Vector2.zero;
        rootRect.offsetMax = Vector2.zero;

        GameObject panel = new GameObject("GameOverCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(root.transform, false);

        Image panelImage = panel.GetComponent<Image>();
        panelImage.color = new Color(0.95f, 0.93f, 0.88f, 0.99f);
        panelImage.raycastTarget = true;

        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(820f, 560f);
        panelRect.anchoredPosition = Vector2.zero;

        Image header = CreatePanelImage(panel.transform, "Img_Header", new Color(0.08f, 0.45f, 0.68f, 1f));
        SetRect(header.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 92f));

        titleText = CreateText(panel.transform, "Txt_Title", new Vector2(0f, -34f), new Vector2(-60f, 46f), 32, TextAlignmentOptions.Center, Color.white);
        titleText.fontStyle = FontStyles.Bold;
        SetRect(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(-60f, 46f));

        matchText = CreateText(panel.transform, "Txt_MatchId", new Vector2(0f, -118f), new Vector2(600f, 28f), 17, TextAlignmentOptions.Center, new Color(0.18f, 0.18f, 0.18f, 1f));
        SetRect(matchText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -118f), new Vector2(-70f, 28f));

        contentText = CreateScrollableContentText(panel.transform);

        Button leaderboardButton = CreateButton(panel.transform, "Btn_Leaderboard", "Bảng xếp hạng", new Vector2(-140f, 42f), new Vector2(230f, 54f));
        leaderboardButton.onClick.AddListener(RequestLeaderboard);

        Button lobbyButton = CreateButton(panel.transform, "Btn_ReturnLobby", "Về Lobby", new Vector2(140f, 42f), new Vector2(180f, 54f));
        lobbyButton.onClick.AddListener(ReturnToLobby);
    }

    private TextMeshProUGUI CreateScrollableContentText(Transform parent)
    {
        GameObject scrollObject = new GameObject(
            "ScrollView_RankingList",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(ScrollRect)
        );

        scrollObject.transform.SetParent(parent, false);

        RectTransform scrollRectTransform = scrollObject.GetComponent<RectTransform>();
        SetStretch(scrollRectTransform, 55f, 150f, 55f, 110f);

        Image scrollBackground = scrollObject.GetComponent<Image>();
        scrollBackground.color = new Color(1f, 1f, 1f, 0.02f);
        scrollBackground.raycastTarget = true;

        contentScrollRect = scrollObject.GetComponent<ScrollRect>();
        contentScrollRect.horizontal = false;
        contentScrollRect.vertical = true;
        contentScrollRect.movementType = ScrollRect.MovementType.Clamped;
        contentScrollRect.inertia = true;
        contentScrollRect.scrollSensitivity = 28f;

        GameObject viewportObject = new GameObject(
            "Viewport",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(RectMask2D)
        );

        viewportObject.transform.SetParent(scrollObject.transform, false);

        RectTransform viewportRect = viewportObject.GetComponent<RectTransform>();
        SetRect(
            viewportRect,
            Vector2.zero,
            Vector2.one,
            new Vector2(0.5f, 0.5f),
            Vector2.zero,
            Vector2.zero
        );

        Image viewportImage = viewportObject.GetComponent<Image>();
        viewportImage.color = new Color(1f, 1f, 1f, 0.01f);
        viewportImage.raycastTarget = false;

        GameObject contentObject = new GameObject(
            "Content",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI),
            typeof(ContentSizeFitter)
        );

        contentObject.transform.SetParent(viewportObject.transform, false);

        RectTransform contentRect = contentObject.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = new Vector2(0f, -8f);
        contentRect.sizeDelta = new Vector2(-20f, 0f);

        TextMeshProUGUI text = contentObject.GetComponent<TextMeshProUGUI>();
        text.fontSize = 20;
        text.color = new Color(0.08f, 0.08f, 0.08f, 1f);
        text.alignment = TextAlignmentOptions.TopLeft;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Overflow;
        text.richText = true;
        text.raycastTarget = false;

        ContentSizeFitter fitter = contentObject.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        contentScrollRect.viewport = viewportRect;
        contentScrollRect.content = contentRect;

        return text;
    }

    private void ResetContentScroll()
    {
        if (contentScrollRect == null)
            return;

        Canvas.ForceUpdateCanvases();
        contentScrollRect.verticalNormalizedPosition = 1f;
    }

    private Image CreatePanelImage(Transform parent, string name, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);

        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private TextMeshProUGUI CreateText(
        Transform parent,
        string name,
        Vector2 anchoredPosition,
        Vector2 size,
        int fontSize,
        TextAlignmentOptions alignment,
        Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);

        TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = alignment;
        text.enableWordWrapping = true;

        RectTransform rect = text.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = anchoredPosition;

        return text;
    }

    private Button CreateButton(Transform parent, string name, string label, Vector2 anchoredPosition, Vector2 size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);

        Image image = go.GetComponent<Image>();
        image.color = new Color(0.08f, 0.45f, 0.68f, 1f);

        Button button = go.GetComponent<Button>();
        button.targetGraphic = image;

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0f);
        rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.sizeDelta = size;
        rect.anchoredPosition = anchoredPosition;

        TextMeshProUGUI text = CreateText(go.transform, "Text", Vector2.zero, size, 22, TextAlignmentOptions.Center, Color.white);
        text.text = label;
        text.fontStyle = FontStyles.Bold;
        SetRect(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

        return button;
    }

    private void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPosition, Vector2 sizeDelta)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = sizeDelta;
    }

    private void SetStretch(RectTransform rect, float left, float top, float right, float bottom)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }
}
