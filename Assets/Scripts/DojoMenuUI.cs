using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Text-styled Main Screen (Classic / Timed), Pause Menu, End Screen (Winner + Retry/Quit),
/// minimal Pause Icon HUD, phone-connection indicator, and Air-Sword UI interaction.
/// </summary>
public class DojoMenuUI : MonoBehaviour
{
    public static DojoMenuUI Instance { get; private set; }

    [Header("Branding")]
    [SerializeField] private string gameTitleOverride = "";
    [SerializeField] private string gameSubtitleOverride = "";

    [Header("Typography")]
    [SerializeField] private Font dojoFont;

    [Header("Air Sword UI")]
    [SerializeField] private float hoverClickSeconds = 0.65f;

    private Canvas targetCanvas;
    private GameObject mainMenuPanel;
    private GameObject pauseMenuPanel;
    private GameObject endScreenPanel;
    private GameObject hudBar;

    private Text mainUrlText;
    private Text mainPhoneBadgeText;
    private Image mainPhoneDot;
    private Text pauseUrlText;
    private Text pausePhoneBadgeText;
    private Image pausePhoneDot;

    private Text hudModeStatusText;
    private Text endReasonText;
    private Text endWinnerText;
    private Text endScoreSummaryText;
    private bool endScreenPopulated;

    private Text connectToastText;
    private float connectToastTimer;
    private int lastKnownPhoneCount;

    private readonly List<Button> mainButtons = new List<Button>();
    private readonly List<Button> pauseButtons = new List<Button>();
    private readonly List<Button> endButtons = new List<Button>();
    private readonly List<PlayerBladeManager.PlayerCursorInfo> cursorBuffer = new List<PlayerBladeManager.PlayerCursorInfo>();
    private readonly List<GameManager.PlayerResult> resultBuffer = new List<GameManager.PlayerResult>();
    private readonly Dictionary<string, RectTransform> uiCursorDots = new Dictionary<string, RectTransform>();
    private readonly Dictionary<string, Button> hoveredButtons = new Dictionary<string, Button>();
    private readonly Dictionary<string, float> hoverTimers = new Dictionary<string, float>();
    private float uiClickCooldown;

    private struct FloatingPopup
    {
        public RectTransform rect;
        public Text text;
        public float elapsed;
        public float duration;
        public float riseDistance;
        public Vector2 startPos;
        public Color baseColor;
    }

    private readonly List<FloatingPopup> activePopups = new List<FloatingPopup>();
    private Camera cachedMainCamera;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        if (dojoFont == null && GameManager.Instance != null)
        {
            dojoFont = GameManager.Instance.ScoreFont;
        }
        if (dojoFont == null)
        {
            dojoFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        EnsureEventSystem();
        targetCanvas = FindAnyObjectByType<Canvas>();
        if (targetCanvas == null)
        {
            Debug.LogWarning("[DojoMenuUI] No Canvas found in scene.", this);
            return;
        }

        if (targetCanvas.GetComponent<GraphicRaycaster>() == null)
        {
            targetCanvas.gameObject.AddComponent<GraphicRaycaster>();
        }

        BuildMainMenu();
        BuildPauseMenu();
        BuildEndScreen();
        BuildMinimalHudPauseIcon();
        BuildConnectToast();
        RefreshVisibility();
    }

