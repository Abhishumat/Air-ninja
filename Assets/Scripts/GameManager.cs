using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public enum GameMode
{
    Classic,
    Timed
}

[DefaultExecutionOrder(-1)]
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [SerializeField] private Blade blade;
    [SerializeField] private Spawner spawner;
    [SerializeField] private Text scoreText;
    [SerializeField] private Image fadeImage;
    [SerializeField] private bool showMainMenuOnStart = true;

    [Header("Game Modes")]
    [SerializeField] private float timedModeSeconds = 60f;
    [SerializeField] private int classicLives = 3;
    [SerializeField] private int timedBombPenalty = 10;

    public int score { get; private set; } = 0;
    public bool IsPaused { get; private set; }
    public bool IsInMenu { get; private set; }
    public bool IsGameOver { get; private set; }
    public string GameOverReason { get; private set; } = "";
    public GameMode CurrentMode { get; private set; } = GameMode.Classic;
    public GameMode TimedModeValue => GameMode.Timed;
    public float TimeRemaining { get; private set; }
    public int LivesRemaining { get; private set; }
    public bool IsMultiplayerMatch { get; private set; }
    public bool MouseSwordEnabled { get; private set; } = true;
    public bool LastRunWasNewBest { get; private set; }
    public Font ScoreFont => scoreText != null ? scoreText.font : null;

    private const string MouseSwordPrefKey = "airninja_mouse_sword";

    private readonly Dictionary<string, int> playerScores = new Dictionary<string, int>();
    private readonly List<string> playerOrder = new List<string>();
    private readonly List<string> tempPlayerIds = new List<string>();
    private readonly List<Text> extraScoreTexts = new List<Text>();
    private string bombOffenderPlayerId;
    private GameObject activeBlastVfx;
    private Camera cachedShakeCam;
    private Vector3 camOriginalPos;
    private bool hasSavedCamPos;
    private bool isEndingRound;
    private bool countdownStarted;
    private readonly HashSet<Text> activeDamageScoreCards = new HashSet<Text>();

    private void Awake()
    {
        if (Instance != null)
        {
            DestroyImmediate(gameObject);
        }
        else
        {
            Instance = this;
            GameSettings.EnsureInitialized();
            MouseSwordEnabled = PlayerPrefs.GetInt(MouseSwordPrefKey, 1) == 1;
            ApplyMouseBladeSetting(false);
            if (GetComponent<DojoMenuUI>() == null)
            {
                gameObject.AddComponent<DojoMenuUI>();
            }
        }
    }

    public void SetMouseSwordEnabled(bool enabled)
    {
        MouseSwordEnabled = enabled;
        PlayerPrefs.SetInt(MouseSwordPrefKey, enabled ? 1 : 0);
        bool gameplayActive = !IsInMenu && !IsPaused && !IsGameOver && !isEndingRound;
        ApplyMouseBladeSetting(gameplayActive);

        if (!enabled && (IsInMenu || IsMultiplayerMatch))
        {
            RemovePlayer("local");
        }
    }

    private void ApplyMouseBladeSetting(bool gameplayActive)
    {
        if (blade == null) return;
        blade.useMouseInput = MouseSwordEnabled;
        blade.enabled = MouseSwordEnabled && gameplayActive;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Start()
    {
        if (showMainMenuOnStart)
        {
            EnterMainMenu();
        }
        else
        {
            StartGame(GameMode.Classic);
        }
    }

    private void Update()
    {
        if (IsInMenu || IsPaused || IsGameOver || isEndingRound) return;

        if (CurrentMode == GameMode.Timed)
        {
            TimeRemaining -= Time.deltaTime;
            if (!countdownStarted && TimeRemaining <= 9.0f)
            {
                countdownStarted = true;
                SliceAudioManager.StartTimerCountdown(Mathf.Max(0f, TimeRemaining));
            }

            if (TimeRemaining <= 0f)
            {
                TimeRemaining = 0f;
                isEndingRound = true;
                StartCoroutine(TimedOutSequence());
            }
        }
    }

    private IEnumerator TimedOutSequence()
    {
        Time.timeScale = 0f;
        if (blade != null) blade.enabled = false;
        if (spawner != null) spawner.enabled = false;
        if (PlayerBladeManager.Instance != null) PlayerBladeManager.Instance.SetAllBladesEnabled(false);

        DojoMenuUI.Instance?.ShowTimesUpBanner(1.65f);
        yield return new WaitForSecondsRealtime(1.65f);
        EndGame("TIME'S UP!");
    }

    public void EnterMainMenu()
    {
        StopAllCoroutines();
        SliceAudioManager.StopAllAudio();
        Bomb.StopAllFuseAudio();
        CleanupBlastAndCamera();
        ResetScoreCardVisuals();
        DojoMenuUI.Instance?.ClearTransientAnimations();
        if (fadeImage != null) fadeImage.color = Color.clear;

        IsInMenu = true;
        IsPaused = false;
        IsGameOver = false;
        isEndingRound = false;
        countdownStarted = false;
        bombOffenderPlayerId = null;
        Time.timeScale = 1f;

        ClearScene();
        PlayerBladeManager.Instance?.PruneInactivePlayers(6f);

        ApplyMouseBladeSetting(false);
        if (spawner != null) spawner.enabled = false;
        if (PlayerBladeManager.Instance != null) PlayerBladeManager.Instance.SetAllBladesEnabled(false);

        score = 0;
        UpdateScoreDisplay();
    }

    public void StartSinglePlayerGame(GameMode mode)
    {
        IsMultiplayerMatch = false;
        StartGame(mode);
    }

    public void StartMultiplayerGame(GameMode mode)
    {
        IsMultiplayerMatch = true;
        StartGame(mode);
    }

    public void StartGame(GameMode mode)
    {
        CurrentMode = mode;
        IsInMenu = false;
        IsPaused = false;
        IsGameOver = false;
        NewGame();
    }

    public void StartGameFromMenu() => StartGame(CurrentMode);

    public void RestartGame() => StartGame(CurrentMode);

    public void SetPaused(bool paused)
    {
        if (IsInMenu || IsGameOver) return;

        IsPaused = paused;
        Time.timeScale = paused ? 0f : 1f;

        ApplyMouseBladeSetting(!paused);
        if (PlayerBladeManager.Instance != null) PlayerBladeManager.Instance.SetAllBladesEnabled(!paused);
        if (CurrentMode == GameMode.Timed && countdownStarted)
        {
            SliceAudioManager.SetTimerCountdownPaused(paused);
        }
    }

    public void TogglePause()
    {
        if (IsInMenu || IsGameOver) return;
        SetPaused(!IsPaused);
    }

    private void NewGame()
    {
        StopAllCoroutines();
        SliceAudioManager.StopAllAudio();
        Bomb.StopAllFuseAudio();
        CleanupBlastAndCamera();
        ResetScoreCardVisuals();
        DojoMenuUI.Instance?.ClearTransientAnimations();
        if (fadeImage != null) fadeImage.color = Color.clear;

        Time.timeScale = 1f;
        IsPaused = false;
        IsGameOver = false;
        isEndingRound = false;
        countdownStarted = false;
        LastRunWasNewBest = false;
        GameOverReason = "";
        bombOffenderPlayerId = null;

        TimeRemaining = timedModeSeconds;
        LivesRemaining = classicLives;

        ClearScene();
        PlayerBladeManager.Instance?.PruneInactivePlayers(6f);
        SyncRosterBeforeRound();

        ApplyMouseBladeSetting(true);
        if (spawner != null) spawner.enabled = true;
        if (PlayerBladeManager.Instance != null) PlayerBladeManager.Instance.SetAllBladesEnabled(true);

        score = 0;
        ResetPlayerScores();
        UpdateScoreDisplay();
    }

    private void SyncRosterBeforeRound()
    {
        playerOrder.Clear();
        playerScores.Clear();

        if (MouseSwordEnabled)
        {
            RegisterPlayer("local");
        }

        if (PlayerBladeManager.Instance != null)
        {
            PlayerBladeManager.Instance.GetConnectedPlayerIds(tempPlayerIds);
            for (int i = 0; i < tempPlayerIds.Count; i++)
            {
                RegisterPlayer(tempPlayerIds[i]);
            }
        }
    }

    public void RemovePlayer(string playerId)
    {
        if (string.IsNullOrEmpty(playerId)) return;
        if (IsInMenu || IsGameOver)
        {
            playerOrder.Remove(playerId);
            playerScores.Remove(playerId);
            UpdateScoreDisplay();
        }
    }

    private void ClearScene()
    {
        for (int i = Fruit.ActiveFruits.Count - 1; i >= 0; i--)
        {
            Fruit fruit = Fruit.ActiveFruits[i];
            if (fruit != null) Destroy(fruit.gameObject);
        }

        for (int i = Bomb.ActiveBombs.Count - 1; i >= 0; i--)
        {
            Bomb bomb = Bomb.ActiveBombs[i];
            if (bomb != null) Destroy(bomb.gameObject);
        }
    }

    public void RegisterPlayer(string playerId)
    {
        if (string.IsNullOrEmpty(playerId)) return;
        if (!playerScores.ContainsKey(playerId))
        {
            playerScores[playerId] = 0;
            playerOrder.Add(playerId);
            UpdateScoreDisplay();
        }
    }

    private void ResetPlayerScores()
    {
        for (int i = 0; i < playerOrder.Count; i++)
        {
            playerScores[playerOrder[i]] = 0;
        }
    }

    public void IncreaseScore(int points, string playerId = "local")
    {
        if (IsGameOver) return;
        if (string.IsNullOrEmpty(playerId)) playerId = "local";
        RegisterPlayer(playerId);

        score += points;
        playerScores[playerId] += points;
        UpdateScoreDisplay();
    }

    public void AwardCombo(int comboCount, Vector3 worldPos, string playerId = "local")
    {
        if (comboCount < 3 || IsGameOver || IsInMenu) return;
        IncreaseScore(comboCount, playerId);
        SliceAudioManager.PlayComboSpecial(comboCount);

        Color comboColor = GetComboColor(comboCount);
        bool glow = comboCount >= 9;
        float size = Mathf.Clamp(30f + (comboCount - 3) * 2.2f, 30f, 44f);
        string label = glow ? $"{comboCount}x ULTRA +{comboCount}" : $"{comboCount}x +{comboCount}";

        DojoMenuUI.Instance?.ShowFloatingPopup(
            worldPos + Vector3.up * 0.35f,
            label,
            comboColor,
            size,
            glow ? 0.96f : 0.80f,
            glow ? 66f : 56f,
            glow
        );
    }

    private static Color GetComboColor(int comboCount)
    {
        switch (comboCount)
        {
            case 3:  return new Color(1.00f, 0.86f, 0.22f, 1f); // Gold yellow
            case 4:  return new Color(1.00f, 0.56f, 0.14f, 1f); // Vibrant orange
            case 5:  return new Color(1.00f, 0.28f, 0.38f, 1f); // Coral red
            case 6:  return new Color(0.96f, 0.30f, 0.68f, 1f); // Vivid magenta
            case 7:  return new Color(0.68f, 0.34f, 0.98f, 1f); // Royal purple
            case 8:  return new Color(0.24f, 0.62f, 1.00f, 1f); // Electric blue
            case 9:  return new Color(0.45f, 0.96f, 1.00f, 1f); // Radiant cyan glow
            default:
                float hue = ((comboCount - 10) * 0.17f + 0.36f) % 1.0f;
                return Color.HSVToRGB(hue, 0.55f, 1.0f);
        }
    }

    public void NotifyMissedFruit(Vector3? missedWorldPos = null)
    {
        if (IsInMenu || IsGameOver || isEndingRound || CurrentMode != GameMode.Classic) return;

        LivesRemaining = Mathf.Max(0, LivesRemaining - 1);
        int newlyMissedIdx = Mathf.Clamp(classicLives - LivesRemaining - 1, 0, 2);
        Vector3 worldPos = missedWorldPos ?? new Vector3(0f, -11f, 0f);

        SliceAudioManager.PlayError();
        DojoMenuUI.Instance?.NotifyLifeLost(newlyMissedIdx, worldPos);

        if (LivesRemaining <= 0)
        {
            isEndingRound = true;
            if (blade != null) blade.enabled = false;
            if (spawner != null) spawner.enabled = false;
            if (PlayerBladeManager.Instance != null) PlayerBladeManager.Instance.SetAllBladesEnabled(false);
            StartCoroutine(DelayedMissedGameOver());
        }
    }

    private IEnumerator DelayedMissedGameOver()
    {
        Time.timeScale = 0f;
        yield return new WaitForSecondsRealtime(0.48f);
        EndGame("3 FRUITS MISSED!");
    }

    private void UpdateScoreDisplay()
    {
        if (scoreText == null) return;

        if (IsInMenu || IsGameOver)
        {
            scoreText.gameObject.SetActive(false);
            for (int i = 0; i < extraScoreTexts.Count; i++)
            {
                if (extraScoreTexts[i] != null) extraScoreTexts[i].gameObject.SetActive(false);
            }
            return;
        }

        scoreText.gameObject.SetActive(true);

        if (playerOrder.Count == 0)
        {
            scoreText.text = score.ToString();
            for (int i = 0; i < extraScoreTexts.Count; i++)
            {
                if (extraScoreTexts[i] != null) extraScoreTexts[i].gameObject.SetActive(false);
            }
            return;
        }

        // Primary counter stays in its exact original style for player 0
        string primaryId = playerOrder[0];
        if (!activeDamageScoreCards.Contains(scoreText))
        {
            scoreText.text = playerScores[primaryId].ToString();
            if (primaryId != "local" && PlayerBladeManager.Instance != null)
            {
                scoreText.color = PlayerBladeManager.Instance.GetPlayerColor(primaryId);
            }
            else
            {
                scoreText.color = new Color(1f, 0.8784314f, 0f, 1f);
            }
        }

        // Additional players get matching cloned counters stacked directly below
        EnsureExtraScoreCount(playerOrder.Count - 1);
        RectTransform baseRt = scoreText.GetComponent<RectTransform>();

        for (int i = 1; i < playerOrder.Count; i++)
        {
            int extraIdx = i - 1;
            Text extra = extraScoreTexts[extraIdx];
            extra.gameObject.SetActive(true);

            RectTransform rt = extra.GetComponent<RectTransform>();
            string id = playerOrder[i];
            if (!activeDamageScoreCards.Contains(extra))
            {
                rt.anchoredPosition = baseRt.anchoredPosition + new Vector2(0f, -72f * i);
                extra.text = playerScores[id].ToString();
                extra.color = id == "local"
                    ? Color.white
                    : (PlayerBladeManager.Instance != null ? PlayerBladeManager.Instance.GetPlayerColor(id) : Color.cyan);
            }
        }

        for (int i = playerOrder.Count - 1; i < extraScoreTexts.Count; i++)
        {
            if (extraScoreTexts[i] != null) extraScoreTexts[i].gameObject.SetActive(false);
        }
    }

    private void EnsureExtraScoreCount(int needed)
    {
        while (extraScoreTexts.Count < needed)
        {
            GameObject clone = Instantiate(scoreText.gameObject, scoreText.transform.parent, false);
            clone.name = $"ScoreText_Player_{extraScoreTexts.Count + 2}";
            Text t = clone.GetComponent<Text>();
            t.raycastTarget = false;
            extraScoreTexts.Add(t);
        }
    }

    public struct PlayerResult
    {
        public string label;
        public int score;
        public Color color;
    }

    private string GetPlayerDisplayLabel(string playerId)
    {
        if (string.IsNullOrEmpty(playerId) || playerId == "local") return "MOUSE";
        if (PlayerBladeManager.Instance != null)
        {
            string customName = PlayerBladeManager.Instance.GetPlayerDisplayName(playerId);
            if (!string.IsNullOrEmpty(customName)) return customName;
        }
        int phoneIdx = 1;
        for (int i = 0; i < playerOrder.Count; i++)
        {
            if (playerOrder[i] == "local") continue;
            if (playerOrder[i] == playerId) return $"P{phoneIdx}";
            phoneIdx++;
        }
        return "PLAYER";
    }

    public void GetFinalResults(List<PlayerResult> results, out string winnerBanner)
    {
        results.Clear();
        winnerBanner = string.Empty;

        int offenderIndex = -1;
        int phoneIdx = 1;
        for (int i = 0; i < playerOrder.Count; i++)
        {
            string id = playerOrder[i];
            bool isOffender = !string.IsNullOrEmpty(bombOffenderPlayerId) && id == bombOffenderPlayerId;
            if (isOffender) offenderIndex = i;

            string baseLabel;
            if (id == "local")
            {
                baseLabel = "MOUSE";
            }
            else
            {
                string customName = PlayerBladeManager.Instance != null
                    ? PlayerBladeManager.Instance.GetPlayerDisplayName(id)
                    : string.Empty;
                baseLabel = !string.IsNullOrEmpty(customName) ? customName : $"P{phoneIdx}";
                phoneIdx++;
            }

            string label = isOffender ? $"{baseLabel} (BOMB)" : baseLabel;
            Color c = id == "local"
                ? new Color(1f, 0.88f, 0.2f, 1f)
                : (PlayerBladeManager.Instance != null ? PlayerBladeManager.Instance.GetPlayerColor(id) : Color.cyan);
            results.Add(new PlayerResult { label = label, score = playerScores[id], color = c });
        }

        if (results.Count >= 2)
        {
            // In multiplayer bomb game-over, the bomb hitter loses automatically even if they had the top score
            int bestScore = int.MinValue;
            int bestIdx = -1;
            bool tie = false;

            for (int i = 0; i < results.Count; i++)
            {
                if (i == offenderIndex) continue;

                if (results[i].score > bestScore)
                {
                    bestScore = results[i].score;
                    bestIdx = i;
                    tie = false;
                }
                else if (results[i].score == bestScore)
                {
                    tie = true;
                }
            }

            if (bestIdx >= 0)
            {
                string winnerLabel = results[bestIdx].label;
                winnerBanner = tie ? "IT'S A TIE!" : $"{winnerLabel} WON!";
            }
        }
    }

    public void Explode(string offenderPlayerId = null, Vector3? bombWorldPos = null, GameObject bombObject = null)
    {
        if (IsGameOver) return;

        string normalizedOffender = string.IsNullOrEmpty(offenderPlayerId) ? "local" : offenderPlayerId;
        Vector3 blastPos = bombWorldPos ?? Vector3.zero;

        if (CurrentMode == GameMode.Timed)
        {
            Text damagedCard = GetScoreCardForPlayer(normalizedOffender, out int cardIndex);
            int prevScore;
            int nextScore;

            if (playerOrder.Count >= 2 && playerScores.ContainsKey(normalizedOffender))
            {
                prevScore = playerScores[normalizedOffender];
                nextScore = Mathf.Max(0, prevScore - timedBombPenalty);
                playerScores[normalizedOffender] = nextScore;
                score = Mathf.Max(0, score - (prevScore - nextScore));
            }
            else if (playerOrder.Count == 1)
            {
                string soleId = playerOrder[0];
                prevScore = playerScores[soleId];
                nextScore = Mathf.Max(0, prevScore - timedBombPenalty);
                playerScores[soleId] = nextScore;
                score = nextScore;
            }
            else
            {
                prevScore = score;
                nextScore = Mathf.Max(0, prevScore - timedBombPenalty);
                score = nextScore;
            }

            UpdateScoreDisplay();
            SliceAudioManager.PlayBombExplode();
            StartCoroutine(BriefKineticBlast(blastPos));
            if (damagedCard != null)
            {
                Color normalColor = GetScoreCardNormalColor(normalizedOffender, cardIndex);
                StartCoroutine(AnimateScoreCardDamage(damagedCard, cardIndex, prevScore, nextScore, normalColor));
            }
            return;
        }

        SliceAudioManager.StopTimerCountdown();
        RegisterPlayer(normalizedOffender);
        bombOffenderPlayerId = normalizedOffender;

        // Immediately freeze time so all motion stops dead on the exact bomb hit frame
        Time.timeScale = 0f;

        if (blade != null) blade.enabled = false;
        if (spawner != null) spawner.enabled = false;
        if (PlayerBladeManager.Instance != null) PlayerBladeManager.Instance.SetAllBladesEnabled(false);

        StartCoroutine(ExplodeSequence(blastPos, bombObject));
    }

    private void CleanupBlastAndCamera()
    {
        if (activeBlastVfx != null)
        {
            Destroy(activeBlastVfx);
            activeBlastVfx = null;
        }
        if (cachedShakeCam != null && hasSavedCamPos)
        {
            cachedShakeCam.transform.position = camOriginalPos;
        }
        hasSavedCamPos = false;
    }

    private Text GetScoreCardForPlayer(string playerId, out int cardIndex)
    {
        cardIndex = 0;
        if (scoreText == null) return null;
        if (playerOrder.Count == 0) return scoreText;

        int idx = playerOrder.IndexOf(playerId);
        if (idx <= 0)
        {
            cardIndex = 0;
            return scoreText;
        }

        int extraIdx = idx - 1;
        if (extraIdx < extraScoreTexts.Count && extraScoreTexts[extraIdx] != null)
        {
            cardIndex = idx;
            return extraScoreTexts[extraIdx];
        }
        return scoreText;
    }

    private Color GetScoreCardNormalColor(string playerId, int cardIndex)
    {
        if (cardIndex == 0)
        {
            string id = playerOrder.Count > 0 ? playerOrder[0] : playerId;
            return (id != "local" && PlayerBladeManager.Instance != null)
                ? PlayerBladeManager.Instance.GetPlayerColor(id)
                : new Color(1f, 0.8784314f, 0f, 1f);
        }

        return playerId == "local"
            ? Color.white
            : (PlayerBladeManager.Instance != null ? PlayerBladeManager.Instance.GetPlayerColor(playerId) : Color.cyan);
    }

    private void ResetScoreCardVisuals()
    {
        activeDamageScoreCards.Clear();
        if (scoreText != null)
        {
            RectTransform rt = scoreText.GetComponent<RectTransform>();
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;
        }
        for (int i = 0; i < extraScoreTexts.Count; i++)
        {
            if (extraScoreTexts[i] == null) continue;
            RectTransform rt = extraScoreTexts[i].GetComponent<RectTransform>();
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;
        }
        UpdateScoreDisplay();
    }

    private IEnumerator AnimateScoreCardDamage(Text cardText, int cardIndex, int prevScore, int nextScore, Color normalColor)
    {
        if (cardText == null) yield break;

        activeDamageScoreCards.Add(cardText);
        RectTransform rt = cardText.GetComponent<RectTransform>();
        RectTransform baseRt = scoreText != null ? scoreText.GetComponent<RectTransform>() : rt;
        Vector2 baseAnchored = cardIndex == 0
            ? baseRt.anchoredPosition
            : baseRt.anchoredPosition + new Vector2(0f, -72f * cardIndex);

        Color damageRed = new Color(1f, 0.16f, 0.16f, 1f);
        const float duration = 0.56f;
        float elapsed = 0f;

        while (elapsed < duration && cardText != null)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float damp = 1f - t;

            // Count down smoothly toward penalized score / 0 while shaking & flashing red
            float countT = Mathf.Clamp01(t / 0.50f);
            int shownVal = Mathf.RoundToInt(Mathf.Lerp(prevScore, nextScore, countT));
            cardText.text = shownVal.ToString();

            float scale = t < 0.22f
                ? Mathf.Lerp(1.0f, 1.44f, t / 0.22f)
                : Mathf.Lerp(1.44f, 1.0f, (t - 0.22f) / 0.78f);
            rt.localScale = Vector3.one * scale;

            float shakeX = Mathf.Sin(elapsed * 58f) * (12f * damp * damp);
            float shakeY = Mathf.Cos(elapsed * 44f) * (4f * damp * damp);
            float tiltZ = Mathf.Sin(elapsed * 52f) * (9f * damp);
            rt.anchoredPosition = baseAnchored + new Vector2(shakeX, shakeY);
            rt.localRotation = Quaternion.Euler(0f, 0f, tiltZ);

            // Flash bright red on impact, then ease cleanly back to normal player color
            cardText.color = t < 0.45f
                ? damageRed
                : Color.Lerp(damageRed, normalColor, (t - 0.45f) / 0.55f);

            yield return null;
        }

        if (cardText != null)
        {
            rt.anchoredPosition = baseAnchored;
            rt.localScale = Vector3.one;
            rt.localRotation = Quaternion.identity;
            cardText.color = normalColor;
            activeDamageScoreCards.Remove(cardText);
        }
        UpdateScoreDisplay();
    }

    private void EndGame(string reason)
    {
        CleanupBlastAndCamera();
        SliceAudioManager.StopAllAudio();
        Bomb.StopAllFuseAudio();
        if (!IsMultiplayerMatch)
        {
            LastRunWasNewBest = HighScoreDatabase.RecordSinglePlayerRun(CurrentMode, score);
        }
        else
        {
            LastRunWasNewBest = false;
        }
        IsGameOver = true;
        IsPaused = false;
        GameOverReason = reason;
        Time.timeScale = 0f;

        ApplyMouseBladeSetting(false);
        if (spawner != null) spawner.enabled = false;
        if (PlayerBladeManager.Instance != null)
        {
            PlayerBladeManager.Instance.SetAllBladesEnabled(false);
            // Disconnect inactive residual phones after round ends while preserving round scores for the End Screen
            PlayerBladeManager.Instance.PruneInactivePlayers(8f);
        }

        UpdateScoreDisplay();
    }

    private IEnumerator BriefKineticBlast(Vector3 blastPos)
    {
        CaptureCameraBasePos();
        GameObject vfx = CreateBombBlastVfx(blastPos, 0.55f, out BlastRayData[] rays, out Transform coreT, out Material coreMat, out Light pointLight);

        float elapsed = 0f;
        float duration = 0.34f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            UpdateBlastDetonation(t, 0.55f, rays, coreT, coreMat, pointLight);
            ApplyCameraShake((1f - t) * 0.45f, elapsed * 42f);
            if (fadeImage != null)
            {
                fadeImage.color = Color.Lerp(new Color(1f, 0.90f, 0.72f, 0.42f), Color.clear, t);
            }
            yield return null;
        }

        if (fadeImage != null) fadeImage.color = Color.clear;
        if (vfx != null) Destroy(vfx);
        activeBlastVfx = null;
        RestoreCameraBasePos();
    }

    private IEnumerator ExplodeSequence(Vector3 blastPos, GameObject bombObject)
    {
        CaptureCameraBasePos();
        GameObject vfx = CreateBombBlastVfx(blastPos, 1.0f, out BlastRayData[] rays, out Transform coreT, out Material coreMat, out Light pointLight);

        Vector3 bombOrigScale = bombObject != null ? bombObject.transform.localScale : Vector3.one;
        Vector3 bombOrigPos = bombObject != null ? bombObject.transform.position : blastPos;

        // Phase 1: Classic Fruit-Ninja freeze + dramatic build-up wait (~0.82s) with staggered piercing needle rays
        const float chargeDuration = 0.82f;
        float elapsed = 0f;
        int lastBurstIdx = -1;

        while (elapsed < chargeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float ct = Mathf.Clamp01(elapsed / chargeDuration);

            // Bomb swells and trembles on the spot as pressure builds
            if (bombObject != null)
            {
                float swell = Mathf.Lerp(1.0f, 1.32f, ct * ct);
                bombObject.transform.localScale = bombOrigScale * swell;
                float vib = Mathf.Lerp(0.03f, 0.14f, ct);
                bombObject.transform.position = bombOrigPos + new Vector3(
                    (Mathf.PerlinNoise(elapsed * 55f, 1.2f) - 0.5f) * vib,
                    (Mathf.PerlinNoise(4.7f, elapsed * 55f) - 0.5f) * vib,
                    0f
                );
            }

            // Initial blade-hit jolt + subtle staggered micro-jolts as each piercing ray stabs out
            float hitShake = ct < 0.14f ? Mathf.Lerp(0.22f, 0f, ct / 0.14f) : 0f;
            float buildShake = ct * ct * 0.16f;
            int unlockedRays = Mathf.FloorToInt(ct * 9f);
            if (unlockedRays > lastBurstIdx)
            {
                lastBurstIdx = unlockedRays;
                hitShake = Mathf.Max(hitShake, 0.14f);
            }
            ApplyCameraShake(hitShake + buildShake, elapsed * 52f);

            UpdateBlastChargeUp(ct, rays, coreT, coreMat, pointLight);
            yield return null;
        }

        // Phase 2: DETONATION! Loud bomb blast sound, heavy trauma shake, and sharp radial light explosion
        SliceAudioManager.PlayBombExplode();

        const float blastDuration = 0.62f;
        elapsed = 0f;
        while (elapsed < blastDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / blastDuration);

            float shakeStrength = Mathf.Pow(1f - t, 1.45f) * 0.95f;
            ApplyCameraShake(shakeStrength, (chargeDuration + elapsed) * 58f);
            UpdateBlastDetonation(t, 1.0f, rays, coreT, coreMat, pointLight);

            if (fadeImage != null)
            {
                float whiteWash = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.28f) / 0.72f));
                fadeImage.color = new Color(1f, 1f, 1f, whiteWash);
            }
            yield return null;
        }

        yield return new WaitForSecondsRealtime(0.22f);

        if (fadeImage != null) fadeImage.color = Color.clear;
        RestoreCameraBasePos();
        if (vfx != null) Destroy(vfx);
        activeBlastVfx = null;

        string reason = !string.IsNullOrEmpty(bombOffenderPlayerId) && playerOrder.Count >= 2
            ? $"{GetPlayerDisplayLabel(bombOffenderPlayerId)} HIT A BOMB!"
            : "BOMB HIT!";
        EndGame(reason);
    }

    private struct BlastRayData
    {
        public Transform transform;
        public Material material;
        public float baseAngleDeg;
        public float targetLength;
        public float baseWidth;
        public float unlockNormalizedTime;
        public bool isChargeRay;
    }

    private void CaptureCameraBasePos()
    {
        if (cachedShakeCam == null) cachedShakeCam = Camera.main;
        if (cachedShakeCam != null && !hasSavedCamPos)
        {
            camOriginalPos = cachedShakeCam.transform.position;
            hasSavedCamPos = true;
        }
    }

    private void RestoreCameraBasePos()
    {
        if (cachedShakeCam != null && hasSavedCamPos)
        {
            cachedShakeCam.transform.position = camOriginalPos;
        }
        hasSavedCamPos = false;
    }

    private void ApplyCameraShake(float amplitude, float phase)
    {
        if (cachedShakeCam == null || !hasSavedCamPos) return;
        float ox = (Mathf.PerlinNoise(phase, 1.7f) - 0.5f) * 2f * amplitude;
        float oy = (Mathf.PerlinNoise(3.9f, phase) - 0.5f) * 2f * amplitude;
        float oz = (Mathf.PerlinNoise(phase * 0.7f, 8.3f) - 0.5f) * amplitude * 0.55f;
        cachedShakeCam.transform.position = camOriginalPos + new Vector3(ox, oy, oz);
    }

    private GameObject CreateBombBlastVfx(Vector3 bombPos, float intensityScale,
        out BlastRayData[] rays, out Transform coreT, out Material coreMat, out Light pointLight)
    {
        if (activeBlastVfx != null) Destroy(activeBlastVfx);

        var root = new GameObject("BombBlastVFX");
        root.transform.position = new Vector3(bombPos.x, bombPos.y, bombPos.z - 0.85f);
        activeBlastVfx = root;

        Shader additiveShader = Shader.Find("FruitNinja/BladeTrail") ?? Shader.Find("Sprites/Default");
        Mesh rayMesh = CreateTaperedRayMesh();
        Mesh discMesh = CreateRadialGlowDiscMesh();

        // Point light radiating cleanly from the bomb position
        var lightGo = new GameObject("BlastWhiteLight");
        lightGo.transform.SetParent(root.transform, false);
        pointLight = lightGo.AddComponent<Light>();
        pointLight.type = LightType.Point;
        pointLight.color = Color.white;
        pointLight.range = 34f;
        pointLight.intensity = 2f * intensityScale;

        // Soft feathered radial glow disc (zero boxy edges)
        var coreGo = new GameObject("BlastWhiteCore");
        coreGo.transform.SetParent(root.transform, false);
        coreT = coreGo.transform;
        coreT.localScale = Vector3.one * (0.4f * intensityScale);
        coreGo.AddComponent<MeshFilter>().sharedMesh = discMesh;
        MeshRenderer coreMr = coreGo.AddComponent<MeshRenderer>();
        coreMat = additiveShader != null ? new Material(additiveShader) : null;
        if (coreMat != null)
        {
            if (coreMat.HasProperty("_Intensity")) coreMat.SetFloat("_Intensity", 2.4f);
            coreMat.color = new Color(1f, 1f, 1f, 0f);
        }
        coreMr.sharedMaterial = coreMat;
        coreMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        coreMr.receiveShadows = false;

        // 20 razor-sharp tapered light rays (first 8 pierce sequentially during wait delay; all 20 burst at detonation)
        const int rayCount = 20;
        rays = new BlastRayData[rayCount];
        var streakMats = new Material[rayCount];

        for (int i = 0; i < rayCount; i++)
        {
            bool chargeRay = i < 8;
            float angle = chargeRay
                ? (i * (360f / 8f)) + Random.Range(-16f, 16f)
                : ((i - 8) * (360f / 12f)) + Random.Range(-10f, 10f);

            var rGo = new GameObject($"BlastRay_{i}");
            rGo.transform.SetParent(root.transform, false);
            rGo.transform.localPosition = new Vector3(0f, 0f, -0.02f * (i % 5));
            rGo.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
            rGo.transform.localScale = Vector3.zero;

            rGo.AddComponent<MeshFilter>().sharedMesh = rayMesh;
            MeshRenderer mr = rGo.AddComponent<MeshRenderer>();
            Material rm = additiveShader != null ? new Material(additiveShader) : null;
            if (rm != null)
            {
                if (rm.HasProperty("_Intensity")) rm.SetFloat("_Intensity", chargeRay ? 2.6f : 3.2f);
                rm.color = new Color(1f, 1f, 1f, 0f);
            }
            mr.sharedMaterial = rm;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            rays[i] = new BlastRayData
            {
                transform = rGo.transform,
                material = rm,
                baseAngleDeg = angle,
                targetLength = chargeRay
                    ? Random.Range(9f, 17f) * intensityScale
                    : Random.Range(22f, 44f) * intensityScale,
                baseWidth = chargeRay
                    ? Random.Range(0.45f, 0.95f) * intensityScale
                    : Random.Range(0.95f, 2.20f) * intensityScale,
                unlockNormalizedTime = chargeRay ? (i / 8.5f) : 0f,
                isChargeRay = chargeRay
            };
            streakMats[i] = rm;
        }

        var cleanup = root.AddComponent<BlastVfxCleanup>();
        cleanup.Initialize(coreMat, streakMats, rayMesh, discMesh);

        return root;
    }

    /// <summary>
    /// Feathered diamond-needle ray mesh along +X [0..1]: razor point at tip (alpha 0) &amp; glowing spine (alpha 1).
    /// </summary>
    private static Mesh CreateTaperedRayMesh()
    {
        Mesh m = new Mesh { name = "TaperedBlastRay" };
        m.vertices = new[]
        {
            new Vector3(0.00f,  0.00f, 0f), // 0: origin inside bomb
            new Vector3(0.14f,  0.00f, 0f), // 1: bright inner core
            new Vector3(0.55f,  0.00f, 0f), // 2: mid spine
            new Vector3(1.00f,  0.00f, 0f), // 3: sharp needle tip
            new Vector3(0.12f,  0.48f, 0f), // 4: upper shoulder edge
            new Vector3(0.48f,  0.22f, 0f), // 5: upper taper edge
            new Vector3(0.12f, -0.48f, 0f), // 6: lower shoulder edge
            new Vector3(0.48f, -0.22f, 0f)  // 7: lower taper edge
        };
        m.colors = new[]
        {
            new Color(1f, 1f, 1f, 0.95f),
            new Color(1f, 1f, 1f, 1.00f),
            new Color(1f, 1f, 1f, 0.85f),
            new Color(1f, 1f, 1f, 0.00f),
            new Color(1f, 1f, 1f, 0.00f),
            new Color(1f, 1f, 1f, 0.00f),
            new Color(1f, 1f, 1f, 0.00f),
            new Color(1f, 1f, 1f, 0.00f)
        };
        m.uv = new Vector2[8];
        m.triangles = new[]
        {
            // Upper wing (origin -> spine -> feathered edges -> sharp tip)
            0, 4, 1,
            1, 4, 5,
            1, 5, 2,
            2, 5, 3,
            // Lower wing
            0, 1, 6,
            1, 7, 6,
            1, 2, 7,
            2, 3, 7
        };
        m.RecalculateBounds();
        return m;
    }

    /// <summary>
    /// Smooth 32-segment radial light glow disc fading cleanly to alpha 0 at perimeter (zero square corners).
    /// </summary>
    private static Mesh CreateRadialGlowDiscMesh()
    {
        const int segs = 32;
        Mesh m = new Mesh { name = "SoftRadialGlowDisc" };
        int vertCount = 1 + segs * 2;
        var verts = new Vector3[vertCount];
        var cols = new Color[vertCount];
        var uvs = new Vector2[vertCount];
        var tris = new List<int>(segs * 9);

        verts[0] = Vector3.zero;
        cols[0] = new Color(1f, 1f, 1f, 1f);
        uvs[0] = new Vector2(0.5f, 0.5f);

        for (int i = 0; i < segs; i++)
        {
            float rad = (i / (float)segs) * Mathf.PI * 2f;
            float cx = Mathf.Cos(rad);
            float cy = Mathf.Sin(rad);

            int midIdx = 1 + i;
            int outIdx = 1 + segs + i;

            verts[midIdx] = new Vector3(cx * 0.42f, cy * 0.42f, 0f);
            cols[midIdx] = new Color(1f, 1f, 1f, 0.52f);
            uvs[midIdx] = new Vector2(0.5f, 0.5f);

            verts[outIdx] = new Vector3(cx, cy, 0f);
            cols[outIdx] = new Color(1f, 1f, 1f, 0.00f);
            uvs[outIdx] = new Vector2(0.5f, 0.5f);
        }

        for (int i = 0; i < segs; i++)
        {
            int next = (i + 1) % segs;
            int m0 = 1 + i;
            int m1 = 1 + next;
            int o0 = 1 + segs + i;
            int o1 = 1 + segs + next;

            tris.Add(0); tris.Add(m1); tris.Add(m0);
            tris.Add(m0); tris.Add(m1); tris.Add(o1);
            tris.Add(m0); tris.Add(o1); tris.Add(o0);
        }

        m.vertices = verts;
        m.colors = cols;
        m.uv = uvs;
        m.triangles = tris.ToArray();
        m.RecalculateBounds();
        return m;
    }

    private sealed class BlastVfxCleanup : MonoBehaviour
    {
        private Material coreMaterial;
        private Material[] streakMaterials;
        private Mesh generatedRayMesh;
        private Mesh generatedDiscMesh;

        public void Initialize(Material coreMat, Material[] streaks, Mesh rayMesh, Mesh discMesh)
        {
            coreMaterial = coreMat;
            streakMaterials = streaks;
            generatedRayMesh = rayMesh;
            generatedDiscMesh = discMesh;
        }

        private void OnDestroy()
        {
            if (coreMaterial != null) Destroy(coreMaterial);
            if (streakMaterials != null)
            {
                for (int i = 0; i < streakMaterials.Length; i++)
                {
                    if (streakMaterials[i] != null) Destroy(streakMaterials[i]);
                }
            }
            if (generatedRayMesh != null) Destroy(generatedRayMesh);
            if (generatedDiscMesh != null) Destroy(generatedDiscMesh);
        }
    }

    private static void UpdateBlastChargeUp(float ct, BlastRayData[] rays, Transform coreT, Material coreMat, Light pointLight)
    {
        if (coreT != null)
        {
            float coreScale = Mathf.Lerp(0.45f, 3.6f, ct * ct);
            coreT.localScale = new Vector3(coreScale, coreScale, 1f);
        }
        if (coreMat != null)
        {
            coreMat.color = new Color(1f, 0.96f, 0.88f, Mathf.Lerp(0.15f, 0.82f, ct));
        }
        if (pointLight != null)
        {
            pointLight.intensity = Mathf.Lerp(2f, 14f, ct * ct);
        }

        if (rays == null) return;
        for (int i = 0; i < rays.Length; i++)
        {
            if (!rays[i].isChargeRay || rays[i].transform == null) continue;
            float localT = Mathf.Clamp01((ct - rays[i].unlockNormalizedTime) / 0.14f);
            float ease = 1f - Mathf.Pow(1f - localT, 3f);

            float len = rays[i].targetLength * ease;
            float wid = rays[i].baseWidth * Mathf.Lerp(0.4f, 1.0f, ease);
            rays[i].transform.localScale = new Vector3(len, wid, 1f);

            if (rays[i].material != null)
            {
                rays[i].material.color = new Color(1f, 0.97f, 0.90f, localT * 0.95f);
            }
        }
    }

    private static void UpdateBlastDetonation(float t, float intensityScale, BlastRayData[] rays,
        Transform coreT, Material coreMat, Light pointLight)
    {
        float easeOut = 1f - Mathf.Pow(1f - t, 3f);

        if (coreT != null)
        {
            float coreScale = Mathf.Lerp(3.2f, 32f * intensityScale, easeOut);
            coreT.localScale = new Vector3(coreScale, coreScale, 1f);
        }
        if (coreMat != null)
        {
            coreMat.color = new Color(1f, 1f, 1f, Mathf.Lerp(1.0f, 0.90f, t));
        }
        if (pointLight != null)
        {
            pointLight.intensity = Mathf.Lerp(28f, 6f, t) * intensityScale;
        }

        if (rays == null) return;
        for (int i = 0; i < rays.Length; i++)
        {
            if (rays[i].transform == null) continue;
            float startLen = rays[i].isChargeRay ? rays[i].targetLength : 2.0f;
            float endLen = rays[i].targetLength * 1.45f;
            float len = Mathf.Lerp(startLen, endLen, easeOut);
            float wid = rays[i].baseWidth * Mathf.Lerp(1.35f, 0.72f, t);

            rays[i].transform.localScale = new Vector3(len, wid, 1f);
            // Subtle swirl rotation during blast expansion
            rays[i].transform.localRotation = Quaternion.Euler(0f, 0f, rays[i].baseAngleDeg + t * (i % 2 == 0 ? 7f : -7f));

            if (rays[i].material != null)
            {
                Color c = i % 4 == 0 ? new Color(1f, 0.97f, 0.85f, 1f) : Color.white;
                c.a = Mathf.Lerp(1f, 0.75f, t);
                rays[i].material.color = c;
            }
        }
    }
}
