using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Creates and configures the standalone Air Ninja scene (Assets/Scenes/AirNinja.unity)
/// with a moonlit blue night-sky image placeholder, warm orange left/right side lights,
/// and painterly post-processing while keeping FruitNinja.unity intact.
/// </summary>
[InitializeOnLoad]
public static class AirNinjaSceneSetup
{
    private const string FruitNinjaScenePath = "Assets/Scenes/FruitNinja.unity";
    private const string AirNinjaScenePath = "Assets/Scenes/AirNinja.unity";
    private const string BgTexturePath = "Assets/Textures/AirNinja_NightBackground.png";
    private const string BgMaterialPath = "Assets/Materials/AirNinjaBackground.mat";

    static AirNinjaSceneSetup()
    {
        EditorApplication.delayCall += EnsureSceneExistsOnce;
    }

    private static void EnsureSceneExistsOnce()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!File.Exists(AirNinjaScenePath) && File.Exists(FruitNinjaScenePath))
        {
            CreateOrUpdateAirNinjaScene(false);
        }
        else
        {
            EnsureBuildSettingsScenes();
        }
    }

    [MenuItem("Tools/Fruit Ninja/Create AirNinja Scene")]
    public static void CreateAirNinjaSceneMenu()
    {
        CreateOrUpdateAirNinjaScene(true);
    }

    public static void CreateOrUpdateAirNinjaScene(bool switchToScene)
    {
        if (!File.Exists(FruitNinjaScenePath))
        {
            Debug.LogError("[AirNinjaSceneSetup] Source scene missing: " + FruitNinjaScenePath);
            return;
        }

        if (File.Exists(BgTexturePath))
        {
            TextureImporter ti = AssetImporter.GetAtPath(BgTexturePath) as TextureImporter;
            if (ti != null)
            {
                bool changed = false;
                if (ti.textureType != TextureImporterType.Default) { ti.textureType = TextureImporterType.Default; changed = true; }
                if (ti.wrapMode != TextureWrapMode.Clamp) { ti.wrapMode = TextureWrapMode.Clamp; changed = true; }
                if (ti.maxTextureSize < 2048) { ti.maxTextureSize = 2048; changed = true; }
                if (changed) ti.SaveAndReimport();
            }
        }

        Texture2D bgTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(BgTexturePath);
        Material bgMat = CreateOrUpdateBackgroundMaterial(bgTexture);

        bool createdFresh = false;
        if (!File.Exists(AirNinjaScenePath))
        {
            AssetDatabase.CopyAsset(FruitNinjaScenePath, AirNinjaScenePath);
            AssetDatabase.Refresh();
            createdFresh = true;
        }

        Scene activeBefore = SceneManager.GetActiveScene();
        bool alreadyActive = string.Equals(activeBefore.path, AirNinjaScenePath, System.StringComparison.OrdinalIgnoreCase);

        if (switchToScene && !alreadyActive)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene opened = EditorSceneManager.OpenScene(AirNinjaScenePath, OpenSceneMode.Single);
            ApplyAirNinjaAtmosphere(opened, bgTexture, bgMat);
            EditorSceneManager.SaveScene(opened);
        }
        else if (alreadyActive)
        {
            ApplyAirNinjaAtmosphere(activeBefore, bgTexture, bgMat);
            EditorSceneManager.SaveScene(activeBefore);
        }
        else
        {
            // Modify additively so we never disrupt whatever scene the user currently has open
            Scene airScene = EditorSceneManager.OpenScene(AirNinjaScenePath, OpenSceneMode.Additive);
            SceneManager.SetActiveScene(airScene);
            ApplyAirNinjaAtmosphere(airScene, bgTexture, bgMat);
            EditorSceneManager.SaveScene(airScene);
            if (activeBefore.IsValid() && activeBefore.isLoaded)
            {
                SceneManager.SetActiveScene(activeBefore);
            }
            EditorSceneManager.CloseScene(airScene, true);
        }

        EnsureBuildSettingsScenes();
        Debug.Log(createdFresh
            ? "[AirNinjaSceneSetup] Created AirNinja scene at " + AirNinjaScenePath
            : "[AirNinjaSceneSetup] Updated AirNinja scene at " + AirNinjaScenePath);
    }

    private static Material CreateOrUpdateBackgroundMaterial(Texture2D bgTex)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(BgMaterialPath);
        Shader unlitTex = Shader.Find("Unlit/Texture") ?? Shader.Find("Standard");
        if (mat == null)
        {
            mat = new Material(unlitTex);
            AssetDatabase.CreateAsset(mat, BgMaterialPath);
        }
        else if (mat.shader != unlitTex)
        {
            mat.shader = unlitTex;
        }

        if (bgTex != null)
        {
            mat.SetTexture("_MainTex", bgTex);
        }
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static void ApplyAirNinjaAtmosphere(Scene scene, Texture2D bgTexture, Material bgMat)
    {
        // Deep blue night sky lighting + subtle atmospheric fog
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.24f, 0.42f, 0.72f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.15f, 0.27f, 0.48f, 1f);
        RenderSettings.ambientGroundColor = new Color(0.10f, 0.14f, 0.24f, 1f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.08f, 0.14f, 0.28f, 1f);
        RenderSettings.fogStartDistance = 14f;
        RenderSettings.fogEndDistance = 48f;

        GameObject[] roots = scene.GetRootGameObjects();
        GameObject backgroundGo = FindRootByName(roots, "Background");
        GameObject mainCameraGo = FindRootByName(roots, "Main Camera");
        GameObject dirLightGo = FindRootByName(roots, "Directional Light");
        GameObject dojoAtmoGo = FindRootByName(roots, "Dojo Atmosphere");

        if (backgroundGo != null)
        {
            ConfigureBackgroundPlaceholder(backgroundGo, bgTexture, bgMat);
        }

        if (mainCameraGo != null)
        {
            Camera cam = mainCameraGo.GetComponent<Camera>();
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.06f, 0.12f, 0.24f, 1f);
            }

            PainterlyPostProcess post = mainCameraGo.GetComponent<PainterlyPostProcess>();
            if (post == null) post = mainCameraGo.AddComponent<PainterlyPostProcess>();
            post.ApplyNightSkyPreset();
            EditorUtility.SetDirty(mainCameraGo);
        }

        if (dirLightGo != null)
        {
            Light dl = dirLightGo.GetComponent<Light>();
            if (dl != null)
            {
                dl.color = new Color(0.65f, 0.80f, 1.00f, 1f);
                dl.intensity = 1.12f;
                dl.shadows = LightShadows.Soft;
                dl.shadowStrength = 0.45f;
            }
            dirLightGo.transform.rotation = Quaternion.Euler(46f, -22f, 0f);
            EditorUtility.SetDirty(dirLightGo);
        }

        if (dojoAtmoGo != null)
        {
            DojoAtmosphere atmo = dojoAtmoGo.GetComponent<DojoAtmosphere>();
            if (atmo != null)
            {
                atmo.ConfigureForNightSky();
                EditorUtility.SetDirty(dojoAtmoGo);
            }
        }

        // Convert / set left & right warm orange side lights
        Light leftOrange = FindOrCreateSideLight(scene, roots, "Dojo Lantern Light", "Left Orange Light",
            new Vector3(-12.5f, 0.5f, -2.5f), new Color(1.00f, 0.46f, 0.14f, 1f), 7.5f, 34f);
        Light rightOrange = FindOrCreateSideLight(scene, roots, "Rim Fill Light", "Right Orange Light",
            new Vector3(12.5f, 0.5f, -2.5f), new Color(1.00f, 0.46f, 0.14f, 1f), 7.5f, 34f);

        EditorUtility.SetDirty(leftOrange.gameObject);
        EditorUtility.SetDirty(rightOrange.gameObject);
    }

    private static void ConfigureBackgroundPlaceholder(GameObject bg, Texture2D bgTexture, Material bgMat)
    {
        MeshFilter mf = bg.GetComponent<MeshFilter>();
        if (mf != null)
        {
            GameObject tempQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Mesh quadMesh = tempQuad.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(tempQuad);
            if (quadMesh != null) mf.sharedMesh = quadMesh;
        }

        Collider oldCol = bg.GetComponent<Collider>();
        if (oldCol != null) Object.DestroyImmediate(oldCol);

        MeshRenderer mr = bg.GetComponent<MeshRenderer>();
        if (mr != null && bgMat != null)
        {
            mr.sharedMaterial = bgMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        bg.transform.position = new Vector3(0f, 0f, 9f);
        bg.transform.rotation = Quaternion.identity;
        bg.transform.localScale = new Vector3(74f, 41.5f, 1f);

        AirNinjaBackgroundPlaceholder placeholder = bg.GetComponent<AirNinjaBackgroundPlaceholder>();
        if (placeholder == null) placeholder = bg.AddComponent<AirNinjaBackgroundPlaceholder>();
        placeholder.SetBackgroundImage(bgTexture);
        EditorUtility.SetDirty(bg);
    }

    private static Light FindOrCreateSideLight(Scene scene, GameObject[] roots, string legacyName, string targetName,
        Vector3 pos, Color color, float intensity, float range)
    {
        GameObject go = FindRootByName(roots, targetName) ?? FindRootByName(roots, legacyName);
        if (go == null)
        {
            go = new GameObject(targetName);
            SceneManager.MoveGameObjectToScene(go, scene);
        }
        else
        {
            go.name = targetName;
        }

        Light light = go.GetComponent<Light>();
        if (light == null) light = go.AddComponent<Light>();

        light.type = LightType.Point;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        light.shadows = LightShadows.None;
        go.transform.position = pos;
        return light;
    }

    private static GameObject FindRootByName(GameObject[] roots, string name)
    {
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i].name == name) return roots[i];
        }
        return null;
    }

    private static void EnsureBuildSettingsScenes()
    {
        var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        bool dirty = false;

        if (File.Exists(FruitNinjaScenePath) && !ContainsScene(list, FruitNinjaScenePath))
        {
            list.Add(new EditorBuildSettingsScene(FruitNinjaScenePath, true));
            dirty = true;
        }
        if (File.Exists(AirNinjaScenePath) && !ContainsScene(list, AirNinjaScenePath))
        {
            list.Add(new EditorBuildSettingsScene(AirNinjaScenePath, true));
            dirty = true;
        }

        if (dirty)
        {
            EditorBuildSettings.scenes = list.ToArray();
        }
    }

    private static bool ContainsScene(List<EditorBuildSettingsScene> scenes, string path)
    {
        for (int i = 0; i < scenes.Count; i++)
        {
            if (string.Equals(scenes[i].path, path, System.StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}
