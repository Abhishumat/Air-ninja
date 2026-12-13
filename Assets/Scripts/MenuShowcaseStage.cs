using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Displays rotating &amp; hovering 3D models framing Menu / Pause / Game Over screens,
/// with a custom load-in swoosh animation paired with spawn/swipe audio.
/// </summary>
public class MenuShowcaseStage : MonoBehaviour
{
    public static MenuShowcaseStage Instance { get; private set; }

    private enum PropSlotMode
    {
        Always,
        OnlyWithBombs,
        OnlyWithoutBombs
    }

    private struct ShowcaseProp
    {
        public Transform root;
        public Vector2 targetViewport;
        public float baseScale;
        public float enterDelay;
        public Vector3 spinSpeed;
        public float bobPhase;
        public float bobAmp;
        public bool isBomb;
        public PropSlotMode slotMode;
        public bool playedWhoosh;
    }

    private readonly List<ShowcaseProp> props = new List<ShowcaseProp>();
    private Camera cachedCamera;
    private bool built;
    private bool visible;
    private bool allowBombs = true;
    private float introElapsed;
    private const float PropEnterDuration = 0.42f;
    private const float DepthFromCamera = 22f;

    public static MenuShowcaseStage EnsureExists()
    {
        if (Instance != null) return Instance;
        var go = new GameObject("MenuShowcaseStage");
        Instance = go.AddComponent<MenuShowcaseStage>();
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        cachedCamera = Camera.main;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private bool IsPropEnabled(in ShowcaseProp prop)
    {
        switch (prop.slotMode)
        {
            case PropSlotMode.OnlyWithBombs: return allowBombs;
            case PropSlotMode.OnlyWithoutBombs: return !allowBombs;
            case PropSlotMode.Always:
            default:
                return true;
        }
    }

    public void SetMenuVisible(bool show, bool playIntro = false, bool includeBombs = true)
    {
        visible = show;
        allowBombs = includeBombs;
        if (show && !built)
        {
            BuildShowcaseProps();
        }

        for (int i = 0; i < props.Count; i++)
        {
            if (props[i].root != null)
            {
                props[i].root.gameObject.SetActive(show && IsPropEnabled(props[i]));
            }
        }

        if (show && playIntro)
        {
            PlayIntroAnimation();
        }
    }

    public void PlayIntroAnimation()
    {
        if (!built) BuildShowcaseProps();
        introElapsed = 0f;
        for (int i = 0; i < props.Count; i++)
        {
            ShowcaseProp p = props[i];
            p.playedWhoosh = false;
            if (p.root != null)
            {
                bool active = visible && IsPropEnabled(p);
                p.root.gameObject.SetActive(active);
                p.root.localScale = Vector3.zero;
            }
            props[i] = p;
        }
    }

    private void BuildShowcaseProps()
    {
        built = true;
        if (cachedCamera == null) cachedCamera = Camera.main;

        Spawner spawner = FindAnyObjectByType<Spawner>();
        GameObject applePrefab = FindPrefabByName(spawner != null ? spawner.fruitPrefabs : null, "apple");
        GameObject mangoPrefab = FindPrefabByName(spawner != null ? spawner.fruitPrefabs : null, "mango");
        GameObject orangePrefab = FindPrefabByName(spawner != null ? spawner.fruitPrefabs : null, "orange");
        GameObject watermelonPrefab = FindPrefabByName(spawner != null ? spawner.fruitPrefabs : null, "watermelon");
        GameObject bombPrefab = spawner != null ? spawner.bombPrefab : null;

        AddShowcaseProp("ShowcaseApple", applePrefab, FruitKind.Apple,
            new Vector2(0.11f, 0.78f), 1.38f, 0.05f, new Vector3(16f, 44f, 10f), 0.0f, 0.24f, false, PropSlotMode.Always);
        AddShowcaseProp("ShowcaseMango", mangoPrefab, FruitKind.Mango,
            new Vector2(0.89f, 0.79f), 1.38f, 0.16f, new Vector3(-14f, -42f, 12f), 1.6f, 0.26f, false, PropSlotMode.Always);
        AddShowcaseProp("ShowcaseOrange", orangePrefab, FruitKind.Orange,
            new Vector2(0.12f, 0.25f), 1.34f, 0.27f, new Vector3(18f, -38f, -12f), 3.1f, 0.22f, false, PropSlotMode.Always);
        AddShowcaseProp("ShowcaseBomb", bombPrefab, FruitKind.BombSphere,
            new Vector2(0.88f, 0.24f), 1.18f, 0.38f, new Vector3(-12f, 36f, 14f), 4.4f, 0.20f, true, PropSlotMode.OnlyWithBombs);
        AddShowcaseProp("ShowcaseWatermelon", watermelonPrefab, FruitKind.Watermelon,
            new Vector2(0.88f, 0.24f), 1.30f, 0.38f, new Vector3(-12f, 36f, 14f), 4.4f, 0.22f, false, PropSlotMode.OnlyWithoutBombs);
    }

    private void AddShowcaseProp(string propName, GameObject sourcePrefab, FruitKind fallbackKind,
        Vector2 viewportPos, float baseScale, float enterDelay, Vector3 spinSpeed, float bobPhase, float bobAmp,
        bool isBomb, PropSlotMode slotMode)
    {
        GameObject holder = new GameObject(propName);
        holder.transform.SetParent(transform, false);

        if (sourcePrefab != null)
        {
            GameObject clone = Instantiate(sourcePrefab, holder.transform, false);
            clone.name = propName + "_Model";
            StripGameplayComponents(clone, isBomb);
            if (!isBomb)
            {
                // Disable sliced child cleanly and keep only Whole visible
                Transform slicedChild = clone.transform.Find("Sliced");
                if (slicedChild != null) slicedChild.gameObject.SetActive(false);
                Transform wholeChild = clone.transform.Find("Whole");
                if (wholeChild != null) wholeChild.gameObject.SetActive(true);
            }
        }
        else
        {
            GameObject prim = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(prim.GetComponent<Collider>());
            prim.transform.SetParent(holder.transform, false);
            prim.GetComponent<MeshFilter>().sharedMesh = FruitMeshFactory.GetMeshes(fallbackKind).whole;
        }

        holder.transform.localScale = Vector3.one * baseScale;
        holder.transform.rotation = Quaternion.Euler(Random.Range(-15f, 15f), Random.Range(0f, 360f), Random.Range(-12f, 12f));
        holder.SetActive(visible && ((slotMode == PropSlotMode.Always) || (slotMode == PropSlotMode.OnlyWithBombs ? allowBombs : !allowBombs)));

        props.Add(new ShowcaseProp
        {
            root = holder.transform,
            targetViewport = viewportPos,
            baseScale = baseScale,
            enterDelay = enterDelay,
            spinSpeed = spinSpeed,
            bobPhase = bobPhase,
            bobAmp = bobAmp,
            isBomb = isBomb,
            slotMode = slotMode,
            playedWhoosh = false
        });
    }

    private static void StripGameplayComponents(GameObject root, bool isBomb)
    {
        Fruit fruitComp = root.GetComponent<Fruit>();
        if (fruitComp != null)
        {
            fruitComp.enabled = false;
            Destroy(fruitComp);
        }

        Bomb bombComp = root.GetComponent<Bomb>();
        if (bombComp != null)
        {
            bombComp.enabled = false;
            Destroy(bombComp);
        }

        AudioSource[] audioSources = root.GetComponentsInChildren<AudioSource>(true);
        for (int i = 0; i < audioSources.Length; i++)
        {
            audioSources[i].Stop();
            Destroy(audioSources[i]);
        }

        Collider[] cols = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++) Destroy(cols[i]);

        Rigidbody[] rbs = root.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < rbs.Length; i++) Destroy(rbs[i]);

