using System.Collections.Generic;
using UnityEngine;

// Flat-shaded low-poly meshes for the boss guard parts (BossGuardLook), built once in code. Sizes match the Unity primitives they
// replaced (sphere/dome diameter 1, spike height 2 like a capsule, blade and limb length 1), so a part is sized by its scale.
// Vertex colours carry a simple baked shade (dark at the root, light at the tip); Ps1/Lit multiplies them in.
public static class BossGuardMesh
{
    static Mesh blob, dome, spike, blade, limb;

    public static Mesh Blob { get { if (blob == null) blob = Ellipsoid("GuardBlob", 7, 5, Mathf.PI, 0.62f); return blob; } }
    // Upper half of a sphere, open at the bottom (it sits on the body).
    public static Mesh Dome { get { if (dome == null) dome = Ellipsoid("GuardDome", 7, 3, Mathf.PI * 0.5f, 0.6f); return dome; } }
    // Horn / spine: along +Y from -1 to 1, the tip sweeps towards -Z.
    public static Mesh Spike
    {
        get
        {
            if (spike == null)
                spike = Loft("GuardSpike", new[] { new Vector3(0f, -1f, 0f), new Vector3(0f, -0.25f, -0.04f), new Vector3(0f, 0.45f, -0.2f), new Vector3(0f, 1f, -0.5f) },
                    new[] { new Vector2(0.5f, 0.5f), new Vector2(0.4f, 0.4f), new Vector2(0.22f, 0.22f), Vector2.zero }, 5, new[] { 0.55f, 0.75f, 0.95f, 1.1f });
            return spike;
        }
    }
    // Scythe blade: along +Z from -0.5 to 0.5, thin in X, tall in Y, the point hooks down.
    public static Mesh Blade
    {
        get
        {
            if (blade == null)
                blade = Loft("GuardBlade", new[] { new Vector3(0f, 0f, -0.5f), new Vector3(0f, 0.16f, -0.15f), new Vector3(0f, 0.1f, 0.25f), new Vector3(0f, -0.45f, 0.5f) },
                    new[] { new Vector2(0.5f, 0.3f), new Vector2(0.5f, 0.5f), new Vector2(0.4f, 0.36f), Vector2.zero }, 4, new[] { 0.6f, 0.85f, 1f, 1.15f });
            return blade;
        }
    }
    // Leg / arm segment: along Y, thick at +0.5, thin at -0.5.
    public static Mesh Limb
    {
        get
        {
            if (limb == null)
                limb = Loft("GuardLimb", new[] { new Vector3(0f, 0.5f, 0f), new Vector3(0f, 0.2f, 0f), new Vector3(0f, -0.5f, 0f) },
                    new[] { new Vector2(0.42f, 0.42f), new Vector2(0.5f, 0.5f), new Vector2(0.16f, 0.16f) }, 4, new[] { 0.7f, 0.95f, 0.8f });
            return limb;
        }
    }

    class Builder
    {
        public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        public readonly List<Color> c = new List<Color>();
        public readonly List<int> t = new List<int>();

        // One flat triangle; 'outside' is any vector pointing away from the solid at this face.
        public void Tri(Vector3 a, Vector3 b, Vector3 d, Vector3 outside, float sa, float sb, float sd)
        {
            Vector3 nr = Vector3.Cross(b - a, d - a);
            if (nr.sqrMagnitude < 1e-10f) return;
            if (Vector3.Dot(nr, outside) < 0f) { var tmp = b; b = d; d = tmp; float ts = sb; sb = sd; sd = ts; nr = -nr; }
            nr.Normalize();
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(d);
            n.Add(nr); n.Add(nr); n.Add(nr);
            c.Add(Shade(sa)); c.Add(Shade(sb)); c.Add(Shade(sd));
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        static Color Shade(float s) { s = Mathf.Clamp(s, 0f, 1.2f); return new Color(s, s, s, 1f); }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
    }

    // Faceted sphere of diameter 1 down to the polar angle phiMax (PI = whole, PI/2 = dome). Shade runs from 'dark' at the bottom to 1.
    static Mesh Ellipsoid(string name, int segs, int rings, float phiMax, float dark)
    {
        var b = new Builder();
        float yMin = 0.5f * Mathf.Cos(phiMax);
        System.Func<int, int, Vector3> P = (ring, seg) =>
        {
            float ph = phiMax * ring / rings, th = Mathf.PI * 2f * seg / segs;
            return new Vector3(Mathf.Sin(ph) * Mathf.Cos(th), Mathf.Cos(ph), Mathf.Sin(ph) * Mathf.Sin(th)) * 0.5f;
        };
        System.Func<Vector3, float> S = p => Mathf.Lerp(dark, 1.05f, Mathf.InverseLerp(yMin, 0.5f, p.y));
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < segs; s++)
            {
                Vector3 a = P(r, s), a2 = P(r, s + 1), c = P(r + 1, s), c2 = P(r + 1, s + 1);
                Vector3 outside = a + a2 + c + c2;
                b.Tri(a, c, c2, outside, S(a), S(c), S(c2));
                b.Tri(a, c2, a2, outside, S(a), S(c2), S(a2));
            }
        return b.Build(name);
    }

    // Tube through 'pts' with elliptic sections 'rad' (x = across, y = along the second axis); a zero radius closes to a point.
    static Mesh Loft(string name, Vector3[] pts, Vector2[] rad, int sides, float[] shade)
    {
        var b = new Builder();
        int nR = pts.Length;
        var ring = new Vector3[nR][];
        for (int i = 0; i < nR; i++)
        {
            Vector3 tan = (pts[Mathf.Min(i + 1, nR - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 reference = Mathf.Abs(tan.x) < 0.9f ? Vector3.right : Vector3.up;
            Vector3 up = Vector3.Cross(tan, reference).normalized;
            Vector3 side = Vector3.Cross(up, tan).normalized;
            ring[i] = new Vector3[sides];
            for (int k = 0; k < sides; k++)
            {
                float a = Mathf.PI * 2f * k / sides;
                ring[i][k] = pts[i] + side * (Mathf.Cos(a) * rad[i].x) + up * (Mathf.Sin(a) * rad[i].y);
            }
        }
        for (int i = 0; i + 1 < nR; i++)
        {
            Vector3 axis = (pts[i] + pts[i + 1]) * 0.5f;
            for (int k = 0; k < sides; k++)
            {
                int k2 = (k + 1) % sides;
                Vector3 a = ring[i][k], a2 = ring[i][k2], c = ring[i + 1][k], c2 = ring[i + 1][k2];
                Vector3 outside = (a + a2 + c + c2) * 0.25f - axis;
                b.Tri(a, c, c2, outside, shade[i], shade[i + 1], shade[i + 1]);
                b.Tri(a, c2, a2, outside, shade[i], shade[i + 1], shade[i]);
            }
        }
        // Flat caps where an end is open.
        for (int e = 0; e < 2; e++)
        {
            int i = e == 0 ? 0 : nR - 1;
            if (rad[i].sqrMagnitude < 1e-8f) continue;
            Vector3 outside = e == 0 ? pts[0] - pts[1] : pts[nR - 1] - pts[nR - 2];
            for (int k = 1; k + 1 < sides; k++) b.Tri(ring[i][0], ring[i][k], ring[i][k + 1], outside, shade[i], shade[i], shade[i]);
        }
        return b.Build(name);
    }
}
