using UnityEngine;

public enum GraphicsPreset
{
    Low = 0,
    Medium = 1,
    High = 2
}

/// <summary>
/// Persistent runtime settings for graphics quality, painterly post-processing,
/// frame-rate cap, and master SFX volume / mute.
/// </summary>
public static class GameSettings
{
    private const string QualityPrefKey = "airninja_gfx_preset";
    private const string PostFxPrefKey = "airninja_postfx_enabled";
    private const string FpsPrefKey = "airninja_target_fps";
    private const string VolumePrefKey = "airninja_sfx_volume";
    private const string MutePrefKey = "airninja_sfx_muted";

    private static bool initialized;
    private static GraphicsPreset qualityPreset = GraphicsPreset.High;
    private static bool postProcessEnabled = true;
    private static int targetFps = 60;
    private static float sfxVolume = 1f;
    private static bool isMuted;

    public static GraphicsPreset QualityPreset
    {
        get { EnsureInitialized(); return qualityPreset; }
    }

    public static bool PostProcessEnabled
    {
        get { EnsureInitialized(); return postProcessEnabled; }
    }

    public static int TargetFps
    {
        get { EnsureInitialized(); return targetFps; }
    }

    public static float SfxVolume
    {
        get { EnsureInitialized(); return sfxVolume; }
    }

    public static bool IsMuted
    {
        get { EnsureInitialized(); return isMuted; }
    }

    public static void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;

        int savedQuality = PlayerPrefs.GetInt(QualityPrefKey, (int)GraphicsPreset.High);
        qualityPreset = (GraphicsPreset)Mathf.Clamp(savedQuality, 0, 2);
        postProcessEnabled = PlayerPrefs.GetInt(PostFxPrefKey, 1) == 1;
        targetFps = PlayerPrefs.GetInt(FpsPrefKey, 60) == 30 ? 30 : 60;
        sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumePrefKey, 1f));
        isMuted = PlayerPrefs.GetInt(MutePrefKey, 0) == 1;

        ApplyAll();
    }

    public static void ApplyAll()
    {
        ApplyGraphics();
        ApplyAudio();
    }

    public static void CycleQualityPreset()
    {
        EnsureInitialized();
        int next = ((int)qualityPreset + 1) % 3;
        SetQualityPreset((GraphicsPreset)next);
    }

    public static void SetQualityPreset(GraphicsPreset preset)
    {
        EnsureInitialized();
        qualityPreset = preset;
        PlayerPrefs.SetInt(QualityPrefKey, (int)qualityPreset);
        ApplyGraphics();
    }

    public static void SetPostProcessEnabled(bool enabled)
    {
        EnsureInitialized();
        postProcessEnabled = enabled;
        PlayerPrefs.SetInt(PostFxPrefKey, enabled ? 1 : 0);
    }

    public static void TogglePostProcess() => SetPostProcessEnabled(!PostProcessEnabled);

    public static void ToggleTargetFps()
    {
        EnsureInitialized();
        targetFps = targetFps == 60 ? 30 : 60;
        PlayerPrefs.SetInt(FpsPrefKey, targetFps);
        ApplyFrameRate();
    }

    public static void AdjustVolume(float delta)
    {
        EnsureInitialized();
        sfxVolume = Mathf.Clamp01(Mathf.Round((sfxVolume + delta) * 10f) / 10f);
        if (sfxVolume > 0f && isMuted)
        {
            isMuted = false;
            PlayerPrefs.SetInt(MutePrefKey, 0);
        }
        PlayerPrefs.SetFloat(VolumePrefKey, sfxVolume);
        ApplyAudio();
    }

    public static void ToggleMute()
    {
        EnsureInitialized();
        isMuted = !isMuted;
        PlayerPrefs.SetInt(MutePrefKey, isMuted ? 1 : 0);
        ApplyAudio();
    }

    private static void ApplyGraphics()
    {
        int unityLevel;
        switch (qualityPreset)
        {
            case GraphicsPreset.Low:
                unityLevel = 0; // Very Low
                break;
            case GraphicsPreset.Medium:
                unityLevel = 2; // Medium
                break;
            case GraphicsPreset.High:
            default:
                unityLevel = 3; // High
                break;
        }
        QualitySettings.SetQualityLevel(unityLevel, true);
        QualitySettings.globalTextureMipmapLimit = 0;
        ApplyFrameRate();
    }

    private static void ApplyFrameRate()
    {
        if (targetFps <= 30)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 30;
        }
        else
        {
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = 60;
        }
    }

    private static void ApplyAudio()
    {
        AudioListener.volume = isMuted ? 0f : sfxVolume;
    }
}