    private void Update()
    {
        if (uiClickCooldown > 0f)
        {
            uiClickCooldown -= Time.unscaledDeltaTime;
        }

        if (GameManager.Instance != null && !GameManager.Instance.IsInMenu && !GameManager.Instance.IsGameOver)
        {
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P))
            {
                GameManager.Instance.TogglePause();
            }
        }
        else if (GameManager.Instance != null && GameManager.Instance.IsInMenu)
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space))
            {
                OnClassicClicked();
            }
        }

        RefreshVisibility();
        RefreshPhoneIndicators();
        RefreshHudModeStatus();
        UpdateAirSwordUiCursors();
        UpdateFloatingPopups();
    }

    public void ShowFloatingPopup(Vector3 worldPos, string message, Color color,
        float fontSize = 32f, float duration = 0.78f, float riseDistance = 54f)
    {
        if (targetCanvas == null) return;
        if (cachedMainCamera == null) cachedMainCamera = Camera.main;
        if (cachedMainCamera == null) return;

        Vector3 screenPos = cachedMainCamera.WorldToScreenPoint(worldPos);
        if (screenPos.z < 0f) return;

        RectTransform canvasRect = targetCanvas.GetComponent<RectTransform>();
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPos, null, out Vector2 localPos))
        {
            return;
        }

        Vector2 halfCanvas = canvasRect.rect.size * 0.5f;
        localPos.x = Mathf.Clamp(localPos.x, -halfCanvas.x + 140f, halfCanvas.x - 140f);
        localPos.y = Mathf.Clamp(localPos.y, -halfCanvas.y + 80f, halfCanvas.y - 95f);

        Text txt = CreateStyledText(
            "FloatingPopup", targetCanvas.transform, message,
            Mathf.RoundToInt(fontSize), localPos, new Vector2(420f, 80f),
            color, TextAnchor.MiddleCenter
        );
        txt.rectTransform.localScale = Vector3.one * 1.22f;

        activePopups.Add(new FloatingPopup
        {
            rect = txt.rectTransform,
            text = txt,
            elapsed = 0f,
            duration = duration,
            riseDistance = riseDistance,
            startPos = localPos,
            baseColor = color
        });
    }

    private void UpdateFloatingPopups()
    {
        for (int i = activePopups.Count - 1; i >= 0; i--)
        {
            FloatingPopup p = activePopups[i];
            if (p.rect == null || p.text == null)
            {
                activePopups.RemoveAt(i);
                continue;
            }

            p.elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(p.elapsed / p.duration);

            p.rect.anchoredPosition = p.startPos + Vector2.up * (p.riseDistance * Mathf.SmoothStep(0f, 1f, t));
            float scale = t < 0.16f
                ? Mathf.Lerp(1.22f, 1.0f, t / 0.16f)
                : Mathf.Lerp(1.0f, 1.03f, (t - 0.16f) / 0.84f);
            p.rect.localScale = Vector3.one * scale;

            Color c = p.baseColor;
            c.a = t < 0.55f ? p.baseColor.a : Mathf.Lerp(p.baseColor.a, 0f, (t - 0.55f) / 0.45f);
            p.text.color = c;

            if (p.elapsed >= p.duration)
            {
                Destroy(p.rect.gameObject);
                activePopups.RemoveAt(i);
            }
            else
            {
                activePopups[i] = p;
            }
        }
    }

    private void RefreshVisibility()
    {
        if (GameManager.Instance == null) return;

        bool inMenu = GameManager.Instance.IsInMenu;
        bool isPaused = GameManager.Instance.IsPaused;
        bool isGameOver = GameManager.Instance.IsGameOver;

        if (mainMenuPanel != null) mainMenuPanel.SetActive(inMenu);
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(!inMenu && !isGameOver && isPaused);
        if (endScreenPanel != null) endScreenPanel.SetActive(isGameOver);
        if (hudBar != null) hudBar.SetActive(!inMenu && !isPaused && !isGameOver);

        if (isGameOver && !endScreenPopulated)
        {
            PopulateEndScreen();
            endScreenPopulated = true;
        }
        else if (!isGameOver)
        {
            endScreenPopulated = false;
        }
    }

    private void PopulateEndScreen()
    {
        if (GameManager.Instance == null) return;

        if (endReasonText != null)
        {
            endReasonText.text = GameManager.Instance.GameOverReason;
        }

        GameManager.Instance.GetFinalResults(resultBuffer, out string winnerBanner);

        if (resultBuffer.Count >= 2 && !string.IsNullOrEmpty(winnerBanner))
        {
            if (endWinnerText != null)
            {
                endWinnerText.gameObject.SetActive(true);
                endWinnerText.text = winnerBanner;

                Color winCol = new Color(1f, 0.86f, 0.25f, 1f);
                if (winnerBanner != "IT'S A TIE!")
                {
                    foreach (var r in resultBuffer)
                    {
                        if (winnerBanner.StartsWith(r.label + " ", System.StringComparison.Ordinal))
                        {
                            winCol = r.color;
                            break;
                        }
                    }
                }
                endWinnerText.color = winCol;
            }

            if (endScoreSummaryText != null)
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < resultBuffer.Count; i++)
                {
                    var r = resultBuffer[i];
                    string hex = ColorUtility.ToHtmlStringRGB(r.color);
                    if (i > 0) sb.Append("    ");
                    sb.Append($"<color=#{hex}>{r.label}: {r.score}</color>");
                }
                endScoreSummaryText.supportRichText = true;
                endScoreSummaryText.text = sb.ToString();
            }
        }
        else
        {
            if (endWinnerText != null) endWinnerText.gameObject.SetActive(false);
            if (endScoreSummaryText != null)
            {
                endScoreSummaryText.supportRichText = false;
                endScoreSummaryText.text = $"FINAL SCORE: {GameManager.Instance.score}";
            }
        }
    }

    private void RefreshHudModeStatus()
    {
        if (hudModeStatusText == null || GameManager.Instance == null) return;

        if (GameManager.Instance.CurrentMode == GameMode.Timed)
        {
            float t = Mathf.Max(0f, GameManager.Instance.TimeRemaining);
            int secs = Mathf.CeilToInt(t);
            int m = secs / 60;
            int s = secs % 60;
            hudModeStatusText.text = $"{m}:{s:00}";
            hudModeStatusText.color = secs <= 10
                ? new Color(1f, 0.30f, 0.22f, 1f)
                : new Color(1f, 0.92f, 0.72f, 1f);
        }
        else
        {
            int lives = GameManager.Instance.LivesRemaining;
            int missed = Mathf.Clamp(3 - lives, 0, 3);
            string crosses = "";
            for (int i = 0; i < 3; i++)
            {
                crosses += i < missed ? "<color=#FF4433>X</color> " : "<color=#665544>X</color> ";
            }
            hudModeStatusText.supportRichText = true;
            hudModeStatusText.text = crosses.TrimEnd();
            hudModeStatusText.color = Color.white;
        }
    }

    private void RefreshPhoneIndicators()
    {
        string url = AirSwordBridge.Instance != null
            ? AirSwordBridge.Instance.CurrentUrl
            : "https://127.0.0.1:8443/sword.html";
        int phones = PlayerBladeManager.Instance != null
            ? PlayerBladeManager.Instance.ConnectedPlayerCount
            : 0;

        if (phones > lastKnownPhoneCount)
        {
            connectToastTimer = 2.6f;
            if (connectToastText != null)
            {
                connectToastText.text = phones == 1 ? "PHONE CONNECTED!" : $"PHONE {phones} CONNECTED!";
            }
        }
        lastKnownPhoneCount = phones;

        if (connectToastText != null)
        {
            if (connectToastTimer > 0f)
            {
                connectToastTimer -= Time.unscaledDeltaTime;
                connectToastText.gameObject.SetActive(true);
                Color c = connectToastText.color;
                c.a = Mathf.Clamp01(connectToastTimer / 0.6f);
                connectToastText.color = c;
            }
            else
            {
                connectToastText.gameObject.SetActive(false);
            }
        }

        string badge = phones == 0
            ? "WAITING FOR PHONE  (SWIPE OR HOVER WITH AIR SWORD)"
            : (phones == 1 ? "1 PHONE CONNECTED  -  SWIPE OR HOLD ON BUTTON" : $"{phones} PHONES CONNECTED  -  SWIPE OR HOLD ON BUTTON");
        Color dotColor = phones > 0
            ? new Color(0.22f, 0.95f, 0.48f, 1f)
            : new Color(1f, 0.72f, 0.25f, 0.9f);
        Color textColor = phones > 0
            ? new Color(0.45f, 1f, 0.65f, 1f)
            : new Color(0.95f, 0.82f, 0.55f, 0.9f);

        if (mainUrlText != null) mainUrlText.text = url;
        if (mainPhoneBadgeText != null) { mainPhoneBadgeText.text = badge; mainPhoneBadgeText.color = textColor; }
        if (mainPhoneDot != null) mainPhoneDot.color = dotColor;

        if (pauseUrlText != null) pauseUrlText.text = url;
        if (pausePhoneBadgeText != null) { pausePhoneBadgeText.text = badge; pausePhoneBadgeText.color = textColor; }
        if (pausePhoneDot != null) pausePhoneDot.color = dotColor;
    }

    private void UpdateAirSwordUiCursors()
    {
        if (PlayerBladeManager.Instance == null || GameManager.Instance == null || targetCanvas == null)
        {
            HideAllUiCursors();
            return;
        }

        bool menuActive = GameManager.Instance.IsInMenu || GameManager.Instance.IsPaused || GameManager.Instance.IsGameOver;
        if (!menuActive)
        {
            HideAllUiCursors();
            return;
        }

        PlayerBladeManager.Instance.GetConnectedCursors(cursorBuffer);
        List<Button> activeButtons = GameManager.Instance.IsInMenu
            ? mainButtons
            : (GameManager.Instance.IsGameOver ? endButtons : pauseButtons);

        for (int i = 0; i < activeButtons.Count; i++)
        {
            activeButtons[i].transform.localScale = Vector3.one;
        }

        var activeIds = new HashSet<string>();
        RectTransform canvasRect = targetCanvas.GetComponent<RectTransform>();

        for (int i = 0; i < cursorBuffer.Count; i++)
        {
            var info = cursorBuffer[i];
            activeIds.Add(info.playerId);

            RectTransform dot = GetOrCreateUiCursor(info.playerId, info.color);
            dot.gameObject.SetActive(true);
            dot.SetAsLastSibling();

            Vector2 screenPos = new Vector2(info.normalizedPos.x * Screen.width, info.normalizedPos.y * Screen.height);
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPos, null, out Vector2 localPt))
            {
                dot.anchoredPosition = localPt;
            }

            Button hitBtn = FindButtonAtScreenPos(activeButtons, screenPos);
            if (hitBtn != null)
            {
                hitBtn.transform.localScale = Vector3.one * 1.08f;

                if (hoveredButtons.TryGetValue(info.playerId, out Button prevBtn) && prevBtn == hitBtn)
                {
                    hoverTimers[info.playerId] = hoverTimers[info.playerId] + Time.unscaledDeltaTime;
                }
                else
                {
                    hoveredButtons[info.playerId] = hitBtn;
                    hoverTimers[info.playerId] = 0f;
                }

                bool dwellReady = hoverTimers[info.playerId] >= hoverClickSeconds;
                if ((info.activeSwipe || dwellReady) && uiClickCooldown <= 0f)
                {
                    uiClickCooldown = 0.45f;
                    hoverTimers[info.playerId] = 0f;
                    hitBtn.onClick.Invoke();
                    break;
                }
            }
            else
            {
                hoveredButtons.Remove(info.playerId);
                hoverTimers[info.playerId] = 0f;
            }
        }

        foreach (var kvp in uiCursorDots)
        {
            if (!activeIds.Contains(kvp.Key))
            {
                kvp.Value.gameObject.SetActive(false);
            }
        }
    }

    private void HideAllUiCursors()
    {
        foreach (var kvp in uiCursorDots)
        {
            if (kvp.Value != null) kvp.Value.gameObject.SetActive(false);
        }
    }

    private static Button FindButtonAtScreenPos(List<Button> buttons, Vector2 screenPos)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            Button b = buttons[i];
            if (b == null || !b.gameObject.activeInHierarchy || !b.interactable) continue;
            RectTransform rt = b.GetComponent<RectTransform>();
            if (RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, null))
            {
                return b;
            }
        }
        return null;
    }

    private RectTransform GetOrCreateUiCursor(string playerId, Color color)
    {
        if (uiCursorDots.TryGetValue(playerId, out RectTransform existing) && existing != null)
        {
            return existing;
        }

        var go = new GameObject($"UiSwordCursor_{playerId}", typeof(RectTransform), typeof(Image), typeof(Outline));
        go.transform.SetParent(targetCanvas.transform, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(26f, 26f);

        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;

        Outline outline = go.GetComponent<Outline>();
        outline.effectColor = Color.white;
        outline.effectDistance = new Vector2(2f, -2f);

        uiCursorDots[playerId] = rt;
        return rt;
    }

    private void BuildMainMenu()
    {
        bool isAirNinja = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name
            .IndexOf("AirNinja", System.StringComparison.OrdinalIgnoreCase) >= 0;
        string resolvedTitle = !string.IsNullOrEmpty(gameTitleOverride)
            ? gameTitleOverride
            : (isAirNinja ? "AIR NINJA" : "FRUIT NINJA");
        string resolvedSubtitle = !string.IsNullOrEmpty(gameSubtitleOverride)
            ? gameSubtitleOverride
            : (isAirNinja ? "MOONLIT NIGHT  AIR-SWORD  DOJO" : "DOJO  AIR-SWORD  EDITION");
        Color titleColor = isAirNinja
            ? new Color(0.56f, 0.90f, 1.00f, 1f)
            : new Color(1f, 0.84f, 0.28f, 1f);
        Color panelColor = isAirNinja
            ? new Color(0.03f, 0.06f, 0.14f, 0.74f)
            : new Color(0.05f, 0.03f, 0.02f, 0.72f);

        mainMenuPanel = CreateOverlayPanel("MainMenuPanel", panelColor);

        CreateStyledText(
            "Title", mainMenuPanel.transform, resolvedTitle,
            92, new Vector2(0f, 205f), new Vector2(900f, 120f),
            titleColor, TextAnchor.MiddleCenter
        );

        CreateStyledText(
            "Subtitle", mainMenuPanel.transform, resolvedSubtitle,
            28, new Vector2(0f, 135f), new Vector2(700f, 48f),
            new Color(0.95f, 0.88f, 0.74f, 0.9f), TextAnchor.MiddleCenter
        );

        CreateStyledText(
            "AirSwordHeader", mainMenuPanel.transform, "OPEN THIS URL ON YOUR PHONE FOR AIR SWORD:",
            22, new Vector2(0f, 56f), new Vector2(920f, 36f),
            new Color(0.75f, 0.90f, 1f, 0.95f), TextAnchor.MiddleCenter
        );

        mainUrlText = CreateStyledText(
            "AirSwordURL", mainMenuPanel.transform, "https://...",
            34, new Vector2(0f, 14f), new Vector2(980f, 52f),
            new Color(0.38f, 0.95f, 1f, 1f), TextAnchor.MiddleCenter
        );

        CreatePhoneStatusRow(mainMenuPanel.transform, new Vector2(0f, -30f), out mainPhoneDot, out mainPhoneBadgeText);

        mainButtons.Add(CreateTextButton(
            "ClassicButton", mainMenuPanel.transform, "CLASSIC",
            new Vector2(-155f, -120f), new Vector2(260f, 64f),
            new Color(0.82f, 0.24f, 0.16f, 0.95f), 34, OnClassicClicked
        ));

        mainButtons.Add(CreateTextButton(
            "TimedButton", mainMenuPanel.transform, "TIMED (60s)",
            new Vector2(155f, -120f), new Vector2(260f, 64f),
            new Color(0.18f, 0.54f, 0.76f, 0.95f), 32, OnTimedClicked
        ));

        mainButtons.Add(CreateTextButton(
            "QuitButton", mainMenuPanel.transform, "QUIT",
            new Vector2(0f, -205f), new Vector2(220f, 50f),
            new Color(0.22f, 0.18f, 0.16f, 0.9f), 26, OnQuitClicked
        ));
    }

    private void BuildPauseMenu()
    {
        pauseMenuPanel = CreateOverlayPanel("PauseMenuPanel", new Color(0.04f, 0.02f, 0.02f, 0.78f));

        CreateStyledText(
            "PauseTitle", pauseMenuPanel.transform, "PAUSED",
            76, new Vector2(0f, 185f), new Vector2(600f, 100f),
            new Color(1f, 0.84f, 0.28f, 1f), TextAnchor.MiddleCenter
        );

        pauseUrlText = CreateStyledText(
            "PauseAirSwordURL", pauseMenuPanel.transform, "https://...",
            26, new Vector2(0f, 96f), new Vector2(920f, 40f),
            new Color(0.38f, 0.95f, 1f, 1f), TextAnchor.MiddleCenter
        );

        CreatePhoneStatusRow(pauseMenuPanel.transform, new Vector2(0f, 56f), out pausePhoneDot, out pausePhoneBadgeText);

        pauseButtons.Add(CreateTextButton(
            "ResumeButton", pauseMenuPanel.transform, "RESUME",
            new Vector2(0f, -20f), new Vector2(280f, 56f),
            new Color(0.22f, 0.58f, 0.28f, 0.95f), 32, OnResumeClicked
        ));

        pauseButtons.Add(CreateTextButton(
            "RestartButton", pauseMenuPanel.transform, "RESTART",
            new Vector2(0f, -92f), new Vector2(280f, 52f),
            new Color(0.72f, 0.44f, 0.14f, 0.95f), 28, OnRestartClicked
        ));

        pauseButtons.Add(CreateTextButton(
            "MainMenuButton", pauseMenuPanel.transform, "MAIN MENU",
            new Vector2(0f, -162f), new Vector2(280f, 52f),
            new Color(0.30f, 0.20f, 0.18f, 0.95f), 26, OnMainMenuClicked
        ));
    }

    private void BuildEndScreen()
    {
        endScreenPanel = CreateOverlayPanel("EndScreenPanel", new Color(0.04f, 0.02f, 0.02f, 0.82f));

        CreateStyledText(
            "EndTitle", endScreenPanel.transform, "GAME OVER",
            82, new Vector2(0f, 200f), new Vector2(760f, 105f),
            new Color(1f, 0.84f, 0.28f, 1f), TextAnchor.MiddleCenter
        );

        endReasonText = CreateStyledText(
            "EndReason", endScreenPanel.transform, "",
            26, new Vector2(0f, 132f), new Vector2(700f, 40f),
            new Color(0.95f, 0.72f, 0.58f, 0.95f), TextAnchor.MiddleCenter
        );

        endWinnerText = CreateStyledText(
            "EndWinner", endScreenPanel.transform, "P1 WON!",
            56, new Vector2(0f, 64f), new Vector2(760f, 76f),
            new Color(0.38f, 0.95f, 1f, 1f), TextAnchor.MiddleCenter
        );

        endScoreSummaryText = CreateStyledText(
            "EndScores", endScreenPanel.transform, "FINAL SCORE: 0",
            36, new Vector2(0f, -8f), new Vector2(920f, 56f),
            new Color(1f, 0.96f, 0.86f, 1f), TextAnchor.MiddleCenter
        );

        endButtons.Add(CreateTextButton(
            "RetryButton", endScreenPanel.transform, "RETRY",
            new Vector2(-145f, -110f), new Vector2(250f, 60f),
            new Color(0.22f, 0.58f, 0.28f, 0.95f), 32, OnRestartClicked
        ));

        endButtons.Add(CreateTextButton(
            "EndQuitButton", endScreenPanel.transform, "QUIT",
            new Vector2(145f, -110f), new Vector2(250f, 60f),
            new Color(0.68f, 0.20f, 0.16f, 0.95f), 32, OnMainMenuClicked
        ));
    }

    private void BuildMinimalHudPauseIcon()
    {
        hudBar = new GameObject("HudPauseContainer", typeof(RectTransform));
        hudBar.transform.SetParent(targetCanvas.transform, false);

        RectTransform rt = hudBar.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        // Top-center mode indicator (Timer in Timed mode, or 3 X's in Classic mode)
        hudModeStatusText = CreateStyledText(
            "HudModeStatus", hudBar.transform, "",
            38, Vector2.zero, new Vector2(360f, 52f),
            new Color(1f, 0.92f, 0.72f, 1f), TextAnchor.UpperCenter
        );
        RectTransform modeRt = hudModeStatusText.GetComponent<RectTransform>();
        modeRt.anchorMin = new Vector2(0.5f, 1f);
        modeRt.anchorMax = new Vector2(0.5f, 1f);
        modeRt.pivot = new Vector2(0.5f, 1f);
        modeRt.anchoredPosition = new Vector2(0f, -18f);

        var btnGo = new GameObject("HudPauseIconButton", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
        btnGo.transform.SetParent(hudBar.transform, false);

        RectTransform btnRt = btnGo.GetComponent<RectTransform>();
        btnRt.anchorMin = new Vector2(1f, 1f);
        btnRt.anchorMax = new Vector2(1f, 1f);
        btnRt.pivot = new Vector2(1f, 1f);
        btnRt.anchoredPosition = new Vector2(-22f, -22f);
        btnRt.sizeDelta = new Vector2(48f, 48f);

        Image bg = btnGo.GetComponent<Image>();
        bg.color = new Color(0.10f, 0.06f, 0.04f, 0.58f);

        Outline border = btnGo.GetComponent<Outline>();
        border.effectColor = new Color(1f, 0.84f, 0.35f, 0.65f);
        border.effectDistance = new Vector2(1.5f, -1.5f);

        Button btn = btnGo.GetComponent<Button>();
        btn.onClick.AddListener(OnPauseClicked);

        CreatePauseBar(btnGo.transform, -7f);
        CreatePauseBar(btnGo.transform, 7f);
    }

    private static void CreatePauseBar(Transform parent, float xOffset)
    {
        var bar = new GameObject("Bar", typeof(RectTransform), typeof(Image));
        bar.transform.SetParent(parent, false);
        RectTransform rt = bar.GetComponent<RectTransform>();
        rt.anchoredPosition = new Vector2(xOffset, 0f);
        rt.sizeDelta = new Vector2(6f, 22f);

        Image img = bar.GetComponent<Image>();
        img.color = new Color(1f, 0.94f, 0.80f, 0.95f);
        img.raycastTarget = false;
    }

    private void BuildConnectToast()
    {
        connectToastText = CreateStyledText(
            "PhoneConnectToast", targetCanvas.transform, "PHONE CONNECTED!",
            26, Vector2.zero, new Vector2(500f, 44f),
            new Color(0.35f, 1f, 0.62f, 1f), TextAnchor.MiddleCenter
        );
        RectTransform rt = connectToastText.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -68f);
        connectToastText.gameObject.SetActive(false);
    }

    private void CreatePhoneStatusRow(Transform parent, Vector2 anchoredPos, out Image dotImg, out Text statusTxt)
    {
        var row = new GameObject("PhoneStatusRow", typeof(RectTransform));
        row.transform.SetParent(parent, false);
        RectTransform rt = row.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = new Vector2(780f, 32f);

        var dotGo = new GameObject("Dot", typeof(RectTransform), typeof(Image));
        dotGo.transform.SetParent(row.transform, false);
        RectTransform dotRt = dotGo.GetComponent<RectTransform>();
        dotRt.anchoredPosition = new Vector2(-280f, 0f);
        dotRt.sizeDelta = new Vector2(14f, 14f);
        dotImg = dotGo.GetComponent<Image>();
        dotImg.raycastTarget = false;

        statusTxt = CreateStyledText(
            "StatusText", row.transform, "WAITING FOR PHONE...",
            18, new Vector2(16f, 0f), new Vector2(720f, 32f),
            new Color(0.95f, 0.82f, 0.55f, 0.9f), TextAnchor.MiddleCenter
        );
    }

    private GameObject CreateOverlayPanel(string name, Color bgColor)
    {
        var panel = new GameObject(name, typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(targetCanvas.transform, false);

        RectTransform rt = panel.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        Image img = panel.GetComponent<Image>();
        img.color = bgColor;
        return panel;
    }

    private Text CreateStyledText(string name, Transform parent, string content, int fontSize,
        Vector2 anchoredPos, Vector2 size, Color color, TextAnchor alignment)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline), typeof(Shadow));
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Text t = go.GetComponent<Text>();
        t.font = dojoFont;
        t.text = content;
        t.fontSize = fontSize;
        t.alignment = alignment;
        t.color = color;
        t.raycastTarget = false;

        Outline outline = go.GetComponent<Outline>();
        outline.effectColor = new Color(0.06f, 0.03f, 0.02f, 0.95f);
        outline.effectDistance = new Vector2(2f, -2f);

        Shadow shadow = go.GetComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.65f);
        shadow.effectDistance = new Vector2(4f, -4f);

        return t;
    }

    private Button CreateTextButton(string name, Transform parent, string label,
        Vector2 anchoredPos, Vector2 size, Color bgColor, int fontSize, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Image img = go.GetComponent<Image>();
        img.color = bgColor;

        Outline border = go.GetComponent<Outline>();
        border.effectColor = new Color(1f, 0.84f, 0.35f, 0.85f);
        border.effectDistance = new Vector2(2f, -2f);

        Button btn = go.GetComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
        cb.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
        btn.colors = cb;
        btn.onClick.AddListener(onClick);

        CreateStyledText(
            "Label", go.transform, label, fontSize, Vector2.zero, size,
            new Color(1f, 0.97f, 0.88f, 1f), TextAnchor.MiddleCenter
        );

        return btn;
    }

    private static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        DontDestroyOnLoad(es);
    }

    private void OnClassicClicked() => GameManager.Instance?.StartGame(GameMode.Classic);
    private void OnTimedClicked() => GameManager.Instance?.StartGame(GameMode.Timed);
    private void OnPauseClicked() => GameManager.Instance?.SetPaused(true);
    private void OnResumeClicked() => GameManager.Instance?.SetPaused(false);
    private void OnRestartClicked() => GameManager.Instance?.RestartGame();
    private void OnMainMenuClicked() => GameManager.Instance?.EnterMainMenu();

    private void OnQuitClicked()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
