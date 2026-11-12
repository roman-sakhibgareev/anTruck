using System.Collections.Generic;
using UnityEngine;

// Terrain-conforming ground decals: a pooled radial mesh (5 rings x 32 segments) whose vertices are sampled onto
// the ground height at build time and lifted a little, with an optional irregular blobby edge. Alpha/brightness
// profile lives in vertex colours (per style); fade and pulse go through a MaterialPropertyBlock colour and the
// XZ scale, so nothing allocates per frame. Used by acid spit markers, acid/toxic puddles and skill novas.
public static class GroundDecals
{
    public enum Style { Disc, Ring, Soft }

    public const int Segs = 32;
    const int RingCount = 5;
    static readonly float[] RingRel = { 0f, 0.5f, 0.8f, 0.92f, 1f };
    // Per-style alpha and brightness for each ring (index 0 = centre).
    static readonly float[][] Alpha =
    {
        new[] { 0.9f, 0.9f, 0.9f, 0.9f, 0f },     // Disc: solid blob, feathered rim
        new[] { 0f, 0.05f, 0.2f, 1f, 0f },        // Ring: thin bright band
        new[] { 0.55f, 0.5f, 0.4f, 0.25f, 0f },   // Soft: translucent fill
    };
    static readonly float[][] Bright =
    {
        new[] { 0.65f, 0.7f, 0.85f, 1f, 1f },
        new[] { 1f, 1f, 1f, 1f, 1f },
        new[] { 0.8f, 0.85f, 0.95f, 1f, 1f },
    };

    static Material mat;
    static GameObject holder;
    static int[] tris;
    static readonly Stack<Decal> pool = new Stack<Decal>();
    static readonly List<Vector3> vertBuf = new List<Vector3>(1 + Segs * (RingCount - 1));
    static readonly List<Color32> colBuf = new List<Color32>(1 + Segs * (RingCount - 1));
    static readonly int ColorId = Shader.PropertyToID("_Color");

    public class Decal
    {
        public GameObject go;
        public MeshFilter filter;
        public MeshRenderer rend;
        public Mesh mesh;
        public MaterialPropertyBlock block;
        public Style style = (Style)(-1);
        public Vector3 center;
        public float radius, wobble;
        public float p1, p2, p3;

        // Tint (alpha included); cheap, safe to call every frame.
        public void SetColor(Color c)
        {
            block.SetColor(ColorId, c);
            rend.SetPropertyBlock(block);
        }

        // Uniform XZ scale around the centre (pulse / shrink). Heights are not rescaled.
        public void SetScale(float s) { go.transform.localScale = new Vector3(s, 1f, s); }

        // Re-sample the ground for a new radius (growing novas).
        public void Rebuild(float newRadius) { radius = newRadius; BuildVerts(this); }

        public void Release()
        {
            if (go == null) return;
            go.SetActive(false);
            pool.Push(this);
        }
    }

    static Material Mat()
    {
        if (mat == null)
        {
            mat = new Material(Shader.Find("Sprites/Default")) { name = "GroundDecal" };
            mat.renderQueue = 3010;
        }
        return mat;
    }

    static int[] Tris()
    {
        if (tris != null) return tris;
        var t = new List<int>();
        // Vertex layout: 0 = centre, then ring r (1..4), segment s at 1 + (r-1)*Segs + s.
        for (int s = 0; s < Segs; s++)
        {
            int s2 = (s + 1) % Segs;
            t.Add(0); t.Add(1 + s2); t.Add(1 + s);
            for (int r = 1; r < RingCount - 1; r++)
            {
                int a = 1 + (r - 1) * Segs, b = 1 + r * Segs;
                t.Add(a + s); t.Add(a + s2); t.Add(b + s);
                t.Add(a + s2); t.Add(b + s2); t.Add(b + s);
            }
        }
        tris = t.ToArray();
        return tris;
    }

