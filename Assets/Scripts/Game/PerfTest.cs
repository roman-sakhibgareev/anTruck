using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;

// Frame-time benchmark of materialized ants (DebugOptions / F1, or the command line flag
// -perftest in a player build, which quits when done). For every case the map is cleared of
// ants, N loose ants of a mixed composition are spread around the (frozen) truck and walk
// about; after a warm-up the frame times are recorded: CPU main / render thread and GPU
// (FrameTimingManager, needs "Frame Timing Stats") plus the main Profiler markers of the
// ant work. Results go to the log and to <persistentDataPath>/perf.txt.
public class PerfTest : MonoBehaviour
{
    public DebugOptions options;
    public int[] counts = { 150, 300 };
    [Tooltip("Share of workers, soldiers, queens among the spawned ants.")]
    public Vector3 composition = new Vector3(0.6f, 0.35f, 0.05f);
    public float innerRadius = 12f;
    public float outerRadius = 95f;
    public float warmup = 3f;
    public float duration = 6f;

    static readonly string[] Markers =
    {
        "PlayerLoop",
        "Update.ScriptRunBehaviourUpdate",
        "PreLateUpdate.DirectorUpdateAnimationBegin",
        "PreLateUpdate.DirectorUpdateAnimationEnd",
        "PostLateUpdate.UpdateAllSkinnedMeshes",
        "PostLateUpdate.FinishFrameRendering",
        "Gfx.WaitForPresentOnGfxThread",
    };

    public bool Running { get; private set; }
    public string LastReport { get; private set; } = "";

    void Start()
    {
        foreach (var arg in System.Environment.GetCommandLineArgs())
        {
            if (arg == "-perftest") StartCoroutine(RunFromCommandLine(false));
            else if (arg == "-gfxperf") StartCoroutine(RunFromCommandLine(true));
        }
    }

    IEnumerator RunFromCommandLine(bool graphics)
    {
        yield return null;
        var game = GameManager.Instance;
        if (!game.IsStarted) game.NewGame();
        yield return new WaitForSecondsRealtime(1f);
        yield return graphics ? RunGraphics() : Run();
        Application.Quit();
    }

    public void BeginGraphics()
    {
        if (!Application.isPlaying) return;
        StopAllCoroutines();
        StartCoroutine(RunGraphics());
    }

    public void Begin()
    {
        if (!Application.isPlaying) return;
        StopAllCoroutines();
        StartCoroutine(Run());
    }

    IEnumerator Run()
    {
        Running = true;
        var ants = AntManager.Instance;
        var game = GameManager.Instance;
        bool[] saved = { options.antsIgnorePlayer, options.turretIgnoresAnts, options.invulnerable, options.freezeTruck, options.noLevelUps, options.antsAsCubes };
        options.antsIgnorePlayer = options.turretIgnoresAnts = options.invulnerable = options.freezeTruck = options.noLevelUps = true;
        // Away from the base and (by the base exclusion) from anthills.
        options.TeleportTruck(new Vector3(0f, 0f, 110f));

        var sb = new StringBuilder();
        sb.Append($"PERF {System.DateTime.Now:yyyy-MM-dd HH:mm}  {SystemInfo.graphicsDeviceName} / {SystemInfo.processorType}  {Screen.width}x{Screen.height}  editor={Application.isEditor}  skinning GPU  lodBias={QualitySettings.lodBias}\n");
        sb.Append("case                 | fps  | CPU main ms | CPU render ms | GPU ms | script upd | anim begin+end | skinning | tris on screen\n");

        // Warm the pools (models and cubes) so no case pays for instantiation.
        int most = 0;
        foreach (int c in counts) most = Mathf.Max(most, c);
        foreach (bool cubes in new[] { false, true })
        {
            options.antsAsCubes = cubes;
            yield return null;
            ants.ClearAll();
            Spawn(ants, most, game.LocalTruck.transform.position);
            yield return new WaitForSecondsRealtime(1f);
        }

        foreach (bool cubes in new[] { false, true })
        foreach (int count in counts)
        {
            options.antsAsCubes = cubes;
            yield return null;
            ants.ClearAll();
            yield return null;
            Spawn(ants, count, game.LocalTruck.transform.position);
            yield return new WaitForSecondsRealtime(warmup);
            yield return Measure(count, cubes, sb);
        }
        ants.ClearAll();

        options.antsIgnorePlayer = saved[0];
        options.turretIgnoresAnts = saved[1];
        options.invulnerable = saved[2];
        options.freezeTruck = saved[3];
        options.noLevelUps = saved[4];
        options.antsAsCubes = saved[5];
        LastReport = sb.ToString();
        Debug.Log(LastReport);
        try { File.WriteAllText(Path.Combine(Application.persistentDataPath, "perf.txt"), LastReport); } catch { }
        Running = false;
    }

