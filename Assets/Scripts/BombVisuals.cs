using UnityEngine;

public class BombVisuals : MonoBehaviour
{
    [SerializeField] private Material sparkMaterial;

    private Transform emberTransform;
    private Renderer emberRenderer;
    private Light emberLight;
    private Renderer bombBodyRenderer;
    private MaterialPropertyBlock propBlock;
    private Transform wickTransform;
    private Vector3 wickBasePos;
    private float animPhase;

    private static Shader cachedStandardShader;
    private static Material sharedBombBodyMaterial;
    private static Material sharedBombBodySource;
    private static Material sharedEmberMaterial;

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        propBlock = new MaterialPropertyBlock();

        // Replace UV-less FBX sphere mesh with UV-mapped sphere mesh so cast-iron & red emblem render crisply
        Mesh sphereMesh = FruitMeshFactory.GetMeshes(FruitKind.BombSphere).whole;
        StylizedMeshUtility.BakeSmoothOutlineNormals(sphereMesh);
        Transform sphere = transform.Find("Sphere");
        if (sphere != null)
        {
            MeshFilter mf = sphere.GetComponent<MeshFilter>();
            if (mf != null)
            {
                mf.sharedMesh = sphereMesh;
            }

            MeshRenderer mr = sphere.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                bombBodyRenderer = mr;
                Material srcMat = mr.sharedMaterial;
                if (srcMat != null)
                {
                    if (sharedBombBodyMaterial == null || sharedBombBodySource != srcMat)
                    {
                        if (sharedBombBodyMaterial != null)
                        {
                            if (Application.isPlaying) Destroy(sharedBombBodyMaterial);
                            else DestroyImmediate(sharedBombBodyMaterial);
                        }
                        sharedBombBodySource = srcMat;
                        sharedBombBodyMaterial = new Material(srcMat)
                        {
                            name = "BombBody_SharedRuntime",
                            hideFlags = HideFlags.HideAndDontSave
                        };
                        sharedBombBodyMaterial.EnableKeyword("_EMISSION");
                    }
                    mr.sharedMaterial = sharedBombBodyMaterial;
                }
            }
        }

        // Find wick child if present for subtle sizzle animation
        foreach (Transform child in transform)
        {
            string n = child.name.ToLowerInvariant();
            if (n.Contains("wick") || n.Contains("fuse") || n.Contains("cylinder"))
            {
                wickTransform = child;
                wickBasePos = child.localPosition;
                break;
            }
        }

        animPhase = Random.Range(0f, 10f);
        SetupFuseEmber();
        SetupFuseSparks();
        SetupFuseSmoke();
    }

    private void Update()
    {
        float t = Time.time + animPhase;

        // Rapid sizzle flicker for fuse ember & light
        float flicker = 0.72f + 0.28f * Mathf.PerlinNoise(t * 24f, 1.3f);
        float pulse = 0.5f + 0.5f * Mathf.Sin(t * 14f);

        if (emberTransform != null)
        {
            float s = Mathf.Lerp(0.14f, 0.24f, flicker);
            emberTransform.localScale = Vector3.one * s;
        }

        if (emberRenderer != null)
        {
            Color hot = Color.Lerp(new Color(1f, 0.35f, 0.05f), new Color(1f, 0.95f, 0.45f), flicker);
            emberRenderer.GetPropertyBlock(propBlock);
            propBlock.SetColor(ColorId, hot);
            propBlock.SetColor(EmissionColorId, hot * (1.8f + flicker));
            emberRenderer.SetPropertyBlock(propBlock);
        }

        if (emberLight != null)
        {
            emberLight.intensity = Mathf.Lerp(1.0f, 2.2f, flicker);
        }

        if (bombBodyRenderer != null)
        {
            float warn = Mathf.Lerp(0.45f, 1.45f, pulse);
            bombBodyRenderer.GetPropertyBlock(propBlock);
            propBlock.SetColor(EmissionColorId, new Color(warn, warn * 0.14f, warn * 0.06f, 1f));
            bombBodyRenderer.SetPropertyBlock(propBlock);
        }

        if (wickTransform != null)
        {
            float jx = (Mathf.PerlinNoise(t * 32f, 0f) - 0.5f) * 0.025f;
            float jz = (Mathf.PerlinNoise(0f, t * 32f) - 0.5f) * 0.025f;
            wickTransform.localPosition = wickBasePos + new Vector3(jx, 0f, jz);
        }
    }

    private void SetupFuseEmber()
    {
        var emberGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        emberGo.name = "FuseEmber";
        Destroy(emberGo.GetComponent<Collider>());
        emberGo.transform.SetParent(transform, false);
        emberGo.transform.localPosition = new Vector3(0f, 1.48f, 0f);
        emberGo.transform.localScale = Vector3.one * 0.18f;
        emberTransform = emberGo.transform;

        var mr = emberGo.GetComponent<MeshRenderer>();
        if (sharedEmberMaterial == null)
        {
            if (cachedStandardShader == null) cachedStandardShader = Shader.Find("Standard");
            if (cachedStandardShader != null)
            {
                sharedEmberMaterial = new Material(cachedStandardShader)
                {
                    name = "BombEmber_SharedRuntime",
                    hideFlags = HideFlags.HideAndDontSave
                };
                sharedEmberMaterial.EnableKeyword("_EMISSION");
                sharedEmberMaterial.color = new Color(1f, 0.75f, 0.2f);
            }
        }
        mr.sharedMaterial = sharedEmberMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        emberRenderer = mr;

        if (QualitySettings.GetQualityLevel() > 1)
        {
            emberLight = emberGo.AddComponent<Light>();
            emberLight.type = LightType.Point;
            emberLight.color = new Color(1f, 0.58f, 0.15f);
            emberLight.range = 3.6f;
            emberLight.intensity = 1.6f;
        }
    }

    private void SetupFuseSparks()
    {
        var sparkGo = new GameObject("FuseSparks");
        sparkGo.transform.SetParent(transform, false);
        sparkGo.transform.localPosition = new Vector3(0f, 1.48f, 0f);

        var ps = sparkGo.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.34f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.8f, 6.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
        main.gravityModifier = 0.85f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(1f, 0.94f, 0.45f, 1f),
            new Color(1f, 0.32f, 0.04f, 1f)
        );

        bool lowQuality = QualitySettings.GetQualityLevel() <= 1;
        var emission = ps.emission;
        emission.rateOverTime = lowQuality ? 22f : 48f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, lowQuality ? (short)2 : (short)4, lowQuality ? (short)4 : (short)8, 0, 0.18f) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.06f;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        var psr = sparkGo.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Stretch;
        psr.lengthScale = 2.4f;
        psr.velocityScale = 0.12f;
        if (sparkMaterial != null)
        {
            psr.sharedMaterial = sparkMaterial;
        }
    }

    private void SetupFuseSmoke()
    {
        var smokeGo = new GameObject("FuseSmoke");
        smokeGo.transform.SetParent(transform, false);
        smokeGo.transform.localPosition = new Vector3(0f, 1.52f, 0f);

        var ps = smokeGo.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
        main.gravityModifier = -0.35f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startColor = new Color(0.28f, 0.25f, 0.24f, 0.38f);

        var emission = ps.emission;
        emission.rateOverTime = 16f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 22f;
        shape.radius = 0.05f;

        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(0.35f, 0.32f, 0.30f), 0f), new GradientColorKey(new Color(0.18f, 0.16f, 0.16f), 1f) },
            new[] { new GradientAlphaKey(0.42f, 0f), new GradientAlphaKey(0f, 1f) }
        );
        colLife.color = grad;

        var psr = smokeGo.GetComponent<ParticleSystemRenderer>();
        psr.renderMode = ParticleSystemRenderMode.Billboard;
        if (sparkMaterial != null)
        {
            psr.sharedMaterial = sparkMaterial;
        }
    }
}
