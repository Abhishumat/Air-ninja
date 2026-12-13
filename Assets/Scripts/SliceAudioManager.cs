using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lightweight pooled 2D audio player for fruit slice tiers, spawn whooshes,
/// error sounds, special/critical chimes, and bomb SFX.
/// Automatically preloads audio data and trims leading MP3 encoder silence for zero-latency playback.
/// </summary>
public sealed class SliceAudioManager : MonoBehaviour
{
    private static SliceAudioManager instance;
    private static SliceAudioConfig config;
    private const int SourcePoolSize = 14;

    private AudioSource[] pool;
    private AudioSource countdownSource;
    private AudioSource uiClickSource;
    private int nextSourceIndex;
    private int lastStandardIndex = -1;
    private int lastSwoshIndex = -1;
    private readonly Dictionary<AudioClip, float> trimStartCache = new Dictionary<AudioClip, float>();

    private static SliceAudioManager EnsureInstance()
    {
        if (instance == null)
        {
            var go = new GameObject("SliceAudioManager");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SliceAudioManager>();
            instance.InitPool();
        }
        if (config == null)
        {
            config = Resources.Load<SliceAudioConfig>("SliceAudioConfig");
#if UNITY_EDITOR
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<SliceAudioConfig>();
            }
            if (config.standardSlices == null || config.standardSlices.Length == 0)
            {
                config.standardSlices = new[]
                {
                    UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/slice_1.mp3"),
                    UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/slide_2.mp3"),
                    UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/slice_3.mp3"),
                    UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/slice_4.mp3")
                };
            }
            if (config.smallSlice == null) config.smallSlice = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/slice_small.mp3");
            if (config.bigSlice == null) config.bigSlice = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/slide_big.mp3");
            if (config.specialSlice == null) config.specialSlice = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/slice_special.mp3");
            if (config.bombFuse == null) config.bombFuse = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/bomb_fuse.mp3");
            if (config.bombExplode == null) config.bombExplode = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/bomb_explode.mp3");
            if (config.errorSound == null) config.errorSound = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/error.mp3");
            if (config.buttonClick == null) config.buttonClick = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/click.mp3");
            if (config.timerOver == null) config.timerOver = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/timer_over.mp3");
            if (config.spawnWhooshes == null || config.spawnWhooshes.Length == 0)
            {
                config.spawnWhooshes = LoadEditorSwoshClips();
            }
#endif
            instance.PreloadAllConfiguredClips();
        }
        return instance;
    }

#if UNITY_EDITOR
    private static AudioClip[] LoadEditorSwoshClips()
    {
        var list = new List<AudioClip>();
        string dir = "Assets/Audio/swosh";
        if (System.IO.Directory.Exists(dir))
        {
            string[] files = System.IO.Directory.GetFiles(dir, "swosh_*.mp3");
            System.Array.Sort(files, System.StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Length; i++)
            {
                AudioClip c = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(files[i].Replace('\\', '/'));
                if (c != null) list.Add(c);
            }
        }
        return list.ToArray();
    }
