using System.Collections.Generic;
using UnityEngine;

// Floor lamps of the base (BASE_REWORK.md; replaced the old lamp posts of BaseLights). Level 1: warm, dim; level 2:
// bright neutral white. Low lamps along the inner side of the walls and round the hangar; every lamp has a bulb and
// a soft ground pool, a part of them also a real point light (URP and the PS1 shader allow 4 lights per object).
// Fades in with DayNightCycle.Night and is off while the truck is far away. Placeholder primitives until Blender lamps exist.
public class BaseLamps : MonoBehaviour
{
    const float ActiveDistance = 220f;
    const float WallInset = 3.2f;
    const float WallSpacing = 15f;
    const int LightEvery = 3;                  // every n-th wall lamp gets a real light

    BaseDefense defense;
    readonly List<Transform> pools = new List<Transform>();
    readonly List<Renderer> poolRenderers = new List<Renderer>();
    readonly List<Light> lights = new List<Light>();
    Material bulbMat, poolMat, housingMat;
    Texture2D poolTex;
    Transform root;                            // own child: this component sits on the base itself, never toggle its other children
    float glow;
    bool built;
    int builtTier = -1;

    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int Color0 = Shader.PropertyToID("_Color");

    public void Init(BaseDefense owner) => defense = owner;

    void Update()
    {
        var game = GameManager.Instance;
        var cycle = DayNightCycle.Instance;
        int tier = defense.LampTier;
        if (tier == 0 || game == null || cycle == null || !game.IsStarted)
        {
            if (built && glow > 0f) { glow = 0f; Apply(tier == 0 ? 1 : tier, 0f); }
            if (built) SetVisible(false);
            return;
        }
        if (!built) Build();
        SetVisible(true);
        float want = defense.Previewing ? 1f : Mathf.Clamp01((cycle.Night - 0.05f) * 2.5f);
        var truck = game.LocalTruck;
        bool near = truck == null || (truck.transform.position - defense.transform.position).sqrMagnitude < ActiveDistance * ActiveDistance;
        if (!near) want = 0f;
        glow = Mathf.MoveTowards(glow, want, Time.unscaledDeltaTime * (defense.Previewing ? 2f : 0.35f));
        Apply(tier, glow);
    }

    void SetVisible(bool on)
    {
        if (root != null && root.gameObject.activeSelf != on) root.gameObject.SetActive(on);
    }

    // Colours, light strength and pool size of the current tier at this night-glow.
    void Apply(int tier, float g)
    {
        if (tier != builtTier)
        {
            builtTier = tier;
            float size = BaseUpgrades.LampPoolSize(tier);
            foreach (var p in pools) p.localScale = new Vector3(size, size, 1f);
            foreach (var l in lights) { l.color = BaseUpgrades.LampColor(tier); l.range = BaseUpgrades.LampRange(tier); }
        }
        Color c = BaseUpgrades.LampColor(tier);
        foreach (var l in lights)
        {
            l.intensity = BaseUpgrades.LampIntensity(tier) * g;
            l.enabled = g > 0.01f;
        }
        var bulb = Color.Lerp(new Color(0.12f, 0.12f, 0.13f), c * (tier >= 2 ? 2.0f : 1.8f), g);
        bulbMat.SetColor(BaseColor, bulb);
        bulbMat.SetColor(Color0, bulb);
        // The pool modulates the floor instead of painting a pale veil over its texture.
        float alpha = BaseUpgrades.LampPoolAlpha(tier) * g;
        poolMat.SetVector(BaseColor, new Vector4(alpha * (1f + c.r * 4f), alpha * (1f + c.g * 4f), alpha * (1f + c.b * 4f), alpha));
        foreach (var r in poolRenderers) r.enabled = g > 0.01f;
    }

