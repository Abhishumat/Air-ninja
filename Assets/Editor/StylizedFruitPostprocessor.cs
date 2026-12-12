#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Configures imported stylized low-poly fruit OBJs for crisp flat-shaded facets,
/// smooth crack-free ink outlines (UV4), and automatic material slot binding.
/// </summary>
public class StylizedFruitPostprocessor : AssetPostprocessor
{
    private const string TargetFolder = "Assets/Resources/StylizedFruits/";

    private void OnPreprocessModel()
    {
        if (!assetPath.Replace('\\', '/').StartsWith(TargetFolder)) return;

        ModelImporter importer = (ModelImporter)assetImporter;
        importer.isReadable = true;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.CalculateMikk;
        importer.weldVertices = true;
        importer.meshCompression = ModelImporterMeshCompression.Off;
        importer.importAnimation = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
    }

    private Material OnAssignMaterialModel(Material material, Renderer renderer)
    {
        if (!assetPath.Replace('\\', '/').StartsWith(TargetFolder)) return null;

        string matPath = Path.Combine("Assets/Materials", material.name + ".mat").Replace('\\', '/');
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        return existing != null ? existing : null;
    }

    private void OnPostprocessModel(GameObject root)
    {
        if (!assetPath.Replace('\\', '/').StartsWith(TargetFolder)) return;

        MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
        foreach (MeshFilter mf in filters)
        {
            if (mf.sharedMesh != null)
            {
                StylizedMeshUtility.BakeSmoothOutlineNormals(mf.sharedMesh);
            }
        }
    }
}
#endif
