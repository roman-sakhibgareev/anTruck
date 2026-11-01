using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Applies the graphics options from GameSettings (shadows, AA, upscaler, post-process, SSAO) to the live
// URP asset, cameras and Volumes. With GfxEnhanced off, or every option at its default, the result is the
// original look. The URP asset is shared with the editor, so its original values are captured on first use
// and restored on quit. Fog is applied by DayNightCycle (GameSettings.FogScale).
public class GraphicsApplier : MonoBehaviour
{
    static GraphicsApplier inst;

    // Shadow quality tiers: distance in metres, shadow map resolution.
    static readonly float[] ShadowDistances = { 0f, 100f, 150f };      // tier 0 keeps the asset's own value
    static readonly int[] ShadowMaps = { 0, 2048, 4096 };

    // Grass tiers (GameSettings.GrassQuality): detail draw distance from the camera (m) and density.
    // At the default zoom the top screen edge is ~45 m away, so medium already fills the view.
    public static readonly float[] GrassDistances = { 0f, 35f, 55f, 80f, 120f };
    public static readonly float[] GrassDensities = { 0f, 0.35f, 0.75f, 1f, 1f };

    UniversalRenderPipelineAsset urp;
    bool captured;
    float origShadowDistance, origRenderScale;
    int origShadowMap;
    UpscalingFilterSelection origUpscaler;
    readonly Dictionary<ScreenSpaceAmbientOcclusion, bool> origSsao = new Dictionary<ScreenSpaceAmbientOcclusion, bool>();
    float nextScan;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (inst != null) return;
        var go = new GameObject("GraphicsApplier");
        DontDestroyOnLoad(go);
        inst = go.AddComponent<GraphicsApplier>();
        inst.ApplyNow();
    }

    public static void Apply()
    {
        if (inst != null) inst.ApplyNow();
    }

    void Update()
    {
        // Cameras and Volumes can appear later (menu camera, scene reloads): re-apply now and then.
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + 2f;
        ApplyNow();
    }

    void OnDestroy()
    {
        if (inst == this) { Restore(); inst = null; }
    }

    void Capture()
    {
        if (captured) return;
        urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp == null) return;
        captured = true;
        origShadowDistance = urp.shadowDistance;
        origShadowMap = urp.mainLightShadowmapResolution;
        origRenderScale = urp.renderScale;
#pragma warning disable CS0618
        origUpscaler = urp.upscalingFilter;
#pragma warning restore CS0618
    }

    void Restore()
    {
        if (!captured || urp == null) return;
        urp.shadowDistance = origShadowDistance;
        urp.mainLightShadowmapResolution = origShadowMap;
        urp.renderScale = origRenderScale;
#pragma warning disable CS0618
        urp.upscalingFilter = origUpscaler;
#pragma warning restore CS0618
        foreach (var kv in origSsao) if (kv.Key != null) kv.Key.SetActive(kv.Value);
    }

    // The scenery benchmark drives the grass settings itself.
    static bool PerfTestRunning() => PerfTest.SceneryRunning;

    void ApplyNow()
    {
        GameSettings.ApplyFpsLimit();
        Capture();
        if (urp == null) return;
        bool on = GameSettings.GfxEnhanced;

        // Shadows.
        int tier = on ? GameSettings.ShadowQuality : 0;
        urp.shadowDistance = tier == 0 ? origShadowDistance : ShadowDistances[tier];
        if (!Ps1Atmosphere.Active) urp.mainLightShadowmapResolution = tier == 0 ? origShadowMap : ShadowMaps[tier];   // PS1 mode owns shadow res

        // Grass (terrain details). Applies with the master switch off too: it is a performance option.
        int grass = GameSettings.GrassQuality;
        var terrain = Terrain.activeTerrain;
        if (terrain != null && !PerfTestRunning())
        {
            terrain.detailObjectDistance = GrassDistances[grass];
            terrain.detailObjectDensity = GrassDensities[grass];
        }

        // Render scale + STP upscaler.
        // Native resolution: the look comes from the world tile textures, not from pixelation.
        urp.renderScale = 1f;
#pragma warning disable CS0618
        urp.upscalingFilter = UpscalingFilterSelection.Point;
#pragma warning restore CS0618

        // Anti-aliasing on every camera that renders the world (STP does its own AA, so leave it off then).
        var mode = AntialiasingMode.None;   // PS1: hard edges, no AA
        foreach (var cam in Camera.allCameras)
        {
            if (cam.cameraType != CameraType.Game) continue;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null) data.antialiasing = mode;
        }

        // Post-process overrides on the global Volumes (runtime profile instance, the asset is untouched).
        foreach (var volume in FindObjectsByType<Volume>())
        {
            if (!volume.isGlobal) continue;
            var profile = volume.profile;
            if (profile == null) continue;
            if (profile.TryGet(out Bloom bloom)) bloom.active = false;   // PS1: no bloom
            if (profile.TryGet(out MotionBlur blur)) blur.active = false;   // PS1: no motion blur
            if (profile.TryGet(out Vignette vig)) vig.active = false;   // PS1 post draws its own light vignette
        }

        // SSAO is a renderer feature; the loaded feature objects are found directly.
        foreach (var ssao in Resources.FindObjectsOfTypeAll<ScreenSpaceAmbientOcclusion>())
        {
            if (!origSsao.ContainsKey(ssao)) origSsao[ssao] = ssao.isActive;
            if (!Ps1Atmosphere.Active) ssao.SetActive(!on || GameSettings.Ssao ? origSsao[ssao] : false);   // PS1 mode owns SSAO
        }
    }
}