#endif

    private void InitPool()
    {
        pool = new AudioSource[SourcePoolSize];
        for (int i = 0; i < SourcePoolSize; i++)
        {
            AudioSource src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            src.ignoreListenerPause = true;
            pool[i] = src;
        }

        countdownSource = gameObject.AddComponent<AudioSource>();
        countdownSource.playOnAwake = false;
        countdownSource.loop = false;
        countdownSource.spatialBlend = 0f;
        countdownSource.volume = 0.85f;
        countdownSource.ignoreListenerPause = true;

        uiClickSource = gameObject.AddComponent<AudioSource>();
        uiClickSource.playOnAwake = false;
        uiClickSource.loop = false;
        uiClickSource.spatialBlend = 0f;
        uiClickSource.volume = 0.90f;
        uiClickSource.ignoreListenerPause = true;
    }

    private void PreloadAllConfiguredClips()
    {
        if (config == null) return;
        PreloadClip(config.smallSlice);
        PreloadClip(config.bigSlice);
        PreloadClip(config.specialSlice);
        PreloadClip(config.bombFuse);
        PreloadClip(config.bombExplode);
        PreloadClip(config.errorSound);
        PreloadClip(config.buttonClick);
        PreloadClip(config.timerOver);
        if (config.standardSlices != null)
        {
            for (int i = 0; i < config.standardSlices.Length; i++) PreloadClip(config.standardSlices[i]);
        }
        if (config.spawnWhooshes != null)
        {
            for (int i = 0; i < config.spawnWhooshes.Length; i++) PreloadClip(config.spawnWhooshes[i]);
        }
    }

    private void PreloadClip(AudioClip clip)
    {
        if (clip == null) return;
        if (clip.loadState == AudioDataLoadState.Unloaded)
        {
            clip.LoadAudioData();
        }
        GetTrimOffsetSeconds(clip);
    }

    private float GetTrimOffsetSeconds(AudioClip clip)
    {
        if (clip == null) return 0f;
        if (trimStartCache.TryGetValue(clip, out float cached)) return cached;

        float trimSec = 0f;
        if (clip.loadType == AudioClipLoadType.DecompressOnLoad && clip.frequency > 0 && clip.channels > 0)
        {
            if (clip.loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }

            if (clip.loadState == AudioDataLoadState.Loaded)
            {
                int scanSamples = Mathf.Min(clip.samples, Mathf.RoundToInt(clip.frequency * 0.45f));
                if (scanSamples > 64)
                {
                    float[] buf = new float[scanSamples * clip.channels];
                    if (clip.GetData(buf, 0))
                    {
                        int stride = clip.channels;
                        for (int s = 0; s < scanSamples; s++)
                        {
                            float peak = 0f;
                            int baseIdx = s * stride;
                            for (int c = 0; c < stride; c++)
                            {
                                float v = Mathf.Abs(buf[baseIdx + c]);
                                if (v > peak) peak = v;
                            }
                            if (peak >= 0.018f)
                            {
                                // Back up 4ms to avoid any click at transient onset
                                trimSec = Mathf.Max(0f, (s / (float)clip.frequency) - 0.004f);
                                break;
                            }
                        }
                    }
                }
            }
        }

        trimStartCache[clip] = trimSec;
        return trimSec;
    }

    private void PlayClip(AudioClip clip, float volume, float pitch)
    {
        if (clip == null || pool == null || pool.Length == 0) return;

        AudioSource src = pool[nextSourceIndex];
        nextSourceIndex = (nextSourceIndex + 1) % pool.Length;
        src.Stop();
        src.clip = clip;
        src.volume = volume;
        src.pitch = pitch;

        float offset = GetTrimOffsetSeconds(clip);
        src.time = offset < clip.length - 0.05f ? offset : 0f;
        src.Play();
    }

    private static AudioClip PickRandomNonRepeating(AudioClip[] clips, ref int lastIndex)
    {
        if (clips == null || clips.Length == 0) return null;
        int len = clips.Length;
        int idx = Random.Range(0, len);
        if (len > 1 && idx == lastIndex)
        {
            idx = (idx + Random.Range(1, len)) % len;
        }
        lastIndex = idx;
        return clips[idx];
    }

    public static void PlaySpawnWhoosh(float scaleMultiplier = 1f)
    {
        SliceAudioManager mgr = EnsureInstance();
        if (config == null || config.spawnWhooshes == null || config.spawnWhooshes.Length == 0) return;

        AudioClip clip = PickRandomNonRepeating(config.spawnWhooshes, ref mgr.lastSwoshIndex);
        if (clip == null) return;

        float sizeBias = Mathf.Lerp(1.09f, 0.90f, Mathf.InverseLerp(0.74f, 1.24f, scaleMultiplier));
        float pitch = sizeBias * Random.Range(0.96f, 1.05f);
        mgr.PlayClip(clip, Random.Range(0.42f, 0.58f), pitch);
    }

    public static AudioClip GetBombFuseClip()
    {
        EnsureInstance();
        return config != null ? config.bombFuse : null;
    }

    public static void PlayBombExplode()
    {
        SliceAudioManager mgr = EnsureInstance();
        if (config != null && config.bombExplode != null)
        {
            mgr.PlayClip(config.bombExplode, 1.0f, 1.0f);
        }
    }

    public static void PlayError()
    {
        SliceAudioManager mgr = EnsureInstance();
        if (config != null && config.errorSound != null)
        {
            mgr.PlayClip(config.errorSound, 0.95f, Random.Range(0.97f, 1.03f));
        }
    }

    public static void PlayButtonClick()
    {
        SliceAudioManager mgr = EnsureInstance();
        if (config != null && config.buttonClick != null && mgr.uiClickSource != null)
        {
            mgr.uiClickSource.pitch = Random.Range(0.97f, 1.04f);
            mgr.uiClickSource.PlayOneShot(config.buttonClick, 0.92f);
        }
    }

    public static void PlayShowcaseSwipe(int propIndex)
    {
        SliceAudioManager mgr = EnsureInstance();
        if (config == null) return;

        if (config.spawnWhooshes != null && config.spawnWhooshes.Length > 0)
        {
            AudioClip c = config.spawnWhooshes[Mathf.Abs(propIndex) % config.spawnWhooshes.Length];
            mgr.PlayClip(c, 0.52f, Random.Range(0.96f, 1.10f));
        }
        else if (config.standardSlices != null && config.standardSlices.Length > 0)
        {
            AudioClip c = config.standardSlices[Mathf.Abs(propIndex) % config.standardSlices.Length];
            mgr.PlayClip(c, 0.50f, Random.Range(0.96f, 1.10f));
        }
    }

    /// <summary>
    /// Starts the 12.74s timer countdown clip (9s ticking followed by bell ring at 9s -> 0 on clock).
    /// </summary>
    public static void StartTimerCountdown(float timeRemainingSeconds)
    {
        SliceAudioManager mgr = EnsureInstance();
        if (config == null || config.timerOver == null || mgr.countdownSource == null) return;

        AudioClip clip = config.timerOver;
        float clipTime = Mathf.Clamp(9.0f - timeRemainingSeconds, 0f, Mathf.Max(0f, clip.length - 0.1f));
        mgr.countdownSource.Stop();
        mgr.countdownSource.clip = clip;
        mgr.countdownSource.time = clipTime;
        mgr.countdownSource.Play();
    }

    public static void SetTimerCountdownPaused(bool paused)
    {
        if (instance == null || instance.countdownSource == null) return;
        if (paused)
        {
            if (instance.countdownSource.isPlaying) instance.countdownSource.Pause();
        }
        else if (instance.countdownSource.clip != null && instance.countdownSource.time > 0f && instance.countdownSource.time < instance.countdownSource.clip.length - 0.05f)
        {
            instance.countdownSource.UnPause();
        }
    }

    public static void StopTimerCountdown()
    {
        if (instance == null || instance.countdownSource == null) return;
        instance.countdownSource.Stop();
        instance.countdownSource.clip = null;
    }

    public static void StopAllAudio()
    {
        if (instance == null) return;
        StopTimerCountdown();
        if (instance.pool != null)
        {
            for (int i = 0; i < instance.pool.Length; i++)
            {
                if (instance.pool[i] != null && instance.pool[i].isPlaying)
                {
                    instance.pool[i].Stop();
                }
            }
        }
    }

    public static void PlayFruitSlice(FruitKind kind, float scaleMultiplier, bool isLeafCritical)
    {
        SliceAudioManager mgr = EnsureInstance();
        if (config == null) return;

        FruitCatalog.Spec spec = FruitCatalog.GetSpec(kind);
        AudioClip stdClip = PickRandomNonRepeating(config.standardSlices, ref mgr.lastStandardIndex);

        if (isLeafCritical)
        {
            AudioClip crisp = config.smallSlice != null ? config.smallSlice : stdClip;
            if (crisp != null) mgr.PlayClip(crisp, 0.50f, Random.Range(1.06f, 1.16f));
            mgr.PlayClip(config.specialSlice != null ? config.specialSlice : crisp, 0.95f, Random.Range(0.98f, 1.06f));
            return;
        }

        FruitSizeTier tier = spec.sizeTier;
        if (scaleMultiplier <= 0.87f) tier = FruitSizeTier.Small;
        else if (scaleMultiplier >= 1.12f) tier = FruitSizeTier.Large;

        switch (tier)
        {
            case FruitSizeTier.Small:
                if (config.smallSlice != null)
                {
                    mgr.PlayClip(config.smallSlice, 0.88f, Random.Range(1.02f, 1.14f));
                }
                if (stdClip != null)
                {
                    mgr.PlayClip(stdClip, config.smallSlice != null ? 0.44f : 0.88f, Random.Range(1.05f, 1.16f));
                }
                break;

            case FruitSizeTier.Large:
                if (config.bigSlice != null)
                {
                    mgr.PlayClip(config.bigSlice, 0.92f, Random.Range(0.92f, 1.02f));
                }
                if (stdClip != null)
                {
                    mgr.PlayClip(stdClip, config.bigSlice != null ? 0.46f : 0.92f, Random.Range(0.84f, 0.95f));
                }
                break;

            case FruitSizeTier.Medium:
            default:
                if (stdClip != null)
                {
                    mgr.PlayClip(stdClip, 0.90f, Random.Range(0.94f, 1.08f));
                }
                break;
        }
    }

    public static void PlayComboSpecial(int comboCount)
    {
        SliceAudioManager mgr = EnsureInstance();
        if (config == null || config.specialSlice == null) return;
        float pitch = Mathf.Clamp(0.96f + (comboCount - 3) * 0.045f, 0.96f, 1.32f);
        mgr.PlayClip(config.specialSlice, 1.0f, pitch);
    }
}
