using UnityEngine;

/// <summary>
/// Data asset for adding any new fruit (e.g. a low-poly banana.obj) to the game.
/// The mesh is automatically sliced in half by MeshSlicer at runtime or in the Importer Window.
/// </summary>
[CreateAssetMenu(fileName = "NewFruit", menuName = "Fruit Ninja/Fruit Definition")]
public class FruitDefinition : ScriptableObject
{
    [Header("Identity")]
    public string fruitName = "NewFruit";
    public int points = 1;
    public Color juiceColor = new Color(1f, 0.85f, 0.15f, 1f);

    [Header("3D Model (Drop any OBJ / FBX / Prefab here)")]
    public GameObject modelPrefab;
    [Range(0.4f, 3.0f)]
    public float scale = 1.0f;
    public Vector3 slicePlaneNormal = Vector3.up;

    [Header("Materials")]
    [Tooltip("Material used for the newly sliced interior flesh cap. Leave empty to auto-generate.")]
    public Material insideCapMaterial;
    [Tooltip("Optional overrides for each material slot found on the model.")]
    public Material[] materialOverrides;
}
