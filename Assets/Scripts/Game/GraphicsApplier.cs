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

    void ApplyNow()
    {
        Capture();
        if (urp == null) return;
        bool on = GameSettings.GfxEnhanced;

        // Shadows.
        int tier = on ? GameSettings.ShadowQuality : 0;
        urp.shadowDistance = tier == 0 ? origShadowDistance : ShadowDistances[tier];
        if (!Ps1Atmosphere.Active) urp.mainLightShadowmapResolution = tier == 0 ? origShadowMap : ShadowMaps[tier];   // PS1 mode owns shadow res

        // Render scale + STP upscaler.
        bool stp = on && GameSettings.UpscalerStp;
        urp.renderScale = on ? GameSettings.RenderScaleTenths / 10f : origRenderScale;
#pragma warning disable CS0618
        urp.upscalingFilter = stp ? UpscalingFilterSelection.STP : origUpscaler;
#pragma warning restore CS0618

        // Anti-aliasing on every camera that renders the world (STP does its own AA, so leave it off then).
        var mode = AntialiasingMode.None;
        if (on && !stp)
        {
            if (GameSettings.AntiAliasing == 1) mode = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            else if (GameSettings.AntiAliasing == 2) mode = AntialiasingMode.TemporalAntiAliasing;
        }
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
            if (!Ps1Atmosphere.Active && profile.TryGet(out Bloom bloom)) bloom.active = !on || GameSettings.Bloom;
            if (profile.TryGet(out MotionBlur blur)) blur.active = !on || GameSettings.MotionBlur;
            if (profile.TryGet(out Vignette vig)) vig.active = !on || GameSettings.Vignette;
        }

        // SSAO is a renderer feature; the loaded feature objects are found directly.
        foreach (var ssao in Resources.FindObjectsOfTypeAll<ScreenSpaceAmbientOcclusion>())
        {
            if (!origSsao.ContainsKey(ssao)) origSsao[ssao] = ssao.isActive;
            if (!Ps1Atmosphere.Active) ssao.SetActive(!on || GameSettings.Ssao ? origSsao[ssao] : false);   // PS1 mode owns SSAO
        }
    }
}
