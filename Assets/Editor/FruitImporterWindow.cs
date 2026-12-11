#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Streamlined Editor tool: drop any .obj/.fbx fruit model (e.g. banana.obj),
/// inspect all material slots it contains, assign materials, auto-slice it into halves,
/// and generate a FruitDefinition + Prefab ready for Spawner.
/// </summary>
public class FruitImporterWindow : EditorWindow
{
    private GameObject sourceModel;
    private string fruitName = "Banana";
    private Color juiceColor = new Color(1f, 0.88f, 0.20f, 1f);
    private float targetScale = 1.0f;
    private int points = 1;
    private Vector3 sliceNormal = Vector3.up;
    private Material insideCapMaterial;

    private readonly List<string> detectedSlotNames = new List<string>();
    private readonly List<Material> slotMaterials = new List<Material>();
    private Vector2 scrollPos;

    [MenuItem("Tools/Fruit Ninja/Add Fruit From OBJ")]
    public static void ShowWindow()
    {
        GetWindow<FruitImporterWindow>("Add Fruit From OBJ");
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Streamlined Fruit Importer & Auto-Slicer", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "1. Drop any .obj / .fbx model (e.g. a low-poly banana).\n" +
            "2. Assign or customize the detected material slots below + Inside Flesh Cap.\n" +
            "3. Click 'Create Fruit' to auto-slice it and add it to the Spawner.",
            MessageType.Info
        );

        EditorGUI.BeginChangeCheck();
        sourceModel = (GameObject)EditorGUILayout.ObjectField("Model (.obj / .fbx)", sourceModel, typeof(GameObject), false);
        if (EditorGUI.EndChangeCheck() && sourceModel != null)
        {
            fruitName = sourceModel.name;
            InspectModelMaterials();
        }

        fruitName = EditorGUILayout.TextField("Fruit Name", fruitName);
        juiceColor = EditorGUILayout.ColorField("Juice & Splatter Color", juiceColor);
        targetScale = EditorGUILayout.Slider("Scale", targetScale, 0.4f, 2.5f);
        points = EditorGUILayout.IntField("Points", points);
        sliceNormal = EditorGUILayout.Vector3Field("Slice Plane Normal", sliceNormal);

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Detected Material Slots on Model", EditorStyles.boldLabel);

        scrollPos = EditorGUILayout.BeginScrollView(scrollPos, GUILayout.Height(180));
        if (sourceModel == null)
        {
            EditorGUILayout.LabelField("Assign a model above to inspect its material slots.", EditorStyles.miniLabel);
        }
        else
        {
            for (int i = 0; i < detectedSlotNames.Count; i++)
            {
                slotMaterials[i] = (Material)EditorGUILayout.ObjectField(
                    $"Slot {i}: {detectedSlotNames[i]}",
                    slotMaterials[i],
                    typeof(Material),
                    false
                );
            }

            EditorGUILayout.Space(4);
            insideCapMaterial = (Material)EditorGUILayout.ObjectField(
                "Cut Cap (Inside Flesh)",
                insideCapMaterial,
                typeof(Material),
                false
            );
        }
        EditorGUILayout.EndScrollView();

        EditorGUILayout.Space(8);
        GUI.enabled = sourceModel != null && !string.IsNullOrWhiteSpace(fruitName);
        if (GUILayout.Button("Create Fruit Definition & Add to Spawner", GUILayout.Height(36)))
        {
            CreateFruitAsset();
        }
        GUI.enabled = true;
    }

    private void InspectModelMaterials()
    {
        detectedSlotNames.Clear();
        slotMaterials.Clear();
        if (sourceModel == null) return;

        MeshRenderer[] renderers = sourceModel.GetComponentsInChildren<MeshRenderer>(true);
        foreach (MeshRenderer mr in renderers)
        {
            Material[] mats = mr.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                string matName = mats[i] != null ? mats[i].name : $"{mr.gameObject.name}_Submesh_{i}";
                detectedSlotNames.Add(matName);
                slotMaterials.Add(mats[i]);
            }
        }
    }

    private void CreateFruitAsset()
    {
        string folder = "Assets/Fruits";
        if (!AssetDatabase.IsValidFolder(folder))
        {
            AssetDatabase.CreateFolder("Assets", "Fruits");
        }

        var def = ScriptableObject.CreateInstance<FruitDefinition>();
        def.fruitName = fruitName;
        def.modelPrefab = sourceModel;
        def.juiceColor = juiceColor;
        def.scale = targetScale;
        def.points = points;
        def.slicePlaneNormal = sliceNormal.sqrMagnitude > 0.001f ? sliceNormal.normalized : Vector3.up;
        def.insideCapMaterial = insideCapMaterial;
        def.materialOverrides = slotMaterials.ToArray();

        string assetPath = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(folder, fruitName + ".asset"));
        AssetDatabase.CreateAsset(def, assetPath);
        AssetDatabase.SaveAssets();

        Spawner spawner = FindAnyObjectByType<Spawner>();
        if (spawner != null)
        {
            Undo.RecordObject(spawner, "Add Custom Fruit to Spawner");
            var list = new List<FruitDefinition>(spawner.customFruits ?? new FruitDefinition[0]);
            list.Add(def);
            spawner.customFruits = list.ToArray();
            EditorUtility.SetDirty(spawner);
        }

        Selection.activeObject = def;
        EditorUtility.DisplayDialog(
            "Fruit Added",
            $"Created '{assetPath}' and added it to Spawner.customFruits!\n\n" +
            $"Material slots found: {detectedSlotNames.Count} (+1 Inside Cap).\n" +
            "MeshSlicer will automatically cut it in half at runtime.",
            "OK"
        );
    }
}
#endif
