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
        public bool glow;
        public Outline outline;
    }

    private struct HudCrossIcon
    {
        public RectTransform root;
        public Image barA;
        public Image barB;
        public Vector2 basePos;
        public float animElapsed;
        public float animDuration;
        public bool wasMissed;
    }

    private struct BottomDropCross
    {
        public RectTransform root;
        public Image barA;
        public Image barB;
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

        BuildHudEffectsLayer();
        BuildMainMenu();
        BuildPauseMenu();
        BuildEndScreen();
        BuildMinimalHudPauseIcon();
        BuildConnectToast();
        RefreshVisibility();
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
        UpdateHudCrossAnimations();
        UpdateBottomDropCrosses();
        UpdateTimesUpBanner();
        UpdateEndScreenSlide();
        UpdateAirSwordUiCursors();
        UpdateFloatingPopups();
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

        endScreenContent.anchoredPosition = new Vector2(0f, Mathf.Lerp(-520f, 0f, easeOut));
        endScreenContent.localScale = Vector3.one * Mathf.Lerp(0.94f, 1.0f, easeOut);

        if (endScreenBackdrop != null)
        {
            Color bg = endScreenBackdrop.color;
            bg.a = Mathf.Lerp(0f, 0.82f, easeOut);
            endScreenBackdrop.color = bg;
        }

        if (t >= 1f)
        {
            endSlideAnimating = false;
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

        var go = new GameObject("BottomMissCross", typeof(RectTransform));
        go.transform.SetParent(hudEffectsLayer != null ? hudEffectsLayer : targetCanvas.transform, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchoredPosition = new Vector2(localX, localY);
        rt.sizeDelta = new Vector2(52f, 52f);
        rt.localScale = Vector3.one * 1.35f;

        Color crossColor = new Color(1f, 0.24f, 0.20f, 0.85f);
        CreateCrossIconBars(go.transform, 42f, 8f, crossColor, new Color(0.08f, 0.02f, 0.02f, 0.85f), out Image bA, out Image bB);

        bottomDropCrosses.Add(new BottomDropCross
        {
            root = rt,
            barA = bA,
            barB = bB,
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
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPos, null, out Vector2 localPos))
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

        if (mainMenuPanel != null) mainMenuPanel.SetActive(inMenu);
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(!inMenu && !isGameOver && isPaused);
        if (hudBar != null) hudBar.SetActive(!inMenu && !isPaused && !isGameOver);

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
            if (endScreenContent != null)
            {
                endScreenContent.anchoredPosition = new Vector2(0f, -520f);
                endScreenContent.localScale = Vector3.one * 0.94f;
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
        if (GameManager.Instance == null) return;

        bool isTimed = GameManager.Instance.CurrentMode == GameMode.Timed;
        if (hudModeStatusText != null)
        {
            hudModeStatusText.gameObject.SetActive(isTimed);
            if (isTimed)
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

        Color idleCol = new Color(0.48f, 0.42f, 0.36f, 0.65f);
        Color redCol = new Color(1f, 0.16f, 0.14f, 1f);

        for (int i = 0; i < hudCrosses.Length; i++)
        {
            HudCrossIcon c = hudCrosses[i];
            if (c.root == null) continue;

            if (!c.wasMissed)
            {
                c.root.anchoredPosition = c.basePos;
                c.root.localRotation = Quaternion.identity;
                c.root.localScale = Vector3.one * 0.85f;
                if (c.barA != null) c.barA.color = idleCol;
                if (c.barB != null) c.barB.color = idleCol;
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

                Color flash = t < 0.20f ? Color.Lerp(Color.white, redCol, t / 0.20f) : redCol;
                if (c.barA != null) c.barA.color = flash;
                if (c.barB != null) c.barB.color = flash;
            }
            else
            {
                c.root.anchoredPosition = c.basePos;
                c.root.localRotation = Quaternion.identity;
                c.root.localScale = Vector3.one * 1.38f;
                if (c.barA != null) c.barA.color = redCol;
                if (c.barB != null) c.barB.color = redCol;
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
            if (m.barA != null) m.barA.color = col;
            if (m.barB != null) m.barB.color = col;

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
        endScreenBackdrop = endScreenPanel.GetComponent<Image>();

        var contentGo = new GameObject("EndScreenContent", typeof(RectTransform));
        contentGo.transform.SetParent(endScreenPanel.transform, false);
        endScreenContent = contentGo.GetComponent<RectTransform>();
        endScreenContent.anchorMin = Vector2.zero;
        endScreenContent.anchorMax = Vector2.one;
        endScreenContent.offsetMin = Vector2.zero;
        endScreenContent.offsetMax = Vector2.zero;

        CreateStyledText(
            "EndTitle", endScreenContent, "GAME OVER",
            82, new Vector2(0f, 200f), new Vector2(760f, 105f),
            new Color(1f, 0.84f, 0.28f, 1f), TextAnchor.MiddleCenter
        );

        endReasonText = CreateStyledText(
            "EndReason", endScreenContent, "",
            26, new Vector2(0f, 132f), new Vector2(700f, 40f),
            new Color(0.95f, 0.72f, 0.58f, 0.95f), TextAnchor.MiddleCenter
        );

        endWinnerText = CreateStyledText(
            "EndWinner", endScreenContent, "P1 WON!",
            56, new Vector2(0f, 64f), new Vector2(760f, 76f),
            new Color(0.38f, 0.95f, 1f, 1f), TextAnchor.MiddleCenter
        );

        endScoreSummaryText = CreateStyledText(
            "EndScores", endScreenContent, "FINAL SCORE: 0",
            36, new Vector2(0f, -8f), new Vector2(920f, 56f),
            new Color(1f, 0.96f, 0.86f, 1f), TextAnchor.MiddleCenter
        );

        endButtons.Add(CreateTextButton(
            "RetryButton", endScreenContent, "RETRY",
            new Vector2(-145f, -110f), new Vector2(250f, 60f),
            new Color(0.22f, 0.58f, 0.28f, 0.95f), 32, OnRestartClicked
        ));

        endButtons.Add(CreateTextButton(
            "EndQuitButton", endScreenContent, "QUIT",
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

        // Top-center Timer (Timed mode) + Clean Vector Crosses (Classic mode)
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

        BuildHudCrossesRow();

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
        btn.onClick.AddListener(SliceAudioManager.PlayButtonClick);
        btn.onClick.AddListener(OnPauseClicked);

        CreatePauseBar(btnGo.transform, -7f);
        CreatePauseBar(btnGo.transform, 7f);
    }

    private void BuildHudCrossesRow()
    {
        hudLivesRow = new GameObject("HudLivesRow", typeof(RectTransform));
        hudLivesRow.transform.SetParent(hudBar.transform, false);

        RectTransform rowRt = hudLivesRow.GetComponent<RectTransform>();
        rowRt.anchorMin = new Vector2(0.5f, 1f);
        rowRt.anchorMax = new Vector2(0.5f, 1f);
        rowRt.pivot = new Vector2(0.5f, 1f);
        rowRt.anchoredPosition = new Vector2(0f, -38f);
        rowRt.sizeDelta = new Vector2(220f, 56f);

        hudCrosses = new HudCrossIcon[3];
        const float spacing = 54f;
        for (int i = 0; i < 3; i++)
        {
            var crossGo = new GameObject($"LifeCross_{i}", typeof(RectTransform));
            crossGo.transform.SetParent(hudLivesRow.transform, false);
            RectTransform rt = crossGo.GetComponent<RectTransform>();
            Vector2 basePos = new Vector2((i - 1) * spacing, 0f);
            rt.anchoredPosition = basePos;
            rt.sizeDelta = new Vector2(40f, 40f);

            CreateCrossIconBars(
                crossGo.transform, 32f, 6.5f,
                new Color(0.48f, 0.42f, 0.36f, 0.65f),
                new Color(0.06f, 0.03f, 0.02f, 0.92f),
                out Image bA, out Image bB
            );

            hudCrosses[i] = new HudCrossIcon
            {
                root = rt,
                barA = bA,
                barB = bB,
                basePos = basePos,
                animElapsed = 0f,
                animDuration = 0f,
                wasMissed = false
            };
        }
    }

    private static void CreateCrossIconBars(Transform parent, float length, float thickness, Color fillColor,
        Color outlineColor, out Image barA, out Image barB)
    {
        barA = CreateCrossArm(parent, "ArmA", 45f, length, thickness, fillColor, outlineColor);
        barB = CreateCrossArm(parent, "ArmB", -45f, length, thickness, fillColor, outlineColor);
    }

    private static Image CreateCrossArm(Transform parent, string name, float zRot, float length, float thickness,
        Color fillColor, Color outlineColor)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Outline));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(length, thickness);
        rt.localRotation = Quaternion.Euler(0f, 0f, zRot);

        Image img = go.GetComponent<Image>();
        img.color = fillColor;
        img.raycastTarget = false;

        Outline outline = go.GetComponent<Outline>();
        outline.effectColor = outlineColor;
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        return img;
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
        btn.onClick.AddListener(SliceAudioManager.PlayButtonClick);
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
