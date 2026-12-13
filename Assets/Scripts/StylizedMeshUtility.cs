using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Mesh helpers for stylized low-poly rendering: computes averaged smooth normals
/// into UV4 (TEXCOORD3) so inverted-hull ink outlines never crack along flat-shaded edges.
/// </summary>
public static class StylizedMeshUtility
{
    private static readonly HashSet<Mesh> BakedMeshes = new HashSet<Mesh>();

    public static void ForgetMesh(Mesh mesh)
    {
        if (mesh != null)
        {
            BakedMeshes.Remove(mesh);
        }
    }

    public static void BakeSmoothOutlineNormals(Mesh mesh)
    {
        if (mesh == null || !mesh.isReadable) return;
        if (!BakedMeshes.Add(mesh)) return;

        Vector3[] verts = mesh.vertices;
        Vector3[] normals = mesh.normals;
        if (verts == null || normals == null || verts.Length == 0 || normals.Length != verts.Length)
        {
            return;
        }

        var accum = new Dictionary<Vector3Int, Vector3>(verts.Length);
        var keys = new Vector3Int[verts.Length];

        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 v = verts[i];
            Vector3Int k = new Vector3Int(
                Mathf.RoundToInt(v.x * 10000f),
                Mathf.RoundToInt(v.y * 10000f),
                Mathf.RoundToInt(v.z * 10000f)
            );
            keys[i] = k;

            if (accum.TryGetValue(k, out Vector3 sum))
            {
                accum[k] = sum + normals[i];
            }
            else
            {
                accum[k] = normals[i];
            }
        }

        var smoothNormals = new List<Vector3>(verts.Length);
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 avg = accum[keys[i]];
            smoothNormals.Add(avg.sqrMagnitude > 1e-6f ? avg.normalized : normals[i]);
        }

        mesh.SetUVs(3, smoothNormals);
    }
}
