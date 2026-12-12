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
    public Font ScoreFont => scoreText != null ? scoreText.font : null;

    private readonly Dictionary<string, int> playerScores = new Dictionary<string, int>();
    private readonly List<string> playerOrder = new List<string>();
    private readonly List<Text> extraScoreTexts = new List<Text>();
    private string bombOffenderPlayerId;

    private void Awake()
    {
        if (Instance != null)
        {
            DestroyImmediate(gameObject);
        }
        else
        {
            Instance = this;
            if (GetComponent<DojoMenuUI>() == null)
            {
                gameObject.AddComponent<DojoMenuUI>();
            }
        }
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
        if (IsInMenu || IsPaused || IsGameOver) return;

        if (CurrentMode == GameMode.Timed)
        {
            TimeRemaining -= Time.deltaTime;
            if (TimeRemaining <= 0f)
            {
                TimeRemaining = 0f;
                EndGame("TIME'S UP!");
            }
        }
    }

    public void EnterMainMenu()
    {
        StopAllCoroutines();
        if (fadeImage != null) fadeImage.color = Color.clear;

        IsInMenu = true;
        IsPaused = false;
        IsGameOver = false;
        bombOffenderPlayerId = null;
        Time.timeScale = 1f;

        ClearScene();

        if (blade != null) blade.enabled = false;
        if (spawner != null) spawner.enabled = false;
        if (PlayerBladeManager.Instance != null) PlayerBladeManager.Instance.SetAllBladesEnabled(false);

        score = 0;
        UpdateScoreDisplay();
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

        if (blade != null) blade.enabled = !paused;
        if (PlayerBladeManager.Instance != null) PlayerBladeManager.Instance.SetAllBladesEnabled(!paused);
    }

    public void TogglePause()
    {
        if (IsInMenu || IsGameOver) return;
        SetPaused(!IsPaused);
    }

    private void NewGame()
    {
        StopAllCoroutines();
        if (fadeImage != null) fadeImage.color = Color.clear;

        Time.timeScale = 1f;
        IsPaused = false;
        IsGameOver = false;
        GameOverReason = "";
        bombOffenderPlayerId = null;

        TimeRemaining = timedModeSeconds;
        LivesRemaining = classicLives;

        ClearScene();

        if (blade != null) blade.enabled = true;
        if (spawner != null) spawner.enabled = true;
        if (PlayerBladeManager.Instance != null) PlayerBladeManager.Instance.SetAllBladesEnabled(true);

        score = 0;
        ResetPlayerScores();
        UpdateScoreDisplay();
    }

    private void ClearScene()
    {
        Fruit[] fruits = FindObjectsByType<Fruit>();
        foreach (Fruit fruit in fruits)
        {
            Destroy(fruit.gameObject);
        }

        Bomb[] bombs = FindObjectsByType<Bomb>();
        foreach (Bomb bomb in bombs)
        {
            Destroy(bomb.gameObject);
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

        float hiscore = PlayerPrefs.GetFloat("hiscore", 0);
        if (score > hiscore)
        {
            PlayerPrefs.SetFloat("hiscore", score);
        }
    }

    public void AwardCombo(int comboCount, Vector3 worldPos, string playerId = "local")
    {
        if (comboCount < 3 || IsGameOver || IsInMenu) return;
        IncreaseScore(comboCount, playerId);
        DojoMenuUI.Instance?.ShowFloatingPopup(
            worldPos + Vector3.up * 0.35f,
            $"{comboCount}x +{comboCount}",
            new Color(1f, 0.85f, 0.22f, 1f),
            30f,
            0.78f,
            54f
        );
    }

    public void NotifyMissedFruit()
    {
        if (IsInMenu || IsGameOver || CurrentMode != GameMode.Classic) return;

        LivesRemaining = Mathf.Max(0, LivesRemaining - 1);
        if (LivesRemaining <= 0)
        {
            EndGame("3 FRUITS MISSED!");
        }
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
        scoreText.text = playerScores[primaryId].ToString();
        if (primaryId != "local" && PlayerBladeManager.Instance != null)
        {
            scoreText.color = PlayerBladeManager.Instance.GetPlayerColor(primaryId);
        }
        else
        {
            scoreText.color = new Color(1f, 0.8784314f, 0f, 1f);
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
            rt.anchoredPosition = baseRt.anchoredPosition + new Vector2(0f, -72f * i);

            string id = playerOrder[i];
            extra.text = playerScores[id].ToString();
            extra.color = id == "local"
                ? Color.white
                : (PlayerBladeManager.Instance != null ? PlayerBladeManager.Instance.GetPlayerColor(id) : Color.cyan);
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

            string baseLabel = id == "local" ? "MOUSE" : $"P{phoneIdx++}";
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
                string rawWinnerLabel = playerOrder[bestIdx] == "local" ? "MOUSE" : results[bestIdx].label;
                winnerBanner = tie ? "IT'S A TIE!" : $"{rawWinnerLabel} WON!";
            }
        }
    }

    public void Explode(string offenderPlayerId = null)
    {
        if (IsGameOver) return;

        string normalizedOffender = string.IsNullOrEmpty(offenderPlayerId) ? "local" : offenderPlayerId;

        if (CurrentMode == GameMode.Timed)
        {
            if (playerOrder.Count >= 2 && playerScores.ContainsKey(normalizedOffender))
            {
                int prev = playerScores[normalizedOffender];
                int next = Mathf.Max(0, prev - timedBombPenalty);
                playerScores[normalizedOffender] = next;
                score = Mathf.Max(0, score - (prev - next));
            }
            else
            {
                for (int i = 0; i < playerOrder.Count; i++)
                {
                    string id = playerOrder[i];
                    playerScores[id] = Mathf.Max(0, playerScores[id] - timedBombPenalty);
                }
                score = Mathf.Max(0, score - timedBombPenalty);
            }
            UpdateScoreDisplay();
            StartCoroutine(BriefFlash());
            return;
        }

        RegisterPlayer(normalizedOffender);
        bombOffenderPlayerId = normalizedOffender;

        if (blade != null) blade.enabled = false;
        if (spawner != null) spawner.enabled = false;
        if (PlayerBladeManager.Instance != null) PlayerBladeManager.Instance.SetAllBladesEnabled(false);

        StartCoroutine(ExplodeSequence());
    }

    private void EndGame(string reason)
    {
        IsGameOver = true;
        IsPaused = false;
        GameOverReason = reason;
        Time.timeScale = 0f;

        if (blade != null) blade.enabled = false;
        if (spawner != null) spawner.enabled = false;
        if (PlayerBladeManager.Instance != null) PlayerBladeManager.Instance.SetAllBladesEnabled(false);

        UpdateScoreDisplay();
    }

    private IEnumerator BriefFlash()
    {
        if (fadeImage == null) yield break;
        fadeImage.color = new Color(1f, 0.35f, 0.15f, 0.45f);
        float elapsed = 0f;
        while (elapsed < 0.35f)
        {
            elapsed += Time.unscaledDeltaTime;
            fadeImage.color = Color.Lerp(new Color(1f, 0.35f, 0.15f, 0.45f), Color.clear, elapsed / 0.35f);
            yield return null;
        }
        fadeImage.color = Color.clear;
    }

    private IEnumerator ExplodeSequence()
    {
        float elapsed = 0f;
        float duration = 0.5f;

        while (elapsed < duration)
        {
            float t = Mathf.Clamp01(elapsed / duration);
            if (fadeImage != null) fadeImage.color = Color.Lerp(Color.clear, Color.white, t);
            Time.timeScale = 1f - t;
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        yield return new WaitForSecondsRealtime(0.6f);

        if (fadeImage != null) fadeImage.color = Color.clear;
        string reason = !string.IsNullOrEmpty(bombOffenderPlayerId) && playerOrder.Count >= 2
            ? $"{GetPlayerDisplayLabel(bombOffenderPlayerId)} HIT A BOMB!"
            : "BOMB HIT!";
        EndGame(reason);
    }
}
