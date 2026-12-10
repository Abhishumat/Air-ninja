using UnityEngine;

public class DojoAtmosphere : MonoBehaviour
{
    public static DojoAtmosphere Instance { get; private set; }

    [Header("Materials")]
    [SerializeField] private Material splatterMaterial;
    [SerializeField] private Material vignetteMaterial;
    [SerializeField] private Material dropletMaterial;

    private Mesh quadMesh;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        quadMesh = CreateQuadMesh();
        SetupVignetteOverlay();
        SetupDustMotes();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void SpawnSplatter(Vector3 worldPos, Color juiceColor, float scale)
    {
        if (splatterMaterial == null) return;

        var go = new GameObject("JuiceSplatter");
        // Place just in front of the background wall (z = 5)
        go.transform.position = new Vector3(
            worldPos.x + Random.Range(-0.35f, 0.35f),
            worldPos.y + Random.Range(-0.35f, 0.35f),
            4.88f + Random.Range(-0.04f, 0.04f)
        );
        go.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));

        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = quadMesh;
        go.AddComponent<MeshRenderer>();

        var splat = go.AddComponent<JuiceSplatter>();
        splat.Initialize(splatterMaterial, juiceColor, scale * Random.Range(0.9f, 1.25f));
    }

    private void SetupVignetteOverlay()
    {
        if (vignetteMaterial == null) return;

        var vig = new GameObject("DojoVignette");
        vig.transform.SetParent(transform, false);
        vig.transform.position = new Vector3(0f, 0f, 4.75f);
        vig.transform.localScale = new Vector3(44f, 24f, 1f);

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
        main.startColor = new Color(1f, 0.85f, 0.52f, 0.22f);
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
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.86f, 0.55f), 0f), new GradientColorKey(new Color(1f, 0.86f, 0.55f), 1f) },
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