    static float Ground(Vector3 p, float fallbackY)
    {
        var ants = AntManager.Instance;
        if (ants != null) return ants.GroundHeight(p);
        var terr = Terrain.activeTerrain;
        return terr != null ? terr.SampleHeight(p) + terr.transform.position.y : fallbackY;
    }

    static void BuildVerts(Decal d)
    {
        vertBuf.Clear();
        float lift = 0.1f;
        vertBuf.Add(new Vector3(0f, Ground(d.center, d.center.y) + lift - d.center.y, 0f));
        for (int r = 1; r < RingCount; r++)
        {
            float rel = RingRel[r];
            for (int s = 0; s < Segs; s++)
            {
                float a = s * (Mathf.PI * 2f / Segs);
                float n = 0.5f * Mathf.Sin(3f * a + d.p1) + 0.3f * Mathf.Sin(5f * a + d.p2) + 0.2f * Mathf.Sin(8f * a + d.p3);
                float rad = d.radius * rel * (1f + d.wobble * n * rel);
                float x = Mathf.Cos(a) * rad, z = Mathf.Sin(a) * rad;
                Vector3 w = d.center + new Vector3(x, 0f, z);
                vertBuf.Add(new Vector3(x, Ground(w, d.center.y) + lift - d.center.y, z));
            }
        }
        d.mesh.SetVertices(vertBuf);
        d.mesh.RecalculateBounds();
    }

    static void BuildColors(Decal d)
    {
        colBuf.Clear();
        var al = Alpha[(int)d.style];
        var br = Bright[(int)d.style];
        colBuf.Add(new Color32(ToB(br[0]), ToB(br[0]), ToB(br[0]), ToB(al[0])));
        for (int r = 1; r < RingCount; r++)
            for (int s = 0; s < Segs; s++) colBuf.Add(new Color32(ToB(br[r]), ToB(br[r]), ToB(br[r]), ToB(al[r])));
        d.mesh.SetColors(colBuf);
    }

    static byte ToB(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);

    // Takes a decal from the pool (or builds one) lying on the ground at 'center'. wobble = blobby edge (0 = exact circle).
    public static Decal Take(Vector3 center, float radius, Style style, Color color, float wobble = 0f)
    {
        Decal d = null;
        while (pool.Count > 0 && d == null)
        {
            var p = pool.Pop();
            if (p.go != null) d = p;
        }
        if (d == null)
        {
            if (holder == null)
            {
                holder = new GameObject("GroundDecals");
                Object.DontDestroyOnLoad(holder);
            }
            d = new Decal { block = new MaterialPropertyBlock(), mesh = new Mesh { name = "GroundDecal" } };
            d.go = new GameObject("GroundDecal");
            d.go.transform.SetParent(holder.transform, false);
            d.filter = d.go.AddComponent<MeshFilter>();
            d.rend = d.go.AddComponent<MeshRenderer>();
            d.rend.sharedMaterial = Mat();
            d.rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            d.rend.receiveShadows = false;
            d.mesh.MarkDynamic();
            d.filter.sharedMesh = d.mesh;
            BuildVerts(d.center = center, d, radius, wobble);   // sizes the vertex buffer before triangles are set
            d.mesh.SetTriangles(Tris(), 0);
        }
        d.center = center;
        d.radius = radius;
        d.wobble = wobble;
        d.p1 = Random.value * 6.28f; d.p2 = Random.value * 6.28f; d.p3 = Random.value * 6.28f;
        d.go.transform.position = center;
        d.go.transform.localScale = Vector3.one;
        if (d.style != style) { d.style = style; BuildColors(d); }
        BuildVerts(d);
        d.SetColor(color);
        d.go.SetActive(true);
        return d;
    }

    static void BuildVerts(Vector3 center, Decal d, float radius, float wobble)
    {
        d.center = center; d.radius = radius; d.wobble = wobble;
        d.p1 = d.p2 = d.p3 = 0f;
        BuildVerts(d);
    }
}
