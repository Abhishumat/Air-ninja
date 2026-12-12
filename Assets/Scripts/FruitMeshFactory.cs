using System.Collections.Generic;
using UnityEngine;

public enum FruitKind
{
    Watermelon,
    Apple,
    Orange,
    Lemon,
    Kiwi,
    BombSphere,
    Banana,
    Mango,
    Strawberry,
    Pineapple,
    Pear
}

public static class FruitMeshFactory
{
    public struct FruitMeshSet
    {
        public Mesh whole;
        public Mesh topHalf;
        public Mesh bottomHalf;
    }

    private static readonly Dictionary<FruitKind, FruitMeshSet> Cache = new Dictionary<FruitKind, FruitMeshSet>();

    public static FruitMeshSet GetMeshes(FruitKind kind)
    {
        if (Cache.TryGetValue(kind, out FruitMeshSet existing) && existing.whole != null)
        {
            return existing;
        }

        FruitMeshSet set = new FruitMeshSet
        {
            whole = BuildWholeMesh(kind),
            topHalf = BuildHalfMesh(kind, true),
            bottomHalf = BuildHalfMesh(kind, false)
        };

        Cache[kind] = set;
        return set;
    }

    private static Vector3 EvaluateFruitPoint(FruitKind kind, float phi, float theta)
    {
        float cosPhi = Mathf.Cos(phi);
        float sinPhi = Mathf.Sin(phi);
        float cosT = Mathf.Cos(theta);
        float sinT = Mathf.Sin(theta);

        float x = cosPhi * cosT;
        float y = sinPhi;
        float z = cosPhi * sinT;

        switch (kind)
        {
            case FruitKind.Watermelon:
            {
                // Chunky oblong watermelon
                x *= 0.90f;
                y *= 1.18f;
                z *= 0.90f;
                break;
            }
            case FruitKind.Apple:
            {
                // Wider upper shoulder, tapered base, 5-lobe subtlety, top/bottom dimples
                float lobe = 1f + 0.035f * Mathf.Cos(theta * 5f) * cosPhi;
                float shoulder = 1f + 0.12f * sinPhi - 0.06f * sinPhi * sinPhi;
                float dimpleTop = Mathf.Pow(Mathf.Max(0f, sinPhi), 6f) * 0.28f;
                float dimpleBot = Mathf.Pow(Mathf.Max(0f, -sinPhi), 6f) * 0.22f;
                x *= lobe * shoulder * 0.98f;
                z *= lobe * shoulder * 0.98f;
                y = y * 0.96f - dimpleTop + dimpleBot;
                break;
            }
            case FruitKind.Orange:
            {
                // Slightly oblate citrus sphere
                float dimpleTop = Mathf.Pow(Mathf.Max(0f, sinPhi), 10f) * 0.06f;
                x *= 1.03f;
                z *= 1.03f;
                y = y * 0.94f - dimpleTop;
                break;
            }
            case FruitKind.Lemon:
            {
                // Classic pointed citrus tips at +Y and -Y
                float absS = Mathf.Abs(sinPhi);
                float tip = Mathf.Pow(absS, 4f) * 0.22f;
                float waist = 0.80f + 0.06f * (1f - absS * absS);
                x *= waist;
                z *= waist;
                y = y * 1.12f + Mathf.Sign(sinPhi) * tip;
                break;
            }
            case FruitKind.Kiwi:
            {
                // Smooth fuzzy oval
                x *= 0.85f;
                y *= 1.12f;
                z *= 0.85f;
                break;
            }
            case FruitKind.BombSphere:
            default:
                break;
        }

        return new Vector3(x, y, z);
    }

