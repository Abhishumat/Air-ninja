using UnityEngine;

public class DojoAtmosphere : MonoBehaviour
{
    public static DojoAtmosphere Instance { get; private set; }

    [Header("Materials")]
    [SerializeField] private Material splatterMaterial;
    [SerializeField] private Material vignetteMaterial;
    [SerializeField] private Material dropletMaterial;

    [Header("Background Normal Sync")]
    [SerializeField] private Renderer backgroundRenderer;

    [Header("Scene Atmosphere Options")]
    [SerializeField] private bool enableWallSplatters = true;
    [SerializeField] private bool enableVignetteQuad = true;
    [SerializeField] private Color dustTint = new Color(1f, 0.85f, 0.52f, 0.22f);

    public void ConfigureForNightSky()
    {
        enableWallSplatters = false;
        enableVignetteQuad = false;
        dustTint = new Color(0.72f, 0.88f, 1.0f, 0.28f);
    }

    private static readonly int WoodNormalMapId = Shader.PropertyToID("_WoodNormalMap");
    private static readonly int WoodNormalSTId = Shader.PropertyToID("_WoodNormalMap_ST");
    private static readonly int WoodBumpScaleId = Shader.PropertyToID("_WoodBumpScale");
    private static readonly int WoodHasNormalId = Shader.PropertyToID("_WoodHasNormal");
    private static readonly int WoodWorldToLocalId = Shader.PropertyToID("_WoodWorldToLocal");

    private Mesh quadMesh;
    private PhysicsMaterial backstopPhysicsMaterial;

