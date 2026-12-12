using UnityEngine;

/// <summary>
/// Attachable backdrop controller for the Air Ninja scene.
/// Assign any custom image to <see cref="backgroundImage"/> to replace the night-sky placeholder artwork.
/// </summary>
[ExecuteAlways]
public class AirNinjaBackgroundPlaceholder : MonoBehaviour
{
    [Header("Placeholder Image Slot")]
    [Tooltip("Drop any custom image here to replace the Air Ninja background placeholder.")]
    [SerializeField] private Texture2D backgroundImage;
    [SerializeField] private Color tintColor = Color.white;
    [SerializeField] private Renderer targetRenderer;

    private MaterialPropertyBlock propBlock;
    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private void Awake()
    {
        ApplyBackground();
    }

    private void OnEnable()
    {
        ApplyBackground();
    }

    private void OnValidate()
    {
        ApplyBackground();
    }

    public void SetBackgroundImage(Texture2D texture)
    {
        backgroundImage = texture;
        ApplyBackground();
    }

    public void ApplyBackground()
    {
        if (targetRenderer == null)
        {
            targetRenderer = GetComponent<Renderer>();
        }
        if (targetRenderer == null) return;

        if (propBlock == null)
        {
            propBlock = new MaterialPropertyBlock();
        }

        targetRenderer.GetPropertyBlock(propBlock);
        if (backgroundImage != null)
        {
            propBlock.SetTexture(MainTexId, backgroundImage);
            if (targetRenderer.sharedMaterial != null && targetRenderer.sharedMaterial.HasProperty(MainTexId))
            {
                targetRenderer.sharedMaterial.SetTexture(MainTexId, backgroundImage);
            }
        }
        propBlock.SetColor(ColorId, tintColor);
        targetRenderer.SetPropertyBlock(propBlock);
    }
}
