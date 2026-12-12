#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class StylizedFruitVerifier
{
    private struct CutTest
    {
        public string prefabName;
        public Vector3 cutDir;
        public float offset;
    }

    public static void RunBatchVerification()
    {
        try
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            // 1. Setup/refresh all 10 prefabs & wire Spawner in FruitNinja.unity
            StylizedFruitSetup.SetupAllTenFruitsAndWireScene();

            // 2. Verify shader compiles cleanly
            Shader shader = Shader.Find("FruitNinja/StylizedFruit");
            if (shader == null)
                throw new Exception("Shader 'FruitNinja/StylizedFruit' not found!");

            int msgCount = ShaderUtil.GetShaderMessageCount(shader);
            for (int i = 0; i < msgCount; i++)
            {
                var msg = ShaderUtil.GetShaderMessages(shader)[i];
                if (msg.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                {
                    throw new Exception($"Shader error in StylizedFruit.shader: {msg.message} (line {msg.line})");
                }
            }
            Debug.Log($"[Verifier] StylizedFruit shader verified ({msgCount} messages, 0 errors).");

            // 3. Open scene and verify Spawner has all 10 fruits
            EditorSceneManager.OpenScene("Assets/Scenes/FruitNinja.unity", OpenSceneMode.Single);
            Spawner spawner = UnityEngine.Object.FindAnyObjectByType<Spawner>();
            if (spawner == null || spawner.fruitPrefabs == null || spawner.fruitPrefabs.Length != 10)
            {
                throw new Exception($"Expected 10 fruitPrefabs on Spawner, found {(spawner?.fruitPrefabs?.Length ?? 0)}");
            }
            Debug.Log($"[Verifier] Spawner verified with {spawner.fruitPrefabs.Length} fruit prefabs.");

            // 4. Render Whole 10-fruit showcase (2 rows of 5)
            var spawned = new List<GameObject>();
            for (int i = 0; i < spawner.fruitPrefabs.Length; i++)
            {
                GameObject prefab = spawner.fruitPrefabs[i];
                int row = i / 5;
                int col = i % 5;
                float x = (col - 2) * 3.1f;
                float y = row == 0 ? 2.1f : -1.8f;

                GameObject wholeGo = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                wholeGo.name = "Verify_Whole_" + prefab.name;
                wholeGo.transform.position = new Vector3(x, y, 0f);
                wholeGo.transform.rotation = Quaternion.Euler(14f, -24f, 6f);
                Fruit wf = wholeGo.GetComponent<Fruit>();
                wf.ApplyEnhancedVisuals();
                ValidateFruitVisuals(wholeGo, false);
                spawned.Add(wholeGo);
            }

            CaptureCamera("C:/Users/singh/.gemini/antigravity/brain/9ffcb889-9acf-4ffd-ab38-575daea1e9dd/scratch/unity_10fruits_whole.png");
            foreach (var go in spawned) UnityEngine.Object.DestroyImmediate(go);
            spawned.Clear();

            // 5. Test dynamic cutting (horizontal, vertical, diagonal, 1/3rd off-center) across all 10 fruits
            CutTest[] cutTests =
            {
                new CutTest { prefabName = "Apple",      cutDir = Vector3.right,                  offset = 0.0f  }, // Horizontal center
                new CutTest { prefabName = "Watermelon", cutDir = Vector3.right,                  offset = 0.34f }, // Horizontal 1/3rd!
                new CutTest { prefabName = "Kiwi",       cutDir = new Vector3(1f, 1f, 0f),        offset = 0.0f  }, // Diagonal center
                new CutTest { prefabName = "Orange",     cutDir = Vector3.up,                     offset = 0.0f  }, // Vertical center
                new CutTest { prefabName = "Lemon",      cutDir = Vector3.right,                  offset = -0.32f}, // Horizontal 1/3rd!
                new CutTest { prefabName = "Banana",     cutDir = Vector3.right,                  offset = 0.0f  }, // Horizontal banana cut
                new CutTest { prefabName = "Mango",      cutDir = new Vector3(1f, -0.8f, 0f),     offset = 0.34f }, // Diagonal 1/3rd!
                new CutTest { prefabName = "Strawberry", cutDir = Vector3.up,                     offset = 0.0f  }, // Vertical center
                new CutTest { prefabName = "Pineapple",  cutDir = new Vector3(1f, 0.35f, 0f),     offset = 0.0f  }, // Diagonal cut
                new CutTest { prefabName = "Pear",       cutDir = Vector3.right,                  offset = 0.32f }, // Horizontal 1/3rd!
            };

            for (int i = 0; i < cutTests.Length; i++)
            {
                CutTest ct = cutTests[i];
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{ct.prefabName}.prefab");
                int row = i / 5;
                int col = i % 5;
                float x = (col - 2) * 3.1f;
                float y = row == 0 ? 2.1f : -1.8f;

                GameObject cutGo = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                cutGo.name = "Verify_Cut_" + ct.prefabName;
                cutGo.transform.position = new Vector3(x, y, 0f);
                // Give each fruit a realistic 3D tumble rotation before cutting
                cutGo.transform.rotation = Quaternion.Euler(18f, -20f + i * 11f, -12f + i * 5f);

                Fruit f = cutGo.GetComponent<Fruit>();
                f.ApplyEnhancedVisuals();
                if (!f.SliceDynamicForPreview(ct.cutDir, ct.offset))
                {
                    throw new Exception($"SliceDynamicForPreview failed for {ct.prefabName}");
                }

                // Separate halves along cut normal & tilt slightly toward camera so caps are visible
                Vector3 cutDir = ct.cutDir.normalized;
                Vector3 worldNormal = new Vector3(-cutDir.y, cutDir.x, 0f).normalized;
                Rigidbody[] halves = f.sliced.GetComponentsInChildren<Rigidbody>(true);
                if (halves.Length >= 2)
                {
                    halves[0].transform.position += worldNormal * 0.42f;
                    halves[1].transform.position -= worldNormal * 0.42f;
                    halves[0].transform.RotateAround(halves[0].transform.position, cutDir, 36f);
                    halves[1].transform.RotateAround(halves[1].transform.position, cutDir, -36f);
                }

                ValidateFruitVisuals(cutGo, true);
                spawned.Add(cutGo);
            }

            CaptureCamera("C:/Users/singh/.gemini/antigravity/brain/9ffcb889-9acf-4ffd-ab38-575daea1e9dd/scratch/unity_10fruits_cuts.png");
            foreach (var go in spawned) UnityEngine.Object.DestroyImmediate(go);

            Debug.Log("[Verifier] ALL 10 FRUITS & DYNAMIC CUT CHECKS PASSED!");
        }
        catch (Exception ex)
        {
            Debug.LogError("[Verifier] FAILED: " + ex);
            EditorApplication.Exit(1);
        }
    }

    private static void CaptureCamera(string outPath)
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        int w = 1600, h = 900;
        RenderTexture rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();

        RenderTexture.active = rt;
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();

        cam.targetTexture = null;
        RenderTexture.active = null;
        UnityEngine.Object.DestroyImmediate(rt);

        File.WriteAllBytes(outPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        Debug.Log("[Verifier] Saved render to " + outPath);
    }

    private static void ValidateFruitVisuals(GameObject go, bool checkSliced)
    {
        Fruit f = go.GetComponent<Fruit>();
        GameObject target = checkSliced ? f.sliced : f.whole;
        MeshFilter[] filters = target.GetComponentsInChildren<MeshFilter>(false);
        if (filters.Length == 0) throw new Exception($"No active MeshFilters on {go.name}");

        foreach (MeshFilter mf in filters)
        {
            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            if (mr == null || !mr.enabled) continue;
            if (mf.sharedMesh == null) throw new Exception($"Null mesh on {go.name}/{mf.name}");

            var uv4 = new List<Vector3>();
            mf.sharedMesh.GetUVs(3, uv4);
            if (uv4.Count != mf.sharedMesh.vertexCount)
                throw new Exception($"Missing UV4 smooth normals on {go.name}/{mf.name}: {uv4.Count} vs {mf.sharedMesh.vertexCount}");

            Material[] mats = mr.sharedMaterials;
            if (mats.Length < mf.sharedMesh.subMeshCount)
                throw new Exception($"Material count mismatch on {go.name}/{mf.name}");
            if (checkSliced && mf.sharedMesh.subMeshCount < 2)
                throw new Exception($"Expected >= 2 submeshes on sliced half {go.name}/{mf.name}, got {mf.sharedMesh.subMeshCount}");

            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null || mats[i].shader == null || mats[i].shader.name == "Hidden/InternalErrorShader")
                    throw new Exception($"Invalid material/shader at slot {i} on {go.name}/{mf.name}");
            }
            Debug.Log($"[Verifier] OK {go.name}/{mf.name}: tris={mf.sharedMesh.triangles.Length/3}, submeshes={mf.sharedMesh.subMeshCount}, uv4={uv4.Count}");
        }
    }
}
#endif
