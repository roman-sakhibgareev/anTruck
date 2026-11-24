using System.Collections.Generic;
using UnityEngine;

// The fixed pedestal under a truck weapon: one solid column per weapon, from the deck up to the rotating cradle (the
// weapon model is only the cradle and the gun, its foot at y = 0). Every pedestal has the same build so they read as one
// family: a bolted foot flange, a single tapered column and a bearing ring. The ring matches the cradle's
// footprint (WeaponDefinition.standRadius); the height is whatever the clearance check picked.
public static class WeaponStand
{
    // Lowest pedestal: below this a ring and a flange would just be a plate.
    public const float MinHeight = 0.25f;

    static readonly Dictionary<string, Mesh> cache = new Dictionary<string, Mesh>();

    // Returns the transform the weapon model goes on (local y = height above 'parent').
    public static Transform Build(Transform parent, WeaponDefinition weapon, float height)
    {
        var go = new GameObject("Stand_" + weapon.id);
        go.transform.SetParent(parent, false);
        float radius = RadiusOf(weapon);
        var material = BodyMaterial(weapon, out Rect uvRect);
        string key = $"{weapon.ModelPrefix}_{radius:0.000}_{height:0.00}";
        if (!cache.TryGetValue(key, out var mesh) || mesh == null)
        {
            mesh = Make(radius, height, key, uvRect);
            cache[key] = mesh;
        }
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = MovingCopy(material);
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        var top = new GameObject("Stand_Top").transform;
        top.SetParent(go.transform, false);
        top.localPosition = new Vector3(0f, height, 0f);
        return top;
    }

    static readonly Dictionary<Material, Material> movingCopies = new Dictionary<Material, Material>();

    // The pedestal rides on a truck: a world-mapped tile would swim across it as the truck drives, so use an object-space copy.
    public static Material Moving(Material m) => MovingCopy(m);

    static Material MovingCopy(Material m)
    {
        if (m == null || !m.HasProperty("_WorldMap") || m.GetFloat("_WorldMap") < 0.5f
            || !m.HasProperty("_ObjectSpace") || m.GetFloat("_ObjectSpace") > 0.5f) return m;
        if (movingCopies.TryGetValue(m, out var c) && c != null) return c;
        c = new Material(m) { name = m.name + "_Stand" };
        c.SetFloat("_ObjectSpace", 1f);
        movingCopies[m] = c;
        return c;
    }

