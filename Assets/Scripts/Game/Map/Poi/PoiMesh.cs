using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// What a mesh piece of a POI building is, for the damage stages (Docs/Design/MAP_POI.md).
public enum PoiPart : byte { Wall, Corner, Glass, Slab, Roof, Parapet, Ring, Detail, Plinth }

// Mesh made of quads, grouped into single-material pieces that can each be dropped at a damage stage.
// A piece is a contiguous run of quads (4 vertices each), so its triangles are implied: no index storage.
public class PoiMesh
{
    public const int MatWall = 0, MatTrim = 1, MatGlass = 2, MatRoof = 3, MatDark = 4, MatCount = 5;

    public struct Piece
    {
        public int start, count;        // vertex range (multiple of 4)
        public byte mat;
        public PoiPart part;
        public byte drop;               // stage at which it is gone (1..3), 4 = stays until the building is rubble
        public byte sec;                // section of a long building (255 = none / whole building)
        public Vector3 min, max;
        public Vector3 Center => (min + max) * 0.5f;
        public Vector3 Size => max - min;
    }

    public readonly List<Vector3> verts = new List<Vector3>();
    public readonly List<Vector3> normals = new List<Vector3>();
    public readonly List<Piece> pieces = new List<Piece>();

    int open = -1;
    byte curMat;
    PoiPart curPart;

    public void Begin(int mat, PoiPart part)
    {
        End();
        open = verts.Count;
        curMat = (byte)mat;
        curPart = part;
    }

    public void End()
    {
        if (open < 0) return;
        int count = verts.Count - open;
        if (count > 0)
        {
            Vector3 mn = verts[open], mx = mn;
            for (int i = open + 1; i < verts.Count; i++) { mn = Vector3.Min(mn, verts[i]); mx = Vector3.Max(mx, verts[i]); }
            pieces.Add(new Piece { start = open, count = count, mat = curMat, part = curPart, drop = 4, sec = 255, min = mn, max = mx });
        }
        open = -1;
    }

    // Quad a-b-c-d (a loop); flipped if needed so its face points along 'outward'. d == a makes a triangle.
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
    {
        Vector3 n = Vector3.Cross(b - a, c - a);
        if (n.sqrMagnitude < 1e-10f) n = Vector3.Cross(c - a, d - a);
        if (Vector3.Dot(n, outward) < 0f) { var t = b; b = d; d = t; n = -n; }
        n = n.sqrMagnitude > 1e-10f ? n.normalized : outward.normalized;
        verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
        normals.Add(n); normals.Add(n); normals.Add(n); normals.Add(n);
    }

    // Rectangle centred at c facing 'normal', 'up' in its plane, half sizes hw (across) and hh (along up).
    public void Face(Vector3 c, Vector3 normal, Vector3 up, float hw, float hh)
    {
        Vector3 right = Vector3.Cross(up, -normal).normalized;
        up = up.normalized;
        Quad(c + up * hh - right * hw, c + up * hh + right * hw, c - up * hh + right * hw, c - up * hh - right * hw, normal);
    }

    // Box with its own rotation.
    public void Box(Vector3 c, Vector3 half, Quaternion rot)
    {
        if (half.x <= 0.001f || half.y <= 0.001f || half.z <= 0.001f) return;
        Vector3 X = rot * Vector3.right, Y = rot * Vector3.up, Z = rot * Vector3.forward;
        Face(c + X * half.x, X, Y, half.z, half.y);
        Face(c - X * half.x, -X, Y, half.z, half.y);
        Face(c + Y * half.y, Y, Z, half.x, half.z);
        Face(c - Y * half.y, -Y, Z, half.x, half.z);
        Face(c + Z * half.z, Z, Y, half.x, half.y);
        Face(c - Z * half.z, -Z, Y, half.x, half.y);
    }

    // Axis-aligned box from min/max corners.
    public void BoxMinMax(Vector3 mn, Vector3 mx) => Box((mn + mx) * 0.5f, (mx - mn) * 0.5f, Quaternion.identity);

    // Ring of 'sides' outward quads (a tapered prism wall) round the vertical axis at 'c'. a0..a1 = angle range (deg).
    public void Prism(Vector3 c, float y0, float y1, float r0, float r1, int sides, float a0 = 0f, float a1 = 360f, bool inward = false)
    {
        float step = (a1 - a0) / sides;
        for (int i = 0; i < sides; i++)
        {
            float u = (a0 + i * step) * Mathf.Deg2Rad, w = (a0 + (i + 1) * step) * Mathf.Deg2Rad;
            Vector3 du = new Vector3(Mathf.Sin(u), 0f, Mathf.Cos(u)), dw = new Vector3(Mathf.Sin(w), 0f, Mathf.Cos(w));
            Vector3 mid = (du + dw).normalized;
            Quad(c + du * r1 + Vector3.up * y1, c + dw * r1 + Vector3.up * y1, c + dw * r0 + Vector3.up * y0, c + du * r0 + Vector3.up * y0, inward ? -mid : mid);
        }
    }

