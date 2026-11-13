using System.Collections.Generic;
using UnityEngine;

// Global controls for the PS1 look. Every "Ps1/Lit" material reads the _Ps1_* shader globals pushed here.
// Also holds the runtime helpers that swap URP Lit/SimpleLit/Unlit materials to the PS1 shader
// (used by the editor converter and by code that creates or imports materials at runtime).
// Plan and status: Docs/Design/PS1_STYLE.md
public class Ps1Style : MonoBehaviour
{
    public const string ShaderName = "Ps1/Lit";

    // PS1 is THE look: always on, no player switch. No vertex snapping, no affine texture mapping (removed on purpose).
    public const bool Enabled = true;
    // Internal 3D resolution as a fraction of the screen (point-upscaled, UI stays full-res). Lower = chunkier pixels.
    // Applied by GraphicsApplier to the URP asset (renderScale + Point upscaling filter). Tweak this one number.
    public const float PixelScale = 0.5f;   // = Medium pixelation (default)
    public static float ColorBits = 4f;            // bits per channel (PS1 = 5, 4 = fewer colours)
    public static float DitherStrength = 0f;       // 0..1
    public static bool OverrideFog;                // true: use the values below instead of the scene's RenderSettings fog
    public static float FogStart = 20f, FogEnd = 150f;
    public static Color FogColor = new Color(0.45f, 0.5f, 0.55f, 1f);

    // Vertex-light grade (stage 3)
    // The old shader scaled sun x1.35 / ambient x0.7; the light rig does that now (DayNightCycle, MenuBackdrop) so plain Lit
    // baked models and the remaining Ps1/Lit objects get the same light.
    public const float SunMul = 1.35f, AmbMul = 0.7f;
    public static float MainGain = 1f;             // main light multiplier
    public static float AmbientGain = 1f;          // SH/ambient multiplier
    public static float LightSaturation = 1.4f;    // 1 = unchanged
    public static float DarkCrush = 1.15f;         // >1 darkens the lows
    public static float AmbientFloor = 0.075f;     // minimum light so night is not pure black

    // Post-process (stage 4)
    public static float PostIntensity = 0f;       // 0..1 master multiplier, 0 = pass skipped
    public static float PostBarrel = 0f, PostVignette = 0.3f, PostChroma = 0f;   // clean image, light vignette only
    public static float PostGrain = 0f;            // grain + scanline strength
    public static float PostContrast = 1.08f, PostSaturation = 1.12f;

    static Ps1Style inst;
    static Shader shader;
    int lastW, lastH;