    private static Mesh BuildWholeMesh(FruitKind kind)
    {
        const int lonSegs = 40;
        const int latSegs = 28;
        int stride = lonSegs + 1;

        var verts = new List<Vector3>(stride * (latSegs + 1));
        var uvs = new List<Vector2>(stride * (latSegs + 1));
        var tris = new List<int>(lonSegs * latSegs * 6);

        for (int iy = 0; iy <= latSegs; iy++)
        {
            float v = (float)iy / latSegs;
            float phi = Mathf.Lerp(-Mathf.PI * 0.5f, Mathf.PI * 0.5f, v);

            for (int ix = 0; ix <= lonSegs; ix++)
            {
                float u = (float)ix / lonSegs;
                float theta = u * Mathf.PI * 2f;

                verts.Add(EvaluateFruitPoint(kind, phi, theta));
                uvs.Add(new Vector2(u, v));
            }
        }

        for (int iy = 0; iy < latSegs; iy++)
        {
            for (int ix = 0; ix < lonSegs; ix++)
            {
                int a = iy * stride + ix;
                int b = a + 1;
                int c = a + stride;
                int d = c + 1;

                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
        }

        Mesh mesh = new Mesh { name = kind + "_Whole" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        BlendSeamNormals(mesh, stride, latSegs + 1);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        StylizedMeshUtility.BakeSmoothOutlineNormals(mesh);
        return mesh;
    }

    private static Mesh BuildHalfMesh(FruitKind kind, bool isTop)
    {
        const int lonSegs = 40;
        const int halfLatSegs = 14;
        int stride = lonSegs + 1;

        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var skinTris = new List<int>();
        var capTris = new List<int>();

        float phiStart = isTop ? 0f : -Mathf.PI * 0.5f;
        float phiEnd = isTop ? Mathf.PI * 0.5f : 0f;

        // Submesh 0: Outer skin
        for (int iy = 0; iy <= halfLatSegs; iy++)
        {
            float t = (float)iy / halfLatSegs;
            float phi = Mathf.Lerp(phiStart, phiEnd, t);
            float v = isTop ? Mathf.Lerp(0.5f, 1f, t) : Mathf.Lerp(0f, 0.5f, t);

            for (int ix = 0; ix <= lonSegs; ix++)
            {
                float u = (float)ix / lonSegs;
                float theta = u * Mathf.PI * 2f;
                verts.Add(EvaluateFruitPoint(kind, phi, theta));
                uvs.Add(new Vector2(u, v));
            }
        }

        for (int iy = 0; iy < halfLatSegs; iy++)
        {
            for (int ix = 0; ix < lonSegs; ix++)
            {
                int a = iy * stride + ix;
                int b = a + 1;
                int c = a + stride;
                int d = c + 1;

                skinTris.Add(a); skinTris.Add(c); skinTris.Add(b);
                skinTris.Add(b); skinTris.Add(c); skinTris.Add(d);
            }
        }

        // Submesh 1: Flat circular cut face at phi = 0 (y = 0)
        int capStartIdx = verts.Count;
        verts.Add(Vector3.zero);
        uvs.Add(new Vector2(0.5f, 0.5f));

        // Find max equator radius to normalize disc UV into [0.03 .. 0.97]
        float maxEqR = 0.001f;
        var eqPoints = new Vector3[lonSegs + 1];
        for (int ix = 0; ix <= lonSegs; ix++)
        {
            float u = (float)ix / lonSegs;
            Vector3 p = EvaluateFruitPoint(kind, 0f, u * Mathf.PI * 2f);
            p.y = 0f;
            eqPoints[ix] = p;
            float r = Mathf.Sqrt(p.x * p.x + p.z * p.z);
            if (r > maxEqR) maxEqR = r;
        }

        for (int ix = 0; ix <= lonSegs; ix++)
        {
            Vector3 p = eqPoints[ix];
            verts.Add(p);
            uvs.Add(new Vector2(
                0.5f + (p.x / maxEqR) * 0.47f,
                0.5f + (p.z / maxEqR) * 0.47f
            ));
        }

        for (int ix = 0; ix < lonSegs; ix++)
        {
            int v1 = capStartIdx + 1 + ix;
            int v2 = capStartIdx + 2 + ix;
            if (isTop)
            {
                capTris.Add(capStartIdx);
                capTris.Add(v1);
                capTris.Add(v2);
            }
            else
            {
                capTris.Add(capStartIdx);
                capTris.Add(v2);
                capTris.Add(v1);
            }
        }

        Mesh mesh = new Mesh { name = kind + (isTop ? "_TopHalf" : "_BottomHalf") };
        mesh.subMeshCount = 2;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(skinTris, 0);
        mesh.SetTriangles(capTris, 1);
        mesh.RecalculateNormals();

        // Force crisp flat normals on the cut cap vertices and blend seam on skin
        Vector3[] normals = mesh.normals;
        BlendSeamNormalArray(normals, stride, halfLatSegs + 1);
        Vector3 capNormal = isTop ? Vector3.down : Vector3.up;
        for (int i = capStartIdx; i < normals.Length; i++)
        {
            normals[i] = capNormal;
        }
        mesh.normals = normals;

        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        StylizedMeshUtility.BakeSmoothOutlineNormals(mesh);
        return mesh;
    }

    private static void BlendSeamNormals(Mesh mesh, int stride, int rows)
    {
        Vector3[] normals = mesh.normals;
        BlendSeamNormalArray(normals, stride, rows);
        mesh.normals = normals;
    }

    private static void BlendSeamNormalArray(Vector3[] normals, int stride, int rows)
    {
        for (int iy = 0; iy < rows; iy++)
        {
            int first = iy * stride;
            int last = first + stride - 1;
            Vector3 avg = (normals[first] + normals[last]).normalized;
            normals[first] = avg;
            normals[last] = avg;
        }
    }
}
