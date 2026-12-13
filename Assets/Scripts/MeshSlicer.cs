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
        public readonly List<Vector3> verts = new List<Vector3>(256);
        public readonly List<Vector3> normals = new List<Vector3>(256);
        public readonly List<Vector2> uvs = new List<Vector2>(256);
        public readonly List<List<int>> submeshes = new List<List<int>>(4);

        public void Reset()
        {
            verts.Clear();
            normals.Clear();
            uvs.Clear();
            for (int i = 0; i < submeshes.Count; i++)
            {
                submeshes[i].Clear();
            }
        }

        public void EnsureSubmeshes(int count)
        {
            while (submeshes.Count < count)
                submeshes.Add(new List<int>(256));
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

        public Mesh ToMesh(string name, int activeSubmeshCount = -1)
        {
            Mesh m = new Mesh { name = name };
            if (verts.Count > 65535)
                m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

            int count = activeSubmeshCount > 0 ? Mathf.Min(activeSubmeshCount, submeshes.Count) : submeshes.Count;
            m.SetVertices(verts);
            m.SetNormals(normals);
            m.SetUVs(0, uvs);
            m.subMeshCount = count;
            for (int i = 0; i < count; i++)
            {
                m.SetTriangles(submeshes[i], i, true);
            }
            m.RecalculateBounds();
            return m;
        }
    }

    private static readonly MeshBuilder SharedTopBuilder = new MeshBuilder();
    private static readonly MeshBuilder SharedBotBuilder = new MeshBuilder();
    private static readonly List<(Vector3 a, Vector3 b)> SharedCapEdges = new List<(Vector3 a, Vector3 b)>(64);
    private static readonly List<Vector3> SharedSrcVerts = new List<Vector3>(512);
    private static readonly List<Vector3> SharedSrcNorms = new List<Vector3>(512);
    private static readonly List<Vector2> SharedSrcUvs = new List<Vector2>(512);
    private static readonly List<int> SharedSrcTris = new List<int>(1024);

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

        MeshBuilder top = SharedTopBuilder;
        MeshBuilder bot = SharedBotBuilder;
        top.Reset();
        bot.Reset();
        int origSubCount = source.subMeshCount;
        int totalSubmeshes = origSubCount + 1;
        top.EnsureSubmeshes(totalSubmeshes);
        bot.EnsureSubmeshes(totalSubmeshes);

        source.GetVertices(SharedSrcVerts);
        source.GetNormals(SharedSrcNorms);
        source.GetUVs(0, SharedSrcUvs);
        bool hasNorms = SharedSrcNorms.Count == SharedSrcVerts.Count;
        bool hasUvs = SharedSrcUvs.Count == SharedSrcVerts.Count;

        SharedCapEdges.Clear();

        for (int sm = 0; sm < origSubCount; sm++)
        {
            source.GetTriangles(SharedSrcTris, sm);
            for (int i = 0; i < SharedSrcTris.Count; i += 3)
            {
                VertexData v0 = MakeVD(SharedSrcTris[i], SharedSrcVerts, hasNorms ? SharedSrcNorms : null, hasUvs ? SharedSrcUvs : null);
                VertexData v1 = MakeVD(SharedSrcTris[i + 1], SharedSrcVerts, hasNorms ? SharedSrcNorms : null, hasUvs ? SharedSrcUvs : null);
                VertexData v2 = MakeVD(SharedSrcTris[i + 2], SharedSrcVerts, hasNorms ? SharedSrcNorms : null, hasUvs ? SharedSrcUvs : null);

                bool s0 = plane.GetDistanceToPoint(v0.pos) >= -1e-5f;
                bool s1 = plane.GetDistanceToPoint(v1.pos) >= -1e-5f;
                bool s2 = plane.GetDistanceToPoint(v2.pos) >= -1e-5f;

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
                    ClipTriangle(sm, plane, v0, v1, v2, s0, s1, s2, top, bot, SharedCapEdges);
                }
            }
        }

        BuildCap(origSubCount, nrm, planePoint, SharedCapEdges, top, bot);

        topMesh = top.ToMesh(source.name + "_TopHalf", totalSubmeshes);
        bottomMesh = bot.ToMesh(source.name + "_BottomHalf", totalSubmeshes);
    }

    private static VertexData MakeVD(int idx, List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs)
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

        // Compute tangent basis on the cut plane for 2D triangulation and planar UVs
        Vector3 tangent = Vector3.Cross(nrm, Mathf.Abs(nrm.y) < 0.9f ? Vector3.up : Vector3.forward).normalized;
        Vector3 bitangent = Vector3.Cross(nrm, tangent).normalized;

        List<List<Vector3>> loops = StitchCapLoops(edges, planePoint, tangent, bitangent);
        if (loops.Count == 0)
        {
            BuildCapCentroidFallback(capSubmesh, nrm, tangent, bitangent, edges, top, bot);
            return;
        }

        // Compute planar UV bounds from the primary (largest) loop so oval/off-center cuts map cleanly
        List<Vector3> primaryLoop = loops[0];
        float bestArea = 0f;
        for (int l = 0; l < loops.Count; l++)
        {
            float a = Mathf.Abs(PolygonArea2D(loops[l], planePoint, tangent, bitangent));
            if (a > bestArea)
            {
                bestArea = a;
                primaryLoop = loops[l];
            }
        }

        float minU = float.MaxValue, maxU = float.MinValue;
        float minV = float.MaxValue, maxV = float.MinValue;
        for (int i = 0; i < primaryLoop.Count; i++)
        {
            Vector3 d = primaryLoop[i] - planePoint;
            float u = Vector3.Dot(d, tangent);
            float v = Vector3.Dot(d, bitangent);
            if (u < minU) minU = u;
            if (u > maxU) maxU = u;
            if (v < minV) minV = v;
            if (v > maxV) maxV = v;
        }

        float cx = (minU + maxU) * 0.5f;
        float cy = (minV + maxV) * 0.5f;
        float rx = Mathf.Max(0.001f, (maxU - minU) * 0.5f);
        float ry = Mathf.Max(0.001f, (maxV - minV) * 0.5f);

        Vector2 PlanarUV(Vector3 p)
        {
            Vector3 d = p - planePoint;
            float u = 0.5f + ((Vector3.Dot(d, tangent) - cx) / rx) * 0.465f;
            float v = 0.5f + ((Vector3.Dot(d, bitangent) - cy) / ry) * 0.465f;
            return new Vector2(Mathf.Clamp(u, 0.02f, 0.98f), Mathf.Clamp(v, 0.02f, 0.98f));
        }

        for (int l = 0; l < loops.Count; l++)
        {
            List<Vector3> loop = loops[l];
            if (loop.Count < 3) continue;

            List<(Vector3 a, Vector3 b, Vector3 c)> capTris = EarClip2D(loop, planePoint, tangent, bitangent);
            for (int t = 0; t < capTris.Count; t++)
            {
                Vector3 pa = capTris[t].a;
                Vector3 pb = capTris[t].b;
                Vector3 pc = capTris[t].c;

                Vector3 faceN = Vector3.Cross(pb - pa, pc - pa);
                if (faceN.sqrMagnitude < 1e-10f) continue;

                // Top cap faces -nrm; bottom cap faces +nrm
                if (Vector3.Dot(faceN, nrm) > 0f)
                {
                    (pb, pc) = (pc, pb);
                }

                VertexData vaTop = new VertexData { pos = pa, normal = -nrm, uv = PlanarUV(pa) };
                VertexData vbTop = new VertexData { pos = pb, normal = -nrm, uv = PlanarUV(pb) };
                VertexData vcTop = new VertexData { pos = pc, normal = -nrm, uv = PlanarUV(pc) };
                top.AddTriangle(capSubmesh, vaTop, vbTop, vcTop);

                VertexData vaBot = new VertexData { pos = pa, normal = nrm, uv = PlanarUV(pa) };
                VertexData vbBot = new VertexData { pos = pc, normal = nrm, uv = PlanarUV(pc) };
                VertexData vcBot = new VertexData { pos = pb, normal = nrm, uv = PlanarUV(pb) };
                bot.AddTriangle(capSubmesh, vaBot, vbBot, vcBot);
            }
        }
    }

    private static List<List<Vector3>> StitchCapLoops(List<(Vector3 a, Vector3 b)> edges, Vector3 origin, Vector3 tangent, Vector3 bitangent)
    {
        Vector2Int Quantize(Vector3 p)
        {
            Vector3 d = p - origin;
            return new Vector2Int(
                Mathf.RoundToInt(Vector3.Dot(d, tangent) * 2000f),
                Mathf.RoundToInt(Vector3.Dot(d, bitangent) * 2000f)
            );
        }

        var adj = new Dictionary<Vector2Int, List<Vector2Int>>();
        var posMap = new Dictionary<Vector2Int, Vector3>();

        for (int i = 0; i < edges.Count; i++)
        {
            Vector2Int ka = Quantize(edges[i].a);
            Vector2Int kb = Quantize(edges[i].b);
            if (ka == kb) continue;

            if (!posMap.ContainsKey(ka)) posMap[ka] = edges[i].a;
            if (!posMap.ContainsKey(kb)) posMap[kb] = edges[i].b;

            if (!adj.TryGetValue(ka, out List<Vector2Int> la)) adj[ka] = la = new List<Vector2Int>(2);
            if (!adj.TryGetValue(kb, out List<Vector2Int> lb)) adj[kb] = lb = new List<Vector2Int>(2);
            la.Add(kb);
            lb.Add(ka);
        }

        var usedEdges = new HashSet<(Vector2Int, Vector2Int)>();
        var loops = new List<List<Vector3>>();

        (Vector2Int, Vector2Int) EdgeKey(Vector2Int u, Vector2Int v)
        {
            if (u.x < v.x || (u.x == v.x && u.y <= v.y)) return (u, v);
            return (v, u);
        }

        foreach (var kv in adj)
        {
            Vector2Int start = kv.Key;
            List<Vector2Int> nbs = kv.Value;
            for (int i = 0; i < nbs.Count; i++)
            {
                Vector2Int nxt = nbs[i];
                var ek = EdgeKey(start, nxt);
                if (usedEdges.Contains(ek)) continue;

                var loopKeys = new List<Vector2Int> { start };
                Vector2Int prev = start;
                Vector2Int cur = nxt;
                usedEdges.Add(ek);

                int guard = edges.Count + 8;
                while (guard-- > 0)
                {
                    loopKeys.Add(cur);
                    if (cur == start) break;

                    if (!adj.TryGetValue(cur, out List<Vector2Int> curNbs)) break;
                    Vector2Int nextNode = cur;
                    bool found = false;
                    for (int j = 0; j < curNbs.Count; j++)
                    {
                        Vector2Int cand = curNbs[j];
                        if (cand == prev) continue;
                        var cek = EdgeKey(cur, cand);
                        if (!usedEdges.Contains(cek))
                        {
                            usedEdges.Add(cek);
                            nextNode = cand;
                            found = true;
                            break;
                        }
                    }
                    if (!found) break;
                    prev = cur;
                    cur = nextNode;
                }

                if (loopKeys.Count >= 4 && loopKeys[loopKeys.Count - 1] == start)
                {
                    var pts = new List<Vector3>(loopKeys.Count - 1);
                    for (int k = 0; k < loopKeys.Count - 1; k++)
                    {
                        pts.Add(posMap[loopKeys[k]]);
                    }
                    loops.Add(pts);
                }
            }
        }

        return loops;
    }

    private static float PolygonArea2D(List<Vector3> pts, Vector3 origin, Vector3 tangent, Vector3 bitangent)
    {
        float area = 0f;
        int n = pts.Count;
        for (int i = 0; i < n; i++)
        {
            Vector3 d1 = pts[i] - origin;
            Vector3 d2 = pts[(i + 1) % n] - origin;
            float x1 = Vector3.Dot(d1, tangent), y1 = Vector3.Dot(d1, bitangent);
            float x2 = Vector3.Dot(d2, tangent), y2 = Vector3.Dot(d2, bitangent);
            area += x1 * y2 - x2 * y1;
        }
        return area * 0.5f;
    }

    private static List<(Vector3 a, Vector3 b, Vector3 c)> EarClip2D(List<Vector3> pts, Vector3 origin, Vector3 tangent, Vector3 bitangent)
    {
        var tris = new List<(Vector3, Vector3, Vector3)>(pts.Count);
        var poly = new List<(Vector3 pos, float x, float y)>(pts.Count);

        for (int i = 0; i < pts.Count; i++)
        {
            Vector3 d = pts[i] - origin;
            poly.Add((pts[i], Vector3.Dot(d, tangent), Vector3.Dot(d, bitangent)));
        }

        if (PolygonArea2D(pts, origin, tangent, bitangent) < 0f)
        {
            poly.Reverse();
        }

        bool PointInTri(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float d1 = (px - cx) * (ay - cy) - (ax - cx) * (py - cy);
            float d2 = (px - ax) * (by - ay) - (bx - ax) * (py - ay);
            float d3 = (px - bx) * (cy - by) - (cx - bx) * (py - by);
            bool hasNeg = (d1 < -1e-6f) || (d2 < -1e-6f) || (d3 < -1e-6f);
            bool hasPos = (d1 > 1e-6f) || (d2 > 1e-6f) || (d3 > 1e-6f);
            return !(hasNeg && hasPos);
        }

        int guard = 0;
        while (poly.Count > 3 && guard++ < 512)
        {
            bool earFound = false;
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                var a = poly[(i - 1 + n) % n];
                var b = poly[i];
                var c = poly[(i + 1) % n];

                float cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                if (cross <= 1e-7f) continue;

                bool inside = false;
                for (int j = 0; j < n; j++)
                {
                    if (j == (i - 1 + n) % n || j == i || j == (i + 1) % n) continue;
                    var p = poly[j];
                    if (PointInTri(p.x, p.y, a.x, a.y, b.x, b.y, c.x, c.y))
                    {
                        inside = true;
                        break;
                    }
                }

                if (!inside)
                {
                    tris.Add((a.pos, b.pos, c.pos));
                    poly.RemoveAt(i);
                    earFound = true;
                    break;
                }
            }
            if (!earFound) break;
        }

        if (poly.Count == 3)
        {
            tris.Add((poly[0].pos, poly[1].pos, poly[2].pos));
        }

        return tris;
    }

    private static void BuildCapCentroidFallback(int capSubmesh, Vector3 nrm, Vector3 tangent, Vector3 bitangent,
        List<(Vector3 a, Vector3 b)> edges, MeshBuilder top, MeshBuilder bot)
    {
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
