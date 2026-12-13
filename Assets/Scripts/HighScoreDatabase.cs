using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Single-player persistent high-score JSON database stored in Application.persistentDataPath
/// (mirrored with PlayerPrefs fallback). Multiplayer matches do not record into this database.
/// </summary>
public static class HighScoreDatabase
{
    [Serializable]
    public struct ScoreEntry
    {
        public string mode;
        public int score;
        public string dateUtc;
    }

    [Serializable]
    private class DatabaseData
    {
        public int classicBest;
        public int timedBest;
        public List<ScoreEntry> topRuns = new List<ScoreEntry>();
    }

    private const string FileName = "airninja_highscores.json";
    private const string ClassicPrefKey = "airninja_sp_best_classic";
    private const string TimedPrefKey = "airninja_sp_best_timed";
    private static DatabaseData cachedData;

    private static string DatabasePath => Path.Combine(Application.persistentDataPath, FileName);

    private static DatabaseData EnsureLoaded()
    {
        if (cachedData != null) return cachedData;

        cachedData = new DatabaseData
        {
            classicBest = PlayerPrefs.GetInt(ClassicPrefKey, 0),
            timedBest = PlayerPrefs.GetInt(TimedPrefKey, 0)
        };

        try
        {
            if (File.Exists(DatabasePath))
            {
                string json = File.ReadAllText(DatabasePath);
                if (!string.IsNullOrEmpty(json))
                {
                    DatabaseData parsed = JsonUtility.FromJson<DatabaseData>(json);
                    if (parsed != null)
                    {
                        cachedData.classicBest = Mathf.Max(cachedData.classicBest, parsed.classicBest);
                        cachedData.timedBest = Mathf.Max(cachedData.timedBest, parsed.timedBest);
                        if (parsed.topRuns != null)
                        {
                            cachedData.topRuns = parsed.topRuns;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[HighScoreDatabase] Failed reading {DatabasePath}: {ex.Message}");
        }

        return cachedData;
    }

    public static int GetBestScore(GameMode mode)
    {
        DatabaseData data = EnsureLoaded();
        return mode == GameMode.Timed ? data.timedBest : data.classicBest;
    }

    public static int GetOverallBestScore()
    {
        DatabaseData data = EnsureLoaded();
        return Mathf.Max(data.classicBest, data.timedBest);
    }

    public static IReadOnlyList<ScoreEntry> GetTopRuns()
    {
        return EnsureLoaded().topRuns;
    }

    /// <summary>
    /// Records a finished single-player run into the JSON database. Returns true if it set a new mode record.
    /// </summary>
    public static bool RecordSinglePlayerRun(GameMode mode, int score)
    {
        DatabaseData data = EnsureLoaded();
        int clamped = Mathf.Max(0, score);
        bool isNewBest = false;

        if (mode == GameMode.Timed)
        {
            if (clamped > data.timedBest)
            {
                data.timedBest = clamped;
                isNewBest = true;
                PlayerPrefs.SetInt(TimedPrefKey, clamped);
            }
        }
        else
        {
            if (clamped > data.classicBest)
            {
                data.classicBest = clamped;
                isNewBest = true;
                PlayerPrefs.SetInt(ClassicPrefKey, clamped);
            }
        }

        PlayerPrefs.SetFloat("hiscore", Mathf.Max(data.classicBest, data.timedBest));

        if (clamped > 0)
        {
            data.topRuns.Add(new ScoreEntry
            {
                mode = mode == GameMode.Timed ? "Timed" : "Classic",
                score = clamped,
                dateUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm")
            });
            data.topRuns.Sort((a, b) => b.score.CompareTo(a.score));
            if (data.topRuns.Count > 5)
            {
                data.topRuns.RemoveRange(5, data.topRuns.Count - 5);
            }
        }

        SaveToDisk(data);
        return isNewBest;
    }

    private static void SaveToDisk(DatabaseData data)
    {
        try
        {
            string dir = Path.GetDirectoryName(DatabasePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            string json = JsonUtility.ToJson(data, true);
            File.WriteAllText(DatabasePath, json);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[HighScoreDatabase] Failed writing {DatabasePath}: {ex.Message}");
        }
    }
}
