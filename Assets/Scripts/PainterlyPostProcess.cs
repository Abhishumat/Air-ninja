using UnityEngine;

/// <summary>
/// Built-in Render Pipeline painterly Kuwahara + canvas grain post-processing effect.
/// Runs before Screen Space - Overlay UI so HUD scores and menus remain razor sharp.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(Camera))]
public class PainterlyPostProcess : MonoBehaviour
{
    [Header("Painterly Filter")]
    [Range(0f, 1f)] public float paintStrength = 0.48f;
    [Range(0.5f, 3f)] public float brushRadius = 1.55f;
    [Range(0f, 0.15f)] public float canvasGrain = 0.032f;

    [Header("Color Grading & Vignette")]
    public Color shadowTint = new Color(0.92f, 0.92f, 1.04f, 1f);
    public Color highlightTint = new Color(1.06f, 1.01f, 0.94f, 1f);
    [Range(0.5f, 1.5f)] public float saturation = 1.08f;
    [Range(0.7f, 1.4f)] public float contrast = 1.04f;
    [Range(0f, 0.8f)] public float vignetteStrength = 0.22f;
    public Color vignetteColor = new Color(0.05f, 0.04f, 0.04f, 1f);

    private Material postMaterial;

    public void ApplyNightSkyPreset()
    {
        paintStrength = 0.54f;
        brushRadius = 1.65f;
        canvasGrain = 0.034f;
        shadowTint = new Color(0.84f, 0.92f, 1.12f, 1f);
        highlightTint = new Color(1.08f, 0.99f, 0.92f, 1f);
        saturation = 1.12f;
        contrast = 1.06f;
        vignetteStrength = 0.30f;
        vignetteColor = new Color(0.03f, 0.06f, 0.14f, 1f);
    }

    public void ApplyDojoPreset()
    {
        paintStrength = 0.44f;
        brushRadius = 1.45f;
        canvasGrain = 0.028f;
        shadowTint = new Color(0.95f, 0.90f, 1.02f, 1f);
        highlightTint = new Color(1.06f, 1.01f, 0.94f, 1f);
        saturation = 1.07f;
        contrast = 1.03f;
        vignetteStrength = 0.18f;
        vignetteColor = new Color(0.07f, 0.04f, 0.02f, 1f);
    }

    private void OnDisable()
    {
        if (postMaterial != null)
        {
            if (Application.isPlaying) Destroy(postMaterial);
            else DestroyImmediate(postMaterial);
            postMaterial = null;
        }
    }

    private void OnRenderImage(RenderTexture source, RenderTexture destination)
    {
        Shader shader = Shader.Find("Hidden/FruitNinja/PainterlyPostProcess");
        if (shader == null || !shader.isSupported)
        {
            Graphics.Blit(source, destination);
            return;
        }

        if (postMaterial == null || postMaterial.shader != shader)
        {
            postMaterial = new Material(shader)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        postMaterial.SetFloat("_PaintStrength", paintStrength);
        postMaterial.SetFloat("_BrushRadius", brushRadius);
        postMaterial.SetFloat("_CanvasGrain", canvasGrain);
        postMaterial.SetColor("_ShadowTint", shadowTint);
        postMaterial.SetColor("_HighlightTint", highlightTint);
        postMaterial.SetFloat("_Saturation", saturation);
        postMaterial.SetFloat("_Contrast", contrast);
        postMaterial.SetFloat("_VignetteStrength", vignetteStrength);
        postMaterial.SetColor("_VignetteColor", vignetteColor);

        Graphics.Blit(source, destination, postMaterial);
    }
}
