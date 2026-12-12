#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class StylizedFruitSetup
{
    static StylizedFruitSetup()
    {
        EditorApplication.delayCall += EnsureTenFruitsSetupIfNeeded;
    }

    private static void EnsureTenFruitsSetupIfNeeded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        bool missingPrefab = false;
        foreach (string fname in AllTenFruitNames)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{fname}.prefab") == null)
            {
                missingPrefab = true;
                break;
            }
        }

        Spawner spawner = Object.FindAnyObjectByType<Spawner>();
        bool needsWiring = spawner != null && (spawner.fruitPrefabs == null || spawner.fruitPrefabs.Length < AllTenFruitNames.Length);

        if (missingPrefab || needsWiring)
        {
            SetupAllTenFruitsAndWireScene();
        }
    }
    private struct FruitSpec
    {
        public string name;
        public float scale;
        public Color juiceColor;
    }

    private static readonly FruitSpec[] NewFruits =
    {
        new FruitSpec { name = "Banana",     scale = 1.05f, juiceColor = new Color(0.98f, 0.88f, 0.36f, 1f) },
        new FruitSpec { name = "Mango",      scale = 1.02f, juiceColor = new Color(1.00f, 0.62f, 0.10f, 1f) },
        new FruitSpec { name = "Strawberry", scale = 0.92f, juiceColor = new Color(0.94f, 0.16f, 0.24f, 1f) },
        new FruitSpec { name = "Pineapple",  scale = 1.30f, juiceColor = new Color(0.98f, 0.82f, 0.16f, 1f) },
        new FruitSpec { name = "Pear",       scale = 0.98f, juiceColor = new Color(0.68f, 0.86f, 0.26f, 1f) },
    };

    private static readonly string[] AllTenFruitNames =
    {
        "Apple", "Watermelon", "Kiwi", "Orange", "Lemon",
        "Banana", "Mango", "Strawberry", "Pineapple", "Pear"
    };

    [MenuItem("Tools/Fruit Ninja/Setup All 10 Stylized Fruits")]
    public static void SetupAllTenFruitsAndWireScene()
    {
        GameObject basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Fruit_Base.prefab");
        if (basePrefab == null)
        {
            Debug.LogError("[StylizedFruitSetup] Missing Assets/Prefabs/Fruit_Base.prefab");
            return;
        }

        // Create/update the 5 new fruit prefab variants
        foreach (FruitSpec spec in NewFruits)
        {
            string prefabPath = $"Assets/Prefabs/{spec.name}.prefab";
            Material outsideMat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/{spec.name}_Outside.mat");
            Material insideMat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/{spec.name}_Inside.mat");

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            instance.name = spec.name;
            instance.transform.localScale = Vector3.one * spec.scale;

            Fruit fruit = instance.GetComponent<Fruit>();
            if (fruit != null)
            {
                SerializedObject so = new SerializedObject(fruit);
                so.FindProperty("insideMaterialOverride").objectReferenceValue = insideMat;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            if (fruit != null && fruit.whole != null)
            {
                foreach (MeshRenderer mr in fruit.whole.GetComponentsInChildren<MeshRenderer>(true))
                {
                    mr.sharedMaterials = new[] { outsideMat };
                }
            }

            if (fruit != null && fruit.sliced != null)
            {
                foreach (MeshRenderer mr in fruit.sliced.GetComponentsInChildren<MeshRenderer>(true))
                {
                    mr.sharedMaterials = new[] { outsideMat, insideMat };
                }
            }

            ParticleSystem ps = instance.GetComponentInChildren<ParticleSystem>(true);
            if (ps != null)
            {
                var main = ps.main;
                main.startColor = spec.juiceColor;
            }

            PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            Object.DestroyImmediate(instance);
            Debug.Log($"[StylizedFruitSetup] Saved {prefabPath}");
        }

        // Wire all 10 prefabs into Spawner in FruitNinja.unity
        const string scenePath = "Assets/Scenes/FruitNinja.unity";
        var activeScene = EditorSceneManager.GetActiveScene();
        var scene = activeScene.path == scenePath
            ? activeScene
            : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        Spawner spawner = Object.FindAnyObjectByType<Spawner>();
        if (spawner != null)
        {
            var list = new List<GameObject>();
            foreach (string fname in AllTenFruitNames)
            {
                GameObject pf = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{fname}.prefab");
                if (pf != null) list.Add(pf);
                else Debug.LogError($"[StylizedFruitSetup] Missing prefab for {fname}");
            }

            Undo.RecordObject(spawner, "Wire 10 Stylized Fruit Prefabs");
            spawner.fruitPrefabs = list.ToArray();
            EditorUtility.SetDirty(spawner);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[StylizedFruitSetup] Wired {list.Count} fruit prefabs into Spawner and saved FruitNinja.unity");
        }
        else
        {
            Debug.LogError("[StylizedFruitSetup] Spawner not found in FruitNinja.unity");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }
}
#endif