    // Graphics matrix (-gfxperf): the same 300 loose ants for every GameSettings graphics case.
    // The player's own gfx preferences are restored afterwards. Results: perf_gfx.txt.
    IEnumerator RunGraphics()
    {
        Running = true;
        var ants = AntManager.Instance;
        var game = GameManager.Instance;
        bool[] saved = { options.antsIgnorePlayer, options.turretIgnoresAnts, options.invulnerable, options.freezeTruck, options.noLevelUps, options.antsAsCubes };
        options.antsIgnorePlayer = options.turretIgnoresAnts = options.invulnerable = options.freezeTruck = options.noLevelUps = true;
        options.antsAsCubes = false;
        options.TeleportTruck(new Vector3(0f, 0f, 110f));

        bool on = GameSettings.GfxEnhanced; int sh = GameSettings.ShadowQuality, aa = GameSettings.AntiAliasing, sc = GameSettings.RenderScaleTenths;
        bool stp = GameSettings.UpscalerStp, ssao = GameSettings.Ssao, bloom = GameSettings.Bloom, blur = GameSettings.MotionBlur, vig = GameSettings.Vignette;

        var sb = new StringBuilder();
        sb.Append($"PERFGFX {System.DateTime.Now:yyyy-MM-dd HH:mm}  {SystemInfo.graphicsDeviceName} / {SystemInfo.processorType}  {Screen.width}x{Screen.height}  editor={Application.isEditor}  api={SystemInfo.graphicsDeviceType}  300 model ants\n");
        sb.Append("case                 | fps  | CPU main ms | CPU render ms | GPU ms | script upd | anim begin+end | skinning | tris on screen\n");

        var cases = new (string name, System.Action set)[]
        {
            ("master OFF (original)", () => { GameSettings.GfxEnhanced = false; }),
            ("shadows 0 (50 m)", () => Cfg(0, 0, false, 10)),
            ("shadows 1 (100 m)", () => Cfg(1, 0, false, 10)),
            ("shadows 2 (150 m 4k)", () => Cfg(2, 0, false, 10)),
            ("SMAA", () => Cfg(0, 1, false, 10)),
            ("TAA", () => Cfg(0, 2, false, 10)),
            ("STP 100%", () => Cfg(0, 0, true, 10)),
            ("STP 70%", () => Cfg(0, 0, true, 7)),
            ("scale 70% no STP", () => Cfg(0, 0, false, 7)),
            ("all high: sh2+TAA", () => Cfg(2, 2, false, 10)),
            ("all high: sh2+STP 70%", () => Cfg(2, 0, true, 7)),
        };

        ants.ClearAll();
        Spawn(ants, 300, game.LocalTruck.transform.position);
        yield return new WaitForSecondsRealtime(2f);
        foreach (var c in cases)
        {
            c.set();
            yield return new WaitForSecondsRealtime(warmup);
            if (c.name.StartsWith("master") || c.name.StartsWith("shadows 2")) ScreenCapture.CaptureScreenshot(Path.Combine(Application.persistentDataPath, "gfx_" + c.name.Split(' ')[0] + c.name.Split(' ')[1] + ".png"));
            yield return null;
            yield return Measure(300, false, sb, c.name);
        }
        ants.ClearAll();

        GameSettings.GfxEnhanced = on; GameSettings.ShadowQuality = sh; GameSettings.AntiAliasing = aa; GameSettings.RenderScaleTenths = sc;
        GameSettings.UpscalerStp = stp; GameSettings.Ssao = ssao; GameSettings.Bloom = bloom; GameSettings.MotionBlur = blur; GameSettings.Vignette = vig;
        options.antsIgnorePlayer = saved[0];
        options.turretIgnoresAnts = saved[1];
        options.invulnerable = saved[2];
        options.freezeTruck = saved[3];
        options.noLevelUps = saved[4];
        options.antsAsCubes = saved[5];
        LastReport = sb.ToString();
        Debug.Log(LastReport);
        try { File.WriteAllText(Path.Combine(Application.persistentDataPath, "perf_gfx.txt"), LastReport); } catch { }
        Running = false;
    }

