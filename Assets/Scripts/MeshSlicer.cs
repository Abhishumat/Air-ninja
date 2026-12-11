using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runtime & Editor mesh slicer that cuts any closed 3D mesh along a plane,
/// preserving all submeshes/materials and generating a cap submesh for the sliced flesh.
/// </summary>
public static class MeshSlicer
{
    private struct VertexData
    {
        public Vector3 pos;
        public Vector3 normal;
        public Vector2 uv;
    }

    private class MeshBuilder
    {
        public readonly List<Vector3> verts = new List<Vector3>();
        public readonly List<Vector3> normals = new List<Vector3>();
        public readonly List<Vector2> uvs = new List<Vector2>();
        public readonly List<List<int>> submeshes = new List<List<int>>();

        public void EnsureSubmeshes(int count)
        {
            while (submeshes.Count < count)
                submeshes.Add(new List<int>());
        }

        public int AddVertex(VertexData v)
        {
            int idx = verts.Count;
            verts.Add(v.pos);
            normals.Add(v.normal);
            uvs.Add(v.uv);
            return idx;
        }

        public void AddTriangle(int submesh, VertexData a, VertexData b, VertexData c)
        {
            EnsureSubmeshes(submesh + 1);
            int ia = AddVertex(a);
            int ib = AddVertex(b);
            int ic = AddVertex(c);
            submeshes[submesh].Add(ia);
            submeshes[submesh].Add(ib);
            submeshes[submesh].Add(ic);
        }

        public Mesh ToMesh(string name)
        {
            Mesh m = new Mesh { name = name };
            if (verts.Count > 65535)
                m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

            m.SetVertices(verts);
            m.SetNormals(normals);
            m.SetUVs(0, uvs);
            m.subMeshCount = submeshes.Count;
            for (int i = 0; i < submeshes.Count; i++)
            {
                m.SetTriangles(submeshes[i], i, true);
            }
            m.RecalculateBounds();
            return m;
        }
    }

    /// <summary>
    /// Extracts a single centered, normalized mesh (and its material list) from any imported OBJ/FBX GameObject.
    /// </summary>
    public static Mesh ExtractNormalizedMesh(GameObject modelPrefab, float targetExtent, out Material[] materials)
    {
        MeshFilter[] filters = modelPrefab.GetComponentsInChildren<MeshFilter>(true);
        var matList = new List<Material>();
        var combineMeshes = new List<CombineInstance>();

        Matrix4x4 rootInv = modelPrefab.transform.worldToLocalMatrix;

        // First compute combined bounds
        Bounds totalBounds = new Bounds();
        bool hasBounds = false;

        foreach (MeshFilter mf in filters)
        {
            if (mf.sharedMesh == null) continue;
            Matrix4x4 mtx = rootInv * mf.transform.localToWorldMatrix;
            Vector3[] v = mf.sharedMesh.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 wp = mtx.MultiplyPoint3x4(v[i]);
                if (!hasBounds)
                {
                    totalBounds = new Bounds(wp, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    totalBounds.Encapsulate(wp);
                }
            }
        }

        if (!hasBounds)
        {
            materials = new Material[0];
            return new Mesh();
        }

        float maxDim = Mathf.Max(totalBounds.size.x, Mathf.Max(totalBounds.size.y, totalBounds.size.z));
        float scale = (maxDim > 0.0001f) ? (targetExtent / maxDim) : 1f;
        Vector3 center = totalBounds.center;

        var finalBuilder = new MeshBuilder();

        foreach (MeshFilter mf in filters)
        {
            if (mf.sharedMesh == null) continue;
            Mesh src = mf.sharedMesh;
            MeshRenderer mr = mf.GetComponent<MeshRenderer>();
            Material[] srcMats = mr != null ? mr.sharedMaterials : new Material[0];

            Matrix4x4 mtx = rootInv * mf.transform.localToWorldMatrix;
            Vector3[] sVerts = src.vertices;
            Vector3[] sNorms = src.normals.Length == sVerts.Length ? src.normals : null;
            Vector2[] sUvs = src.uv.Length == sVerts.Length ? src.uv : null;

            for (int sm = 0; sm < src.subMeshCount; sm++)
            {
                Material mat = sm < srcMats.Length ? srcMats[sm] : null;
                int targetSubmesh = matList.Count;
                matList.Add(mat);

                int[] tris = src.GetTriangles(sm);
                for (int t = 0; t < tris.Length; t += 3)
                {
                    VertexData a = ReadVertex(tris[t], mtx, center, scale, sVerts, sNorms, sUvs);
                    VertexData b = ReadVertex(tris[t + 1], mtx, center, scale, sVerts, sNorms, sUvs);
                    VertexData c = ReadVertex(tris[t + 2], mtx, center, scale, sVerts, sNorms, sUvs);
                    finalBuilder.AddTriangle(targetSubmesh, a, b, c);
                }
            }
        }

        materials = matList.ToArray();
        Mesh result = finalBuilder.ToMesh(modelPrefab.name + "_Normalized");
        if (result.normals.Length == 0) result.RecalculateNormals();
        return result;
    }

