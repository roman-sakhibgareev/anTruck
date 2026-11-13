using System.Collections.Generic;
using UnityEngine;

// Boss guard visuals (BOSSES.md "Guards"): procedural boss parts (shell plates, acid sac, egg pod, scythes...) attached to an
// ordinary ant visual. One inactive template per guard kind, built once from primitives in the model's own units
// (AntRole.modelSize; the visual root carries role.scale and eliteScale, so the parts follow the ant's size).
public static class BossGuardLook
{
    static readonly Dictionary<BossGuardDef, GameObject> templates = new Dictionary<BossGuardDef, GameObject>();
    static readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();
    static Transform holder;
    static readonly Color EyeColor = new Color(1f, 0.85f, 0.2f);

    public static void Attach(AntManager.Ant a)
    {
        if (a == null || a.guard == null || a.visual == null || a.cube || a.guard.parts == GuardPart.None) return;
        RemoveParts(a);
        var t = Template(a.guard, a.role);
        if (t == null) return;
        var go = Object.Instantiate(t, a.visual.transform, false);
        go.name = "GuardParts";
        go.SetActive(true);
        a.guardParts = go;
    }

    // The visual leaves this ant (pool, rig swap): drop the parts and the per-material colour blocks.
    public static void Detach(AntManager.Ant a)
    {
        if (a == null) return;
        if (a.guard != null) ClearBody(a.renderers);
        RemoveParts(a);
    }

    static void RemoveParts(AntManager.Ant a)
    {
        if (a.guardParts == null) return;
        // Off the visual at once (Destroy is end-of-frame; the pooled visual may be reused this frame).
        a.guardParts.SetActive(false);
        a.guardParts.transform.SetParent(null, false);
        Object.Destroy(a.guardParts);
        a.guardParts = null;
    }

    // ---------- body colour ----------
    // The ant skin is a multiply of _BaseColor over a green chitin texture, so a tint alone cannot make a guard blue or bone-white.
    // A guard's chitin materials get a block with a greyscale, brightened copy of the texture; other materials (eyes) are left alone.

    static readonly Dictionary<Texture, Texture2D> greyOf = new Dictionary<Texture, Texture2D>();
    static readonly List<Material> tmpMats = new List<Material>();
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

    static bool IsChitin(Material m, out Texture tex)
    {
        tex = m != null && m.HasProperty(BaseMapId) ? m.GetTexture(BaseMapId) : null;
        return tex != null && tex.name.StartsWith("chitin");
    }

    // Body block of a guard: tint + grey chitin of the ant's first chitin material.
    public static MaterialPropertyBlock BodyBlock(AntManager.Ant a, Color tint, int baseColorId)
    {
        var block = new MaterialPropertyBlock();
        block.SetColor(baseColorId, tint);
        if (a.renderers != null)
            foreach (var r in a.renderers)
            {
                if (r == null) continue;
                r.GetSharedMaterials(tmpMats);
                foreach (var m in tmpMats)
                    if (IsChitin(m, out var tex)) { var g = Grey(tex); if (g != null) block.SetTexture(BaseMapId, g); return block; }
            }
        return block;
    }

    // Per-material blocks on the chitin slots (null block clears them). On a hit flash every slot flashes.
    public static void ApplyBody(AntManager.Ant a, MaterialPropertyBlock body, MaterialPropertyBlock flash)
    {
        if (a.renderers == null) return;
        foreach (var r in a.renderers)
        {
            if (r == null) continue;
            r.SetPropertyBlock(null);
            r.GetSharedMaterials(tmpMats);
            for (int i = 0; i < tmpMats.Count; i++)
                r.SetPropertyBlock(flash != null ? flash : IsChitin(tmpMats[i], out _) ? body : null, i);
        }
    }

    static void ClearBody(Renderer[] rs)
    {
        if (rs == null) return;
        foreach (var r in rs)
        {
            if (r == null) continue;
            r.GetSharedMaterials(tmpMats);
            for (int i = 0; i < tmpMats.Count; i++) r.SetPropertyBlock(null, i);
        }
    }

