using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Automatically links audio clips from Assets/Audio/ into Resources/SliceAudioConfig.asset
/// and ensures preloadAudioData is enabled on all clips to eliminate playback latency.
/// </summary>
[InitializeOnLoad]
public static class SliceAudioSetup
{
    private const string ConfigAssetPath = "Assets/Resources/SliceAudioConfig.asset";

    static SliceAudioSetup()
    {
        EditorApplication.delayCall += SyncIfNeeded;
    }

    private static void SyncIfNeeded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        SliceAudioConfig cfg = AssetDatabase.LoadAssetAtPath<SliceAudioConfig>(ConfigAssetPath);
        if (cfg == null
            || cfg.bombFuse == null
            || cfg.bombExplode == null
            || cfg.errorSound == null
            || cfg.buttonClick == null
            || cfg.timerOver == null
            || cfg.spawnWhooshes == null
            || cfg.spawnWhooshes.Length < 9)
        {
            SyncSliceAudioConfig();
        }
    }

    [MenuItem("Tools/Fruit Ninja/Sync Slice Audio Config")]
    public static void SyncSliceAudioConfig()
    {
        EnsurePreloadOnAudioFolder("Assets/Audio");

        if (!Directory.Exists("Assets/Resources"))
        {
            Directory.CreateDirectory("Assets/Resources");
        }

        SliceAudioConfig cfg = AssetDatabase.LoadAssetAtPath<SliceAudioConfig>(ConfigAssetPath);
        if (cfg == null)
        {
            cfg = ScriptableObject.CreateInstance<SliceAudioConfig>();
            AssetDatabase.CreateAsset(cfg, ConfigAssetPath);
        }

        cfg.standardSlices = LoadClipList(new[]
        {
            "Assets/Audio/slice_1.mp3",
            "Assets/Audio/slide_2.mp3",
            "Assets/Audio/slice_3.mp3",
            "Assets/Audio/slice_4.mp3"
        });
        cfg.smallSlice = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/slice_small.mp3");
        cfg.bigSlice = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/slide_big.mp3");
        cfg.specialSlice = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/slice_special.mp3");

        cfg.spawnWhooshes = LoadSwoshClips();
        cfg.bombFuse = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/bomb_fuse.mp3");
        cfg.bombExplode = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/bomb_explode.mp3");
        cfg.errorSound = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/error.mp3");
        cfg.buttonClick = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/click.mp3");
        cfg.timerOver = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/timer_over.mp3");

        EditorUtility.SetDirty(cfg);
        AssetDatabase.SaveAssets();
        Debug.Log($"[SliceAudioSetup] Synced {cfg.standardSlices.Length} slice clips + {(cfg.spawnWhooshes != null ? cfg.spawnWhooshes.Length : 0)} swosh clips + error/bomb audio to {ConfigAssetPath}");
    }

    private static void EnsurePreloadOnAudioFolder(string rootFolder)
    {
        if (!Directory.Exists(rootFolder)) return;
        string[] files = Directory.GetFiles(rootFolder, "*.mp3", SearchOption.AllDirectories);
        for (int i = 0; i < files.Length; i++)
        {
            string path = files[i].Replace('\\', '/');
            AudioImporter importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) continue;

            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            bool changed = false;
            if (!settings.preloadAudioData)
            {
                settings.preloadAudioData = true;
                importer.defaultSampleSettings = settings;
                changed = true;
            }
            if (importer.loadInBackground)
            {
                importer.loadInBackground = false;
                changed = true;
            }
            if (changed)
            {
                importer.SaveAndReimport();
            }
        }
    }

    private static AudioClip[] LoadClipList(string[] paths)
    {
        var list = new List<AudioClip>();
        for (int i = 0; i < paths.Length; i++)
        {
            AudioClip c = AssetDatabase.LoadAssetAtPath<AudioClip>(paths[i]);
            if (c != null) list.Add(c);
        }
        return list.ToArray();
    }

    private static AudioClip[] LoadSwoshClips()
    {
        var list = new List<AudioClip>();
        string swoshDir = "Assets/Audio/swosh";
        if (!Directory.Exists(swoshDir)) return list.ToArray();

        string[] files = Directory.GetFiles(swoshDir, "swosh_*.mp3");
        System.Array.Sort(files, System.StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < files.Length; i++)
        {
            string assetPath = files[i].Replace('\\', '/');
            AudioClip c = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
            if (c != null) list.Add(c);
        }
        return list.ToArray();
    }
}