    private static VertexData ReadVertex(int idx, Matrix4x4 mtx, Vector3 center, float scale,
        Vector3[] verts, Vector3[] norms, Vector2[] uvs)
    {
        Vector3 p = (mtx.MultiplyPoint3x4(verts[idx]) - center) * scale;
        Vector3 n = norms != null ? mtx.MultiplyVector(norms[idx]).normalized : Vector3.up;
        Vector2 uv = uvs != null ? uvs[idx] : Vector2.zero;
        return new VertexData { pos = p, normal = n, uv = uv };
    }

    /// <summary>
    /// Slices a mesh by a plane (planeNormal, planePoint) into topMesh and bottomMesh,
    /// adding a cap submesh at index `source.subMeshCount` for the exposed interior.
    /// </summary>
    public static void Slice(Mesh source, Vector3 planeNormal, Vector3 planePoint,
        out Mesh topMesh, out Mesh bottomMesh)
    {
        Vector3 nrm = planeNormal.normalized;
        Plane plane = new Plane(nrm, planePoint);

        var top = new MeshBuilder();
        var bot = new MeshBuilder();
        int origSubCount = source.subMeshCount;
        top.EnsureSubmeshes(origSubCount + 1);
        bot.EnsureSubmeshes(origSubCount + 1);

        Vector3[] verts = source.vertices;
        Vector3[] norms = source.normals.Length == verts.Length ? source.normals : null;
        Vector2[] uvs = source.uv.Length == verts.Length ? source.uv : null;

        var capEdges = new List<(Vector3 a, Vector3 b)>();

        for (int sm = 0; sm < origSubCount; sm++)
        {
            int[] tris = source.GetTriangles(sm);
            for (int i = 0; i < tris.Length; i += 3)
            {
                VertexData v0 = MakeVD(tris[i], verts, norms, uvs);
                VertexData v1 = MakeVD(tris[i + 1], verts, norms, uvs);
                VertexData v2 = MakeVD(tris[i + 2], verts, norms, uvs);

                bool s0 = plane.GetSide(v0.pos);
                bool s1 = plane.GetSide(v1.pos);
                bool s2 = plane.GetSide(v2.pos);

                if (s0 && s1 && s2)
                {
                    top.AddTriangle(sm, v0, v1, v2);
                }
                else if (!s0 && !s1 && !s2)
                {
                    bot.AddTriangle(sm, v0, v1, v2);
                }
                else
                {
                    ClipTriangle(sm, plane, v0, v1, v2, s0, s1, s2, top, bot, capEdges);
                }
            }
        }

        BuildCap(origSubCount, nrm, planePoint, capEdges, top, bot);

        topMesh = top.ToMesh(source.name + "_TopHalf");
        bottomMesh = bot.ToMesh(source.name + "_BottomHalf");
    }

    private static VertexData MakeVD(int idx, Vector3[] verts, Vector3[] norms, Vector2[] uvs)
    {
        return new VertexData
        {
            pos = verts[idx],
            normal = norms != null ? norms[idx] : Vector3.up,
            uv = uvs != null ? uvs[idx] : Vector2.zero
        };
    }