    static void Cfg(int shadows, int aa, bool stp, int scaleTenths)
    {
        GameSettings.GfxEnhanced = true;
        GameSettings.ShadowQuality = shadows;
        GameSettings.AntiAliasing = aa;
        GameSettings.UpscalerStp = stp;
        GameSettings.RenderScaleTenths = scaleTenths;
    }

    void Spawn(AntManager ants, int count, Vector3 center)
    {
        var rng = new System.Random(count);
        for (int i = 0; i < count; i++)
        {
            float r = (float)rng.NextDouble();
            var role = r < composition.x ? AntRoleType.Worker : r < composition.x + composition.y ? AntRoleType.Soldier : AntRoleType.Queen;
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            float d = Mathf.Lerp(innerRadius, outerRadius, Mathf.Sqrt((float)rng.NextDouble()));
            ants.DebugSpawn(role, center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * d);
        }
    }

    IEnumerator Measure(int count, bool cubes, StringBuilder sb, string label = null)
    {
        var recorders = new List<ProfilerRecorder>();
        foreach (var m in Markers) recorders.Add(ProfilerRecorder.StartNew(ProfilerCategory.Internal, m, 1));
        var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 1);
        var sums = new double[Markers.Length];
        double cpuMain = 0, cpuRender = 0, gpu = 0, trisSum = 0;
        int frames = 0, timingFrames = 0;
        var timings = new FrameTiming[1];
        float end = Time.realtimeSinceStartup + duration;
        float start = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup < end)
        {
            yield return null;
            frames++;
            for (int i = 0; i < recorders.Count; i++) sums[i] += recorders[i].Valid ? recorders[i].LastValue * 1e-6 : 0;
            trisSum += tris.Valid ? tris.LastValue : 0;
            FrameTimingManager.CaptureFrameTimings();
            // Skip frames whose timings are not ready yet (0 or garbage).
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0 && timings[0].gpuFrameTime < 1000
                && timings[0].cpuMainThreadFrameTime > 0 && timings[0].cpuMainThreadFrameTime < 1000)
            {
                cpuMain += timings[0].cpuMainThreadFrameTime;
                cpuRender += timings[0].cpuRenderThreadFrameTime;
                gpu += timings[0].gpuFrameTime;
                timingFrames++;
            }
        }
        float elapsed = Time.realtimeSinceStartup - start;
        foreach (var r in recorders) r.Dispose();
        tris.Dispose();
        double Avg(double v, int n) => n > 0 ? v / n : 0;
        string name = label ?? $"{count} {(cubes ? "cubes" : "models")} (alive {AntManager.Instance.AliveCount})";
        sb.Append($"{name,-20} | {frames / elapsed,4:0} | {Avg(cpuMain, timingFrames),11:0.00} | {Avg(cpuRender, timingFrames),13:0.00} | {Avg(gpu, timingFrames),6:0.00} | "
                  + $"{Avg(sums[1], frames),10:0.00} | {Avg(sums[2] + sums[3], frames),14:0.00} | {Avg(sums[4], frames),8:0.00} | {Avg(trisSum, frames) / 1000.0,8:0}k\n");
    }
}
