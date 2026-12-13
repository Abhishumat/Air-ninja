using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Dojo-styled Main Screen (Classic / Timed), Pause Menu, End Screen (Winner + Retry/Quit),
/// brush-stroke Lives HUD / Timed HUD, Pause Icon HUD, phone-connection indicator, and Air-Sword UI interaction.
/// </summary>
public class DojoMenuUI : MonoBehaviour
{
    public static DojoMenuUI Instance { get; private set; }

    [Header("Branding")]
    [SerializeField] private string gameTitleOverride = "";

    [Header("Typography")]
    [SerializeField] private Font dojoFont;

    [Header("Air Sword UI")]
    [SerializeField] private float hoverClickSeconds = 0.65f;

    private enum MainMenuView
    {
        Home,
        SinglePlayer,
        MultiplayerLobby
    }

    private Canvas targetCanvas;
    private GameObject mainMenuPanel;
    private Transform mainMenuContentTransform;
    private GameObject homeViewGo;
    private GameObject singlePlayerViewGo;
    private GameObject lobbyViewGo;
    private GameObject pauseMenuPanel;
    private GameObject settingsPanel;
    private GameObject endScreenPanel;
    private GameObject hudBar;
    private bool settingsOpen;

    private Text settingsQualityLabel;
    private Text settingsPostFxLabel;
    private Text settingsFpsLabel;
    private Text settingsMuteLabel;
    private Text settingsVolumeText;

    private MainMenuView currentMenuView = MainMenuView.Home;
    private GameMode lobbySelectedMode = GameMode.Classic;
    private bool wasMainMenuVisible;
    private bool wasPauseMenuVisible;
    private bool wasEndScreenVisible;
    private float mainIntroElapsed;
    private bool mainIntroAnimating;
    private const float MainIntroDuration = 0.45f;

    private Text homeBestSummaryText;
    private Text homeMouseBtnLabel;
    private Text spDbSummaryText;
    private Text spDbTopRunsText;
    private Text mainUrlText;
    private Text mainPhoneBadgeText;
    private Image mainPhoneDot;
    private RawImage lobbyQrImage;
    private Text lobbyRosterText;
    private Text lobbyModeBtnLabel;
    private Text lobbyMouseBtnLabel;
    private Text pauseUrlText;
    private Text pausePhoneBadgeText;
    private Image pausePhoneDot;
    private RawImage pauseQrImage;
    private Text pauseModeSubtitleText;
    private Texture2D qrTexture;
    private string lastQrUrl;

    private Text hudModeStatusText;
    private Button hudPauseButton;
    private Text endReasonText;
    private Text endWinnerText;
    private Text endScoreSummaryText;
    private Text endBestScoreText;
    private bool endScreenPopulated;

    private Text connectToastText;
    private float connectToastTimer;
    private int lastKnownPhoneCount;
    private float lastResponsiveScale = -1f;
    private int lastDisplayedTimerSeconds = -1;
    private string lastDisplayedUrl;
    private string lastDisplayedPhoneBadge;
    private string lastDisplayedLobbyRoster;
    private readonly System.Text.StringBuilder lobbySb = new System.Text.StringBuilder(256);
    private readonly HashSet<string> activeCursorIds = new HashSet<string>();
    private List<Button> lastResetButtonList;

    private readonly List<Button> homeButtons = new List<Button>();
    private readonly List<Button> singlePlayerButtons = new List<Button>();
    private readonly List<Button> lobbyButtons = new List<Button>();
    private readonly List<Button> settingsButtons = new List<Button>();
    private readonly List<Button> pauseButtons = new List<Button>();
    private readonly List<Button> endButtons = new List<Button>();
    private readonly List<Button> hudButtons = new List<Button>();
    private readonly List<RectTransform> responsiveMenuRoots = new List<RectTransform>();
    private readonly List<PlayerBladeManager.PlayerCursorInfo> cursorBuffer = new List<PlayerBladeManager.PlayerCursorInfo>();
    private readonly List<PlayerBladeManager.LobbyPlayerInfo> lobbyRosterBuffer = new List<PlayerBladeManager.LobbyPlayerInfo>();
    private readonly List<GameManager.PlayerResult> resultBuffer = new List<GameManager.PlayerResult>();
    private readonly Dictionary<string, RectTransform> uiCursorDots = new Dictionary<string, RectTransform>();
    private readonly Dictionary<string, Button> hoveredButtons = new Dictionary<string, Button>();
    private readonly Dictionary<string, float> hoverTimers = new Dictionary<string, float>();
    private float uiClickCooldown;

    private Sprite sprTitleRibbon;
    private Sprite sprSubtitlePlaque;
    private Sprite sprPanel;
    private Sprite sprButton;
    private Sprite sprDivider;
    private Sprite sprBackdrop;
    private Sprite sprGlyphPlay;
    private Sprite sprGlyphClock;
    private Sprite sprGlyphClose;
    private Sprite sprGlyphRestart;
    private Sprite sprGlyphHome;
    private readonly Sprite[] sprBrushX = new Sprite[3];

    private struct FloatingPopup
    {
        public RectTransform rect;
        public Text text;
        public float elapsed;
        public float duration;
        public float riseDistance;
        public Vector2 startPos;
        public Color baseColor;
        public bool glow;
        public Outline outline;
    }

    private struct HudCrossIcon
    {
        public RectTransform root;
        public Image image;
        public Outline outline;
        public Vector2 basePos;
        public float animElapsed;
        public float animDuration;
        public bool wasMissed;
    }

    private struct BottomDropCross
    {
        public RectTransform root;
        public Image image;
        public float baseX;
        public float baseY;
        public float elapsed;
        public float duration;
    }

    private GameObject hudLivesRow;
    private Transform hudEffectsLayer;
    private HudCrossIcon[] hudCrosses;
    private readonly List<BottomDropCross> bottomDropCrosses = new List<BottomDropCross>();

    private readonly List<FloatingPopup> activePopups = new List<FloatingPopup>();
    private Camera cachedMainCamera;

    private Image endScreenBackdrop;
    private RectTransform endScreenContent;
    private bool endSlideAnimating;
    private float endSlideElapsed;
    private const float EndSlideDuration = 0.42f;

    private Text timesUpBannerText;
    private float timesUpElapsed;
    private float timesUpDuration;

    private static readonly Color UnmissedCrossColor = new Color(0.06f, 0.04f, 0.03f, 0.94f);
    private static readonly Color MissedCrossColor = new Color(0.98f, 0.14f, 0.10f, 1f);
    private static readonly Color UnmissedOutlineColor = new Color(0.95f, 0.88f, 0.76f, 0.26f);
    private static readonly Color MissedOutlineColor = new Color(0.18f, 0.02f, 0.01f, 0.94f);

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (qrTexture != null)
        {
            if (Application.isPlaying) Destroy(qrTexture);
            else DestroyImmediate(qrTexture);
            qrTexture = null;
        }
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

        LoadDojoSprites();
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