    // Greyscale copy scaled so the mean brightness is ~0.8 (the tint then reads at its own colour). Read back through a
    // RenderTexture, so the source does not need to be CPU-readable. Built once per texture.
    static Texture2D Grey(Texture src)
    {
        if (src == null) return null;
        if (greyOf.TryGetValue(src, out var g) && g != null) return g;
        int w = Mathf.Min(src.width, 256), h = Mathf.Min(src.height, 256);
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var prev = RenderTexture.active;
        Graphics.Blit(src, rt);
        RenderTexture.active = rt;
        g = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "guard_grey_" + src.name, filterMode = src.filterMode, wrapMode = src.wrapMode };
        g.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        var px = g.GetPixels();
        float sum = 0f;
        for (int i = 0; i < px.Length; i++) sum += px[i].r * 0.3f + px[i].g * 0.59f + px[i].b * 0.11f;
        float k = Mathf.Clamp(0.8f / Mathf.Max(0.05f, sum / px.Length), 1f, 6f);
        for (int i = 0; i < px.Length; i++)
        {
            float l = Mathf.Clamp01((px[i].r * 0.3f + px[i].g * 0.59f + px[i].b * 0.11f) * k);
            px[i] = new Color(l, l, l, 1f);
        }
        g.SetPixels(px);
        g.Apply(true, true);
        greyOf[src] = g;
        return g;
    }

    static GameObject Template(BossGuardDef g, AntRole role)
    {
        if (templates.TryGetValue(g, out var t) && t != null) return t;
        if (holder == null)
        {
            var h = new GameObject("BossGuardTemplates");
            h.SetActive(false);
            Object.DontDestroyOnLoad(h);
            holder = h.transform;
        }
        t = new GameObject("Guard_" + g.nameRu);
        t.transform.SetParent(holder, false);
        Build(t.transform, g, role != null ? role.modelSize : new Vector3(6f, 2.6f, 6.7f));
        templates[g] = t;
        return t;
    }

    static void Build(Transform root, BossGuardDef g, Vector3 size)
    {
        float W = size.x, H = size.y, L = size.z;
        Color c = g.accent;
        var p = g.parts;
        if ((p & GuardPart.Plates) != 0)
        {
            Piece(root, PrimitiveType.Sphere, new Vector3(0f, H * 0.66f, -L * 0.04f), new Vector3(W * 0.5f, H * 0.2f, L * 0.32f), Vector3.zero, c);
            Piece(root, PrimitiveType.Sphere, new Vector3(0f, H * 0.62f, -L * 0.27f), new Vector3(W * 0.46f, H * 0.18f, L * 0.3f), new Vector3(-8f, 0f, 0f), c * 0.85f);
        }
        if ((p & GuardPart.Plate) != 0)
            Piece(root, PrimitiveType.Sphere, new Vector3(0f, H * 0.82f, -L * 0.12f), new Vector3(W * 0.5f, H * 0.18f, L * 0.4f), Vector3.zero, c);
        if ((p & GuardPart.Horn) != 0)
            Piece(root, PrimitiveType.Capsule, new Vector3(0f, H * 0.72f, L * 0.42f), new Vector3(W * 0.07f, L * 0.09f, W * 0.07f), new Vector3(60f, 0f, 0f), c * 0.7f);
        if ((p & GuardPart.Sac) != 0)
            Piece(root, PrimitiveType.Sphere, new Vector3(0f, H * 0.62f, -L * 0.36f), new Vector3(W * 0.42f, H * 0.5f, L * 0.3f), Vector3.zero, c);
        if ((p & GuardPart.EggPod) != 0)
        {
            float e = W * 0.17f;
            Piece(root, PrimitiveType.Sphere, new Vector3(-W * 0.1f, H * 0.9f, -L * 0.12f), new Vector3(e, e * 0.9f, e * 1.3f), Vector3.zero, c);
            Piece(root, PrimitiveType.Sphere, new Vector3(W * 0.1f, H * 0.9f, -L * 0.15f), new Vector3(e, e * 0.9f, e * 1.3f), Vector3.zero, c);
            Piece(root, PrimitiveType.Sphere, new Vector3(0f, H * 0.95f, -L * 0.3f), new Vector3(e, e * 0.9f, e * 1.3f), Vector3.zero, c * 0.95f);
        }
        if ((p & GuardPart.Crown) != 0)
            for (int i = -1; i <= 1; i++)
                Piece(root, PrimitiveType.Capsule, new Vector3(i * W * 0.07f, H * 0.82f, L * 0.36f), new Vector3(W * 0.04f, H * 0.12f, W * 0.04f), new Vector3(-15f, 0f, -i * 25f), g.tint * 0.6f);
        if ((p & GuardPart.SpiderLegs) != 0)
            for (int s = -1; s <= 1; s += 2)
                for (int k = 0; k < 2; k++)
                {
                    float z = (k == 0 ? 0.08f : -0.12f) * L;
                    Piece(root, PrimitiveType.Cube, new Vector3(s * W * 0.42f, H * 0.62f, z), new Vector3(W * 0.5f, H * 0.05f, H * 0.05f), new Vector3(0f, s * (k == 0 ? -20f : 20f), s * -30f), c);
                    Piece(root, PrimitiveType.Cube, new Vector3(s * W * 0.68f, H * 0.42f, z), new Vector3(H * 0.04f, H * 0.4f, H * 0.04f), new Vector3(0f, 0f, s * 15f), c);
                }
        if ((p & GuardPart.Eyes) != 0)
            for (int i = 0; i < 4; i++)
            {
                float x = (i % 2 == 0 ? -1f : 1f) * W * (i < 2 ? 0.06f : 0.12f);
                float y = H * (i < 2 ? 0.66f : 0.6f);
                Piece(root, PrimitiveType.Sphere, new Vector3(x, y, L * 0.46f), Vector3.one * W * 0.045f, Vector3.zero, EyeColor);
            }
        if ((p & GuardPart.Scythes) != 0)
            for (int s = -1; s <= 1; s += 2)
            {
                // Mantis arm: an upper bar raised forward, then a long thin blade hanging down and forward.
                Piece(root, PrimitiveType.Cube, new Vector3(s * W * 0.18f, H * 0.75f, L * 0.4f), new Vector3(W * 0.05f, W * 0.05f, L * 0.3f), new Vector3(-30f, 0f, 0f), c * 0.6f);
                Piece(root, PrimitiveType.Cube, new Vector3(s * W * 0.18f, H * 0.6f, L * 0.62f), new Vector3(W * 0.03f, H * 0.14f, L * 0.5f), new Vector3(40f, 0f, 0f), c);
            }
        if ((p & GuardPart.BoneSpikes) != 0)
            for (int i = 0; i < 4; i++)
            {
                float z = Mathf.Lerp(0.18f, -0.36f, i / 3f) * L;
                Piece(root, PrimitiveType.Capsule, new Vector3(0f, H * 0.92f, z), new Vector3(W * 0.06f, H * 0.2f, W * 0.06f), new Vector3(-25f, 0f, 0f), c);
            }
    }

    static void Piece(Transform root, PrimitiveType type, Vector3 pos, Vector3 scale, Vector3 euler, Color col)
    {
        var go = Ps1Style.Primitive(type);
        var col3d = go.GetComponent<Collider>();
        if (col3d != null) Object.DestroyImmediate(col3d);
        go.name = type.ToString();
        go.transform.SetParent(root, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        if (r != null)
        {
            r.sharedMaterial = Mat(r.sharedMaterial, col);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    static Material Mat(Material src, Color c)
    {
        c.a = 1f;
        if (mats.TryGetValue(c, out var m) && m != null) return m;
        m = new Material(src) { name = "GuardPart" };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        mats[c] = m;
        return m;
    }
}