    // Flat ring (annulus) at height y facing up (or down), from rInner to rOuter. rInner 0 = disc.
    public void Annulus(Vector3 c, float y, float rInner, float rOuter, int sides, bool down = false)
    {
        float step = 360f / sides;
        for (int i = 0; i < sides; i++)
        {
            float u = i * step * Mathf.Deg2Rad, w = (i + 1) * step * Mathf.Deg2Rad;
            Vector3 du = new Vector3(Mathf.Sin(u), 0f, Mathf.Cos(u)), dw = new Vector3(Mathf.Sin(w), 0f, Mathf.Cos(w));
            Vector3 h = c + Vector3.up * y;
            Vector3 a = h + du * rOuter, b = h + dw * rOuter, cc = h + dw * rInner, d = h + du * rInner;
            if (rInner <= 0.001f) Quad(a, b, h, h, down ? Vector3.down : Vector3.up);
            else Quad(a, b, cc, d, down ? Vector3.down : Vector3.up);
        }
    }

    // Cone (sides) from base ring to an apex.
    public void Cone(Vector3 c, float y0, float r, float y1, int sides)
    {
        float step = 360f / sides;
        Vector3 apex = c + Vector3.up * y1;
        for (int i = 0; i < sides; i++)
        {
            float u = i * step * Mathf.Deg2Rad, w = (i + 1) * step * Mathf.Deg2Rad;
            Vector3 du = new Vector3(Mathf.Sin(u), 0f, Mathf.Cos(u)), dw = new Vector3(Mathf.Sin(w), 0f, Mathf.Cos(w));
            Vector3 a = c + du * r + Vector3.up * y0, b = c + dw * r + Vector3.up * y0;
            Quad(a, b, apex, apex, (du + dw).normalized + Vector3.up * 0.5f);
        }
    }

    // ---- to Unity meshes ----

    public bool IsAlive(int i, int stage) => pieces[i].drop > stage;

    public Mesh ToMesh(string name, int stage)
    {
        var mesh = new Mesh { name = name };
        if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.subMeshCount = MatCount;
        SetStage(mesh, stage);
        mesh.RecalculateBounds();
        return mesh;
    }

    static readonly List<int>[] tris = { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };

    // Rebuilds the submesh indices from the pieces still standing at 'stage'.
    public void SetStage(Mesh mesh, int stage)
    {
        foreach (var t in tris) t.Clear();
        for (int i = 0; i < pieces.Count; i++)
        {
            var p = pieces[i];
            if (p.drop <= stage) continue;
            var t = tris[p.mat];
            for (int q = p.start; q < p.start + p.count; q += 4)
            {
                t.Add(q); t.Add(q + 1); t.Add(q + 2);
                t.Add(q); t.Add(q + 2); t.Add(q + 3);
            }
        }
        for (int m = 0; m < MatCount; m++) mesh.SetTriangles(tris[m], m, false);
    }

    static readonly List<int>[] secTris = { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };

    // Section version of SetStage: each piece uses its section's stage (4 = section collapsed, only the plinth stays). The side of
    // a section next to a collapsed one gets a jagged cut: upper pieces within a random strip of the boundary vanish too.
    public void SetStages(Mesh mesh, byte[] secStage, float x0, float secW, float y0)
    {
        foreach (var t in secTris) t.Clear();
        int n = secStage.Length;
        for (int i = 0; i < pieces.Count; i++)
        {
            var p = pieces[i];
            int st = 0;
            if (p.sec != 255)
            {
                st = secStage[p.sec];
                if (st >= 4) continue;
                if (p.part != PoiPart.Plinth && p.drop < 4 + 0 && p.Center.y > y0 + 2.5f)
                {
                    float h = ((uint)(i * 2654435761u) >> 8 & 255) / 255f;
                    float lx = p.Center.x - (x0 + p.sec * secW);
                    bool cutL = p.sec > 0 && secStage[p.sec - 1] >= 4 && lx < 0.6f + 3.2f * h;
                    bool cutR = p.sec < n - 1 && secStage[p.sec + 1] >= 4 && secW - lx < 0.6f + 3.2f * h;
                    if (cutL || cutR) continue;
                }
            }
            if (p.drop <= st) continue;
            var t = secTris[p.mat];
            for (int q = p.start; q < p.start + p.count; q += 4)
            {
                t.Add(q); t.Add(q + 1); t.Add(q + 2);
                t.Add(q); t.Add(q + 2); t.Add(q + 3);
            }
        }
        for (int m = 0; m < MatCount; m++) mesh.SetTriangles(secTris[m], m, false);
    }

    // A piece as its own mesh, centred on its bounds (for a thrown chunk). 'center' = where it was, local.
    public Mesh PieceMesh(int i, out Vector3 center)
    {
        var p = pieces[i];
        center = p.Center;
        var v = new Vector3[p.count];
        var n = new Vector3[p.count];
        var t = new int[p.count / 4 * 6];
        for (int k = 0; k < p.count; k++) { v[k] = verts[p.start + k] - center; n[k] = normals[p.start + k]; }
        for (int q = 0, j = 0; q < p.count; q += 4)
        {
            t[j++] = q; t[j++] = q + 1; t[j++] = q + 2;
            t[j++] = q; t[j++] = q + 2; t[j++] = q + 3;
        }
        var mesh = new Mesh { name = "PoiChunk", vertices = v, normals = n, triangles = t };
        mesh.RecalculateBounds();
        return mesh;
    }
}