    // Gun model on a truck / turning turret: every world-mapped material gets its object-space copy so the tile rides with the gun.
    public static void MakeMoving(GameObject model)
    {
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var c = MovingCopy(mats[i]);
                if (c != mats[i]) { mats[i] = c; changed = true; }
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    public static float RadiusOf(WeaponDefinition w)
    {
        if (w.standRadius > 0.01f) return w.standRadius;
        switch (w.spacerClass)
        {
            case "S": return 0.14f;
            case "M": return 0.25f;
            case "L": return 0.4f;
            default: return 0.6f;
        }
    }

    // The paint: the material that covers most of the cradle among the coloured ones (never the dark gun steel), and the
    // part of its texture the cradle's paint uses (the pedestal maps into the same patch so the two look alike).
    static Material BodyMaterial(WeaponDefinition w, out Rect uvRect)
    {
        uvRect = new Rect(0f, 0f, 1f, 1f);
        if (w.model == null) return null;
        var yaw = TruckWeapons.FindDeep(w.model.transform, w.ModelPrefix + "_Yaw");
        var mf = yaw != null ? yaw.GetComponent<MeshFilter>() : null;
        var rend = yaw != null ? yaw.GetComponent<Renderer>() : w.model.GetComponentInChildren<Renderer>();
        if (rend == null || rend.sharedMaterials.Length == 0) return null;
        foreach (var m in rend.sharedMaterials)
            if (m != null && m.name.Contains("Body")) return m;   // the generated rocket cradles: RocketBody
        int best = 0;
        if (mf != null && mf.sharedMesh != null)
        {
            float most = -1f;
            for (int i = 0; i < Mathf.Min(mf.sharedMesh.subMeshCount, rend.sharedMaterials.Length); i++)
            {
                var m = rend.sharedMaterials[i];
                if (m == null) continue;
                Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
                float score = mf.sharedMesh.GetIndexCount(i) * (c.grayscale < 0.2f || c.maxColorComponent - Mathf.Min(c.r, Mathf.Min(c.g, c.b)) < 0.04f ? 0.01f : 1f);
                if (score > most) { most = score; best = i; }
            }
        }
        if (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable && best < mf.sharedMesh.subMeshCount)
        {
            var uv = mf.sharedMesh.uv;
            if (uv.Length > 0)
            {
                Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
                foreach (int i in mf.sharedMesh.GetTriangles(best)) { min = Vector2.Min(min, uv[i]); max = Vector2.Max(max, uv[i]); }
                if (max.x >= min.x) uvRect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }
        }
        return rend.sharedMaterials[best];
    }

    // ---------- Mesh ----------

    public class MB
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<int> t = new List<int>();

        void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) { var x = b; b = c; c = x; }
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        // Vertical frustum around the axis through (cx, cz).
        public void Cyl(float cx, float cz, float y0, float y1, float r0, float r1, int sides)
        {
            var a = new Vector3[sides];
            var b = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float ang = i * Mathf.PI * 2f / sides;
                a[i] = new Vector3(cx + Mathf.Cos(ang) * r0, y0, cz + Mathf.Sin(ang) * r0);
                b[i] = new Vector3(cx + Mathf.Cos(ang) * r1, y1, cz + Mathf.Sin(ang) * r1);
            }
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                float mid = (i + 0.5f) * Mathf.PI * 2f / sides;
                var outward = new Vector3(Mathf.Cos(mid), 0f, Mathf.Sin(mid));
                Tri(a[i], a[j], b[j], outward); Tri(a[i], b[j], b[i], outward);
                Tri(new Vector3(cx, y0, cz), a[j], a[i], Vector3.down);
                Tri(new Vector3(cx, y1, cz), b[i], b[j], Vector3.up);
            }
        }

        public void Box(Vector3 c, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            var p = new Vector3[8];
            for (int i = 0; i < 8; i++)
                p[i] = c + new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
            Quad(p[0], p[2], p[6], p[4], Vector3.left);
            Quad(p[1], p[3], p[7], p[5], Vector3.right);
            Quad(p[0], p[1], p[5], p[4], Vector3.down);
            Quad(p[2], p[3], p[7], p[6], Vector3.up);
            Quad(p[0], p[1], p[3], p[2], Vector3.back);
            Quad(p[4], p[5], p[7], p[6], Vector3.forward);
        }

        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward) { Tri(a, b, c, outward); Tri(a, c, d, outward); }

        // A round bar between two points.
        public void Strut(Vector3 a, Vector3 b, float r, int sides = 6)
        {
            Vector3 dir = b - a;
            float len = dir.magnitude;
            if (len < 1e-4f) return;
            var q = Quaternion.LookRotation(dir / len, Mathf.Abs(dir.y / len) > 0.98f ? Vector3.forward : Vector3.up);
            int from = v.Count;
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                float a0 = i * Mathf.PI * 2f / sides, a1 = j * Mathf.PI * 2f / sides;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * r, Mathf.Sin(a0) * r, 0f), p1 = new Vector3(Mathf.Cos(a1) * r, Mathf.Sin(a1) * r, 0f);
                Vector3 f = new Vector3(0f, 0f, len);
                var outward = new Vector3(Mathf.Cos((a0 + a1) * 0.5f), Mathf.Sin((a0 + a1) * 0.5f), 0f);
                Tri(p0, p1, p1 + f, outward); Tri(p0, p1 + f, p0 + f, outward);
            }
            for (int i = from; i < v.Count; i++) v[i] = a + q * v[i];
        }

        public Mesh ToMesh(string name) => ToMesh(name, new Rect(0f, 0f, 1f, 1f));

        public Mesh ToMesh(string name, Rect uvRect)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v);
            // Wrap-around UVs (around the axis, up the height): the weapon paint is a textured camo, a mesh without UVs
            // would sample one texel and come out flat grey.
            var uv = new List<Vector2>(v.Count);
            foreach (var p in v)
            {
                float u = Mathf.Atan2(p.z, p.x) / (Mathf.PI * 2f) + 0.5f, w = Mathf.Repeat(p.y * 0.6f, 1f);
                uv.Add(new Vector2(uvRect.xMin + u * uvRect.width, uvRect.yMin + w * uvRect.height));
            }
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }

    static Mesh Make(float R, float H, string name, Rect uvRect)
    {
        var mb = new MB();
        int sides = R < 0.2f ? 10 : R < 0.5f ? 14 : 18;
        float flangeH = Mathf.Min(0.05f, H * 0.2f), ringH = Mathf.Min(0.05f, H * 0.2f);
        float colTop = H - ringH;
        float foot = Mathf.Min(R * 1.3f, 0.85f);
        mb.Cyl(0f, 0f, 0f, flangeH, foot, foot, sides);                                 // foot flange
        for (int i = 0; i < 8; i++)                                                     // bolt heads on it
        {
            float a = (i + 0.5f) * Mathf.PI * 0.25f;
            float bolt = Mathf.Clamp(R * 0.08f, 0.012f, 0.04f);
            mb.Cyl(Mathf.Cos(a) * foot * 0.88f, Mathf.Sin(a) * foot * 0.88f, flangeH, flangeH + bolt, bolt, bolt, 6);
        }
        // The column: tapered, and no fatter than a heavy naval pedestal even under a wide rocket turntable (a drum that
        // wide reads as a barrel); the foot flange spreads to match.
        float colBottom = Mathf.Min(R * 0.78f, 0.5f), colTopR = Mathf.Min(R * 0.6f, 0.36f);
        if (colTop > flangeH + 0.02f) mb.Cyl(0f, 0f, flangeH, colTop, colBottom, colTopR, sides);
        mb.Cyl(0f, 0f, colTop, H, R * 0.95f, R * 0.95f, sides);                         // bearing ring the cradle turns on
        return mb.ToMesh("Stand_" + name, uvRect);
    }
}
