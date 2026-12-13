using System.Collections.Generic;
using UnityEngine;

public class Bomb : MonoBehaviour
{
    public static readonly List<Bomb> ActiveBombs = new List<Bomb>();

    private bool triggered;
    private bool fuseActiveOnScreen;
    private Collider bombCollider;
    private static PhysicsMaterial sharedBouncyMaterial;
    private AudioSource fuseAudioSource;
    private Camera cachedMainCamera;

    private void Awake()
    {
        cachedMainCamera = Camera.main;
        bombCollider = GetComponent<Collider>();
        if (bombCollider != null)
        {
            bombCollider.isTrigger = true;
        }

        fuseAudioSource = GetComponent<AudioSource>();
        if (fuseAudioSource == null)
        {
            fuseAudioSource = gameObject.AddComponent<AudioSource>();
        }
        fuseAudioSource.playOnAwake = false;
        fuseAudioSource.loop = true;
        fuseAudioSource.spatialBlend = 0f;
        fuseAudioSource.volume = 0.65f;
        fuseAudioSource.ignoreListenerPause = true;

        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.constraints |= RigidbodyConstraints.FreezePositionZ;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        }

        EnsureSolidBodyCollider();
    }

    private void Update()
    {
        if (triggered) return;

        bool suppressAudio = GameManager.Instance != null
            && (GameManager.Instance.IsInMenu || GameManager.Instance.IsPaused || GameManager.Instance.IsGameOver);
        if (suppressAudio)
        {
            StopFuseAudio();
            return;
        }

        if (cachedMainCamera == null) cachedMainCamera = Camera.main;
        if (cachedMainCamera == null) return;

        Vector3 vp = cachedMainCamera.WorldToViewportPoint(transform.position);
        bool inSight = vp.z > 0f && vp.x >= -0.04f && vp.x <= 1.04f && vp.y >= -0.04f && vp.y <= 1.02f;

        if (inSight && !fuseActiveOnScreen)
        {
            AudioClip fuseClip = SliceAudioManager.GetBombFuseClip();
            if (fuseClip != null && fuseAudioSource != null)
            {
                fuseAudioSource.clip = fuseClip;
                fuseAudioSource.Play();
                fuseActiveOnScreen = true;
            }
        }
        else if (!inSight && fuseActiveOnScreen)
        {
            StopFuseAudio();
        }
    }

    private void StopFuseAudio()
    {
        fuseActiveOnScreen = false;
        if (fuseAudioSource != null && fuseAudioSource.isPlaying)
        {
            fuseAudioSource.Stop();
        }
    }

    public static void StopAllFuseAudio()
    {
        for (int i = ActiveBombs.Count - 1; i >= 0; i--)
        {
            if (ActiveBombs[i] != null)
            {
                ActiveBombs[i].StopFuseAudio();
            }
        }
    }

    private void Start()
    {
        EnsureSolidBodyCollider();
    }

    private void EnsureSolidBodyCollider()
    {
        if (sharedBouncyMaterial == null)
        {
            sharedBouncyMaterial = new PhysicsMaterial("BombBouncy")
            {
                bounciness = 0.58f,
                dynamicFriction = 0.15f,
                staticFriction = 0.15f,
                bounceCombine = PhysicsMaterialCombine.Maximum
            };
        }

        Transform body = transform.Find("Sphere");
        if (body == null) return;

        SphereCollider solidCol = body.GetComponent<SphereCollider>();
        if (solidCol == null)
        {
            solidCol = body.gameObject.AddComponent<SphereCollider>();
        }
        solidCol.isTrigger = false;
        solidCol.sharedMaterial = sharedBouncyMaterial;

        MeshFilter mf = body.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null)
        {
            Bounds b = mf.sharedMesh.bounds;
            solidCol.center = b.center;
            float maxExt = Mathf.Max(b.extents.x, b.extents.y, b.extents.z);
            solidCol.radius = Mathf.Clamp(maxExt * 0.98f, 0.45f, 1.05f);
        }
        else
        {
            solidCol.center = Vector3.zero;
            solidCol.radius = 0.98f;
        }
    }

    private void OnEnable()
    {
        triggered = false;
        fuseActiveOnScreen = false;
        if (bombCollider != null) bombCollider.enabled = true;
        if (!ActiveBombs.Contains(this)) ActiveBombs.Add(this);
    }

    private void OnDisable()
    {
        StopFuseAudio();
        ActiveBombs.Remove(this);
    }

    public float GetHitRadius()
    {
        if (bombCollider is SphereCollider sc)
        {
            return sc.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.y);
        }
        return 0.85f * Mathf.Max(transform.lossyScale.x, transform.lossyScale.y);
    }

    public void TriggerExplosion(string offenderPlayerId)
    {
        if (triggered) return;
        triggered = true;
        StopFuseAudio();
        if (bombCollider != null) bombCollider.enabled = false;
        GameManager.Instance?.Explode(offenderPlayerId, transform.position, gameObject);
    }

    private void OnTriggerEnter(Collider other)
    {
        TryHandleBladeTrigger(other);
    }

    private void OnTriggerStay(Collider other)
    {
        TryHandleBladeTrigger(other);
    }

    private void TryHandleBladeTrigger(Collider other)
    {
        if (triggered || !other.CompareTag("Player")) return;
        Blade blade = other.GetComponent<Blade>();
        if (blade == null || !blade.slicing) return;
        TriggerExplosion(blade.playerId);
    }
}
