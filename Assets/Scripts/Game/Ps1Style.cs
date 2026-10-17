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
    // Player option "Pixelation" (GameSettings.Pixelation): 0 off, 1 low, 2 medium (the look before the option existed), 3 high.
    public static readonly string[] PixelNames = { "Выкл", "Низкая", "Средняя", "Высокая" };
    public static readonly float[] PixelScales = { 1f, 0.75f, 0.5f, 0.35f };   // internal 3D resolution
    public static readonly float[] PixelBits = { 8f, 5f, 4f, 4f };             // bits per colour channel
    public static readonly int[] PixelGroundRes = { 64, 32, 16, 8 };           // ground texels per 6 m tile
    public static float ColorBits = 4f;            // bits per channel (PS1 = 5, 4 = fewer colours)
    public static float DitherStrength = 0f;       // 0..1
    public static bool OverrideFog;                // true: use the values below instead of the scene's RenderSettings fog
    public static float FogStart = 20f, FogEnd = 150f;
    public static Color FogColor = new Color(0.45f, 0.5f, 0.55f, 1f);

    // Vertex-light grade (stage 3)
    public static float MainGain = 1.35f;          // main light multiplier
    public static float AmbientGain = 0.7f;        // SH/ambient multiplier
    public static float LightSaturation = 1.4f;    // 1 = unchanged
    public static float DarkCrush = 1.15f;         // >1 darkens the lows
    public static float AmbientFloor = 0.075f;     // minimum light so night is not pure black

    // Post-process (stage 4)
    public static float PostIntensity = 1f;        // 0..1 master multiplier, 0 = pass skipped
    public static float PostBarrel = 0f, PostVignette = 0.3f, PostChroma = 0f;   // clean image, light vignette only
    public static float PostGrain = 0f;            // grain + scanline strength
    public static float PostContrast = 1.08f, PostSaturation = 1.12f;

    static Ps1Style inst;
    static Shader shader;
    int lastW, lastH;

    public static Shader Shader
    {
        get { if (shader == null) shader = Shader.Find(ShaderName); return shader; }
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

    // Swap a URP Lit / SimpleLit / Unlit (or Standard) material to the PS1 shader, keeping base map, colour,
    // emission, cutout / transparent mode. Returns true when the material was changed.
    public static bool Convert(Material m)
    {
        if (m == null || Shader == null || IsPs1(m)) return false;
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
        SetTransparent(m, transparent);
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

    // Convert every material instance of a renderer (instantiates materials like Renderer.materials does).
    public static int ConvertRenderer(Renderer r)
    {
        if (r == null) return 0;
        var mats = r.sharedMaterials;
        int n = 0;
        for (int i = 0; i < mats.Length; i++)
        {
            if (mats[i] == null || IsPs1(mats[i])) continue;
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
