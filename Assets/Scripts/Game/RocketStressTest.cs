using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Profiling;
using UnityEngine;

// Dev-only automated perf test: the truck stands still on the test polygon, 600 loose light ants stream left to right
// 30-55 m in front (inside the 9M120's 60 m auto range) of it, quad 9M120 with boosted fire rate / reload / magazine, four phases (idle baseline, manual
// without seeker, manual with the free seeker, auto fire). Handles god mode / no level-ups / infinite ammo itself and restores everything
// when done. Result: persistentDataPath/rocket_stress.txt. Start with RocketStressTest.Run() (eval) in a running game.
public class RocketStressTest : MonoBehaviour
{
    public static int AntCount = 600;
    const float PhaseSeconds = 14f, Skip = 2f;
    static readonly string[] PhaseNames = { "idle", "manual, seeker on", "manual, seeker off", "manual, seeker on, NO gibs/blood", "auto (assigned targets)" };
    static readonly string[] MarkerNames = { "Rocket.Fly", "Rocket.Seek", "Rocket.Explode", "Ant.Kill", "Fx.BloodHit", "Fx.GibThrow" };
    ProfilerRecorder[] rec;
    // Every available time marker (engine + game): summed per frame, compared against the idle phase.
    List<string> allNames = new List<string>();
    List<ProfilerRecorder> allRec = new List<ProfilerRecorder>();
    double[] allSum; Dictionary<string, double> idleAvg = new Dictionary<string, double>();
    int allFrames;
    double cpuMainSum, cpuRenderSum, gpuSum; int timingN;
    FrameTiming[] timing = new FrameTiming[1];
    double[] markerSum;
    double gibSum; int gibPeak, gibN;
    float aimPitchPrev, aimDistPrev, aimSign = -1f;
    int savedGibMax; bool savedBlood;

    public static bool Running { get; private set; }
    public static string ResultPath => Path.Combine(Application.persistentDataPath, $"rocket_stress_x{DistScale:0}.txt");

    public static float DistScale = 1f;
    public static string Run(float distScale = 1f, int antCount = 600)
    {
        AntCount = antCount;
        if (Running) return "already running";
        var game = GameManager.Instance;
        if (game == null || !game.IsStarted) return "game not started";
        DistScale = distScale;
        var go = new GameObject("RocketStressTest");
        go.AddComponent<RocketStressTest>();
        return "started";
    }

    DebugOptions o;
    bool[] saved;
    bool savedManual;
    Vector3 fwd, right, origin;
    int phase = -1;
    double flightSum; int flightN, replaced;
    float phaseClock, topUp;
    readonly List<float> frames = new List<float>();
    int rocketsPeak;
    readonly StringBuilder report = new StringBuilder();

    float savedVolume = 1f;
    UnityEngine.InputSystem.Mouse mouseOff;

