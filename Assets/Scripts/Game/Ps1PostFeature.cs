using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

// PS1 full-screen post (stage 4). A ScriptableRendererFeature injected into every renderer of the active URP
// asset at runtime (reflection on ScriptableRendererData), so PC_RPAsset / PC_Renderer files stay untouched.
// Runs after URP post-processing on game + menu cameras; screen-space overlay UI is drawn later and stays clean.
// Values live in Ps1Style (PostIntensity etc.). Plan: Docs/Design/PS1_STYLE.md
public class Ps1PostFeature : ScriptableRendererFeature
{
    Material mat, nvgMat;
    Pass pass, nvgPass;

    public override void Create()
    {
        var sh = Shader.Find("Ps1/Post");
        if (sh != null) mat = CoreUtils.CreateEngineMaterial(sh);
        pass = new Pass { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing };
        var nsh = Shader.Find("Ps1/Nvg");   // night-vision goggles (NVG.md), run BEFORE the PS1 post so it quantises the green image
        if (nsh != null) nvgMat = CoreUtils.CreateEngineMaterial(nsh);
        nvgPass = new Pass { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing, name = "Nvg" };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        var ct = renderingData.cameraData.cameraType;
        if (ct != CameraType.Game && ct != CameraType.SceneView) return;
        if (nvgMat != null && NightVision.Intensity > 0.001f)
        {
            nvgPass.mat = nvgMat;
            renderer.EnqueuePass(nvgPass);
        }
        if (mat == null || pass == null || !Ps1Style.Enabled || Ps1Style.PostIntensity <= 0.001f) return;
        pass.mat = mat;
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing) { CoreUtils.Destroy(mat); CoreUtils.Destroy(nvgMat); }

    class Pass : ScriptableRenderPass
    {
        public Material mat;
        public string name = "Ps1Post";
        public Pass() { profilingSampler = new ProfilingSampler("Ps1Post"); }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var res = frameData.Get<UniversalResourceData>();
            if (res.isActiveTargetBackBuffer) return;   // nothing to read from
            var src = res.activeColorTexture;
            var desc = renderGraph.GetTextureDesc(src);
            desc.name = name == "Nvg" ? "_NvgTex" : "_Ps1PostTex";
            desc.clearBuffer = false;
            var dst = renderGraph.CreateTexture(desc);
            renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(src, dst, mat, 0), name);
            res.cameraColor = dst;
        }
    }

    // ---- runtime injection ----
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Inject()
    {
        var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (asset == null) return;
        var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var listF = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", flags);
        var datas = listF?.GetValue(asset) as ScriptableRendererData[];
        if (datas == null) return;
        var featF = typeof(ScriptableRendererData).GetField("m_RendererFeatures", flags);
        var mapF = typeof(ScriptableRendererData).GetField("m_RendererFeatureMap", flags);
        var dirty = typeof(ScriptableRendererData).GetMethod("SetDirty", flags);
        foreach (var d in datas)
        {
            if (d == null || featF == null) continue;
            var feats = featF.GetValue(d) as List<ScriptableRendererFeature>;
            if (feats == null || feats.Exists(f => f is Ps1PostFeature)) continue;
            var nf = CreateInstance<Ps1PostFeature>();
            nf.name = "Ps1Post";
            nf.Create();
            feats.Add(nf);
            (mapF?.GetValue(d) as List<long>)?.Add(0L);
            dirty?.Invoke(d, null);
        }
    }
}