    public static Shader Shader
    {
        get
        {
            if (shader == null) shader = Shader.Find(ShaderName);
#if UNITY_EDITOR
            // During model import Shader.Find can miss a project shader that is not loaded yet: load it by path.
            if (shader == null) shader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Ps1/Ps1Lit.shader");
#endif
            return shader;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (inst != null) return;
        var go = new GameObject("Ps1Style");
        DontDestroyOnLoad(go);
        inst = go.AddComponent<Ps1Style>();
        QualitySettings.lodBias = Mathf.Min(QualitySettings.lodBias, 0.5f);   // simpler LODs sooner
        Push();
    }

    void Update()
    {
        // Cheap enough to push every frame (a handful of globals); lets debug edits apply live.
        Push();
    }

    // Push all values to the shader globals. Call after changing any setting.
    public static void Push()
    {
        Shader.SetGlobalFloat("_Ps1_Enabled", 1f);
        Shader.SetGlobalVector("_Ps1_Colour", new Vector4(ColorBits, DitherStrength, 0f, 0f));
        Shader.SetGlobalVector("_Ps1_Fog", new Vector4(OverrideFog ? 1f : 0f, FogStart, FogEnd, 0f));
        // Same convention as RenderSettings.fogColor and the sky material colours: the numbers are treated as sRGB and
        // converted to linear, so the PS1 shader's own fog matches the terrain fog and the sky. (A raw global colour was
        // read as linear and came out ~2.5x brighter: far PS1 objects turned pale against a dark sky.)
        Shader.SetGlobalVector("_Ps1_FogColor", FogColor.linear);
        Shader.SetGlobalVector("_Ps1_Light", new Vector4(MainGain, AmbientGain, LightSaturation, DarkCrush));
        Shader.SetGlobalVector("_Ps1_Post", new Vector4(PostIntensity, PostBarrel, PostVignette, PostChroma));
        Shader.SetGlobalVector("_Ps1_Post2", new Vector4(PostGrain, PostContrast, PostSaturation, 0f));
        Shader.SetGlobalVector("_Ps1_Light2", new Vector4(AmbientFloor, 0f, 0f, 0f));
    }

    // True for materials already on the PS1 shader.
    public static bool IsPs1(Material m) => m != null && m.shader != null && m.shader.name == ShaderName;

    // ---- world tiles (Godot-port look): a small point-sampled tile in world space x material colour x grunge ----
    static readonly Dictionary<string, Texture2D> tiles = new Dictionary<string, Texture2D>();
    public static Texture2D Tile(string name)
    {
        if (!tiles.TryGetValue(name, out var t) || t == null) tiles[name] = t = Resources.Load<Texture2D>("Style/" + name);
        return t;
    }

    static bool Has(string n, params string[] parts) { foreach (var p in parts) if (n.IndexOf(p, System.StringComparison.OrdinalIgnoreCase) >= 0) return true; return false; }
    static bool Starts(string n, params string[] parts) { foreach (var p in parts) if (n.StartsWith(p, System.StringComparison.Ordinal)) return true; return false; }

    // Tile, tiles per metre and grunge strength picked from the material name.
    public static void PickTile(string raw, out string tile, out float tiling, out float grunge)
    {
        string n = raw.Replace(" (Instance)", "").Replace("_ps1", "");
        if (n.StartsWith("Mat_")) n = n.Substring(4);
        grunge = 0.35f;
        if (Has(n, "Glow", "Lamp", "Lens", "Glass", "Eye", "Water", "Tracer", "Ember", "Energy", "Bulb", "Wound", "Orb", "Projectile"))
        { tile = null; tiling = 1f; grunge = 0f; }
        else if (Starts(n, "A_", "G_", "ABA_", "ABB_", "ABC_") || Has(n, "Ant", "Larva", "Queen")) { tile = "chitin"; tiling = 0.8f; }
        else if (Has(n, "BasePad", "HangarFloor")) { tile = "dirt"; tiling = 0.16f; }   // base floors: same texel density as the terrain tiles (32 px per 6.25 m)
        else if (Starts(n, "H_") || Has(n, "Mound", "Dirt", "Soil", "Mud", "Clay", "Sand", "Gravel", "Asphalt", "Anthill", "Rubble", "Debris", "Pad")) { tile = "dirt"; tiling = 0.25f; }
        else if (Has(n, "Leaf", "Grass", "Moss", "Pine", "Fern", "Corn", "Cabbage", "Weeds", "Wheat", "Hay", "Straw", "trunk")) { tile = "ground"; tiling = 0.5f; }
        else if (Starts(n, "T_", "Body_", "W_", "AP_", "TL_") || Has(n, "Car", "Enamel", "Fur", "Feather", "Rubber", "Tyre", "Turret", "Barrel", "Armor", "Truck", "Trailer", "Ammo")) { tile = "paint"; tiling = 0.5f; }
        else { tile = "siding"; tiling = 0.2f; }
    }

    // Material that is on the tile shader but still has no tile / texture assigned.
    public static bool NeedsStyle(Material m)
    {
        if (!IsPs1(m) || !m.HasProperty("_WorldMap") || m.GetFloat("_WorldMap") > 0.5f) return false;
        var t = m.GetTexture("_BaseMap");
        return t == null || t == Texture2D.whiteTexture;
    }

    // Apply the tile look to a material that is already on the tile shader and carries no texture of its own.
    public static void ApplyTile(Material m)
    {
        PickTile(m.name, out var tile, out float tiling, out float grunge);
        m.SetTexture("_BaseMap", tile == null ? Texture2D.whiteTexture : Tile(tile));
        m.SetTextureScale("_BaseMap", Vector2.one);
        m.SetTextureOffset("_BaseMap", Vector2.zero);
        m.SetFloat("_WorldMap", 1f);
        m.SetFloat("_ObjectSpace", tile == "chitin" || tile == "paint" ? 1f : 0f);   // trucks, ants, turrets: the tile must move with them
        m.SetFloat("_Tiling", tiling);
        m.SetFloat("_Grunge", grunge);
        m.SetFloat("_GrungeCell", 0.5f);
    }

    // Restyle an already-PS1 material in place. Returns true when it changed.
    public static bool Restyle(Material m)
    {
        if (!NeedsStyle(m)) return false;
        ApplyTile(m);
        return true;
    }

    // Swap a URP Lit / SimpleLit / Unlit (or Standard) material to the tile shader, keeping colour,
    // emission, cutout / transparent mode. A real base map is kept (mesh UVs); otherwise a world tile is applied.
    // Returns true when the material was changed.
    public static bool Convert(Material m)
    {
        if (m == null || Shader == null) return false;
        if (IsPs1(m)) return Restyle(m);
        string n = m.shader != null ? m.shader.name : "";
        // Lit-family only: Unlit/Particles/Terrain/Sprites (FX, UI, bars, ground splat) keep their shader.
        bool known = n == "Universal Render Pipeline/Lit" || n == "Universal Render Pipeline/Simple Lit"
                  || n == "Universal Render Pipeline/Baked Lit" || n == "Standard";
        if (!known) return false;

        Texture tex = null;
        Vector2 scale = Vector2.one, offset = Vector2.zero;
        Color col = Color.white, emis = Color.black;
        if (m.HasProperty("_BaseMap")) { tex = m.GetTexture("_BaseMap"); scale = m.GetTextureScale("_BaseMap"); offset = m.GetTextureOffset("_BaseMap"); }
        else if (m.HasProperty("_MainTex")) { tex = m.GetTexture("_MainTex"); scale = m.GetTextureScale("_MainTex"); offset = m.GetTextureOffset("_MainTex"); }
        if (m.HasProperty("_BaseColor")) col = m.GetColor("_BaseColor");
        else if (m.HasProperty("_Color")) col = m.GetColor("_Color");
        if (m.HasProperty("_EmissionColor") && m.IsKeywordEnabled("_EMISSION")) emis = m.GetColor("_EmissionColor");
        bool clipOn = m.HasProperty("_AlphaClip") ? m.GetFloat("_AlphaClip") > 0.5f : m.IsKeywordEnabled("_ALPHATEST_ON");
        float cutoff = m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : 0.5f;
        bool transparent = m.HasProperty("_Surface") && m.GetFloat("_Surface") > 0.5f;
        float cull = m.HasProperty("_Cull") ? m.GetFloat("_Cull") : 2f;
        int queue = m.renderQueue;

        m.shader = Shader;
        m.SetTexture("_BaseMap", tex);
        m.SetTextureScale("_BaseMap", scale);
        m.SetTextureOffset("_BaseMap", offset);
        m.SetColor("_BaseColor", col);
        m.SetColor("_EmissionColor", emis);
        m.SetFloat("_Cutoff", cutoff);
        m.SetFloat("_Cull", cull);
        SetKeyword(m, "_ALPHATEST_ON", clipOn, "_AlphaClip");
        if (tex == null || tex == Texture2D.whiteTexture) ApplyTile(m);
        else { m.SetFloat("_WorldMap", 0f); m.SetFloat("_Grunge", 0f); }
        SetTransparent(m, transparent);
        // Ground overlays (asphalt ribbons, road lines, base pad) sit only ~2 cm above the terrain so wheels do not
        // sink into them; a depth offset keeps them drawn over the terrain where its LOD rises at a distance.
        bool overlay = m.name.Contains("Asphalt") || m.name.Contains("LineWhite") || m.name.Contains("BasePad");
        m.SetFloat("_OffsetFactor", overlay ? -1f : 0f);
        m.SetFloat("_OffsetUnits", overlay ? -2f : 0f);
        // keep the original queue for cutout / transparent, opaque stays at Geometry
        m.renderQueue = transparent ? Mathf.Max(queue, 3000) : (clipOn ? Mathf.Max(queue, 2450) : 2000);
        return true;
    }

    public static void SetTransparent(Material m, bool transparent)
    {
        m.SetFloat("_Surface", transparent ? 1f : 0f);
        m.SetFloat("_SrcBlend", transparent ? (float)UnityEngine.Rendering.BlendMode.SrcAlpha : 1f);
        m.SetFloat("_DstBlend", transparent ? (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha : 0f);
        m.SetFloat("_ZWrite", transparent ? 0f : 1f);
        m.SetOverrideTag("RenderType", transparent ? "Transparent" : "Opaque");
    }

    static void SetKeyword(Material m, string keyword, bool on, string floatProp)
    {
        if (on) m.EnableKeyword(keyword); else m.DisableKeyword(keyword);
        if (m.HasProperty(floatProp)) m.SetFloat(floatProp, on ? 1f : 0f);
    }

    // A material made at runtime is PS1 from the moment it is built: call this when its colour / textures are set
    // (replaces the old once-a-second renderer sweep). moving = rides on a truck / skinned body (tile in object space).
    public static Material Born(Material m, bool moving = false)
    {
        if (m == null) return m;
        Convert(m);
        if (moving && m.HasProperty("_WorldMap") && m.GetFloat("_WorldMap") > 0.5f) m.SetFloat("_ObjectSpace", 1f);
        Ps1WorldApplier.CapTexture(m);
        return m;
    }

    static Material primitiveMat;
    // GameObject.CreatePrimitive with the PS1 material from the start (the built-in default would be plain URP Lit).
    public static GameObject Primitive(PrimitiveType type)
    {
        var go = GameObject.CreatePrimitive(type);
        var r = go.GetComponent<Renderer>();
        if (r == null) return go;
        if (primitiveMat == null)
        {
            var src = r.sharedMaterial;
            primitiveMat = src != null ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            primitiveMat.name = "PrimitiveDefault";
            Born(primitiveMat, false);
        }
        r.sharedMaterial = primitiveMat;
        return go;
    }

    // Convert every material instance of a renderer (instantiates materials like Renderer.materials does).
    public static int ConvertRenderer(Renderer r)
    {
        if (r == null) return 0;
        var mats = r.sharedMaterials;
        int n = 0;
        for (int i = 0; i < mats.Length; i++)
        {
            if (mats[i] == null || (IsPs1(mats[i]) && !NeedsStyle(mats[i]))) continue;
            // Work on an instance so imported/shared assets are not edited at runtime.
            var inst = Application.isPlaying ? new Material(mats[i]) : mats[i];
            if (Convert(inst)) { mats[i] = inst; n++; }
        }
        if (n > 0) r.sharedMaterials = mats;
        return n;
    }

    // Convert all renderers under a root (inactive included).
    public static int ConvertHierarchy(GameObject root)
    {
        int n = 0;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true)) n += ConvertRenderer(r);
        return n;
    }
}