        BuildHudEffectsLayer();
        BuildMainMenu();
        BuildPauseMenu();
        BuildSettingsPanel();
        BuildEndScreen();
        BuildMinimalHudPauseIcon();
        BuildConnectToast();
        UpdateResponsiveMenuScales();
        RefreshVisibility();
    }

    private void LoadDojoSprites()
    {
        sprTitleRibbon = Resources.Load<Sprite>("DojoUI/title_ribbon");
        sprSubtitlePlaque = Resources.Load<Sprite>("DojoUI/subtitle_plaque");
        sprPanel = Resources.Load<Sprite>("DojoUI/panel");
        sprButton = Resources.Load<Sprite>("DojoUI/button");
        sprDivider = Resources.Load<Sprite>("DojoUI/divider");
        sprBackdrop = Resources.Load<Sprite>("DojoUI/backdrop");
        sprGlyphPlay = Resources.Load<Sprite>("DojoUI/glyph_play");
        sprGlyphClock = Resources.Load<Sprite>("DojoUI/glyph_clock");
        sprGlyphClose = Resources.Load<Sprite>("DojoUI/glyph_close");
        sprGlyphRestart = Resources.Load<Sprite>("DojoUI/glyph_restart");
        sprGlyphHome = Resources.Load<Sprite>("DojoUI/glyph_home");

        sprBrushX[0] = Resources.Load<Sprite>("DojoUI/brush_x_1");
        sprBrushX[1] = Resources.Load<Sprite>("DojoUI/brush_x_2");
        sprBrushX[2] = Resources.Load<Sprite>("DojoUI/brush_x_3");
    }

    private void BuildHudEffectsLayer()
    {
        var layerGo = new GameObject("HudEffectsLayer", typeof(RectTransform));
        layerGo.transform.SetParent(targetCanvas.transform, false);
        RectTransform rt = layerGo.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        hudEffectsLayer = layerGo.transform;
    }

    public void ClearTransientAnimations()
    {
        for (int i = activePopups.Count - 1; i >= 0; i--)
        {
            if (activePopups[i].rect != null) Destroy(activePopups[i].rect.gameObject);
        }
        activePopups.Clear();

        for (int i = bottomDropCrosses.Count - 1; i >= 0; i--)
        {
            if (bottomDropCrosses[i].root != null) Destroy(bottomDropCrosses[i].root.gameObject);
        }
        bottomDropCrosses.Clear();

        if (timesUpBannerText != null)
        {
            timesUpBannerText.gameObject.SetActive(false);
        }
        timesUpElapsed = 0f;

        if (hudCrosses != null)
        {
            for (int i = 0; i < hudCrosses.Length; i++)
            {
                hudCrosses[i].wasMissed = false;
                hudCrosses[i].animElapsed = 0f;
                hudCrosses[i].animDuration = 0f;
            }
        }
        endSlideAnimating = false;
    }

    private void Update()
    {
        if (uiClickCooldown > 0f)
        {
            uiClickCooldown -= Time.unscaledDeltaTime;
        }

        if (settingsOpen && Input.GetKeyDown(KeyCode.Escape))
        {
            OnCloseSettingsClicked();
        }
        else if (GameManager.Instance != null && !GameManager.Instance.IsInMenu && !GameManager.Instance.IsGameOver)
        {
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P))
            {
                GameManager.Instance.TogglePause();
            }
        }
        else if (GameManager.Instance != null && GameManager.Instance.IsInMenu && !settingsOpen)
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space))
            {
                if (currentMenuView == MainMenuView.MultiplayerLobby)
                {
                    OnLobbyStartMatchClicked();
                }
                else
                {
                    OnSinglePlayerClassicClicked();
                }
            }
        }

        UpdateMainMenuIntro();
        UpdateResponsiveMenuScales();
        RefreshVisibility();
        RefreshPhoneIndicators();
        RefreshHudModeStatus();
        UpdateHudCrossAnimations();
        UpdateBottomDropCrosses();
        UpdateTimesUpBanner();
        UpdateEndScreenSlide();
        UpdateAirSwordUiCursors();
        UpdateFloatingPopups();
    }

    private void UpdateMainMenuIntro()
    {
        if (!mainIntroAnimating || mainMenuContentTransform == null) return;

        mainIntroElapsed += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(mainIntroElapsed / MainIntroDuration);
        float ease = 1f - Mathf.Pow(1f - t, 3f);

        RectTransform rt = mainMenuContentTransform as RectTransform;
        if (rt != null)
        {
            rt.anchoredPosition = new Vector2(0f, Mathf.Lerp(56f, 0f, ease));
            float baseScale = GetResponsiveMenuScale();
            rt.localScale = Vector3.one * (baseScale * Mathf.Lerp(0.90f, 1.0f, ease));
        }

        if (t >= 1f)
        {
            mainIntroAnimating = false;
        }
    }

    private float GetResponsiveMenuScale()
    {
        if (targetCanvas == null) return 1f;
        RectTransform canvasRect = targetCanvas.GetComponent<RectTransform>();
        if (canvasRect == null) return 1f;

        float availW = Mathf.Max(320f, canvasRect.rect.width - 28f);
        float availH = Mathf.Max(240f, canvasRect.rect.height - 28f);
        return Mathf.Min(1f, availH / 650f, availW / 1040f);
    }

    private void UpdateResponsiveMenuScales()
    {
        if (targetCanvas == null || responsiveMenuRoots.Count == 0) return;

        float scale = GetResponsiveMenuScale();
        if (Mathf.Approximately(scale, lastResponsiveScale) && !mainIntroAnimating && !endSlideAnimating)
        {
            return;
        }
        lastResponsiveScale = scale;
        Vector3 targetScale = new Vector3(scale, scale, 1f);

        for (int i = 0; i < responsiveMenuRoots.Count; i++)
        {
            if (responsiveMenuRoots[i] == null) continue;
            if (responsiveMenuRoots[i] == endScreenContent && endSlideAnimating) continue;
            if (responsiveMenuRoots[i] == mainMenuContentTransform && mainIntroAnimating) continue;
            responsiveMenuRoots[i].localScale = targetScale;
        }
    }

    public void ShowTimesUpBanner(float duration = 1.65f)
    {
        if (targetCanvas == null) return;
        if (timesUpBannerText == null)
        {
            Transform parent = hudEffectsLayer != null ? hudEffectsLayer : targetCanvas.transform;
            timesUpBannerText = CreateStyledText(
                "TimesUpBanner", parent, "TIME'S UP!",
                84, Vector2.zero, new Vector2(800f, 140f),
                new Color(1f, 0.86f, 0.24f, 1f), TextAnchor.MiddleCenter
            );
            Outline ol = timesUpBannerText.GetComponent<Outline>();
            if (ol != null)
            {
                ol.effectColor = new Color(0.18f, 0.05f, 0.02f, 0.98f);
                ol.effectDistance = new Vector2(4f, -4f);
            }
        }

        timesUpDuration = Mathf.Max(0.4f, duration);
        timesUpElapsed = 0f;
        timesUpBannerText.gameObject.SetActive(true);
        timesUpBannerText.rectTransform.anchoredPosition = Vector2.zero;
        timesUpBannerText.rectTransform.localScale = Vector3.one * 2.15f;
        timesUpBannerText.transform.SetAsLastSibling();
    }

    private void UpdateTimesUpBanner()
    {
        if (timesUpBannerText == null || !timesUpBannerText.gameObject.activeSelf) return;

        timesUpElapsed += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(timesUpElapsed / timesUpDuration);

        // Explosive pop-in with gentle ringing pulse, then smooth fade out right as End Screen slides in
        float popScale = t < 0.16f
            ? Mathf.Lerp(2.15f, 1.02f, Mathf.SmoothStep(0f, 1f, t / 0.16f))
            : 1.02f + 0.05f * Mathf.Sin((timesUpElapsed - 0.16f) * 14f);
        timesUpBannerText.rectTransform.localScale = Vector3.one * popScale;

        float damp = 1f - Mathf.Clamp01(t / 0.25f);
        float jitterX = Mathf.Sin(timesUpElapsed * 55f) * (10f * damp);
        timesUpBannerText.rectTransform.anchoredPosition = new Vector2(jitterX, 0f);

        float alpha = t < 0.78f ? 1f : Mathf.Lerp(1f, 0f, (t - 0.78f) / 0.22f);
        Color col = new Color(1f, 0.86f, 0.24f, alpha);
        timesUpBannerText.color = col;

        if (timesUpElapsed >= timesUpDuration)
        {
            timesUpBannerText.gameObject.SetActive(false);
        }
    }

    private void UpdateEndScreenSlide()
    {
        if (!endSlideAnimating || endScreenContent == null) return;

        endSlideElapsed += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(endSlideElapsed / EndSlideDuration);
        float easeOut = 1f - Mathf.Pow(1f - t, 3f);

        float baseScale = GetResponsiveMenuScale();
        endScreenContent.anchoredPosition = new Vector2(0f, Mathf.Lerp(-520f, 0f, easeOut));
        endScreenContent.localScale = Vector3.one * (baseScale * Mathf.Lerp(0.94f, 1.0f, easeOut));

        if (endScreenBackdrop != null)
        {
            Color bg = endScreenBackdrop.color;
            bg.a = Mathf.Lerp(0f, 0.42f, easeOut);
            endScreenBackdrop.color = bg;
        }

        if (t >= 1f)
        {
            endSlideAnimating = false;
            endScreenContent.localScale = Vector3.one * baseScale;
        }
    }

    public void NotifyLifeLost(int crossIndex, Vector3 missedWorldPos)
    {
        if (hudCrosses != null && crossIndex >= 0 && crossIndex < hudCrosses.Length)
        {
            hudCrosses[crossIndex].wasMissed = true;
            hudCrosses[crossIndex].animElapsed = 0f;
            hudCrosses[crossIndex].animDuration = 0.52f;
        }
        ShowMissedDropCross(missedWorldPos);
    }

    public void ShowMissedDropCross(Vector3 missedWorldPos)
    {
        if (targetCanvas == null) return;
        if (cachedMainCamera == null) cachedMainCamera = Camera.main;
        if (cachedMainCamera == null) return;

        Vector3 vp = cachedMainCamera.WorldToViewportPoint(missedWorldPos);
        RectTransform canvasRect = targetCanvas.GetComponent<RectTransform>();
        Vector2 size = canvasRect.rect.size;
        float halfW = size.x * 0.5f;
        float halfH = size.y * 0.5f;

        float localX = Mathf.Clamp((vp.x - 0.5f) * size.x, -halfW + 64f, halfW - 64f);
        float localY = -halfH + 64f;

        var go = new GameObject("BottomMissCross", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Shadow));
        go.transform.SetParent(hudEffectsLayer != null ? hudEffectsLayer : targetCanvas.transform, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = new Vector2(localX, localY);
        rt.sizeDelta = new Vector2(58f, 58f);
        rt.localScale = Vector3.one * 1.35f;

        Sprite crossSprite = sprBrushX[bottomDropCrosses.Count % sprBrushX.Length];
        if (crossSprite == null) crossSprite = sprGlyphClose;

        Image img = go.GetComponent<Image>();
        img.sprite = crossSprite;
        img.preserveAspect = true;
        img.color = new Color(1f, 0.24f, 0.20f, 0.85f);
        img.raycastTarget = false;

        Outline ol = go.GetComponent<Outline>();
        ol.effectColor = new Color(0.08f, 0.02f, 0.02f, 0.85f);
        ol.effectDistance = new Vector2(1.5f, -1.5f);

        Shadow sh = go.GetComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.5f);
        sh.effectDistance = new Vector2(3f, -3f);

        bottomDropCrosses.Add(new BottomDropCross
        {
            root = rt,
            image = img,
            baseX = localX,
            baseY = localY,
            elapsed = 0f,
            duration = 0.85f
        });
    }

    public void ShowFloatingPopup(Vector3 worldPos, string message, Color color,
        float fontSize = 32f, float duration = 0.78f, float riseDistance = 54f, bool glow = false)
    {
        if (targetCanvas == null) return;
        if (cachedMainCamera == null) cachedMainCamera = Camera.main;
        if (cachedMainCamera == null) return;

        Vector3 screenPos = cachedMainCamera.WorldToScreenPoint(worldPos);
        if (screenPos.z < 0f) return;

        RectTransform canvasRect = targetCanvas.GetComponent<RectTransform>();
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPos, GetUiEventCamera(), out Vector2 localPos))
        {
            return;
        }

        Vector2 halfCanvas = canvasRect.rect.size * 0.5f;
        localPos.x = Mathf.Clamp(localPos.x, -halfCanvas.x + 140f, halfCanvas.x - 140f);
        localPos.y = Mathf.Clamp(localPos.y, -halfCanvas.y + 80f, halfCanvas.y - 95f);

        Text txt = CreateStyledText(
            "FloatingPopup", hudEffectsLayer != null ? hudEffectsLayer : targetCanvas.transform, message,
            Mathf.RoundToInt(fontSize), localPos, new Vector2(460f, 92f),
            color, TextAnchor.MiddleCenter
        );
        txt.rectTransform.localScale = Vector3.one * (glow ? 1.38f : 1.22f);

        Outline outline = txt.GetComponent<Outline>();
        if (glow)
        {
            if (outline != null)
            {
                outline.effectColor = new Color(0.55f, 0.92f, 1f, 0.95f);
                outline.effectDistance = new Vector2(3f, -3f);
            }
            Shadow shadow = txt.GetComponent<Shadow>();
            if (shadow != null)
            {
                shadow.effectColor = new Color(color.r, color.g, color.b, 0.85f);
                shadow.effectDistance = new Vector2(0f, 0f);
            }
        }

        activePopups.Add(new FloatingPopup
        {
            rect = txt.rectTransform,
            text = txt,
            elapsed = 0f,
            duration = duration,
            riseDistance = riseDistance,
            startPos = localPos,
            baseColor = color,
            glow = glow,
            outline = outline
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

            p.elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(p.elapsed / p.duration);

            p.rect.anchoredPosition = p.startPos + Vector2.up * (p.riseDistance * Mathf.SmoothStep(0f, 1f, t));
            float baseScale = t < 0.16f
                ? Mathf.Lerp(p.glow ? 1.38f : 1.22f, 1.0f, t / 0.16f)
                : Mathf.Lerp(1.0f, p.glow ? 1.12f : 1.03f, (t - 0.16f) / 0.84f);
            if (p.glow)
            {
                baseScale *= 1f + 0.06f * Mathf.Sin(p.elapsed * 26f);
            }
            p.rect.localScale = Vector3.one * baseScale;

            Color c = p.baseColor;
            float alpha = t < 0.55f ? p.baseColor.a : Mathf.Lerp(p.baseColor.a, 0f, (t - 0.55f) / 0.45f);
            c.a = alpha;
            p.text.color = c;

            if (p.glow && p.outline != null)
            {
                Color oc = p.outline.effectColor;
                oc.a = alpha * (0.75f + 0.25f * Mathf.Sin(p.elapsed * 22f));
                p.outline.effectColor = oc;
            }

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

        bool showMain = inMenu && !settingsOpen;
        bool showPause = !inMenu && !isGameOver && isPaused && !settingsOpen;
        bool showSettings = settingsOpen && (inMenu || (!isGameOver && isPaused));
        bool showEnd = isGameOver;

        if (!inMenu && !isPaused) settingsOpen = false;

        if (mainMenuPanel != null) mainMenuPanel.SetActive(showMain);
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(showPause);
        if (settingsPanel != null) settingsPanel.SetActive(showSettings);
        if (hudBar != null) hudBar.SetActive(!inMenu && !isPaused && !isGameOver);

        if (showMain && !wasMainMenuVisible)
        {
            mainIntroAnimating = true;
            mainIntroElapsed = 0f;
            RefreshMainMenuDataLabels();
            MenuShowcaseStage.EnsureExists().SetMenuVisible(true, true, includeBombs: true);
        }
        else if (showPause && !wasPauseMenuVisible)
        {
            mainIntroAnimating = false;
            MenuShowcaseStage.EnsureExists().SetMenuVisible(true, true, includeBombs: false);
        }
        else if (showEnd && !wasEndScreenVisible)
        {
            mainIntroAnimating = false;
            MenuShowcaseStage.EnsureExists().SetMenuVisible(true, true, includeBombs: true);
        }
        else if (!showMain && !showPause && !showSettings && !showEnd && (wasMainMenuVisible || wasPauseMenuVisible || wasEndScreenVisible))
        {
            mainIntroAnimating = false;
            MenuShowcaseStage.EnsureExists().SetMenuVisible(false, false);
        }
        wasMainMenuVisible = showMain;
        wasPauseMenuVisible = showPause;
        wasEndScreenVisible = showEnd;

        if (!inMenu && !isGameOver && isPaused && pauseModeSubtitleText != null)
        {
            string scope = GameManager.Instance.IsMultiplayerMatch ? "MULTIPLAYER" : "SINGLE PLAYER";
            string modeStr = GameManager.Instance.CurrentMode == GameMode.Timed ? "TIMED (60S)" : "CLASSIC";
            pauseModeSubtitleText.text = $"{scope}  •  {modeStr}";
        }

        if (isGameOver && !endScreenPopulated)
        {
            if (timesUpBannerText != null) timesUpBannerText.gameObject.SetActive(false);
            if (endScreenPanel != null)
            {
                endScreenPanel.SetActive(true);
                endScreenPanel.transform.SetAsLastSibling();
            }
            PopulateEndScreen();
            endScreenPopulated = true;

            endSlideAnimating = true;
            endSlideElapsed = 0f;
            float baseScale = GetResponsiveMenuScale();
            if (endScreenContent != null)
            {
                endScreenContent.anchoredPosition = new Vector2(0f, -520f);
                endScreenContent.localScale = Vector3.one * (baseScale * 0.94f);
            }
            if (endScreenBackdrop != null)
            {
                Color bg = endScreenBackdrop.color;
                bg.a = 0f;
                endScreenBackdrop.color = bg;
            }
        }
        else if (!isGameOver)
        {
            endScreenPopulated = false;
            endSlideAnimating = false;
            if (endScreenPanel != null) endScreenPanel.SetActive(false);
        }
    }

    private void PopulateEndScreen()
    {
        if (GameManager.Instance == null) return;

        string reason = GameManager.Instance.GameOverReason;
        if (endReasonText != null)
        {
            endReasonText.text = string.IsNullOrEmpty(reason) ? "ROUND COMPLETE" : reason;
        }

        GameManager.Instance.GetFinalResults(resultBuffer, out string winnerBanner);

        if (endBestScoreText != null)
        {
            if (GameManager.Instance.IsMultiplayerMatch)
            {
                endBestScoreText.text = "MULTIPLAYER MATCH";
                endBestScoreText.color = new Color(0.72f, 0.90f, 1f, 1f);
            }
            else
            {
                int bestScore = HighScoreDatabase.GetBestScore(GameManager.Instance.CurrentMode);
                string modeTag = GameManager.Instance.CurrentMode == GameMode.Timed ? "TIMED BEST" : "CLASSIC BEST";
                endBestScoreText.text = GameManager.Instance.LastRunWasNewBest
                    ? $"NEW RECORD!  {modeTag}: {bestScore}"
                    : $"{modeTag}: {bestScore}";
                endBestScoreText.color = GameManager.Instance.LastRunWasNewBest
                    ? new Color(0.45f, 1f, 0.56f, 1f)
                    : new Color(0.96f, 0.80f, 0.34f, 1f);
            }
        }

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
                endScoreSummaryText.rectTransform.anchoredPosition = new Vector2(0f, 40f);
            }
        }
        else
        {
            if (endWinnerText != null) endWinnerText.gameObject.SetActive(false);
            if (endScoreSummaryText != null)
            {
                endScoreSummaryText.supportRichText = false;
                endScoreSummaryText.text = $"FINAL SCORE: {GameManager.Instance.score}";
                endScoreSummaryText.rectTransform.anchoredPosition = new Vector2(0f, 66f);
            }
        }
    }

    private void RefreshHudModeStatus()
    {
        if (GameManager.Instance == null) return;

        bool isTimed = GameManager.Instance.CurrentMode == GameMode.Timed;
        if (hudModeStatusText != null)
        {
            if (hudModeStatusText.gameObject.activeSelf != isTimed)
            {
                hudModeStatusText.gameObject.SetActive(isTimed);
                lastDisplayedTimerSeconds = -1;
            }
            if (isTimed)
            {
                float t = Mathf.Max(0f, GameManager.Instance.TimeRemaining);
                int secs = Mathf.CeilToInt(t);
                if (secs != lastDisplayedTimerSeconds)
                {
                    lastDisplayedTimerSeconds = secs;
                    int m = secs / 60;
                    int s = secs % 60;
                    hudModeStatusText.text = $"{m}:{s:00}";
                    hudModeStatusText.color = secs <= 10
                        ? new Color(1f, 0.30f, 0.22f, 1f)
                        : new Color(1f, 0.92f, 0.72f, 1f);
                }
            }
        }

        if (hudLivesRow != null)
        {
            hudLivesRow.SetActive(!isTimed);
            if (!isTimed && hudCrosses != null)
            {
                int lives = GameManager.Instance.LivesRemaining;
                int missed = Mathf.Clamp(3 - lives, 0, 3);
                for (int i = 0; i < hudCrosses.Length; i++)
                {
                    bool isMissed = i < missed;
                    if (!isMissed && hudCrosses[i].wasMissed)
                    {
                        hudCrosses[i].wasMissed = false;
                        hudCrosses[i].animDuration = 0f;
                    }
                    else if (isMissed && !hudCrosses[i].wasMissed)
                    {
                        hudCrosses[i].wasMissed = true;
                        hudCrosses[i].animElapsed = 0f;
                        hudCrosses[i].animDuration = 0.52f;
                    }
                }
            }
        }
    }

    private void UpdateHudCrossAnimations()
    {
        if (hudCrosses == null || hudLivesRow == null || !hudLivesRow.activeSelf) return;

        for (int i = 0; i < hudCrosses.Length; i++)
        {
            HudCrossIcon c = hudCrosses[i];
            if (c.root == null) continue;

            if (!c.wasMissed)
            {
                c.root.anchoredPosition = c.basePos;
                c.root.localRotation = Quaternion.identity;
                c.root.localScale = Vector3.one * 0.85f;
                if (c.image != null) c.image.color = UnmissedCrossColor;
                if (c.outline != null) c.outline.effectColor = UnmissedOutlineColor;
                hudCrosses[i] = c;
                continue;
            }

            if (c.animDuration > 0f && c.animElapsed < c.animDuration)
            {
                c.animElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(c.animElapsed / c.animDuration);
                float damp = 1f - t;

                float popScale = t < 0.22f
                    ? Mathf.Lerp(2.35f, 1.52f, t / 0.22f)
                    : Mathf.Lerp(1.52f, 1.38f, (t - 0.22f) / 0.78f);
                float shakeX = Mathf.Sin(c.animElapsed * 62f) * (14f * damp * damp);
                float shakeY = Mathf.Cos(c.animElapsed * 48f) * (5f * damp * damp);
                float rotZ = Mathf.Sin(c.animElapsed * 54f) * (18f * damp);

                c.root.anchoredPosition = c.basePos + new Vector2(shakeX, shakeY);
                c.root.localRotation = Quaternion.Euler(0f, 0f, rotZ);
                c.root.localScale = Vector3.one * popScale;

                Color flash = t < 0.20f ? Color.Lerp(Color.white, MissedCrossColor, t / 0.20f) : MissedCrossColor;
                if (c.image != null) c.image.color = flash;
                if (c.outline != null) c.outline.effectColor = MissedOutlineColor;
            }
            else
            {
                c.root.anchoredPosition = c.basePos;
                c.root.localRotation = Quaternion.identity;
                c.root.localScale = Vector3.one * 1.38f;
                if (c.image != null) c.image.color = MissedCrossColor;
                if (c.outline != null) c.outline.effectColor = MissedOutlineColor;
            }

            hudCrosses[i] = c;
        }
    }

    private void UpdateBottomDropCrosses()
    {
        for (int i = bottomDropCrosses.Count - 1; i >= 0; i--)
        {
            BottomDropCross m = bottomDropCrosses[i];
            if (m.root == null)
            {
                bottomDropCrosses.RemoveAt(i);
                continue;
            }

            m.elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(m.elapsed / m.duration);
            float damp = 1f - t;

            float wiggleX = Mathf.Sin(m.elapsed * 46f) * (7f * damp * damp);
            m.root.anchoredPosition = new Vector2(m.baseX + wiggleX, m.baseY + t * 14f);
            float scale = t < 0.18f
                ? Mathf.Lerp(1.42f, 1.0f, t / 0.18f)
                : Mathf.Lerp(1.0f, 0.88f, (t - 0.18f) / 0.82f);
            m.root.localScale = Vector3.one * scale;

            float alpha = t < 0.45f ? 0.85f : Mathf.Lerp(0.85f, 0f, (t - 0.45f) / 0.55f);
            Color col = new Color(1f, 0.24f, 0.20f, alpha);
            if (m.image != null) m.image.color = col;

            if (m.elapsed >= m.duration)
            {
                Destroy(m.root.gameObject);
                bottomDropCrosses.RemoveAt(i);
            }
            else
            {
                bottomDropCrosses[i] = m;
            }
        }
    }

    private void RefreshPhoneIndicators()
    {
        string url = AirSwordBridge.Instance != null
            ? AirSwordBridge.Instance.CurrentUrl
            : "https://127.0.0.1:8443";
        if (AirSwordBridge.Instance != null)
        {
            string fallback = AirSwordBridge.Instance.FallbackIpUrl;
            if (!string.IsNullOrEmpty(fallback) && !string.Equals(url, fallback, System.StringComparison.OrdinalIgnoreCase))
            {
                url = $"{url}   ({fallback})";
            }
        }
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
            : new Color(1f, 0.68f, 0.18f, 0.95f);
        Color textColor = phones > 0
            ? new Color(0.45f, 1f, 0.65f, 1f)
            : new Color(0.95f, 0.84f, 0.58f, 0.95f);

        if (mainUrlText != null && url != lastDisplayedUrl) mainUrlText.text = url;
        if (mainPhoneBadgeText != null && badge != lastDisplayedPhoneBadge)
        {
            mainPhoneBadgeText.text = badge;
            mainPhoneBadgeText.color = textColor;
        }
        if (mainPhoneDot != null && badge != lastDisplayedPhoneBadge) mainPhoneDot.color = dotColor;

        string qrTarget = AirSwordBridge.Instance != null && !string.IsNullOrEmpty(AirSwordBridge.Instance.FallbackIpUrl)
            ? AirSwordBridge.Instance.FallbackIpUrl
            : (AirSwordBridge.Instance != null ? AirSwordBridge.Instance.CurrentUrl : string.Empty);
        if (!string.IsNullOrEmpty(qrTarget) && qrTarget != lastQrUrl)
        {
            lastQrUrl = qrTarget;
            if (qrTexture != null)
            {
                if (Application.isPlaying) Destroy(qrTexture);
                else DestroyImmediate(qrTexture);
            }
            qrTexture = QrCodeGenerator.GenerateTexture(qrTarget, 4);
            if (lobbyQrImage != null) lobbyQrImage.texture = qrTexture;
            if (pauseQrImage != null) pauseQrImage.texture = qrTexture;
        }

        if (lobbyRosterText != null && GameManager.Instance != null && GameManager.Instance.IsInMenu && currentMenuView == MainMenuView.MultiplayerLobby)
        {
            lobbySb.Clear();
            bool hasAny = false;
            if (GameManager.Instance.MouseSwordEnabled)
            {
                lobbySb.Append("<color=#FFDF3A>● MOUSE (HOST)</color>");
                hasAny = true;
            }
            if (PlayerBladeManager.Instance != null)
            {
                PlayerBladeManager.Instance.GetLobbyPlayers(lobbyRosterBuffer);
                for (int i = 0; i < lobbyRosterBuffer.Count; i++)
                {
                    var p = lobbyRosterBuffer[i];
                    string hex = ColorUtility.ToHtmlStringRGB(p.color);
                    if (hasAny) lobbySb.Append("    ");
                    lobbySb.Append($"<color=#{hex}>● {p.displayName}</color>");
                    hasAny = true;
                }
            }
            string nextRoster = hasAny
                ? lobbySb.ToString()
                : "<color=#E6C88A>NO SWORDS ACTIVE — CONNECT PHONE OR ENABLE MOUSE</color>";
            if (nextRoster != lastDisplayedLobbyRoster)
            {
                lastDisplayedLobbyRoster = nextRoster;
                lobbyRosterText.supportRichText = true;
                lobbyRosterText.text = nextRoster;
            }
        }

        if (pauseUrlText != null && url != lastDisplayedUrl) pauseUrlText.text = url;
        if (pausePhoneBadgeText != null && badge != lastDisplayedPhoneBadge)
        {
            pausePhoneBadgeText.text = badge;
            pausePhoneBadgeText.color = textColor;
        }
        if (pausePhoneDot != null && badge != lastDisplayedPhoneBadge) pausePhoneDot.color = dotColor;

        lastDisplayedUrl = url;
        lastDisplayedPhoneBadge = badge;
    }

    private List<Button> GetActiveMainMenuButtons()
    {
        switch (currentMenuView)
        {
            case MainMenuView.SinglePlayer: return singlePlayerButtons;
            case MainMenuView.MultiplayerLobby: return lobbyButtons;
            case MainMenuView.Home:
            default:
                return homeButtons;
        }
    }

    private void UpdateAirSwordUiCursors()
    {
        if (PlayerBladeManager.Instance == null || GameManager.Instance == null || targetCanvas == null)
        {
            HideAllUiCursors();
            hoveredButtons.Clear();
            hoverTimers.Clear();
            return;
        }

        bool menuActive = GameManager.Instance.IsInMenu || GameManager.Instance.IsPaused || GameManager.Instance.IsGameOver;
        bool hudPauseActive = !menuActive && hudBar != null && hudBar.activeInHierarchy && hudButtons.Count > 0;

        if (!menuActive && !hudPauseActive)
        {
            HideAllUiCursors();
            hoveredButtons.Clear();
            hoverTimers.Clear();
            return;
        }

        PlayerBladeManager.Instance.GetConnectedCursors(cursorBuffer);
        List<Button> activeButtons = menuActive
            ? (settingsOpen
                ? settingsButtons
                : (GameManager.Instance.IsInMenu ? GetActiveMainMenuButtons() : (GameManager.Instance.IsGameOver ? endButtons : pauseButtons)))
            : hudButtons;

        if (lastResetButtonList != null && lastResetButtonList != activeButtons)
        {
            ResetButtonScales(lastResetButtonList);
        }
        ResetButtonScales(activeButtons);
        lastResetButtonList = activeButtons;

        activeCursorIds.Clear();
        var activeIds = activeCursorIds;
        RectTransform canvasRect = targetCanvas.GetComponent<RectTransform>();
        Camera uiCam = GetUiEventCamera();
        float hitPadding = hudPauseActive ? 22f : 0f;

        for (int i = 0; i < cursorBuffer.Count; i++)
        {
            var info = cursorBuffer[i];
            Vector2 screenPos = new Vector2(info.normalizedPos.x * Screen.width, info.normalizedPos.y * Screen.height);
            Button hitBtn = FindButtonAtScreenPos(activeButtons, screenPos, uiCam, hitPadding);

            if (menuActive || hitBtn != null)
            {
                activeIds.Add(info.playerId);
                RectTransform dot = GetOrCreateUiCursor(info.playerId, info.color);
                dot.gameObject.SetActive(true);
                dot.SetAsLastSibling();

                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPos, uiCam, out Vector2 localPt))
                {
                    dot.anchoredPosition = localPt;
                }
            }

            if (hitBtn != null)
            {
                hitBtn.transform.localScale = Vector3.one * (hudPauseActive ? 1.12f : 1.07f);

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
                // In active gameplay, require deliberate hover to pause so fast fruit swipes near the corner don't pause accidentally
                bool canTrigger = hudPauseActive ? dwellReady : (info.activeSwipe || dwellReady);
                if (canTrigger && uiClickCooldown <= 0f)
                {
                    uiClickCooldown = 0.45f;
                    hoveredButtons.Clear();
                    hoverTimers.Clear();
                    hitBtn.onClick.Invoke();
                    break;
                }
            }
            else
            {
                hoveredButtons.Remove(info.playerId);
                hoverTimers.Remove(info.playerId);
            }
        }

        foreach (var kvp in uiCursorDots)
        {
            if (kvp.Value != null && !activeIds.Contains(kvp.Key))
            {
                kvp.Value.gameObject.SetActive(false);
            }
        }
    }

    private static void ResetButtonScales(List<Button> buttons)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            if (buttons[i] != null) buttons[i].transform.localScale = Vector3.one;
        }
    }

    private void HideAllUiCursors()
    {
        foreach (var kvp in uiCursorDots)
        {
            if (kvp.Value != null) kvp.Value.gameObject.SetActive(false);
        }
    }

    private Camera GetUiEventCamera()
    {
        if (targetCanvas == null || targetCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
        {
            return null;
        }
        return targetCanvas.worldCamera != null ? targetCanvas.worldCamera : cachedMainCamera;
    }

    private static Button FindButtonAtScreenPos(List<Button> buttons, Vector2 screenPos, Camera uiCam, float padding = 0f)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            Button b = buttons[i];
            if (b == null || !b.gameObject.activeInHierarchy || !b.interactable) continue;
            RectTransform rt = b.GetComponent<RectTransform>();
            if (padding <= 0f)
            {
                if (RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, uiCam))
                {
                    return b;
                }
            }
            else if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screenPos, uiCam, out Vector2 localPt))
            {
                Rect padded = rt.rect;
                padded.xMin -= padding;
                padded.xMax += padding;
                padded.yMin -= padding;
                padded.yMax += padding;
                if (padded.Contains(localPt))
                {
                    return b;
                }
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
            : "AIR NINJA";
        Color titleColor = isAirNinja
            ? new Color(0.68f, 0.94f, 1.00f, 1f)
            : new Color(1f, 0.84f, 0.28f, 1f);
        Color scrimColor = isAirNinja
            ? new Color(0.02f, 0.04f, 0.10f, 0.42f)
            : new Color(0.04f, 0.025f, 0.015f, 0.38f);

        mainMenuPanel = CreateOverlayPanel("MainMenuPanel", scrimColor);
        Transform content = CreateResponsiveMenuRoot(mainMenuPanel.transform, "MainMenuContent");
        mainMenuContentTransform = content;

        // Clean title ribbon banner (no subtitle clutter; framed by live 3D rotating showcase objects)
        CreateTitleRibbon("TitleBanner", content, resolvedTitle, titleColor, new Vector2(0f, 212f), new Vector2(760f, 206f), 74);

        BuildHomeView(content);
        BuildSinglePlayerView(content);
        BuildMultiplayerLobbyView(content);
        SwitchMainMenuView(MainMenuView.Home, playSound: false);
    }

    private void BuildHomeView(Transform parent)
    {
        homeViewGo = CreateMenuViewRoot(parent, "HomeView");

        RectTransform bestCard = CreateDojoPanel("BestScoreBadge", homeViewGo.transform, new Vector2(0f, 74f), new Vector2(740f, 68f));
        homeBestSummaryText = CreateStyledText(
            "HomeBestText", bestCard, "SINGLE PLAYER BEST  •  CLASSIC: 0   |   TIMED: 0",
            20, Vector2.zero, new Vector2(700f, 40f),
            new Color(0.98f, 0.88f, 0.56f, 1f), TextAnchor.MiddleCenter
        );

        homeButtons.Add(CreateDojoButton(
            "SinglePlayerButton", homeViewGo.transform, "SINGLE PLAYER", sprGlyphPlay,
            new Vector2(-190f, -32f), new Vector2(340f, 84f),
            new Color(0.86f, 0.22f, 0.18f, 1f), 28, OnOpenSinglePlayerClicked
        ));

        homeButtons.Add(CreateDojoButton(
            "MultiplayerButton", homeViewGo.transform, "MULTIPLAYER", sprGlyphClock,
            new Vector2(190f, -32f), new Vector2(340f, 84f),
            new Color(0.16f, 0.52f, 0.86f, 1f), 28, OnOpenMultiplayerLobbyClicked
        ));

        Button mouseBtn = CreateDojoButton(
            "HomeMouseToggle", homeViewGo.transform, "MOUSE SWORD: ON", null,
            new Vector2(-245f, -152f), new Vector2(246f, 60f),
            new Color(0.24f, 0.56f, 0.34f, 1f), 19, OnToggleMouseSwordClicked
        );
        homeMouseBtnLabel = mouseBtn.GetComponentInChildren<Text>();
        homeButtons.Add(mouseBtn);

        homeButtons.Add(CreateDojoButton(
            "HomeSettingsButton", homeViewGo.transform, "SETTINGS", null,
            new Vector2(18f, -152f), new Vector2(226f, 60f),
            new Color(0.76f, 0.46f, 0.14f, 1f), 22, OnOpenSettingsClicked
        ));

        homeButtons.Add(CreateDojoButton(
            "QuitButton", homeViewGo.transform, "QUIT", sprGlyphClose,
            new Vector2(252f, -152f), new Vector2(196f, 60f),
            new Color(0.38f, 0.33f, 0.44f, 1f), 22, OnQuitClicked
        ));
    }

    private void BuildSinglePlayerView(Transform parent)
    {
        singlePlayerViewGo = CreateMenuViewRoot(parent, "SinglePlayerView");

        CreateSubtitlePlaque("SinglePlayerPlaque", singlePlayerViewGo.transform, "SINGLE PLAYER",
            new Vector2(0f, 94f), new Vector2(380f, 50f), 22);

        RectTransform dbCard = CreateDojoPanel("SinglePlayerDbCard", singlePlayerViewGo.transform, new Vector2(0f, -18f), new Vector2(760f, 142f));
        spDbSummaryText = CreateStyledText(
            "SpDbSummary", dbCard, "CLASSIC BEST: 0   •   TIMED BEST: 0",
            24, new Vector2(0f, 28f), new Vector2(710f, 38f),
            new Color(1f, 0.88f, 0.44f, 1f), TextAnchor.MiddleCenter
        );
        spDbTopRunsText = CreateStyledText(
            "SpDbTopRuns", dbCard, "PLAY SOLO TO RECORD HIGH SCORES",
            17, new Vector2(0f, -24f), new Vector2(710f, 44f),
            new Color(0.86f, 0.88f, 0.94f, 0.92f), TextAnchor.MiddleCenter
        );

        singlePlayerButtons.Add(CreateDojoButton(
            "SpClassicButton", singlePlayerViewGo.transform, "CLASSIC", sprGlyphPlay,
            new Vector2(-180f, -142f), new Vector2(290f, 74f),
            new Color(0.86f, 0.22f, 0.18f, 1f), 28, OnSinglePlayerClassicClicked
        ));

        singlePlayerButtons.Add(CreateDojoButton(
            "SpTimedButton", singlePlayerViewGo.transform, "TIMED (60S)", sprGlyphClock,
            new Vector2(180f, -142f), new Vector2(290f, 74f),
            new Color(0.16f, 0.52f, 0.86f, 1f), 26, OnSinglePlayerTimedClicked
        ));

        singlePlayerButtons.Add(CreateDojoButton(
            "SpBackButton", singlePlayerViewGo.transform, "BACK", sprGlyphHome,
            new Vector2(0f, -240f), new Vector2(230f, 56f),
            new Color(0.38f, 0.33f, 0.44f, 1f), 22, OnBackToHomeClicked
        ));
    }

    private void BuildMultiplayerLobbyView(Transform parent)
    {
        lobbyViewGo = CreateMenuViewRoot(parent, "MultiplayerLobbyView");

        CreateSubtitlePlaque("LobbyPlaque", lobbyViewGo.transform, "MULTIPLAYER LOBBY",
            new Vector2(0f, 114f), new Vector2(420f, 48f), 22);

        RectTransform lobbyCard = CreateDojoPanel("LobbyCard", lobbyViewGo.transform, new Vector2(0f, -14f), new Vector2(860f, 252f));

        lobbyQrImage = CreateQrCard(lobbyCard, new Vector2(-302f, 12f), 186f, "SCAN WITH CAMERA", 13);

        mainUrlText = CreateStyledText(
            "AirSwordURL", lobbyCard, "https://...",
            24, new Vector2(106f, 84f), new Vector2(560f, 36f),
            new Color(0.32f, 0.86f, 1f, 1f), TextAnchor.MiddleCenter
        );
        mainUrlText.resizeTextForBestFit = true;
        mainUrlText.resizeTextMinSize = 13;
        mainUrlText.resizeTextMaxSize = 24;

        CreatePhoneStatusRow(lobbyCard, new Vector2(106f, 48f), out mainPhoneDot, out mainPhoneBadgeText, 550f);
        CreateDivider(lobbyCard, new Vector2(106f, 26f), new Vector2(520f, 10f));

        lobbyRosterText = CreateStyledText(
            "LobbyRoster", lobbyCard, "WAITING FOR SWORDS...",
            18, new Vector2(106f, -10f), new Vector2(540f, 44f),
            Color.white, TextAnchor.MiddleCenter
        );
        lobbyRosterText.supportRichText = true;
        lobbyRosterText.resizeTextForBestFit = true;
        lobbyRosterText.resizeTextMinSize = 12;
        lobbyRosterText.resizeTextMaxSize = 18;

        Button modeToggleBtn = CreateDojoButton(
            "LobbyModeToggle", lobbyCard, "MODE: CLASSIC", sprGlyphClock,
            new Vector2(-24f, -76f), new Vector2(252f, 52f),
            new Color(0.18f, 0.48f, 0.78f, 1f), 19, OnToggleLobbyModeClicked
        );
        lobbyModeBtnLabel = modeToggleBtn.GetComponentInChildren<Text>();
        lobbyButtons.Add(modeToggleBtn);

        Button mouseToggleBtn = CreateDojoButton(
            "LobbyMouseToggle", lobbyCard, "MOUSE: ON", null,
            new Vector2(242f, -76f), new Vector2(236f, 52f),
            new Color(0.24f, 0.56f, 0.34f, 1f), 19, OnToggleMouseSwordClicked
        );
        lobbyMouseBtnLabel = mouseToggleBtn.GetComponentInChildren<Text>();
        lobbyButtons.Add(mouseToggleBtn);

        lobbyButtons.Add(CreateDojoButton(
            "LobbyStartButton", lobbyViewGo.transform, "START MATCH", sprGlyphPlay,
            new Vector2(-135f, -196f), new Vector2(310f, 66f),
            new Color(0.20f, 0.66f, 0.30f, 1f), 26, OnLobbyStartMatchClicked
        ));

        lobbyButtons.Add(CreateDojoButton(
            "LobbyBackButton", lobbyViewGo.transform, "BACK", sprGlyphHome,
            new Vector2(175f, -196f), new Vector2(220f, 66f),
            new Color(0.38f, 0.33f, 0.44f, 1f), 24, OnBackToHomeClicked
        ));
    }

    private static GameObject CreateMenuViewRoot(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return go;
    }

    private void SwitchMainMenuView(MainMenuView view, bool playSound = true)
    {
        currentMenuView = view;
        if (homeViewGo != null) homeViewGo.SetActive(view == MainMenuView.Home);
        if (singlePlayerViewGo != null) singlePlayerViewGo.SetActive(view == MainMenuView.SinglePlayer);
        if (lobbyViewGo != null) lobbyViewGo.SetActive(view == MainMenuView.MultiplayerLobby);
        hoveredButtons.Clear();
        hoverTimers.Clear();
        RefreshMainMenuDataLabels();
        if (playSound) SliceAudioManager.PlayButtonClick();
    }

    private void RefreshMainMenuDataLabels()
    {
        int classicBest = HighScoreDatabase.GetBestScore(GameMode.Classic);
        int timedBest = HighScoreDatabase.GetBestScore(GameMode.Timed);

        if (homeBestSummaryText != null)
        {
            homeBestSummaryText.text = $"SINGLE PLAYER BEST   •   CLASSIC: {classicBest}   |   TIMED: {timedBest}";
        }

        if (spDbSummaryText != null)
        {
            spDbSummaryText.text = $"CLASSIC BEST: {classicBest}   •   TIMED BEST: {timedBest}";
        }

        if (spDbTopRunsText != null)
        {
            var top = HighScoreDatabase.GetTopRuns();
            if (top != null && top.Count > 0)
            {
                var sb = new System.Text.StringBuilder("TOP SOLO RUNS:   ");
                int showCount = Mathf.Min(3, top.Count);
                for (int i = 0; i < showCount; i++)
                {
                    if (i > 0) sb.Append("   •   ");
                    sb.Append($"#{i + 1} {top[i].mode.ToUpperInvariant()} {top[i].score}");
                }
                spDbTopRunsText.text = sb.ToString();
            }
            else
            {
                spDbTopRunsText.text = "PLAY SOLO TO RECORD YOUR FIRST HIGH SCORE";
            }
        }

        bool mouseOn = GameManager.Instance == null || GameManager.Instance.MouseSwordEnabled;
        if (homeMouseBtnLabel != null) homeMouseBtnLabel.text = mouseOn ? "MOUSE SWORD: ON" : "MOUSE SWORD: OFF";
        if (lobbyMouseBtnLabel != null) lobbyMouseBtnLabel.text = mouseOn ? "MOUSE: ON" : "MOUSE: OFF";
        if (lobbyModeBtnLabel != null)
        {
            lobbyModeBtnLabel.text = lobbySelectedMode == GameMode.Timed ? "MODE: TIMED (60S)" : "MODE: CLASSIC";
        }
    }

    private void BuildPauseMenu()
    {
        pauseMenuPanel = CreateOverlayPanel("PauseMenuPanel", new Color(0.03f, 0.02f, 0.015f, 0.40f));
        Transform content = CreateResponsiveMenuRoot(pauseMenuPanel.transform, "PauseMenuContent");

        CreateTitleRibbon("PauseBanner", content, "PAUSED", new Color(1f, 0.82f, 0.24f, 1f),
            new Vector2(0f, 228f), new Vector2(700f, 192f), 70);

        pauseModeSubtitleText = CreateSubtitlePlaque("PauseModePlaque", content, "CLASSIC  DOJO",
            new Vector2(0f, 126f), new Vector2(360f, 50f), 20);

        RectTransform pauseCard = CreateDojoPanel("PauseCard", content, new Vector2(0f, -84f), new Vector2(780f, 356f));

        pauseQrImage = CreateQrCard(pauseCard, new Vector2(-290f, 90f), 124f, "SCAN QR", 11);

        CreateStyledText(
            "PauseAirSwordHeader", pauseCard, "AIR SWORD CONNECTION",
            15, new Vector2(78f, 134f), new Vector2(540f, 24f),
            new Color(0.88f, 0.80f, 0.66f, 0.92f), TextAnchor.MiddleCenter
        );

        pauseUrlText = CreateStyledText(
            "PauseAirSwordURL", pauseCard, "https://...",
            24, new Vector2(78f, 96f), new Vector2(560f, 36f),
            new Color(0.32f, 0.86f, 1f, 1f), TextAnchor.MiddleCenter
        );
        pauseUrlText.resizeTextForBestFit = true;
        pauseUrlText.resizeTextMinSize = 13;
        pauseUrlText.resizeTextMaxSize = 24;

        CreatePhoneStatusRow(pauseCard, new Vector2(78f, 56f), out pausePhoneDot, out pausePhoneBadgeText, 550f);
        CreateDivider(pauseCard, new Vector2(0f, 14f), new Vector2(660f, 12f));

        pauseButtons.Add(CreateDojoButton(
            "ResumeButton", pauseCard, "RESUME", sprGlyphPlay,
            new Vector2(0f, -44f), new Vector2(320f, 66f),
            new Color(0.20f, 0.66f, 0.30f, 1f), 30, OnResumeClicked
        ));

        pauseButtons.Add(CreateDojoButton(
            "RestartButton", pauseCard, "RESTART", sprGlyphRestart,
            new Vector2(-232f, -124f), new Vector2(216f, 56f),
            new Color(0.84f, 0.46f, 0.14f, 1f), 22, OnRestartClicked
        ));

        pauseButtons.Add(CreateDojoButton(
            "PauseSettingsButton", pauseCard, "SETTINGS", null,
            new Vector2(0f, -124f), new Vector2(212f, 56f),
            new Color(0.18f, 0.48f, 0.78f, 1f), 22, OnOpenSettingsClicked
        ));

        pauseButtons.Add(CreateDojoButton(
            "MainMenuButton", pauseCard, "MAIN MENU", sprGlyphHome,
            new Vector2(232f, -124f), new Vector2(216f, 56f),
            new Color(0.38f, 0.33f, 0.44f, 1f), 20, OnMainMenuClicked
        ));
    }

    private void BuildSettingsPanel()
    {
        settingsPanel = CreateOverlayPanel("SettingsPanel", new Color(0.03f, 0.02f, 0.015f, 0.40f));
        Transform content = CreateResponsiveMenuRoot(settingsPanel.transform, "SettingsContent");

        CreateTitleRibbon("SettingsBanner", content, "SETTINGS", new Color(1f, 0.82f, 0.24f, 1f),
            new Vector2(0f, 232f), new Vector2(680f, 186f), 68);

        RectTransform settingsCard = CreateDojoPanel("SettingsCard", content, new Vector2(0f, -48f), new Vector2(780f, 376f));

        Button qualityBtn = CreateDojoButton(
            "SettingsQualityBtn", settingsCard, "QUALITY: HIGH", null,
            new Vector2(-175f, 110f), new Vector2(316f, 58f),
            new Color(0.18f, 0.48f, 0.78f, 1f), 21, OnCycleQualityClicked
        );
        settingsQualityLabel = qualityBtn.GetComponentInChildren<Text>();
        settingsButtons.Add(qualityBtn);

        Button postFxBtn = CreateDojoButton(
            "SettingsPostFxBtn", settingsCard, "PAINTERLY FX: ON", null,
            new Vector2(175f, 110f), new Vector2(316f, 58f),
            new Color(0.24f, 0.56f, 0.34f, 1f), 20, OnTogglePostFxClicked
        );
        settingsPostFxLabel = postFxBtn.GetComponentInChildren<Text>();
        settingsButtons.Add(postFxBtn);

        Button fpsBtn = CreateDojoButton(
            "SettingsFpsBtn", settingsCard, "FPS CAP: 60", null,
            new Vector2(-175f, 36f), new Vector2(316f, 58f),
            new Color(0.38f, 0.33f, 0.44f, 1f), 21, OnToggleFpsCapClicked
        );
        settingsFpsLabel = fpsBtn.GetComponentInChildren<Text>();
        settingsButtons.Add(fpsBtn);

        Button muteBtn = CreateDojoButton(
            "SettingsMuteBtn", settingsCard, "SOUND: ON", null,
            new Vector2(175f, 36f), new Vector2(316f, 58f),
            new Color(0.76f, 0.46f, 0.14f, 1f), 21, OnToggleMuteClicked
        );
        settingsMuteLabel = muteBtn.GetComponentInChildren<Text>();
        settingsButtons.Add(muteBtn);

        settingsButtons.Add(CreateDojoButton(
            "SettingsVolDownBtn", settingsCard, "-", null,
            new Vector2(-210f, -42f), new Vector2(94f, 52f),
            new Color(0.42f, 0.28f, 0.22f, 1f), 28, OnVolumeDownClicked
        ));

        settingsVolumeText = CreateStyledText(
            "SettingsVolLabel", settingsCard, "SFX VOLUME: 100%",
            22, new Vector2(0f, -42f), new Vector2(290f, 44f),
            new Color(1f, 0.94f, 0.80f, 1f), TextAnchor.MiddleCenter
        );

        settingsButtons.Add(CreateDojoButton(
            "SettingsVolUpBtn", settingsCard, "+", null,
            new Vector2(210f, -42f), new Vector2(94f, 52f),
            new Color(0.24f, 0.56f, 0.34f, 1f), 28, OnVolumeUpClicked
        ));

        CreateStyledText(
            "SettingsHint", settingsCard, "TIP: USE LOW QUALITY + PAINTERLY FX OFF FOR COOLER LOW-END LAPTOPS",
            14, new Vector2(0f, -94f), new Vector2(720f, 26f),
            new Color(0.86f, 0.80f, 0.68f, 0.85f), TextAnchor.MiddleCenter
        );

        settingsButtons.Add(CreateDojoButton(
            "SettingsBackBtn", settingsCard, "BACK", sprGlyphHome,
            new Vector2(0f, -144f), new Vector2(250f, 56f),
            new Color(0.38f, 0.33f, 0.44f, 1f), 24, OnCloseSettingsClicked
        ));

        RefreshSettingsLabels();
    }

    private void BuildEndScreen()
    {
        endScreenPanel = CreateOverlayPanel("EndScreenPanel", new Color(0.03f, 0.02f, 0.015f, 0.42f));
        endScreenBackdrop = endScreenPanel.GetComponent<Image>();

        Transform content = CreateResponsiveMenuRoot(endScreenPanel.transform, "EndScreenContent");
        endScreenContent = content as RectTransform;

        CreateTitleRibbon("EndBanner", content, "GAME OVER", new Color(1f, 0.82f, 0.24f, 1f),
            new Vector2(0f, 228f), new Vector2(740f, 203f), 72);

        endReasonText = CreateSubtitlePlaque("EndReasonPlaque", content, "ROUND COMPLETE",
            new Vector2(0f, 126f), new Vector2(410f, 52f), 21);
        endReasonText.color = new Color(1f, 0.82f, 0.70f, 1f);

        RectTransform endCard = CreateDojoPanel("EndCard", content, new Vector2(0f, -82f), new Vector2(780f, 326f));

        endWinnerText = CreateStyledText(
            "EndWinner", endCard, "P1 WON!",
            46, new Vector2(0f, 96f), new Vector2(700f, 64f),
            new Color(0.32f, 0.86f, 1f, 1f), TextAnchor.MiddleCenter
        );

        endScoreSummaryText = CreateStyledText(
            "EndScores", endCard, "FINAL SCORE: 0",
            38, new Vector2(0f, 66f), new Vector2(720f, 54f),
            new Color(1f, 0.96f, 0.86f, 1f), TextAnchor.MiddleCenter
        );

        endBestScoreText = CreateStyledText(
            "EndBestScore", endCard, "BEST SCORE: 0",
            22, new Vector2(0f, 8f), new Vector2(540f, 36f),
            new Color(0.96f, 0.80f, 0.34f, 1f), TextAnchor.MiddleCenter
        );

        CreateDivider(endCard, new Vector2(0f, -30f), new Vector2(620f, 14f));

        endButtons.Add(CreateDojoButton(
            "RetryButton", endCard, "RETRY", sprGlyphRestart,
            new Vector2(-165f, -96f), new Vector2(288f, 70f),
            new Color(0.20f, 0.66f, 0.30f, 1f), 30, OnRestartClicked
        ));

        endButtons.Add(CreateDojoButton(
            "EndQuitButton", endCard, "QUIT", sprGlyphHome,
            new Vector2(165f, -96f), new Vector2(288f, 70f),
            new Color(0.84f, 0.22f, 0.18f, 1f), 30, OnMainMenuClicked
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

        // Top-center mode indicator (Timer in Timed mode)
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

        // Top-center 3 calligraphic brush-stroke X's with classic animation effects
        BuildHudCrossesRow();

        // Top-right dojo-framed Pause button
        var btnGo = new GameObject("HudPauseIconButton", typeof(RectTransform), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(hudBar.transform, false);

        RectTransform btnRt = btnGo.GetComponent<RectTransform>();
        btnRt.anchorMin = new Vector2(1f, 1f);
        btnRt.anchorMax = new Vector2(1f, 1f);
        btnRt.pivot = new Vector2(1f, 1f);
        btnRt.anchoredPosition = new Vector2(-22f, -20f);
        btnRt.sizeDelta = new Vector2(54f, 54f);

        Image bg = btnGo.GetComponent<Image>();
        if (sprPanel != null)
        {
            bg.sprite = sprPanel;
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;
        }
        else
        {
            bg.color = new Color(0.14f, 0.09f, 0.06f, 0.85f);
        }

        Button btn = btnGo.GetComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
        cb.pressedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
        btn.colors = cb;
        btn.onClick.AddListener(SliceAudioManager.PlayButtonClick);
        btn.onClick.AddListener(OnPauseClicked);

        hudPauseButton = btn;
        hudButtons.Add(btn);

        CreatePauseBar(btnGo.transform, -7f);
        CreatePauseBar(btnGo.transform, 7f);
    }

    private void BuildHudCrossesRow()
    {
        hudLivesRow = new GameObject("HudClassicCrosses", typeof(RectTransform));
        hudLivesRow.transform.SetParent(hudBar.transform, false);

        RectTransform rowRt = hudLivesRow.GetComponent<RectTransform>();
        rowRt.anchorMin = new Vector2(0.5f, 1f);
        rowRt.anchorMax = new Vector2(0.5f, 1f);
        rowRt.pivot = new Vector2(0.5f, 1f);
        rowRt.anchoredPosition = new Vector2(0f, -14f);
        rowRt.sizeDelta = new Vector2(230f, 58f);

        hudCrosses = new HudCrossIcon[3];
        float[] xOffsets = { -70f, 0f, 70f };
        for (int i = 0; i < 3; i++)
        {
            var xGo = new GameObject($"BrushCross_{i}", typeof(RectTransform), typeof(Image), typeof(Outline), typeof(Shadow));
            xGo.transform.SetParent(hudLivesRow.transform, false);

            RectTransform xRt = xGo.GetComponent<RectTransform>();
            Vector2 basePos = new Vector2(xOffsets[i], 0f);
            xRt.anchoredPosition = basePos;
            xRt.sizeDelta = new Vector2(56f, 56f);

            Image xImg = xGo.GetComponent<Image>();
            xImg.sprite = sprBrushX[i] != null ? sprBrushX[i] : sprGlyphClose;
            xImg.preserveAspect = true;
            xImg.color = UnmissedCrossColor;
            xImg.raycastTarget = false;

            Outline xOutline = xGo.GetComponent<Outline>();
            xOutline.effectColor = UnmissedOutlineColor;
            xOutline.effectDistance = new Vector2(1.4f, -1.4f);

            Shadow xShadow = xGo.GetComponent<Shadow>();
            xShadow.effectColor = new Color(0f, 0f, 0f, 0.55f);
            xShadow.effectDistance = new Vector2(3f, -3f);

            hudCrosses[i] = new HudCrossIcon
            {
                root = xRt,
                image = xImg,
                outline = xOutline,
                basePos = basePos,
                animElapsed = 0f,
                animDuration = 0f,
                wasMissed = false
            };
        }
    }

    private static void CreatePauseBar(Transform parent, float xOffset)
    {
        var bar = new GameObject("Bar", typeof(RectTransform), typeof(Image));
        bar.transform.SetParent(parent, false);
        RectTransform rt = bar.GetComponent<RectTransform>();
        rt.anchoredPosition = new Vector2(xOffset, 0f);
        rt.sizeDelta = new Vector2(6f, 22f);

        Image img = bar.GetComponent<Image>();
        img.color = new Color(1f, 0.94f, 0.80f, 0.96f);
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
        rt.anchoredPosition = new Vector2(0f, -74f);
        connectToastText.gameObject.SetActive(false);
    }

    private Transform CreateResponsiveMenuRoot(Transform parent, string name)
    {
        var root = new GameObject(name, typeof(RectTransform));
        root.transform.SetParent(parent, false);
        RectTransform rt = root.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(1020f, 680f);
        responsiveMenuRoots.Add(rt);
        return root.transform;
    }

    private void CreateTitleRibbon(string name, Transform parent, string titleText, Color textColor,
        Vector2 anchoredPos, Vector2 size, int fontSize)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Image img = go.GetComponent<Image>();
        if (sprTitleRibbon != null)
        {
            img.sprite = sprTitleRibbon;
            img.type = Image.Type.Simple;
            img.color = Color.white;
        }
        else
        {
            img.color = new Color(0.75f, 0.16f, 0.14f, 0.95f);
        }
        img.raycastTarget = false;

        // Title sits slightly above sprite center because the ribbon banner body sits above its bottom fold tails
        CreateStyledText(
            "TitleText", go.transform, titleText,
            fontSize, new Vector2(0f, size.y * 0.09f), new Vector2(size.x * 0.74f, size.y * 0.65f),
            textColor, TextAnchor.MiddleCenter
        );
    }

    private Text CreateSubtitlePlaque(string name, Transform parent, string label, Vector2 anchoredPos, Vector2 size, int fontSize)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Image img = go.GetComponent<Image>();
        if (sprSubtitlePlaque != null)
        {
            img.sprite = sprSubtitlePlaque;
            img.type = Image.Type.Sliced;
            img.color = Color.white;
        }
        else
        {
            img.color = new Color(0.36f, 0.22f, 0.10f, 0.95f);
        }
        img.raycastTarget = false;

        return CreateStyledText(
            "PlaqueText", go.transform, label,
            fontSize, new Vector2(0f, 1f), new Vector2(size.x - 32f, size.y - 8f),
            new Color(0.98f, 0.91f, 0.76f, 1f), TextAnchor.MiddleCenter
        );
    }

    private RectTransform CreateDojoPanel(string name, Transform parent, Vector2 anchoredPos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Image img = go.GetComponent<Image>();
        if (sprPanel != null)
        {
            img.sprite = sprPanel;
            img.type = Image.Type.Sliced;
            img.color = Color.white;
        }
        else
        {
            img.color = new Color(0.14f, 0.10f, 0.08f, 0.92f);
        }
        img.raycastTarget = false;

        return rt;
    }

    private void CreateDivider(Transform parent, Vector2 anchoredPos, Vector2 size)
    {
        var go = new GameObject("Divider", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Image img = go.GetComponent<Image>();
        if (sprDivider != null)
        {
            img.sprite = sprDivider;
            img.color = Color.white;
        }
        else
        {
            img.color = new Color(0.86f, 0.68f, 0.28f, 0.75f);
        }
        img.raycastTarget = false;
    }

    private RawImage CreateQrCard(Transform parent, Vector2 anchoredPos, float size, string caption, int captionFontSize)
    {
        var holder = new GameObject("QrCodeCard", typeof(RectTransform), typeof(Image));
        holder.transform.SetParent(parent, false);
        RectTransform rt = holder.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = new Vector2(size + 12f, size + 12f);

        Image bg = holder.GetComponent<Image>();
        bg.color = new Color(1f, 0.99f, 0.96f, 1f);
        bg.raycastTarget = false;

        var rawGo = new GameObject("QrRawImage", typeof(RectTransform), typeof(RawImage));
        rawGo.transform.SetParent(holder.transform, false);
        RectTransform rawRt = rawGo.GetComponent<RectTransform>();
        rawRt.anchoredPosition = Vector2.zero;
        rawRt.sizeDelta = new Vector2(size, size);

        RawImage raw = rawGo.GetComponent<RawImage>();
        raw.color = Color.white;
        raw.raycastTarget = false;

        CreateStyledText(
            "QrCaption", holder.transform, caption,
            captionFontSize, new Vector2(0f, -(size * 0.5f + 18f)), new Vector2(size + 40f, 22f),
            new Color(0.95f, 0.88f, 0.72f, 0.95f), TextAnchor.MiddleCenter
        );

        return raw;
    }

    private void CreatePhoneStatusRow(Transform parent, Vector2 anchoredPos, out Image dotImg, out Text statusTxt, float width = 560f)
    {
        var row = new GameObject("PhoneStatusRow", typeof(RectTransform));
        row.transform.SetParent(parent, false);
        RectTransform rt = row.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = new Vector2(width, 30f);

        var dotGo = new GameObject("Dot", typeof(RectTransform), typeof(Image));
        dotGo.transform.SetParent(row.transform, false);
        RectTransform dotRt = dotGo.GetComponent<RectTransform>();
        dotRt.anchoredPosition = new Vector2(-(width * 0.5f - 16f), 0f);
        dotRt.sizeDelta = new Vector2(13f, 13f);
        dotImg = dotGo.GetComponent<Image>();
        dotImg.raycastTarget = false;

        statusTxt = CreateStyledText(
            "StatusText", row.transform, "WAITING FOR PHONE...",
            15, new Vector2(12f, 0f), new Vector2(width - 42f, 28f),
            new Color(0.95f, 0.84f, 0.58f, 0.95f), TextAnchor.MiddleCenter
        );
        statusTxt.resizeTextForBestFit = true;
        statusTxt.resizeTextMinSize = 11;
        statusTxt.resizeTextMaxSize = 15;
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

        // Soft radial vignette over the live game background so menus pop cleanly while keeping the game background visible
        if (sprBackdrop != null)
        {
            var vigGo = new GameObject("MenuVignette", typeof(RectTransform), typeof(Image));
            vigGo.transform.SetParent(panel.transform, false);
            RectTransform vRt = vigGo.GetComponent<RectTransform>();
            vRt.anchorMin = Vector2.zero;
            vRt.anchorMax = Vector2.one;
            vRt.offsetMin = Vector2.zero;
            vRt.offsetMax = Vector2.zero;
            Image vImg = vigGo.GetComponent<Image>();
            vImg.sprite = sprBackdrop;
            vImg.color = new Color(1f, 1f, 1f, 0.72f);
            vImg.raycastTarget = false;
        }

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
        shadow.effectDistance = new Vector2(3f, -3f);

        return t;
    }

    private Button CreateDojoButton(string name, Transform parent, string label, Sprite iconSprite,
        Vector2 anchoredPos, Vector2 size, Color tintColor, int fontSize, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);

        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;

        Image img = go.GetComponent<Image>();
        if (sprButton != null)
        {
            img.sprite = sprButton;
            img.type = Image.Type.Sliced;
        }
        img.color = tintColor;

        Button btn = go.GetComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1.14f, 1.14f, 1.14f, 1f);
        cb.pressedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
        btn.colors = cb;
        btn.onClick.AddListener(SliceAudioManager.PlayButtonClick);
        btn.onClick.AddListener(onClick);

        float textShiftX = 0f;
        if (iconSprite != null)
        {
            float iconSize = Mathf.Clamp(size.y * 0.44f, 22f, 34f);
            float iconX = -size.x * 0.5f + 34f + iconSize * 0.3f;

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(Shadow));
            iconGo.transform.SetParent(go.transform, false);
            RectTransform iconRt = iconGo.GetComponent<RectTransform>();
            iconRt.anchoredPosition = new Vector2(iconX, 2f);
            iconRt.sizeDelta = new Vector2(iconSize, iconSize);

            Image iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.preserveAspect = true;
            iconImg.color = new Color(1f, 0.98f, 0.92f, 0.98f);
            iconImg.raycastTarget = false;

            Shadow iconShadow = iconGo.GetComponent<Shadow>();
            iconShadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            iconShadow.effectDistance = new Vector2(2f, -2f);

            textShiftX = iconSize * 0.45f;
        }

        CreateStyledText(
            "Label", go.transform, label, fontSize, new Vector2(textShiftX, 2f),
            new Vector2(size.x - 48f, size.y - 10f),
            new Color(1f, 0.98f, 0.92f, 1f), TextAnchor.MiddleCenter
        );

        return btn;
    }

    private static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        DontDestroyOnLoad(es);
    }

    private void OnOpenSinglePlayerClicked() => SwitchMainMenuView(MainMenuView.SinglePlayer, playSound: false);
    private void OnOpenMultiplayerLobbyClicked() => SwitchMainMenuView(MainMenuView.MultiplayerLobby, playSound: false);
    private void OnBackToHomeClicked() => SwitchMainMenuView(MainMenuView.Home, playSound: false);

    private void OnSinglePlayerClassicClicked() => GameManager.Instance?.StartSinglePlayerGame(GameMode.Classic);
    private void OnSinglePlayerTimedClicked() => GameManager.Instance?.StartSinglePlayerGame(GameMode.Timed);
    private void OnLobbyStartMatchClicked() => GameManager.Instance?.StartMultiplayerGame(lobbySelectedMode);

    private void OnToggleLobbyModeClicked()
    {
        lobbySelectedMode = lobbySelectedMode == GameMode.Classic ? GameMode.Timed : GameMode.Classic;
        RefreshMainMenuDataLabels();
    }

    private void OnToggleMouseSwordClicked()
    {
        if (GameManager.Instance == null) return;
        GameManager.Instance.SetMouseSwordEnabled(!GameManager.Instance.MouseSwordEnabled);
        RefreshMainMenuDataLabels();
    }

    private void OnPauseClicked() => GameManager.Instance?.SetPaused(true);
    private void OnResumeClicked()
    {
        settingsOpen = false;
        GameManager.Instance?.SetPaused(false);
    }
    private void OnRestartClicked()
    {
        settingsOpen = false;
        GameManager.Instance?.RestartGame();
    }

    private void OnMainMenuClicked()
    {
        settingsOpen = false;
        SwitchMainMenuView(MainMenuView.Home, playSound: false);
        GameManager.Instance?.EnterMainMenu();
    }

    private void OnOpenSettingsClicked()
    {
        settingsOpen = true;
        hoveredButtons.Clear();
        hoverTimers.Clear();
        RefreshSettingsLabels();
    }

    private void OnCloseSettingsClicked()
    {
        settingsOpen = false;
        hoveredButtons.Clear();
        hoverTimers.Clear();
    }

    private void OnCycleQualityClicked()
    {
        GameSettings.CycleQualityPreset();
        RefreshSettingsLabels();
    }

    private void OnTogglePostFxClicked()
    {
        GameSettings.TogglePostProcess();
        RefreshSettingsLabels();
    }

    private void OnToggleFpsCapClicked()
    {
        GameSettings.ToggleTargetFps();
        RefreshSettingsLabels();
    }

    private void OnToggleMuteClicked()
    {
        GameSettings.ToggleMute();
        RefreshSettingsLabels();
    }

    private void OnVolumeDownClicked()
    {
        GameSettings.AdjustVolume(-0.1f);
        RefreshSettingsLabels();
    }

    private void OnVolumeUpClicked()
    {
        GameSettings.AdjustVolume(0.1f);
        RefreshSettingsLabels();
    }

    private void RefreshSettingsLabels()
    {
        if (settingsQualityLabel != null)
        {
            string qName = GameSettings.QualityPreset.ToString().ToUpperInvariant();
            settingsQualityLabel.text = $"QUALITY: {qName}";
        }
        if (settingsPostFxLabel != null)
        {
            settingsPostFxLabel.text = GameSettings.PostProcessEnabled ? "PAINTERLY FX: ON" : "PAINTERLY FX: OFF";
        }
        if (settingsFpsLabel != null)
        {
            settingsFpsLabel.text = $"FPS CAP: {GameSettings.TargetFps}";
        }
        if (settingsMuteLabel != null)
        {
            settingsMuteLabel.text = GameSettings.IsMuted ? "SOUND: MUTED" : "SOUND: ON";
        }
        if (settingsVolumeText != null)
        {
            int pct = Mathf.RoundToInt(GameSettings.SfxVolume * 100f);
            settingsVolumeText.text = GameSettings.IsMuted ? $"SFX VOLUME: {pct}% (MUTED)" : $"SFX VOLUME: {pct}%";
        }
    }

    private void OnQuitClicked()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
