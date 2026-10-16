using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// PS1 atmosphere (stage 3): short dark fog tuned by time of day / weather, banded gradient sky matching the fog,
// harder low-res shadows, SSAO off and bloom turned down. Everything is applied only while Ps1Style.Enabled and
// restored when it is switched off. Reads DayNightCycle / WeatherSystem, edits neither.
// Runs after DayNightCycle each frame so its RenderSettings fog wins (terrain and other non-PS1 shaders fade too).
// Plan and status: Docs/Design/PS1_STYLE.md
[DefaultExecutionOrder(200)]
public class Ps1Atmosphere : MonoBehaviour
{
    // --- tuning ---
    public static bool Fog = true, Sky = true, Shadows = true, Post = true;
    public static float FogStartDay = 18f, FogEndDay = 240f;    // clear day
    public static float FogEndNight = 110f;
    public static float FogEndStorm = 70f;                      // rain / cloud pulls the far end in
    public static float FogEndThick = 38f;                      // WeatherType.Fog
    public static int ShadowRes = 1024;
    public static float BloomScale = 0.35f;

    public static bool Active { get; private set; }             // PS1 atmosphere currently applied (GraphicsApplier backs off)

    static Ps1Atmosphere inst;
    UniversalRenderPipelineAsset urp;
    int origShadowRes;
    Material skyMat, origSky;
    bool hasOrigSky;
    LightShadows? sunOrig;
    Light sunLight;
    readonly System.Collections.Generic.Dictionary<Bloom, float> bloomOrig = new System.Collections.Generic.Dictionary<Bloom, float>();
    readonly System.Collections.Generic.Dictionary<ScreenSpaceAmbientOcclusion, bool> ssaoOrig = new System.Collections.Generic.Dictionary<ScreenSpaceAmbientOcclusion, bool>();
    float nextScan;
    bool fogApplied;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (inst != null) return;
        var go = new GameObject("Ps1Atmosphere");
        DontDestroyOnLoad(go);
        inst = go.AddComponent<Ps1Atmosphere>();
    }

    // Current horizon colour (== fog colour): other PS1 code (stage 4/5) can read it.
    public static Color HorizonColor { get; private set; } = new Color(0.62f, 0.68f, 0.78f);

    void LateUpdate()
    {
        bool want = Ps1Style.Enabled;
        if (!want) { if (Active) Revert(); return; }
        if (!Active) Begin();

        var dn = DayNightCycle.Instance;
        var wx = WeatherSystem.Instance;
        float night = dn != null ? dn.Night : 0f;
        float hour = dn != null ? dn.Hour : 12f;
        float cloud = wx != null ? wx.Cloud : 0f;
        float rain = wx != null ? wx.Rain : 0f;
        float thick = wx != null ? wx.Fog : 0f;

        // sun elevation proxy from the hour (same curve as DayNightCycle): glow 0 at night, 1 by day; dusk peaks at the horizon
        float elev = Mathf.Sin((hour - 6f) / 24f * Mathf.PI * 2f);
        float glow = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.30f, 0.30f, elev));
        float dusk = (1f - Mathf.Clamp01(Mathf.Abs(elev) * 3.5f)) * (1f - night * 0.6f);

        Color dayH = Color.Lerp(new Color(0.60f, 0.68f, 0.82f), new Color(0.50f, 0.52f, 0.56f), Mathf.Max(cloud, rain));
        Color nightH = new Color(0.03f, 0.04f, 0.09f);
        Color horizon = Color.Lerp(nightH, dayH, glow);
        horizon = Color.Lerp(horizon, new Color(0.85f, 0.42f, 0.26f), dusk * 0.55f * (1f - Mathf.Max(cloud, rain) * 0.6f));
        horizon = Color.Lerp(horizon, Color.Lerp(new Color(0.05f, 0.06f, 0.08f), new Color(0.58f, 0.60f, 0.62f), glow), thick * 0.8f);
        Color top = Color.Lerp(new Color(0.008f, 0.012f, 0.04f), Color.Lerp(new Color(0.22f, 0.40f, 0.78f), new Color(0.38f, 0.40f, 0.44f), Mathf.Max(cloud, rain)), glow);
        top = Color.Lerp(top, horizon, thick);
        HorizonColor = horizon;

        float fogEnd = Mathf.Lerp(FogEndNight, FogEndDay, glow);
        fogEnd = Mathf.Lerp(fogEnd, FogEndStorm, Mathf.Clamp01(rain + cloud * 0.5f));
        fogEnd = Mathf.Lerp(fogEnd, FogEndThick, thick);
        fogEnd /= Mathf.Max(0.25f, GameSettings.FogScale);
        float fogStart = Mathf.Min(FogStartDay, fogEnd * 0.2f);

        if (Fog)
        {
            Ps1Style.OverrideFog = true;
            Ps1Style.FogStart = fogStart; Ps1Style.FogEnd = fogEnd; Ps1Style.FogColor = horizon;
            // non-PS1 shaders (terrain) use the scene fog: same range and colour so the ground fades with the rest
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
            RenderSettings.fogColor = horizon;
            fogApplied = true;
        }
        if (Sky && skyMat != null)
        {
            skyMat.SetColor("_Top", top);
            skyMat.SetColor("_Horizon", horizon);
            if (RenderSettings.skybox != skyMat) RenderSettings.skybox = skyMat;
        }
        if (Shadows) ApplyShadows();
        if (Post && Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + 1f; ApplyPost(true); }
    }

    void Begin()
    {
        Active = true;
        urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp != null) { origShadowRes = urp.mainLightShadowmapResolution; }
        var sh = Shader.Find("Ps1/Sky");
        if (sh != null && skyMat == null) skyMat = new Material(sh) { name = "Ps1Sky", hideFlags = HideFlags.HideAndDontSave };
        if (skyMat != null) skyMat.SetFloat("_Bands", 6f);
        if (!hasOrigSky) { origSky = RenderSettings.skybox; hasOrigSky = true; }
    }

    void Revert()
    {
        Active = false;
        if (Ps1Style.OverrideFog && fogApplied) Ps1Style.OverrideFog = false;
        fogApplied = false;
        if (urp != null) { urp.mainLightShadowmapResolution = origShadowRes; }
        if (sunLight != null && sunOrig.HasValue) sunLight.shadows = sunOrig.Value;
        sunOrig = null;
        if (hasOrigSky && RenderSettings.skybox == skyMat) RenderSettings.skybox = origSky;
        hasOrigSky = false;
        ApplyPost(false);
        // DayNightCycle rewrites fog/ambient next frame; with no cycle the scene fog stays as set, acceptable.
    }

    void ApplyShadows()
    {
        if (urp == null) return;
        if (urp.mainLightShadowmapResolution != ShadowRes) urp.mainLightShadowmapResolution = ShadowRes;
        if (sunLight == null) sunLight = RenderSettings.sun;
        if (sunLight != null)
        {
            if (!sunOrig.HasValue && sunLight.shadows != LightShadows.None) sunOrig = sunLight.shadows;
            if (sunLight.shadows == LightShadows.Soft) sunLight.shadows = LightShadows.Hard;
        }
    }

    void ApplyPost(bool on)
    {
        foreach (var volume in FindObjectsByType<Volume>())
        {
            if (!volume.isGlobal || volume.profile == null) continue;
            if (volume.profile.TryGet(out Bloom b))
            {
                if (on) { if (!bloomOrig.ContainsKey(b)) bloomOrig[b] = b.intensity.value; b.intensity.value = bloomOrig[b] * BloomScale; }
                else if (bloomOrig.TryGetValue(b, out float o)) b.intensity.value = o;
            }
        }
        foreach (var s in Resources.FindObjectsOfTypeAll<ScreenSpaceAmbientOcclusion>())
        {
            if (on) { if (!ssaoOrig.ContainsKey(s)) ssaoOrig[s] = s.isActive; s.SetActive(false); }
            else if (ssaoOrig.TryGetValue(s, out bool a)) s.SetActive(a);
        }
        if (!on) { bloomOrig.Clear(); ssaoOrig.Clear(); }
    }

    void OnDestroy() { if (inst == this) { if (Active) Revert(); inst = null; } }
}