    private static void ClipTriangle(int submesh, Plane plane,
        VertexData v0, VertexData v1, VertexData v2,
        bool s0, bool s1, bool s2,
        MeshBuilder top, MeshBuilder bot,
        List<(Vector3, Vector3)> capEdges)
    {
        // Rotate vertices so solo vertex is at index 0
        VertexData solo, a, b;
        bool soloTop;
        if (s0 != s1 && s0 != s2)
        {
            solo = v0; a = v1; b = v2; soloTop = s0;
        }
        else if (s1 != s0 && s1 != s2)
        {
            solo = v1; a = v2; b = v0; soloTop = s1;
        }
        else
        {
            solo = v2; a = v0; b = v1; soloTop = s2;
        }

        VertexData iA = Intersect(plane, solo, a);
        VertexData iB = Intersect(plane, solo, b);

        if (soloTop)
        {
            top.AddTriangle(submesh, solo, iA, iB);
            bot.AddTriangle(submesh, iA, a, b);
            bot.AddTriangle(submesh, iA, b, iB);
            capEdges.Add((iB.pos, iA.pos));
        }
        else
        {
            bot.AddTriangle(submesh, solo, iA, iB);
            top.AddTriangle(submesh, iA, a, b);
            top.AddTriangle(submesh, iA, b, iB);
            capEdges.Add((iA.pos, iB.pos));
        }
    }

    private static VertexData Intersect(Plane plane, VertexData p1, VertexData p2)
    {
        float d1 = plane.GetDistanceToPoint(p1.pos);
        float d2 = plane.GetDistanceToPoint(p2.pos);
        float denom = d1 - d2;
        float t = Mathf.Abs(denom) > 1e-6f ? Mathf.Clamp01(d1 / denom) : 0.5f;

        return new VertexData
        {
            pos = Vector3.Lerp(p1.pos, p2.pos, t),
            normal = Vector3.Slerp(p1.normal, p2.normal, t).normalized,
            uv = Vector2.Lerp(p1.uv, p2.uv, t)
        };
    }

    private static void BuildCap(int capSubmesh, Vector3 nrm, Vector3 planePoint,
        List<(Vector3 a, Vector3 b)> edges, MeshBuilder top, MeshBuilder bot)
    {
        if (edges.Count < 3) return;

        // Compute tangent basis on the cut plane for planar UVs
        Vector3 tangent = Vector3.Cross(nrm, Mathf.Abs(nrm.y) < 0.9f ? Vector3.up : Vector3.forward).normalized;
        Vector3 bitangent = Vector3.Cross(nrm, tangent).normalized;

        Vector3 centroid = Vector3.zero;
        for (int i = 0; i < edges.Count; i++)
        {
            centroid += edges[i].a + edges[i].b;
        }
        centroid /= (edges.Count * 2f);

        float maxRad = 0.001f;
        for (int i = 0; i < edges.Count; i++)
        {
            maxRad = Mathf.Max(maxRad, Vector3.Distance(edges[i].a, centroid));
        }

        Vector2 PlanarUV(Vector3 p)
        {
            Vector3 d = (p - centroid) / (maxRad * 2f);
            return new Vector2(Vector3.Dot(d, tangent) + 0.5f, Vector3.Dot(d, bitangent) + 0.5f);
        }

        VertexData topCenter = new VertexData { pos = centroid, normal = -nrm, uv = new Vector2(0.5f, 0.5f) };
        VertexData botCenter = new VertexData { pos = centroid, normal = nrm, uv = new Vector2(0.5f, 0.5f) };

        for (int i = 0; i < edges.Count; i++)
        {
            Vector3 pA = edges[i].a;
            Vector3 pB = edges[i].b;

            // Ensure consistent winding for top (-nrm) and bottom (+nrm)
            Vector3 cross = Vector3.Cross(pA - centroid, pB - centroid);
            bool sameDir = Vector3.Dot(cross, nrm) >= 0f;

            VertexData vaTop = new VertexData { pos = pA, normal = -nrm, uv = PlanarUV(pA) };
            VertexData vbTop = new VertexData { pos = pB, normal = -nrm, uv = PlanarUV(pB) };
            VertexData vaBot = new VertexData { pos = pA, normal = nrm, uv = PlanarUV(pA) };
            VertexData vbBot = new VertexData { pos = pB, normal = nrm, uv = PlanarUV(pB) };

            if (sameDir)
            {
                top.AddTriangle(capSubmesh, topCenter, vbTop, vaTop);
                bot.AddTriangle(capSubmesh, botCenter, vaBot, vbBot);
            }
            else
            {
                top.AddTriangle(capSubmesh, topCenter, vaTop, vbTop);
                bot.AddTriangle(capSubmesh, botCenter, vbBot, vaBot);
            }
        }
    }
}
