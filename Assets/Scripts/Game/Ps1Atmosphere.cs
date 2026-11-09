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
    public static float FogStartDay = 60f, FogEndDay = 700f;    // clear day: only a far horizon haze (was 8-150 m horror fog, 2026-11-01)
    public static float FogEndNight = 450f;                      // night must not cut the view (was 70 m); darkness comes from light, not fog
    public static float FogEndStorm = 110f;                      // rain / cloud pulls the far end in
    public static float FogEndThick = 120f;                     // HeavyFog (fog 1); was 26 m, then 58 m: whited out the ground by day, walled it off at night
    public static int ShadowRes = 1024;
    public static float BloomScale = 0f;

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
        float hour = dn != null ? dn.SunHour : 12f;   // sun-path hour (day/night are not symmetric on the clock)
        float cloud = wx != null ? wx.Cloud : 0f;
        float rain = wx != null ? wx.Rain : 0f;
        float thick = wx != null ? wx.Fog : 0f;

        // sun elevation proxy from the hour (same curve as DayNightCycle): glow 0 at night, 1 by day; dusk peaks at the horizon
        float elev = Mathf.Sin((hour - 6f) / 24f * Mathf.PI * 2f);
        float glow = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.30f, 0.30f, elev));
        float dusk = (1f - Mathf.Clamp01(Mathf.Abs(elev) * 3.5f)) * (1f - night * 0.6f);

        // Horror fog: dark, sickly grey-green murk instead of a pale haze. Distant things sink into gloom, not white.
        float bad = Mathf.Max(cloud, rain);
        Color dayH = Color.Lerp(new Color(0.20f, 0.24f, 0.21f), new Color(0.26f, 0.29f, 0.28f), bad);
        Color nightH = new Color(0.07f, 0.09f, 0.14f);   // moonlit blue haze, not black (far objects fade into it; 0.02 read as pitch black)
        Color horizon = Color.Lerp(nightH, dayH, glow);
        horizon = Color.Lerp(horizon, new Color(0.32f, 0.09f, 0.06f), dusk * 0.6f * (1f - bad * 0.5f));   // dried-blood dusk
        // Fog weather is a pale white murk by day and a dim blue-grey at night (it was near-black: a black screen at night).
        horizon = Color.Lerp(horizon, Color.Lerp(new Color(0.20f, 0.22f, 0.26f), new Color(0.58f, 0.61f, 0.61f), glow), thick * 0.9f);
        Color top = Color.Lerp(new Color(0.004f, 0.006f, 0.012f), Color.Lerp(new Color(0.10f, 0.13f, 0.14f), new Color(0.20f, 0.22f, 0.23f), bad), glow);
        top = Color.Lerp(top, horizon, thick);
        HorizonColor = horizon;

        float fogEnd = Mathf.Lerp(FogEndNight, FogEndDay * GameSettings.ViewDistScale, glow);   // only the clear-day end is scaled
        fogEnd = Mathf.Lerp(fogEnd, FogEndStorm, Mathf.Clamp01(rain * 0.5f + cloud * 0.25f));
        fogEnd = Mathf.Lerp(fogEnd, FogEndThick, thick);
        // (the fog end used to "breathe" with two sines; removed 2026-10-17: the fog edge rippled over a still camera)
        fogEnd /= Mathf.Max(0.25f, GameSettings.FogScale);
        float fogStart = Mathf.Min(FogStartDay, fogEnd * 0.15f);
        // Missile camera (K): the camera is hundreds of metres out, normal fog would hide everything.
        if (NukeCam.Active) { fogEnd = Mathf.Max(fogEnd, 6000f); fogStart = Mathf.Max(fogStart, 2500f); }
        // The new far view levels (ViewDistScale up to x4.3) need a camera that draws that far.
        var farCam = Camera.main;
        if (farCam != null && farCam.farClipPlane < fogEnd + 100f) farCam.farClipPlane = fogEnd + 100f;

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
        if (Sky && skyMat == null) MakeSkyMaterial();       // retry: Shader.Find can miss on the first frames
        if (Sky && skyMat != null)
        {
            skyMat.SetColor("_Top", top);
            skyMat.SetColor("_Horizon", horizon);
            // sun / moon / stars / clouds (same sun path as DayNightCycle), tinted by dusk and weather
            float maxEl = dn != null ? dn.maxSunElevation : 68f;
            float ang = (hour - 6f) / 24f * Mathf.PI * 2f;
            Vector3 toSun = new Vector3(Mathf.Cos(ang), Mathf.Sin(ang) * Mathf.Sin(maxEl * Mathf.Deg2Rad), 0.35f).normalized;
            skyMat.SetVector("_SunDir", toSun);
            skyMat.SetVector("_MoonDir", -toSun);
            skyMat.SetColor("_SunCol", Color.Lerp(new Color(1f, 0.92f, 0.62f), new Color(1f, 0.45f, 0.18f), dusk));
            skyMat.SetColor("_MoonCol", new Color(0.72f, 0.80f, 0.92f));
            Color cloudDay = Color.Lerp(new Color(0.62f, 0.64f, 0.62f), new Color(0.40f, 0.42f, 0.42f), bad);
            Color cloudCol = Color.Lerp(new Color(0.03f, 0.04f, 0.05f), cloudDay, glow);
            cloudCol = Color.Lerp(cloudCol, new Color(0.55f, 0.20f, 0.12f), dusk * 0.55f);
            skyMat.SetColor("_CloudCol", Color.Lerp(cloudCol, horizon, thick * 0.8f));
            skyMat.SetFloat("_Night", night);
            skyMat.SetFloat("_Cloud", Mathf.Max(cloud, rain * 0.8f, 0.2f));
            skyMat.SetFloat("_Clear", (1f - bad * 0.85f) * (1f - thick));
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
        MakeSkyMaterial();
        if (!hasOrigSky) { origSky = RenderSettings.skybox; hasOrigSky = true; }
    }

    void MakeSkyMaterial()
    {
        if (skyMat != null) return;
        var sh = Shader.Find("Ps1/Sky");
        if (sh == null) return;
        skyMat = new Material(sh) { name = "Ps1Sky", hideFlags = HideFlags.HideAndDontSave };
        skyMat.SetFloat("_Bands", 6f);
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