    void Start()
    {
        Running = true;
        o = FindFirstObjectByType<DebugOptions>();
        var game = GameManager.Instance;
        if (o == null || game == null) { Finish("no DebugOptions/GameManager"); return; }
        Application.runInBackground = true;
        // Test isolation: the real mouse is ignored (it would steer the camera and spoil the aim) and the game is silent.
        savedVolume = AudioListener.volume;
        AudioListener.volume = 0f;
        if (UnityEngine.InputSystem.Mouse.current != null) { mouseOff = UnityEngine.InputSystem.Mouse.current; UnityEngine.InputSystem.InputSystem.DisableDevice(mouseOff); }
        saved = new[] { o.antsIgnorePlayer, o.infiniteFuel, o.infiniteAmmo, o.noLevelUps, o.invulnerable, o.freezeTruck, o.turretIgnoresAnts };
        savedManual = TruckWeapons.ManualAim;
        o.antsIgnorePlayer = false;
        o.infiniteFuel = o.infiniteAmmo = o.noLevelUps = o.invulnerable = o.freezeTruck = true;
        AntManager.NoGiveUp = true;
        TestPolygon.TeleportTruck(o);
        o.GiveWeapon("weapon_rocket_block_16_quad");
        o.AddCards(UpgradeType.FireRate, 10, CardTier.Legendary);
        o.AddCards(UpgradeType.ReloadSpeed, 10, CardTier.Legendary);
        o.AddCards(UpgradeType.AmmoCapacity, 10, CardTier.Legendary);
        var t = game.LocalTruck.transform;
        fwd = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
        right = Vector3.Cross(Vector3.up, fwd);
        origin = t.position;
        var w = game.LocalTruck != null ? game.LocalTruck.Weapons : null;
        report.AppendLine($"slot {SaveSystem.CurrentSlot}, mounts {(w != null ? w.MountCount : -1)}, ants target {AntCount}, lane distance x{DistScale}");
        rec = new ProfilerRecorder[MarkerNames.Length];
        for (int i = 0; i < rec.Length; i++) rec[i] = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, MarkerNames[i]);
        markerSum = new double[rec.Length];
        savedGibMax = GibPool.Max; savedBlood = Blood.Enabled;
        allSum = new double[0];
#if UNITY_EDITOR
        var handles = new List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
        Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(handles);
        var seen = new HashSet<string>();
        foreach (var h in handles)
        {
            var d = Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(h);
            if (d.UnitType != Unity.Profiling.ProfilerMarkerDataUnit.TimeNanoseconds || !seen.Add(d.Name)) continue;
            allNames.Add(d.Name);
            allRec.Add(new ProfilerRecorder(h));   // not started: Start below
        }
        for (int i = 0; i < allRec.Count; i++) { var rr = allRec[i]; rr.Start(); allRec[i] = rr; }
        allSum = new double[allRec.Count];
#endif
        NextPhase();
    }

    void NextPhase()
    {
        if (phase >= 0) Summarize();
        phase++;
        frames.Clear();
        rocketsPeak = 0;
        phaseClock = 0f;
        flightSum = 0; flightN = 0; replaced = 0; gibSum = 0; gibPeak = 0; gibN = 0;
        if (markerSum != null) System.Array.Clear(markerSum, 0, markerSum.Length);
        if (allSum != null) System.Array.Clear(allSum, 0, allSum.Length);
        allFrames = 0; cpuMainSum = cpuRenderSum = gpuSum = 0; timingN = 0;
        GibPool.Clear();                                   // gibs from the previous phase must not leak into this one
        GibPool.Max = phase == 3 ? 1 : savedGibMax;
        Blood.Enabled = phase == 3 ? false : savedBlood;
        if (o != null) o.turretIgnoresAnts = phase != 4;     // the idle baseline must not auto-fire
        WeaponController.TestTrigger = phase >= 1 && phase <= 3;
        WeaponController.TestManualSeeker = phase == 1 || phase == 3;
        TruckWeapons.ManualAim = phase >= 1 && phase <= 3;
        if (phase >= PhaseNames.Length) Finish(null);
    }

    // Steers CameraFollow.pitch until the screen-centre ray meets the ground at the lane's mean distance.
    void AimCamera(CameraFollow cf)
    {
        var cam = Camera.main;
        if (cam == null) return;
        var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        float d = 999f;
        if (ray.direction.y < -0.0001f)
        {
            float tt = (origin.y + 1f - ray.origin.y) / ray.direction.y;
            d = Vector3.ProjectOnPlane(ray.GetPoint(Mathf.Max(0f, tt)) - origin, Vector3.up).magnitude;
        }
        float dp = cf.pitch - aimPitchPrev, dd = d - aimDistPrev;
        aimPitchPrev = cf.pitch; aimDistPrev = d;
        float err = 42f * DistScale - d;
        cf.pitch = Mathf.Clamp(cf.pitch - Mathf.Clamp(err * 0.004f, -0.4f, 0.4f), -30f, 80f);
    }

    void Summarize()
    {
        if (frames.Count == 0) return;
        var s = new List<float>(frames);
        s.Sort();
        float sum = 0f;
        foreach (var f in s) sum += f;
        var ants = AntManager.Instance;
        report.AppendLine($"{PhaseNames[phase]}: avg {sum / s.Count * 1000f:0.0} ms ({s.Count / sum:0} fps), p95 {s[(int)(s.Count * 0.95f)] * 1000f:0.0} ms, max {s[s.Count - 1] * 1000f:0.0} ms, ants alive {(ants != null ? ants.Alive.Count : -1)}, ants replaced (kills) {replaced}, rockets in flight avg {flightSum / Mathf.Max(1, flightN):0.0}, peak {rocketsPeak}, gibs avg {gibSum / Mathf.Max(1, gibN):0}, peak {gibPeak}, aim dist {aimDistPrev:0} m (pitch {aimPitchPrev:0.0})");
        if (allSum != null && allFrames > 0)
        {
            report.AppendLine($"    CPU main {cpuMainSum / Mathf.Max(1, timingN):0.0} ms, render thread {cpuRenderSum / Mathf.Max(1, timingN):0.0} ms, GPU {gpuSum / Mathf.Max(1, timingN):0.0} ms");
            var rows = new List<KeyValuePair<string, double>>();
            for (int i = 0; i < allNames.Count; i++)
            {
                double avg = allSum[i] / allFrames / 1e6;
                if (phase == 0) idleAvg[allNames[i]] = avg;
                else { idleAvg.TryGetValue(allNames[i], out double b); rows.Add(new KeyValuePair<string, double>(allNames[i], avg - b)); }
                if (phase == 0) rows.Add(new KeyValuePair<string, double>(allNames[i], avg));
            }
            rows.RemoveAll(q => Mathf.Abs((float)q.Value) > 500f || Mathf.Abs((float)q.Value) < 0.05f);
            rows.Sort((x, y) => y.Value.CompareTo(x.Value));
            var sb2 = new StringBuilder(phase == 0 ? "    top markers (ms/frame, inclusive):" : "    top markers vs idle (+ms/frame):");
            for (int i = 0; i < 60 && i < rows.Count; i++) sb2.Append($"\n      {rows[i].Value:0.00}  {rows[i].Key}");
            report.AppendLine(sb2.ToString());
        }
        if (markerSum != null)
        {
            var sb = new StringBuilder("    per-frame ms (inclusive):");
            for (int i = 0; i < MarkerNames.Length; i++) sb.Append($" {MarkerNames[i]} {markerSum[i] / Mathf.Max(1, gibN) / 1e6:0.00}");
            report.AppendLine(sb.ToString());
        }
    }

    void Update()
    {
        var game = GameManager.Instance;
        var ants = AntManager.Instance;
        if (game == null || ants == null || game.LocalTruck == null) { Finish("game lost"); return; }
        if (Running == false) return;
        // Keep the test going: revive after death and make sure no pause/level-up window blocks time.
        // Manual aim follows the crosshair: keep the camera level so the shots fly along the lane, not into the ground.
        if (TruckWeapons.ManualAim && game.cameraFollow != null) AimCamera(game.cameraFollow);
        if (game.IsTruckDead) game.LocalTruck.Health.Revive();
        phaseClock += Time.unscaledDeltaTime;
        topUp -= Time.unscaledDeltaTime;
        if (topUp <= 0f)
        {
            topUp = 0.5f;
            int missing = AntCount - ants.Alive.Count;
            replaced += Mathf.Max(0, missing);
            for (int i = 0; i < missing && i < 80; i++)
            {
                var p = origin + fwd * Random.Range(30f, 55f) * DistScale + right * Random.Range(-120f, 120f);
                ants.DebugSpawn(AntRoleType.Light, p);
            }
        }
        // Stream: every ant walks to the right of the truck; at the end of the lane it re-enters on the left.
        var list = ants.Alive;
        for (int i = 0; i < list.Count; i++)
        {
            var a = list[i];
            Vector3 rel = a.position - origin;
            float side = Vector3.Dot(rel, right);
            if (side > 130f) { a.position -= right * 260f; a.wanderTimer = 0f; continue; }
            a.wanderTarget = a.position + right * 60f;
            a.wanderTimer = 5f;
        }
        if (phaseClock > Skip && ants.Alive.Count >= AntCount * 0.9f)
        {
            frames.Add(Time.unscaledDeltaTime);
            var ps = ProjectileSystem.Instance;
            for (int i = 0; i < rec.Length; i++) markerSum[i] += rec[i].LastValue;
            for (int i = 0; i < allRec.Count; i++) allSum[i] += allRec[i].LastValue;
            allFrames++;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timing) > 0) { cpuMainSum += timing[0].cpuMainThreadFrameTime; cpuRenderSum += timing[0].cpuRenderThreadFrameTime; gpuSum += timing[0].gpuFrameTime; timingN++; }
            int gc = GibPool.ActiveCount; gibSum += gc; gibPeak = Mathf.Max(gibPeak, gc); gibN++;
            if (ps != null) { rocketsPeak = Mathf.Max(rocketsPeak, ps.FlyingCount); flightSum += ps.FlyingCount; flightN++; }
        }
        if (phaseClock > PhaseSeconds) NextPhase();
    }

    void Finish(string error)
    {
        if (!Running) return;
        Running = false;
        AudioListener.volume = savedVolume;
        if (mouseOff != null) { UnityEngine.InputSystem.InputSystem.EnableDevice(mouseOff); mouseOff = null; }
        WeaponController.TestTrigger = false;
        WeaponController.TestManualSeeker = false;
        if (rec != null) foreach (var rc in rec) rc.Dispose();
        foreach (var rc in allRec) rc.Dispose();
        GibPool.Max = savedGibMax; Blood.Enabled = savedBlood;
        o?.ResetCards();
        TruckWeapons.ManualAim = savedManual;
        AntManager.NoGiveUp = false;
        if (o != null && saved != null)
        {
            o.antsIgnorePlayer = saved[0]; o.infiniteFuel = saved[1]; o.infiniteAmmo = saved[2];
            o.noLevelUps = saved[3]; o.invulnerable = saved[4]; o.freezeTruck = saved[5]; o.turretIgnoresAnts = saved[6];
        }
        var ants = AntManager.Instance;
        if (ants != null) ants.ClearAll();
        GameManager.Instance?.biomass?.ClearAll();
        if (error != null) report.AppendLine("ERROR: " + error);
        File.WriteAllText(ResultPath, report.ToString());
        Destroy(gameObject);
    }
}
