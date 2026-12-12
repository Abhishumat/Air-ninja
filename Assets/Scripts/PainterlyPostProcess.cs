using UnityEngine;

/// <summary>
/// Built-in Render Pipeline painterly Kuwahara, Depth-of-Field (foreground bokeh),
/// and depth-occluded Volumetric God Rays post-processing effect.
/// Runs before Screen Space - Overlay UI so HUD scores and menus remain razor sharp.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(Camera))]
public class PainterlyPostProcess : MonoBehaviour
{
    [Header("Painterly Filter")]
    [Range(0f, 1f)] public float paintStrength = 0.48f;
    [Range(0.5f, 3f)] public float brushRadius = 1.55f;
    [Range(0f, 0.15f)] public float canvasGrain = 0.030f;

    [Header("Depth of Field (Foreground Falling Blur)")]
    public bool enableDepthOfField = true;
    public float focusDistance = 30.8f;
    public float nearFocusStart = 27.2f;
    public float nearFocusFull = 13.5f;
    [Range(0f, 18f)] public float dofMaxBlurPixels = 11.5f;
    [Range(0f, 0.5f)] public float farBlurStrength = 0.14f;

    [Header("Volumetric Lighting & Atmosphere")]
    public bool enableVolumetrics = true;
    public Vector2 volumetricSourceViewport = new Vector2(0.50f, 0.72f);
    public Color volumetricRayColor = new Color(0.55f, 0.82f, 1.0f, 1f);
    [Range(0f, 1.2f)] public float volumetricRayStrength = 0.42f;
    [Range(0.4f, 0.98f)] public float volumetricDecay = 0.90f;
    [Range(0f, 0.6f)] public float depthMistStrength = 0.18f;
    public Color depthMistColor = new Color(0.10f, 0.18f, 0.34f, 1f);
    [Range(0f, 0.8f)] public float sideLightGlowStrength = 0.28f;
    public Color sideLightColor = new Color(1.0f, 0.46f, 0.14f, 1f);

    [Header("Color Grading & Vignette")]
    public Color shadowTint = new Color(0.92f, 0.92f, 1.04f, 1f);
    public Color highlightTint = new Color(1.06f, 1.01f, 0.94f, 1f);
    [Range(0.5f, 1.5f)] public float saturation = 1.08f;
    [Range(0.7f, 1.4f)] public float contrast = 1.04f;
    [Range(0f, 0.8f)] public float vignetteStrength = 0.22f;
    public Color vignetteColor = new Color(0.05f, 0.04f, 0.04f, 1f);

    private Material postMaterial;
    private Camera cachedCam;

    private void OnEnable()
    {
        if (focusDistance <= 0.1f)
        {
            bool isAirNinja = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name
                .IndexOf("AirNinja", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (isAirNinja) ApplyNightSkyPreset();
            else ApplyDojoPreset();
        }
        EnsureDepthMode();
    }

    private void Update()
    {
        EnsureDepthMode();
    }

    private void EnsureDepthMode()
    {
        if (cachedCam == null) cachedCam = GetComponent<Camera>();
        if (cachedCam != null && (cachedCam.depthTextureMode & DepthTextureMode.Depth) == 0)
        {
            cachedCam.depthTextureMode |= DepthTextureMode.Depth;
        }
    }

    public void ApplyNightSkyPreset()
    {
        paintStrength = 0.52f;
        brushRadius = 1.60f;
        canvasGrain = 0.032f;

        enableDepthOfField = true;
        focusDistance = 30.8f;
        nearFocusStart = 27.2f;
        nearFocusFull = 13.5f;
        dofMaxBlurPixels = 12.0f;
        farBlurStrength = 0.14f;

        enableVolumetrics = true;
        volumetricSourceViewport = new Vector2(0.50f, 0.72f);
        volumetricRayColor = new Color(0.58f, 0.84f, 1.00f, 1f);
        volumetricRayStrength = 0.50f;
        volumetricDecay = 0.91f;
        depthMistStrength = 0.20f;
        depthMistColor = new Color(0.09f, 0.17f, 0.34f, 1f);
        sideLightGlowStrength = 0.32f;
        sideLightColor = new Color(1.00f, 0.46f, 0.14f, 1f);

        shadowTint = new Color(0.84f, 0.92f, 1.12f, 1f);
        highlightTint = new Color(1.08f, 0.99f, 0.92f, 1f);
        saturation = 1.12f;
        contrast = 1.06f;
        vignetteStrength = 0.26f;
        vignetteColor = new Color(0.03f, 0.06f, 0.14f, 1f);
    }

    public void ApplyDojoPreset()
    {
        paintStrength = 0.44f;
        brushRadius = 1.45f;
        canvasGrain = 0.028f;

        enableDepthOfField = true;
        focusDistance = 30.8f;
        nearFocusStart = 27.2f;
        nearFocusFull = 13.5f;
        dofMaxBlurPixels = 11.0f;
        farBlurStrength = 0.10f;

        enableVolumetrics = true;
        volumetricSourceViewport = new Vector2(0.74f, 0.85f);
        volumetricRayColor = new Color(1.00f, 0.78f, 0.44f, 1f);
        volumetricRayStrength = 0.34f;
        volumetricDecay = 0.89f;
        depthMistStrength = 0.10f;
        depthMistColor = new Color(0.22f, 0.14f, 0.08f, 1f);
        sideLightGlowStrength = 0.14f;
        sideLightColor = new Color(1.00f, 0.62f, 0.26f, 1f);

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
        EnsureDepthMode();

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

        postMaterial.SetFloat("_FocusDistance", focusDistance);
        postMaterial.SetFloat("_NearFocusStart", nearFocusStart);
        postMaterial.SetFloat("_NearFocusFull", nearFocusFull);
        postMaterial.SetFloat("_DofMaxBlurPixels", enableDepthOfField ? dofMaxBlurPixels : 0f);
        postMaterial.SetFloat("_FarBlurStrength", enableDepthOfField ? farBlurStrength : 0f);

        postMaterial.SetVector("_VolumetricSourceUV", new Vector4(volumetricSourceViewport.x, volumetricSourceViewport.y, 0f, 0f));
        postMaterial.SetColor("_VolumetricColor", volumetricRayColor);
        postMaterial.SetFloat("_VolumetricRayStrength", enableVolumetrics ? volumetricRayStrength : 0f);
        postMaterial.SetFloat("_VolumetricDecay", volumetricDecay);
        postMaterial.SetColor("_DepthMistColor", depthMistColor);
        postMaterial.SetFloat("_DepthMistStrength", enableVolumetrics ? depthMistStrength : 0f);
        postMaterial.SetColor("_SideLightColor", sideLightColor);
        postMaterial.SetFloat("_SideLightGlowStrength", enableVolumetrics ? sideLightGlowStrength : 0f);

        postMaterial.SetColor("_ShadowTint", shadowTint);
        postMaterial.SetColor("_HighlightTint", highlightTint);
        postMaterial.SetFloat("_Saturation", saturation);
        postMaterial.SetFloat("_Contrast", contrast);
        postMaterial.SetFloat("_VignetteStrength", vignetteStrength);
        postMaterial.SetColor("_VignetteColor", vignetteColor);

        Graphics.Blit(source, destination, postMaterial);
    }
}
