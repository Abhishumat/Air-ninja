using UnityEngine;

public class JuiceSplatter : MonoBehaviour
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");
    private static readonly int DripId = Shader.PropertyToID("_DripAmount");
    private static readonly int StainId = Shader.PropertyToID("_StainBlend");

    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock propBlock;
    private Color baseColor;
    private Vector3 targetScale;
    private float elapsed;
    private float seed;
    private float dripAmount;
    private bool settledWetHold;

    private const float PopDuration = 0.08f;
    private const float WetHoldDuration = 1.6f;
    private const float SoakDuration = 1.4f;
    private const float StainLingerDuration = 8.5f;

    public void Initialize(Material splatterMat, Color color, Vector3 scale, float randomSeed, float drip)
    {
        meshRenderer = GetComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = splatterMat;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;

        propBlock = new MaterialPropertyBlock();
        baseColor = new Color(color.r, color.g, color.b, 0.88f);
        targetScale = scale;
        seed = randomSeed;
        dripAmount = drip;

        transform.localScale = targetScale * 0.25f;
        ApplyProperties(baseColor, 0f);
    }

    private void Update()
    {
        elapsed += Time.deltaTime;

        if (elapsed < PopDuration)
        {
            float t = elapsed / PopDuration;
            float s = Mathf.Lerp(0.25f, 1.06f, Mathf.Sin(t * Mathf.PI * 0.5f));
            transform.localScale = targetScale * s;
            ApplyProperties(baseColor, 0f);
        }
        else if (elapsed < PopDuration + WetHoldDuration)
        {
            if (!settledWetHold)
            {
                settledWetHold = true;
                transform.localScale = targetScale;
                ApplyProperties(baseColor, 0f);
            }
        }
        else if (elapsed < PopDuration + WetHoldDuration + SoakDuration)
        {
            float soakT = (elapsed - PopDuration - WetHoldDuration) / SoakDuration;
            Color c = baseColor;
            c.a = Mathf.Lerp(baseColor.a, 0.24f, soakT);
            ApplyProperties(c, soakT);
        }
        else
        {
            float dryT = (elapsed - PopDuration - WetHoldDuration - SoakDuration) / StainLingerDuration;
            if (dryT >= 1f)
            {
                Destroy(gameObject);
                return;
            }
            Color c = baseColor;
            c.a = Mathf.Lerp(0.24f, 0f, dryT * dryT);
            ApplyProperties(c, 1f);
        }
    }

    private void ApplyProperties(Color c, float stainBlend)
    {
        if (meshRenderer == null || propBlock == null) return;
        meshRenderer.GetPropertyBlock(propBlock);
        propBlock.SetColor(ColorId, c);
        propBlock.SetFloat(SeedId, seed);
        propBlock.SetFloat(DripId, dripAmount);
        propBlock.SetFloat(StainId, stainBlend);
        meshRenderer.SetPropertyBlock(propBlock);
    }
}