    public float BackstopZ { get; private set; } = 3.65f;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        quadMesh = CreateQuadMesh();
        ResolveBackgroundRenderer();
        SetupBackstopCollider();
        SyncWoodNormalsToSplatterShader();
        SetupVignetteOverlay();
        SetupDustMotes();
        EnsureCameraPainterlyPostProcess();
    }

    private void SetupBackstopCollider()
    {
        float bgZ = backgroundRenderer != null ? backgroundRenderer.transform.position.z : 5.0f;
        BackstopZ = Mathf.Max(2.8f, bgZ - 1.35f);

        GameObject wall = new GameObject("DojoBackstopCollider");
        wall.transform.SetParent(transform, false);
        wall.transform.position = new Vector3(0f, 0f, BackstopZ + 1.5f);

        BoxCollider box = wall.AddComponent<BoxCollider>();
        box.size = new Vector3(120f, 90f, 3.0f);
        box.isTrigger = false;
        backstopPhysicsMaterial = new PhysicsMaterial("DojoWallBounce")
        {
            bounciness = 0.52f,
            dynamicFriction = 0.2f,
            staticFriction = 0.2f,
            bounceCombine = PhysicsMaterialCombine.Maximum
        };
        box.sharedMaterial = backstopPhysicsMaterial;
    }

    private static void EnsureCameraPainterlyPostProcess()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        PainterlyPostProcess fx = cam.GetComponent<PainterlyPostProcess>();
        if (fx == null)
        {
            fx = cam.gameObject.AddComponent<PainterlyPostProcess>();
            bool isAirNinja = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name
                .IndexOf("AirNinja", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (isAirNinja) fx.ApplyNightSkyPreset();
            else fx.ApplyDojoPreset();
        }
    }

    private void ResolveBackgroundRenderer()
    {
        if (backgroundRenderer != null) return;
        GameObject bg = GameObject.Find("Background");
        if (bg != null)
        {
            backgroundRenderer = bg.GetComponent<Renderer>();
        }
    }

    public void SyncWoodNormalsToSplatterShader()
    {
        if (backgroundRenderer == null)
        {
            Shader.SetGlobalFloat(WoodHasNormalId, 0f);
            return;
        }

        Shader.SetGlobalMatrix(WoodWorldToLocalId, backgroundRenderer.transform.worldToLocalMatrix);

        Material bgMat = backgroundRenderer.sharedMaterial;
        if (bgMat == null)
        {
            Shader.SetGlobalFloat(WoodHasNormalId, 0f);
            return;
        }

        Texture bumpTex = bgMat.HasProperty("_BumpMap") ? bgMat.GetTexture("_BumpMap") : null;
        if (bumpTex == null)
        {
            Shader.SetGlobalFloat(WoodHasNormalId, 0f);
            return;
        }

        Vector4 mainST = bgMat.HasProperty("_MainTex") ? bgMat.GetTextureScale("_MainTex").x != 0f
            ? new Vector4(bgMat.GetTextureScale("_MainTex").x, bgMat.GetTextureScale("_MainTex").y, bgMat.GetTextureOffset("_MainTex").x, bgMat.GetTextureOffset("_MainTex").y)
            : new Vector4(1f, 1f, 0f, 0f)
            : new Vector4(1f, 1f, 0f, 0f);

        Vector2 bumpScaleVec = bgMat.GetTextureScale("_BumpMap");
        Vector2 bumpOffsetVec = bgMat.GetTextureOffset("_BumpMap");
        Vector4 bumpST = new Vector4(bumpScaleVec.x, bumpScaleVec.y, bumpOffsetVec.x, bumpOffsetVec.y);

        // Standard shader shares _MainTex_ST for _BumpMap when _BumpMap_ST is at default (1,1,0,0)
        bool bumpAtDefault = Mathf.Approximately(bumpST.x, 1f) && Mathf.Approximately(bumpST.y, 1f)
            && Mathf.Approximately(bumpST.z, 0f) && Mathf.Approximately(bumpST.w, 0f);
        Vector4 effectiveST = bumpAtDefault ? mainST : bumpST;

        float bumpScale = bgMat.HasProperty("_BumpScale") ? bgMat.GetFloat("_BumpScale") : 1f;

        Shader.SetGlobalTexture(WoodNormalMapId, bumpTex);
        Shader.SetGlobalVector(WoodNormalSTId, effectiveST);
        Shader.SetGlobalFloat(WoodBumpScaleId, bumpScale);
        Shader.SetGlobalFloat(WoodHasNormalId, 1f);
    }

    private void OnDestroy()
    {
        if (quadMesh != null)
        {
            if (Application.isPlaying) Destroy(quadMesh);
            else DestroyImmediate(quadMesh);
            quadMesh = null;
        }
        if (backstopPhysicsMaterial != null)
        {
            if (Application.isPlaying) Destroy(backstopPhysicsMaterial);
            else DestroyImmediate(backstopPhysicsMaterial);
            backstopPhysicsMaterial = null;
        }
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void SpawnSplatter(Vector3 worldPos, Color juiceColor, float scale, Vector3 sliceDirection = default)
    {
        if (!enableWallSplatters || splatterMaterial == null) return;

        Vector2 dir2D = new Vector2(sliceDirection.x, sliceDirection.y);
        float sliceAngle = dir2D.sqrMagnitude > 0.001f
            ? Mathf.Atan2(dir2D.y, dir2D.x) * Mathf.Rad2Deg
            : Random.Range(0f, 360f);

        // Main directional impact splash
        Vector3 mainScale = new Vector3(
            scale * Random.Range(1.05f, 1.35f),
            scale * Random.Range(0.75f, 1.05f),
            1f
        );
        CreateSingleSplatter(
            worldPos + new Vector3(Random.Range(-0.25f, 0.25f), Random.Range(-0.25f, 0.25f), 0f),
            sliceAngle + Random.Range(-18f, 18f),
            juiceColor,
            mainScale,
            Random.Range(0.10f, 0.28f)
        );

        // Satellite spray droplets along the slice arc
        Vector2 normDir = dir2D.sqrMagnitude > 0.001f ? dir2D.normalized : Random.insideUnitCircle.normalized;
        int droplets = Random.Range(3, 6);
        for (int i = 0; i < droplets; i++)
        {
            float along = Random.Range(-1.8f, 2.2f);
            float perp = Random.Range(-1.1f, 1.1f);
            Vector2 perpDir = new Vector2(-normDir.y, normDir.x);
            Vector3 offset = (Vector3)(normDir * along + perpDir * perp);
            offset.y -= Random.Range(0f, 0.65f); // Gravity bias

            float dropScale = scale * Random.Range(0.22f, 0.52f);
            CreateSingleSplatter(
                worldPos + offset,
                Random.Range(0f, 360f),
                Color.Lerp(juiceColor, Color.white, Random.Range(0f, 0.12f)),
                new Vector3(dropScale * Random.Range(0.85f, 1.3f), dropScale, 1f),
                Random.Range(0.05f, 0.22f)
            );
        }
    }

    private void CreateSingleSplatter(Vector3 worldPos, float zAngle, Color juiceColor, Vector3 scaleVec, float drip)
    {
        var go = new GameObject("JuiceSplatter");
        go.transform.position = new Vector3(
            worldPos.x,
            worldPos.y,
            4.88f + Random.Range(-0.04f, 0.04f)
        );
        go.transform.rotation = Quaternion.Euler(0f, 0f, zAngle);

        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = quadMesh;
        go.AddComponent<MeshRenderer>();

        var splat = go.AddComponent<JuiceSplatter>();
        splat.Initialize(splatterMaterial, juiceColor, scaleVec, Random.Range(0f, 100f), drip);
    }

    private void SetupVignetteOverlay()
    {
        if (!enableVignetteQuad || vignetteMaterial == null) return;

        var vig = new GameObject("DojoVignette");
        vig.transform.SetParent(transform, false);
        vig.transform.position = new Vector3(0f, 0f, 4.75f);
        vig.transform.localScale = new Vector3(56f, 32f, 1f);

        var mf = vig.AddComponent<MeshFilter>();
        mf.sharedMesh = quadMesh;
        var mr = vig.AddComponent<MeshRenderer>();
        mr.sharedMaterial = vignetteMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    private void SetupDustMotes()
    {
        if (dropletMaterial == null) return;

        var motesGo = new GameObject("DojoDustMotes");
        motesGo.transform.SetParent(transform, false);
        motesGo.transform.position = new Vector3(0f, 0f, 3.5f);

        var ps = motesGo.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
        main.startColor = dustTint;
        main.maxParticles = 40;

        var emission = ps.emission;
        emission.rateOverTime = 5f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(32f, 18f, 2f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.y = new ParticleSystem.MinMaxCurve(0.25f);

        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        var grad = new Gradient();
        Color rgb = new Color(dustTint.r, dustTint.g, dustTint.b, 1f);
        grad.SetKeys(
            new[] { new GradientColorKey(rgb, 0f), new GradientColorKey(rgb, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.28f, 0.35f), new GradientAlphaKey(0f, 1f) }
        );
        colLife.color = grad;

        var psr = motesGo.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        psr.sharedMaterial = dropletMaterial;
    }

    private static Mesh CreateQuadMesh()
    {
        Mesh m = new Mesh { name = "DojoQuad" };
        m.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3( 0.5f, -0.5f, 0f),
            new Vector3( 0.5f,  0.5f, 0f),
            new Vector3(-0.5f,  0.5f, 0f)
        };
        m.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f)
        };
        m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        m.RecalculateNormals();
        return m;
    }
}