    void Build()
    {
        built = true;
        root = new GameObject("Lamps").transform;
        root.SetParent(transform, false);
        var litShader = Shader.Find("Universal Render Pipeline/Unlit");
        bulbMat = new Material(litShader) { name = "LampBulb" };
        housingMat = new Material(litShader) { name = "LampHousing" };
        housingMat.SetColor(BaseColor, new Color(0.12f, 0.12f, 0.13f));
        poolTex = MakePoolTexture();
        // Reuse the build-retained ground modulation shader; its fog fades to neutral blending.
        var poolTemplate = Resources.Load<Material>("Fx/TyreTrackMul");
        poolMat = poolTemplate != null ? new Material(poolTemplate) : new Material(Shader.Find("Truck/TyreTrackMul"));
        poolMat.name = "LampPool";
        poolMat.SetTexture("_BaseMap", poolTex);

        var spots = new List<Vector3>();
        float hx = defense.InnerHalfX - WallInset, hz = defense.InnerHalfZ - WallInset;
        float perimeter = 4f * (hx + hz);
        int n = Mathf.RoundToInt(perimeter / WallSpacing);
        for (int i = 0; i < n; i++)
        {
            Vector3 p = OnRect((i + 0.5f) / n * perimeter, hx, hz);
            if (Mathf.Abs(p.z) > hz - 0.1f && Mathf.Abs(p.x) < 10f) continue;      // keep the gate lanes clear
            spots.Add(p);
        }
        int wallLamps = spots.Count;
        var hangar = defense.baseController != null ? defense.baseController.hangar : null;
        float ax = (hangar != null ? hangar.outerSize.x * 0.5f : 14f) + 4f, az = (hangar != null ? hangar.outerSize.z * 0.5f : 19f) + 3f;
        foreach (float sx in new[] { -ax, ax })
            foreach (float sz in new[] { -az, 0f, az }) spots.Add(new Vector3(sx, 0f, sz));

        for (int i = 0; i < spots.Count; i++)
            Lamp(defense.transform.TransformPoint(spots[i]), i >= wallLamps || (i % LightEvery == 0));
        builtTier = -1;
    }

    // Point on a rectangle (half sizes hx, hz) after s metres, clockwise from the middle of the north side.
    static Vector3 OnRect(float s, float hx, float hz)
    {
        float p = 4f * (hx + hz);
        s = ((s % p) + p) % p;
        if (s < hx) return new Vector3(s, 0f, hz);
        s -= hx;
        if (s < hz * 2f) return new Vector3(hx, 0f, hz - s);
        s -= hz * 2f;
        if (s < hx * 2f) return new Vector3(hx - s, 0f, -hz);
        s -= hx * 2f;
        if (s < hz * 2f) return new Vector3(-hx, 0f, -hz + s);
        s -= hz * 2f;
        return new Vector3(-hx + s, 0f, hz);
    }

    void Lamp(Vector3 foot, bool realLight)
    {
        foot.y = GroundY(foot);
        var housing = Ps1Style.Primitive(PrimitiveType.Cylinder);
        Prim(housing, "LampHousing", foot + Vector3.up * 0.3f, new Vector3(0.55f, 0.3f, 0.55f), housingMat);
        var bulb = Ps1Style.Primitive(PrimitiveType.Sphere);
        Prim(bulb, "LampBulb", foot + Vector3.up * 0.75f, new Vector3(0.45f, 0.38f, 0.45f), bulbMat);
        var pool = Ps1Style.Primitive(PrimitiveType.Quad);
        Prim(pool, "LightPool", foot + Vector3.up * 0.07f, new Vector3(16f, 16f, 1f), poolMat);
        pool.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var pr = pool.GetComponent<Renderer>();
        pr.receiveShadows = false;
        pools.Add(pool.transform);
        poolRenderers.Add(pr);
        if (!realLight) return;
        var go = new GameObject("LampLight");
        go.transform.SetParent(root, false);
        go.transform.position = foot + Vector3.up * 1.6f;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.shadows = LightShadows.None;
        l.intensity = 0f;
        l.enabled = false;
        lights.Add(l);
    }

    void Prim(GameObject go, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        go.name = name;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        go.transform.SetParent(root, false);
        go.transform.position = pos;
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    static float GroundY(Vector3 p)
    {
        if (Physics.Raycast(p + Vector3.up * 40f, Vector3.down, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore)) return hit.point.y;
        return p.y;
    }

    static Texture2D MakePoolTexture()
    {
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LampPoolTex" };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(n * 0.5f - 0.5f, n * 0.5f - 0.5f)) / (n * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                a *= a;
                // Premultiplied mask: rgb + 1 - alpha is neutral outside the pool.
                tex.SetPixel(x, y, new Color(a, a, a, a));
            }
        tex.Apply(false, true);
        return tex;
    }
}