        if (!isBomb)
        {
            ParticleSystem[] pss = root.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < pss.Length; i++) Destroy(pss[i].gameObject);
        }
    }

    private static GameObject FindPrefabByName(GameObject[] list, string token)
    {
        if (list == null) return null;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i] != null && list[i].name.IndexOf(token, System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return list[i];
            }
        }
        return null;
    }

    private void Update()
    {
        if (!visible || props.Count == 0) return;
        if (cachedCamera == null) cachedCamera = Camera.main;
        if (cachedCamera == null) return;

        float dt = Time.unscaledDeltaTime;
        introElapsed += dt;

        for (int i = 0; i < props.Count; i++)
        {
            ShowcaseProp p = props[i];
            if (p.root == null || !IsPropEnabled(p)) continue;

            if (!p.playedWhoosh && introElapsed >= p.enterDelay)
            {
                p.playedWhoosh = true;
                SliceAudioManager.PlayShowcaseSwipe(i);
            }

            float localT = Mathf.Clamp01((introElapsed - p.enterDelay) / PropEnterDuration);
            float ease = 1f - Mathf.Pow(1f - localT, 3f);

            // Smooth overshoot scale pop-in
            float popCurve = localT <= 0f
                ? 0f
                : (localT < 0.72f
                    ? Mathf.Lerp(0f, 1.16f, Mathf.SmoothStep(0f, 1f, localT / 0.72f))
                    : Mathf.Lerp(1.16f, 1.0f, (localT - 0.72f) / 0.28f));

            p.root.localScale = Vector3.one * (p.baseScale * popCurve);

            // Swoop in from outer edge toward final corner viewport position + gentle hover bob
            Vector2 startVp = new Vector2(
                p.targetViewport.x < 0.5f ? -0.18f : 1.18f,
                p.targetViewport.y - 0.20f
            );
            Vector2 vp = Vector2.Lerp(startVp, p.targetViewport, ease);
            Vector3 worldTarget = cachedCamera.ViewportToWorldPoint(new Vector3(vp.x, vp.y, DepthFromCamera));
            float bobY = Mathf.Sin(introElapsed * 2.1f + p.bobPhase) * p.bobAmp * ease;
            p.root.position = worldTarget + Vector3.up * bobY;

            // Extra celebratory spin during entrance settling into calm continuous rotation
            float spinBoost = Mathf.Lerp(5.5f, 1.0f, ease);
            p.root.Rotate(p.spinSpeed * (dt * spinBoost), Space.World);

            props[i] = p;
        }
    }
}
