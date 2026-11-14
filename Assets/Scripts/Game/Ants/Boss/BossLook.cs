using System.Collections.Generic;
using UnityEngine;

// Boss body colours: every boss wears the ordinary dark-brown ant chitin (like its guards); the colour of the evolution stage it was
// born at shows only as a few tiger/leopard-style stripes (Ps1/Lit stripe paint, the same one evolved ants use). Glow, bone and
// dark materials keep the model's own colours. Docs/Design/BOSSES.md
public static class BossLook
{
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int StripeColorId = Shader.PropertyToID("_StripeColor");
    static readonly int StripeParamId = Shader.PropertyToID("_StripeParam");
    static readonly List<Material> tmp = new List<Material>();
    static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

    const float StripeShare = 0.2f;     // share of the body covered by stripes ("not too many")
    const float StripeFrequency = 0.3f; // bands per model unit (the models are ~10 units long: a few wide bands)

    static bool Brown(string n, out Color c)
    {
        if (n.StartsWith("Chitin_A")) { c = new Color(0.17f, 0.095f, 0.05f); return true; }
        if (n.StartsWith("Chitin_B")) { c = new Color(0.25f, 0.145f, 0.08f); return true; }
        if (n.StartsWith("Flesh")) { c = new Color(0.3f, 0.17f, 0.12f); return true; }
        if (n.StartsWith("Accent")) { c = new Color(0.21f, 0.12f, 0.07f); return true; }
        c = Color.white; return false;
    }

    public static void Apply(GameObject model, int tier)
    {
        if (model == null) return;
        tier = Mathf.Clamp(tier, 1, Evolution.MaxTier);
        Color sc = Evolution.StripeColor(tier);
        if (tier == 5) sc = new Color(0.32f, 0.3f, 0.34f);      // black stripes vanish on dark brown: dark grey instead
        var stripe = new Vector4(sc.r, sc.g, sc.b, StripeShare);
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            r.GetSharedMaterials(tmp);
            var mats = tmp.ToArray();
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null || !Brown(mats[i].name, out var brown)) continue;
                mats[i] = Painted(mats[i], brown, stripe, tier);
                changed = true;
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    // One PS1-lit copy per source material and stage (the stripe paint needs Ps1/Lit; the FBX materials are plain URP Lit).
    static Material Painted(Material src, Color brown, Vector4 stripe, int tier)
    {
        string key = src.name + "#" + tier;
        if (cache.TryGetValue(key, out var m) && m != null) return m;
        m = new Material(src) { name = src.name + "_t" + tier };
        Ps1Style.Born(m, true);
        m.SetColor(BaseColorId, brown);
        m.SetVector(StripeColorId, stripe);
        m.SetVector(StripeParamId, new Vector4(StripeFrequency, (tier * 0.21f) % 1f, 0f, 0f));
        cache[key] = m;
        return m;
    }
}
