using UnityEngine;

/// <summary>
/// Serialized audio clip bank populated from Assets/Audio/ for runtime slice, spawn whoosh,
/// error, button click, countdown timer, bomb, and critical SFX.
/// </summary>
public class SliceAudioConfig : ScriptableObject
{
    [Header("Randomized Standard Slices")]
    public AudioClip[] standardSlices;

    [Header("Size & Special Slices")]
    public AudioClip smallSlice;
    public AudioClip bigSlice;
    public AudioClip specialSlice;

    [Header("Spawn, Error, UI & Bomb Audio")]
    public AudioClip[] spawnWhooshes;
    public AudioClip bombFuse;
    public AudioClip bombExplode;
    public AudioClip errorSound;
    public AudioClip buttonClick;
    public AudioClip timerOver;
}
