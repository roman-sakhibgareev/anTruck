using UnityEngine;

// Primitive stand-in for a boss model with the same node names as the Blender brief (BOSS_MODELS_BRIEF.md), so the whole fight
// works before (or without) the real FBX. Faces +Z, feet on y = 0.
public static class BossPlaceholder
{
    static Material mat;
    static Material Mat(Color c)
    {
        if (mat == null) mat = new Material(Shader.Find("Sprites/Default"));
        var m = new Material(mat) { color = c };
        return m;
    }

    static GameObject Prim(PrimitiveType t, string name, Transform parent, Vector3 pos, Vector3 scale, Color c)
    {
        var g = GameObject.CreatePrimitive(t);
        g.name = name;
        Object.Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = Mat(c);
        return g;
    }

    public static GameObject Build(BossDef d)
    {
        var root = new GameObject("Placeholder_" + d.nameEn);
        float s = d.hitRadius;
        Color body = Color.Lerp(d.tint, Color.black, 0.45f), dark = Color.Lerp(d.tint, Color.black, 0.7f);
        var b = Prim(PrimitiveType.Sphere, "Body", root.transform, new Vector3(0f, d.centerHeight, 0f), new Vector3(s * 1.6f, s * 1.1f, d.hitHalfLength * 1.3f), body);
        Prim(PrimitiveType.Sphere, "Head", b.transform, new Vector3(0f, 0.1f, 0.62f), new Vector3(0.45f, 0.5f, 0.35f), dark);
        Prim(PrimitiveType.Sphere, "Gaster", b.transform, new Vector3(0f, 0.05f, -0.7f), new Vector3(0.8f, 0.8f, 0.7f), body);
        // Legs: pivots at the body, lower segments as children.
        string[] sides = { "L", "R" };
        for (int i = 0; i < 2; i++)
            for (int n = 1; n <= 3; n++)
            {
                float x = (i == 0 ? -1f : 1f), z = (n - 2) * 0.55f;
                var leg = new GameObject("Leg_" + sides[i] + n);
                leg.transform.SetParent(root.transform, false);
                leg.transform.localPosition = new Vector3(x * s * 0.7f, d.centerHeight * 0.8f, z * d.hitHalfLength);
                Prim(PrimitiveType.Cylinder, "Up", leg.transform, new Vector3(x * s * 0.45f, 0f, 0f), new Vector3(0.35f, s * 0.45f, 0.35f), dark).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                var low = new GameObject("Leg_" + sides[i] + n + "_Low");
                low.transform.SetParent(leg.transform, false);
                low.transform.localPosition = new Vector3(x * s * 0.9f, 0f, 0f);
                Prim(PrimitiveType.Cylinder, "Shin", low.transform, new Vector3(x * 0.2f, -d.centerHeight * 0.4f, 0f), new Vector3(0.3f, d.centerHeight * 0.45f, 0.3f), dark);
            }
        // Modules spread around the body by their order: front first, then sides, then back.
        float[] angles = { 0f, 0f, -75f, 75f, 180f, -140f, 140f, 20f };
        for (int i = 0; i < d.modules.Length; i++)
        {
            float ang = angles[i % angles.Length] * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
            var m = new GameObject(d.modules[i].node);
            m.transform.SetParent(root.transform, false);
            m.transform.localPosition = dir * (s * 1.2f) + Vector3.up * (d.centerHeight * (1f + 0.12f * (i % 3)));
            Prim(PrimitiveType.Cube, "Mesh", m.transform, Vector3.zero, new Vector3(s * 0.8f, s * 0.7f, s * 0.8f), Color.Lerp(d.tint, Color.white, 0.2f));
        }
        return root;
    }
}
