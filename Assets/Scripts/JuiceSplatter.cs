using UnityEngine;

public class JuiceSplatter : MonoBehaviour
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock propBlock;
    private Color baseColor;
    private float targetScale;
    private float elapsed;

    private const float PopDuration = 0.09f;
    private const float HoldDuration = 2.0f;
    private const float FadeDuration = 2.2f;

    public void Initialize(Material splatterMat, Color color, float scale)
    {
        meshRenderer = GetComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = splatterMat;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;

        propBlock = new MaterialPropertyBlock();
        baseColor = new Color(color.r, color.g, color.b, 0.88f);
        targetScale = scale;

        transform.localScale = Vector3.one * (targetScale * 0.25f);
        ApplyColor(baseColor);
    }

    private void Update()
    {
        elapsed += Time.deltaTime;

        if (elapsed < PopDuration)
        {
            float t = elapsed / PopDuration;
            float s = Mathf.Lerp(0.25f, 1.05f, Mathf.Sin(t * Mathf.PI * 0.5f));
            transform.localScale = Vector3.one * (targetScale * s);
        }
        else if (elapsed < PopDuration + HoldDuration)
        {
            transform.localScale = Vector3.one * targetScale;
        }
        else
        {
            float fadeT = (elapsed - PopDuration - HoldDuration) / FadeDuration;
            if (fadeT >= 1f)
            {
                Destroy(gameObject);
                return;
            }
            Color c = baseColor;
            c.a = Mathf.Lerp(baseColor.a, 0f, fadeT * fadeT);
            ApplyColor(c);
        }
    }

    private void ApplyColor(Color c)
    {
        if (meshRenderer == null || propBlock == null) return;
        meshRenderer.GetPropertyBlock(propBlock);
        propBlock.SetColor(ColorId, c);
        meshRenderer.SetPropertyBlock(propBlock);
    }
}
