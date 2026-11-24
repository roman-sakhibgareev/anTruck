using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Command center of the base and its mini-nuke (Docs/Design/COMMAND_CENTER_NUKE.md). A purchasable late-game building
// (placeholder primitives: bunker, radar dish, antenna, missile silo with sliding hatch). Once built, warheads can be
// bought and a missile launched at a point of the big map (K key or the "Штаб" tab of the base window): it rises from
// the silo, arcs over and falls on the target; the blast kills ants, wrecks hills and props and burns the ground.
// Purchases and launch go through WorldActions.TryBuildCommandCenter / TryBuyWarhead / TryLaunchNuke.
public class CommandCenter : MonoBehaviour
{
    public static CommandCenter Instance { get; private set; }

    // MinimapUI reads and clears this: open the big map in targeting mode.
    public static bool TargetingRequested;

    // Where the placeholder stands, in base-local metres (x east, z north), clear of the hangar, lamps and towers.
    // The complex (48 x 32 m pad) sits in the north-west of the base, turned 180 deg: its silo is 13 m from the pad centre.
    static readonly Vector3 ComplexLocal = new Vector3(-38f, 0f, 44f);
    static readonly Vector3 SiloLocal = ComplexLocal + new Vector3(-13f, 0f, 0f);
    const float PreLaunch = 3f;             // siren and opening hatch before the missile moves

    BaseDefense defense;
    GameObject root;
    Transform dish, hatchA, hatchB;
    bool dishWorldSpin;
    GameObject pit;                     // dark opening shown on the pad while the hatch is open
    Renderer beacon;
    float hatchOpen, hatchTarget, hatchDirA = -1f, hatchDirB = 1f;
    Vector3 hatchBaseA, hatchBaseB;
    Material concrete, dark, metal, redLamp;

    public bool Built { get; private set; }
    // Field uplink upgrade: strikes can be called from anywhere, not only at the base.
    public bool FieldUplink { get; private set; }
    public void SetFieldUplink(bool on) => FieldUplink = on;
    public bool Mk2Researched { get; private set; }
    public void SetMk2Researched(bool on) => Mk2Researched = on;
    // Warhead stock per kind (WarheadKind index) and the kind the next launch uses.
    readonly int[] stock = new int[WarheadInfo.Count];
    public WarheadKind Selected = WarheadKind.Nuke;
    public int Warheads { get { int n = 0; for (int i = 0; i < stock.Length; i++) n += stock[i]; return n; } }
    public int Stock(WarheadKind k) => stock[(int)k];
    public WarheadKind FlightKind => flightKind;
    // Each rocket kind has its own silo reload.
    readonly float[] cooldown = new float[WarheadInfo.Count];
    public float CooldownOf(WarheadKind k) => cooldown[(int)k];
    public float CooldownLeft => cooldown[(int)Selected];     // of the selected kind
    public bool Flying { get; private set; }
    // Cluster carriers and bomblets remain in flight after the main missile opens.
    public bool StrikeInProgress => Flying || carriers.Count > 0 || bomblets.Count > 0;

    // Missile in flight (not saved).
    Vector3 from, to;
    float clock, duration, trailTimer;
    int launcherId;
    WarheadKind flightKind;
    Vector3 lastTrail;
    bool hasTrail;
    bool whooshed;                          // launch whoosh played (once per flight, when the missile starts to rise)
    Transform missile, missileFlame;
    Light missileLight;
    readonly List<Bomblet> bomblets = new List<Bomblet>();
    int nextToast;
    float apex;

    public Vector3 SiloPosition => defense.transform.TransformPoint(SiloLocal);
    public Vector3 Target => to;
    public bool MissileDescending => Flying && clock > 0f && MissileAt(clock / duration + 0.01f).y < MissileAt(clock / duration).y;

    public void Init(BaseDefense owner)
    {
        defense = owner;
        Instance = this;
    }

    // ---------- State ----------

    public void SetBuilt(bool on)
    {
        if (Built == on) return;
        Built = on;
        if (on) BuildModel(); else DestroyModel();
    }

    // The command center's own radar tower; it only appears once the base radar is bought (BaseRadar drives this).
    GameObject radarNew;
    public bool HasRadarModel => root != null && radarNew != null;
    public void SetRadarShown(bool on) { if (radarNew != null) radarNew.SetActive(on); }

    public void FinishCooldown(WarheadKind k) => cooldown[(int)k] = 0f;

    public void AddWarhead(WarheadKind k) => stock[(int)k] = Mathf.Min(WarheadInfo.MaxStock(k), stock[(int)k] + 1);

    public void ResetAll()
    {
        CancelFlight();
        SetBuilt(false);
        FieldUplink = false;
        Mk2Researched = false;
        for (int i = 0; i < stock.Length; i++) stock[i] = 0;
        System.Array.Clear(cooldown, 0, cooldown.Length);
        TargetingRequested = false;
        ClearBomblets();
        NukeFx.ClearAll();
    }

    public void Capture(BaseState state)
    {
        state.commandCenter = Built;
        state.fieldUplink = FieldUplink;
        state.mk2Research = Mk2Researched;
        state.nukeWarheads = stock[0];
        state.iskanderWarheads = stock[1];
        state.clusterWarheads = stock[2];
        state.nukeCooldown = cooldown[0];
        state.iskanderCooldown = cooldown[1];
        state.clusterCooldown = cooldown[2];
        state.mk2Warheads = new[] { stock[3], stock[4], stock[5] };
        state.mk2Cooldowns = new[] { cooldown[3], cooldown[4], cooldown[5] };
    }

    public void Restore(BaseState state)
    {
        CancelFlight();
        SetBuilt(state.commandCenter);
        FieldUplink = state.fieldUplink;
        stock[0] = Mathf.Clamp(state.nukeWarheads, 0, WarheadInfo.MaxStock(WarheadKind.Nuke));
        stock[1] = Mathf.Clamp(state.iskanderWarheads, 0, WarheadInfo.MaxStock(WarheadKind.Iskander));
        stock[2] = Mathf.Clamp(state.clusterWarheads, 0, WarheadInfo.MaxStock(WarheadKind.Cluster));
        cooldown[0] = Mathf.Clamp(state.nukeCooldown, 0f, WarheadInfo.Cooldown(WarheadKind.Nuke));
        cooldown[1] = Mathf.Clamp(state.iskanderCooldown, 0f, WarheadInfo.Cooldown(WarheadKind.Iskander));
        cooldown[2] = Mathf.Clamp(state.clusterCooldown, 0f, WarheadInfo.Cooldown(WarheadKind.Cluster));
        for (int i = 3; i < WarheadInfo.Count; i++)
        {
            var kind = (WarheadKind)i;
            stock[i] = state.mk2Warheads != null && state.mk2Warheads.Length > i - 3 ? Mathf.Clamp(state.mk2Warheads[i - 3], 0, WarheadInfo.MaxStock(kind)) : 0;
            cooldown[i] = state.mk2Cooldowns != null && state.mk2Cooldowns.Length > i - 3 ? Mathf.Clamp(state.mk2Cooldowns[i - 3], 0f, WarheadInfo.Cooldown(kind)) : 0f;
        }
        Mk2Researched = state.mk2Research || stock[3] > 0 || stock[4] > 0 || stock[5] > 0;
        if (!Mk2Researched && WarheadInfo.IsMk2(Selected)) Selected = WarheadKind.Nuke;
    }

    // ---------- Checks ----------

    static void Toast(string text)
    {
        var game = GameManager.Instance;
        if (game != null && game.ui != null) game.ui.ShowToast(text);
    }

    // Is this point a legal target (on the map, far from the base and from every truck)?
    public bool CheckTarget(Vector3 target, out string reason) => CheckTarget(target, Selected, out reason);

    public bool CheckTarget(Vector3 target, WarheadKind kind, out string reason)
    {
        reason = null;
        float minRange = WarheadInfo.MinRange(kind);
        var terrain = Terrain.activeTerrain;
        if (terrain != null)
        {
            Vector3 o = terrain.transform.position, size = terrain.terrainData.size;
            if (target.x < o.x || target.z < o.z || target.x > o.x + size.x || target.z > o.z + size.z) { reason = "Цель за пределами карты"; return false; }
        }
        if (Flat(target, defense.Center) < minRange) { reason = $"Цель слишком близко к базе (нужно от {minRange:0} м)"; return false; }
        foreach (var truck in TruckEntity.All)
            if (truck != null && truck.IsAlive && Flat(target, truck.transform.position) < minRange)
            { reason = $"Цель слишком близко к грузовику (нужно от {minRange:0} м)"; return false; }
        return true;
    }

    // Why a launch is not possible right now (null = possible), ignoring the target.
    public string LaunchBlocker()
    {
        if (!Built) return "Штаб не построен";
        if (Flying) return "Ракета уже в полёте";
        if (Stock(Selected) <= 0) return $"Нет боеголовки «{WarheadInfo.Name(Selected)}»: купите в штабе";
        if (CooldownLeft > 0f) return $"Перезарядка «{WarheadInfo.Name(Selected)}»: {FormatTime(CooldownLeft)}";
        return null;
    }

    public bool Ready(WarheadKind k) => Built && !Flying && stock[(int)k] > 0 && cooldown[(int)k] <= 0f;
    public bool AnyStock => Warheads > 0;

    public static string FormatTime(float seconds)
    {
        int s = Mathf.CeilToInt(seconds);
        return $"{s / 60}:{s % 60:00}";
    }

    static float Flat(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    // ---------- Launch ----------

    // Pays nothing itself (the warhead is consumed here, the building and warheads were bought earlier). false + toast on refusal.
    // 'kind' null = the selected warhead.
    public bool TryLaunch(int launcherTruckId, Vector3 target, float flightOverride = -1f, bool free = false, WarheadKind? kind = null)
    {
        if (!free)
        {
            string blocker = LaunchBlocker();
            if (blocker != null) { Toast(blocker); return false; }
            if (!CheckTarget(target, kind ?? Selected, out string reason)) { Toast(reason); return false; }
        }
        else if (Flying) CancelFlight();
        var k = kind ?? Selected;
        flightKind = k;
        if (!free) stock[(int)k]--;
        if (!free) cooldown[(int)k] = WarheadInfo.Cooldown(k);
        launcherId = launcherTruckId;
        from = SiloPosition + Vector3.up * 1f;
        to = target;
        var ants = AntManager.Instance;
        if (ants != null) to.y = ants.GroundHeight(target);
        float dist = Flat(from, to);
        duration = flightOverride > 0f ? flightOverride : Mathf.Clamp(dist / WarheadInfo.Speed(k), WarheadInfo.Base(k) == WarheadKind.Iskander ? 8f : 12f, 45f);
        var range = WarheadInfo.ApexRange(k);
        apex = Mathf.Clamp(dist * WarheadInfo.ApexShare(k), range.x, range.y);
        clock = -PreLaunch;
        whooshed = false;
        hasTrail = false;
        nextToast = Mathf.CeilToInt(duration);
        Flying = true;
        StartQuest.OnWarheadLaunched();
        hatchTarget = 1f;
        if (missile != null) Destroy(missile.gameObject);
        missile = BuildMissile(WarheadInfo.Base(k));
        missile.gameObject.SetActive(false);
        if (WarheadInfo.Base(k) == WarheadKind.Nuke) NukeFx.StartSiren(SiloPosition, PreLaunch + duration);
        Toast($"ПУСК «{WarheadInfo.Name(k)}»! Удар через {Mathf.CeilToInt(duration + PreLaunch)} с. K — камера ракеты");
        return true;
    }

    void CancelFlight()
    {
        NukeCam.Stop();
        Flying = false;
        hatchTarget = 0f;
        if (missile != null) missile.gameObject.SetActive(false);
        NukeFx.StopSirenNow();
    }

    // Position of the missile for the map marker (false while on the pad or not flying).
    public bool MissilePosition(out Vector3 position)
    {
        position = Vector3.zero;
        if (!Flying || clock < 0f) return false;
        position = MissileAt(clock / duration);
        return true;
    }

    // Boost-ballistic arc: a cubic Bezier that leaves the silo straight up and comes down almost vertically (control
    // points are the end points raised by the apex height), flown with an accelerating time curve (slow off the pad, fast
    // at the bottom of the dive), so it climbs, rolls over near the apex and falls on the target.
    Vector3 MissileAt(float s)
    {
        s = Mathf.Clamp01(s);
        float t = 2f * s * s - s * s * s;
        float lift = apex / 0.75f;
        Vector3 p0 = from, p3 = to;
        Vector3 p1 = from + Vector3.up * lift, p2 = to + Vector3.up * lift;
        float u = 1f - t;
        return u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
    }

    // ---------- Frame ----------

    void Update()
    {
        var game = GameManager.Instance;
        if (game == null || !game.IsStarted) return;
        float dt = Time.deltaTime;
        for (int i = 0; i < cooldown.Length; i++) if (cooldown[i] > 0f) cooldown[i] = Mathf.Max(0f, cooldown[i] - dt);
        if (Built) Animate(dt);
        if (Flying) StepFlight(dt, game);
        if (carriers.Count > 0) UpdateCarriers(dt);
        if (bomblets.Count > 0) UpdateBomblets(dt);
        // The target area is loaded while a missile is on its way and for a few seconds after the blast (ants visible to the missile camera).
        AntManager.RevealActive = Flying || carriers.Count > 0 || bomblets.Count > 0 || Time.time < revealUntil;
        AntManager.RevealPoint = to;
        HandleKey(game);
    }

    void HandleKey(GameManager game)
    {
        var kb = Keyboard.current;
        if (kb == null || !kb.kKey.wasPressedThisFrame || game.IsPaused || game.IsDefeated) return;
        if (game.garage != null && game.garage.IsOpen) return;
        // A missile in the air (or the camera still watching the blast): K toggles the missile camera.
        if (StrikeInProgress || NukeCam.Active) { NukeCam.Toggle(); return; }
        RequestTargeting(game);
    }

    // Opens the big map in targeting mode (K, or the button of the "Штаб" tab).
    public void RequestTargeting(GameManager game)
    {
        if (!Built) { Toast("Штаб не построен (гараж → База → Штаб)"); return; }
        var truck = game.LocalTruck;
        if (truck == null || !truck.IsAlive || (!FieldUplink && !defense.NearBase(truck.transform.position, 12f))) { Toast("Пуск возможен только с базы (нужен узел полевой связи)"); return; }
        if (Flying) { Toast("Ракета уже в полёте"); return; }
        // The map panel lets the player pick the rocket; start on a ready one if the selected one is not.
        if (!Ready(Selected))
            for (int i = 0; i < WarheadInfo.Count; i++) if (Ready((WarheadKind)i)) { Selected = (WarheadKind)i; break; }
        if (!AnyStock) { Toast("Нет боеголовок: купите в штабе"); return; }
        TargetingRequested = true;
    }

    void StepFlight(float dt, GameManager game)
    {
        clock += dt;
        var bk = WarheadInfo.Base(flightKind);
        if (clock < 0f)
        {
            // Hatch opening, then the missile rises out of the shaft.
            if (!whooshed && clock >= -2f) { whooshed = true; Sfx.Play(Sfx.Id.LaunchWhoosh, from, 1f, bk == WarheadKind.Iskander ? 1.1f : bk == WarheadKind.Cluster ? 1.0f : 0.85f); }
            if (missile != null && hatchOpen > 0.5f)
            {
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-2f, 0f, clock));
                float tailDepth = bk == WarheadKind.Cluster ? 7.5f : bk == WarheadKind.Iskander ? 6.5f : 8.5f;
                missile.SetPositionAndRotation(new Vector3(from.x, Mathf.Lerp(from.y - tailDepth - 5f, from.y, k), from.z), Quaternion.LookRotation(Vector3.up));
                if (missileFlame != null) missileFlame.localScale = new Vector3(1f, 1f, 0.05f);
                if (!missile.gameObject.activeSelf) missile.gameObject.SetActive(true);
            }
            return;
        }
        float s = clock / duration;
        bool mk2c = flightKind == WarheadKind.ClusterMk2;
        bool burst = bk == WarheadKind.Cluster && s >= (mk2c ? ClusterSplitAt : ClusterBurstAt);
        if (s >= 1f || burst)
        {
            Vector3 at = burst ? MissileAt(s) : to;
            Flying = false;
            hatchTarget = 0f;
            missile.gameObject.SetActive(false);
            NukeFx.StopSirenNow();
            if (burst && mk2c) SplitCarrier(at); else if (burst) BurstCluster(at, to, WarheadInfo.Radius(WarheadKind.Cluster), false); else Detonate(to, flightKind);
            return;
        }
        if (!missile.gameObject.activeSelf) missile.gameObject.SetActive(true);
        Vector3 pos = MissileAt(s);
        Vector3 ahead = MissileAt(s + 0.004f);
        Vector3 dir = (ahead - pos);
        if (dir.sqrMagnitude < 1e-6f) dir = Vector3.down;
        missile.SetPositionAndRotation(pos, Quaternion.LookRotation(dir.normalized));
        if (missileFlame != null) missileFlame.localScale = new Vector3(1f, 1f, Random.Range(0.8f, 1.25f));
        if (missileLight != null) missileLight.intensity = Random.Range(2.5f, 4f);
        // Exhaust: puffs along the whole path since the last frame (the missile is fast), thicker near the ground.
        float lowAir = Mathf.Clamp01(1f - (pos.y - from.y) / 900f);
        if (hasTrail) NukeFx.TrailSegment(lastTrail, pos - dir.normalized * 6f, flightKind, lowAir);
        lastTrail = pos - dir.normalized * 6f;
        hasTrail = true;
        // Countdown toasts for the last seconds.
        int left = Mathf.CeilToInt(duration - clock);
        if (left < nextToast && (left == 10 || left <= 5))
        {
            nextToast = left;
            Toast($"Удар через {left} с");
        }
        else if (left < nextToast && left > 10) nextToast = left;
    }

    // ---------- Cluster warhead ----------

    const float ClusterBurstAt = 0.9f;      // flight share where the carrier opens
    const float ClusterSplitAt = 0.78f;     // Mk2: the first split (into two carriers) happens earlier
    const int BombletCount = 28;
    const float SplitTime = 2.4f;           // Mk2 carriers fly apart this long before each opens

    class Bomblet
    {
        public Vector3 from, to;
        public float t, dur;
        public Transform body;
        public bool mk2;
    }

    // Mk2 cluster, stage 2: one of the two halves, flying to its own aim point before it opens.
    class Carrier
    {
        public Vector3 from, to;
        public float t;
        public Transform body;
    }
    readonly List<Carrier> carriers = new List<Carrier>();

    void ClearBomblets()
    {
        foreach (var b in bomblets) if (b.body != null) Destroy(b.body.gameObject);
        bomblets.Clear();
        foreach (var c in carriers) if (c.body != null) Destroy(c.body.gameObject);
        carriers.Clear();
    }

    // The carrier opens above the target and scatters bomblets over a disc of the warhead radius.
    void BurstCluster(Vector3 at, Vector3 centre, float radius, bool mk2)
    {
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetColor("_BaseColor", new Color(0.18f, 0.2f, 0.16f));
        Ps1Style.Born(mat);
        for (int i = 0; i < BombletCount; i++)
        {
            Vector2 o = Random.insideUnitCircle;
            Vector3 dest = centre + new Vector3(o.x, 0f, o.y) * radius * Mathf.Sqrt(Random.value);
            dest.y = GroundY(dest);
            var body = Ps1Style.Primitive(PrimitiveType.Sphere).transform;
            Destroy(body.GetComponent<Collider>());
            body.localScale = new Vector3(0.7f, 0.7f, 1.1f);
            body.GetComponent<Renderer>().sharedMaterial = mat;
            body.gameObject.SetActive(false);
            bomblets.Add(new Bomblet { from = at + Random.insideUnitSphere * 5f, to = dest, t = -Random.Range(0f, 0.6f), dur = Random.Range(1.6f, 3.2f), body = body, mk2 = mk2 });
        }
        NukeFx.Burst(at, centre);
        Sfx.Play(Sfx.Id.Explosion, at, 0.8f, 1.2f);
        NukeCam.OnDetonate();
        Toast(mk2 ? "Половина кассетной Mk2 раскрылась" : "Кассетная боеголовка раскрылась");
    }

    // Mk2 cluster: the warhead splits into two carriers that fly apart over the target; each opens like the Mk1.
    void SplitCarrier(Vector3 at)
    {
        float r = WarheadInfo.Radius(WarheadKind.ClusterMk2);
        Vector3 axis = Flat(from, to) > 1f ? Vector3.ProjectOnPlane(to - from, Vector3.up).normalized : Vector3.forward;
        Vector3 side = Vector3.Cross(Vector3.up, axis);
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetColor("_BaseColor", new Color(0.62f, 0.64f, 0.62f));
        Ps1Style.Born(mat);
        for (int i = 0; i < 2; i++)
        {
            Vector3 aim = to + side * (i == 0 ? -1f : 1f) * r * 0.42f;
            aim.y = GroundY(aim);
            var body = Ps1Style.Primitive(PrimitiveType.Capsule).transform;
            Destroy(body.GetComponent<Collider>());
            body.localScale = new Vector3(1.1f, 2.2f, 1.1f);
            body.GetComponent<Renderer>().sharedMaterial = mat;
            carriers.Add(new Carrier { from = at, to = aim + Vector3.up * 70f, body = body });
        }
        NukeFx.Burst(at, to);
        Sfx.Play(Sfx.Id.Explosion, at, 0.6f, 1.4f);
        Toast("Кассетная Mk2 разделилась надвое");
    }

    void UpdateCarriers(float dt)
    {
        float r = WarheadInfo.Radius(WarheadKind.ClusterMk2) * 0.62f;
        for (int i = carriers.Count - 1; i >= 0; i--)
        {
            var c = carriers[i];
            c.t += dt;
            float s = Mathf.Clamp01(c.t / SplitTime);
            Vector3 p = Vector3.Lerp(c.from, c.to, Mathf.SmoothStep(0f, 1f, s));
            Vector3 d = c.to - c.from;
            c.body.SetPositionAndRotation(p, Quaternion.LookRotation(d.sqrMagnitude > 0.01f ? d : Vector3.down) * Quaternion.Euler(90f, 0f, 0f));
            NukeFx.SpawnPuff(p, Vector3.zero, 2.2f, 7f, 2.4f, new Color(0.9f, 0.9f, 0.9f, 0.7f), new Color(0.6f, 0.6f, 0.6f, 0f), 1f, 0.2f);
            if (s < 1f) continue;
            Destroy(c.body.gameObject);
            carriers.RemoveAt(i);
            Vector3 centre = c.to; centre.y = GroundY(centre);
            BurstCluster(p, centre, r, true);
        }
    }

    void UpdateBomblets(float dt)
    {
        for (int i = bomblets.Count - 1; i >= 0; i--)
        {
            var b = bomblets[i];
            b.t += dt;
            if (b.t < 0f) continue;
            float s = b.t / b.dur;
            if (s >= 1f)
            {
                if (b.body != null) Destroy(b.body.gameObject);
                bomblets.RemoveAt(i);
                Explode(b.to, b.mk2 ? BombletMk2Spec : BombletSpec, false);
                continue;
            }
            Vector3 p = Vector3.Lerp(b.from, b.to, s);
            p.y = Mathf.Lerp(b.from.y, b.to.y, s * s);     // falls with gravity: slow at first, quick at the end
            if (!b.body.gameObject.activeSelf) b.body.gameObject.SetActive(true);
            Vector3 d = new Vector3(b.to.x - b.from.x, (b.to.y - b.from.y) * 2f * s, b.to.z - b.from.z);
            b.body.SetPositionAndRotation(p, Quaternion.LookRotation(d.sqrMagnitude > 0.01f ? d : Vector3.down));
            NukeFx.SpawnPuff(p, Vector3.zero, 1.6f, 4.5f, 1.8f, new Color(0.85f, 0.85f, 0.85f, 0.6f), new Color(0.6f, 0.6f, 0.6f, 0f), 1f, 0.2f);
        }
    }

    // ---------- Blast ----------

    struct Spec
    {
        public float radius, giantNear, giantFar, hillPower, propCaliber, propPower, truckNear, truckFar, fireRadius, fireSeconds;
        public float firePct;       // burning ground: share of max HP per second (ants and hills)
        public bool scaled;         // damage follows the launching truck's damage modifier (Iskander, cluster)
        public NukeFx.Style style;
    }

    static readonly Spec NukeSpec = new Spec { radius = BaseUpgrades.NukeRadius, giantNear = BaseUpgrades.NukeGiantDamageNear, giantFar = BaseUpgrades.NukeGiantDamageFar, hillPower = 1f,
        propCaliber = 400f, propPower = 30f, truckNear = 1.5f, truckFar = 0.6f, fireRadius = 115f, fireSeconds = 150f, firePct = 0.03f, style = NukeFx.Style.Nuke };
    static readonly Spec IskanderSpec = new Spec { radius = 75f, giantNear = 0.8f, giantFar = 0.3f, hillPower = 0.8f,
        propCaliber = 300f, propPower = 22f, truckNear = 1.2f, truckFar = 0.5f, fireRadius = 48f, fireSeconds = 70f, firePct = 0.02f, scaled = true, style = NukeFx.Style.Heavy };
    static readonly Spec BombletSpec = new Spec { radius = 24f, giantNear = 0.3f, giantFar = 0.12f, hillPower = 0.14f,
        propCaliber = 120f, propPower = 9f, truckNear = 0.25f, truckFar = 0.05f, fireRadius = 14f, fireSeconds = 28f, firePct = 0.01f, scaled = true, style = NukeFx.Style.Bomblet };

    // Mk2 numbers: nuke 1.5x radius, thermobaric Iskander (wider, stronger, longer fire), Mk2 bomblets (more damage and radius).
    static readonly Spec NukeMk2Spec = new Spec { radius = WarheadInfo.Mk2NukeRadius, giantNear = BaseUpgrades.NukeGiantDamageNear, giantFar = BaseUpgrades.NukeGiantDamageFar, hillPower = 1f,
        propCaliber = 450f, propPower = 34f, truckNear = 1.5f, truckFar = 0.6f, fireRadius = 170f, fireSeconds = 170f, firePct = 0.03f, style = NukeFx.Style.Nuke };
    static readonly Spec IskanderMk2Spec = new Spec { radius = 105f, giantNear = 1.0f, giantFar = 0.4f, hillPower = 1f,
        propCaliber = 350f, propPower = 28f, truckNear = 1.4f, truckFar = 0.6f, fireRadius = 80f, fireSeconds = 90f, firePct = 0.025f, scaled = true, style = NukeFx.Style.Thermo };
    static readonly Spec BombletMk2Spec = new Spec { radius = 30f, giantNear = 0.42f, giantFar = 0.17f, hillPower = 0.2f,
        propCaliber = 140f, propPower = 11f, truckNear = 0.3f, truckFar = 0.06f, fireRadius = 18f, fireSeconds = 32f, firePct = 0.012f, scaled = true, style = NukeFx.Style.Bomblet };

    void Detonate(Vector3 point, WarheadKind kind)
    {
        Explode(point, kind == WarheadKind.NukeMk2 ? NukeMk2Spec : kind == WarheadKind.IskanderMk2 ? IskanderMk2Spec : kind == WarheadKind.Iskander ? IskanderSpec : NukeSpec, true);
        NukeCam.OnDetonate();
    }

    float revealUntil;
    const float RevealAfterBlast = 10f;

    void OnDisable() { AntManager.RevealActive = false; }

    // One blast: kills and damages ants, hills, props, wrecks, trucks inside the radius, shows the effects, leaves burning ground.
    void Explode(Vector3 point, Spec spec, bool announce)
    {
        revealUntil = Time.time + RevealAfterBlast;
        float radius = spec.radius;
        bool big = spec.style != NukeFx.Style.Bomblet;
        var source = TruckEntity.Find(launcherId);
        int sourceId = source != null ? source.Id : 0;
        // Iskander / cluster: the player's damage modifier (cards, level, very-easy bonus) scales giant damage, hill damage and burning.
        // 'statMod' = cards/level/parts; 'mod' adds the very-easy bonus (DamageAnthill applies that one itself, so hills use statMod).
        float statMod = 1f, mod = 1f;
        if (spec.scaled)
        {
            if (source != null && source.Stats != null) statMod = source.Stats.DamageMultiplier;
            mod = statMod * Difficulty.PlayerDamage(sourceId);
        }
        var ants = AntManager.Instance;
        if (ants != null)
        {
            var hits = new List<AntManager.Ant>();
            ants.QueryRadius(point, radius, hits);
            AntManager.ExplosiveDamage = true;
            BiomassSystem.ManualDrops = true;
            AntManager.BlastOrigin = point;
            AntManager.BlastPower = big ? 1f : 0.4f;
            DamageNumbersFx.Context = DamageNumbersFx.Kind.Explosion;
            int blood = 0;
            foreach (var a in hits)
            {
                if (!a.alive) continue;
                a.manualLoot = true;   // survivors that burn to death later keep manual loot too
                float k = Mathf.Clamp01(Flat(a.position, point) / radius);
                float damage = a.role.IsGiant
                    ? a.maxHealth * Mathf.Lerp(spec.giantNear, spec.giantFar, k) * mod
                    : a.maxHealth * 20f + 1000f;
                WorldActions.ApplyDamage(a.id, damage, sourceId);
                if (blood < (big ? 60 : 6))
                {
                    blood++;
                    Vector3 away = a.AimPoint - point;
                    away.y = Mathf.Max(away.y, 0.5f);
                    Blood.Hit(a.AimPoint, away, 400f, !a.alive);
                }
            }
            AntManager.ExplosiveDamage = false;
            DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
        }
        var hills = AnthillSystem.Instance;
        BiomassSystem.ManualDrops = true;
        if (hills != null) hills.NukeBlast(point, radius, sourceId, spec.hillPower * statMod);
        BiomassSystem.ManualDrops = false;

        MapDestructibles.Blast(point, radius, spec.propCaliber, spec.propPower);
        TruckWreck.Blast(point, radius, spec.propCaliber, spec.propPower);
        PoiSystem.Blast(point, radius, spec.propCaliber, spec.propPower);
        SecretSites.Blast(point, radius, 6000f);
        MapGrass.Clear(point, big ? radius : radius * 0.6f);

        // Trucks caught inside (the player can drive into the zone during the flight).
        foreach (var truck in new List<TruckEntity>(TruckEntity.All))
        {
            if (truck == null || !truck.IsAlive) continue;
            float d = Flat(truck.transform.position, point);
            if (d > radius) continue;
            float max = truck.Health != null ? truck.Health.Max : 1000f;
            WorldActions.ApplyDamage(truck.Id, max * Mathf.Lerp(spec.truckNear, spec.truckFar, d / radius), 0);
        }
        // The base is never inside the zone (targets keep NukeMinDistance), nothing to do for it.

        NukeFx.Detonate(point, radius, spec.style);
        if (spec.style == NukeFx.Style.Nuke) RadiationZones.Add(point, radius, sourceId);   // 5 min: ants burn, no hills founded
        NukeFx.AddFire(point, spec.fireRadius, spec.fireSeconds, sourceId, spec.firePct * statMod);
        if (announce) Toast(spec.style == NukeFx.Style.Nuke ? "Ядерный удар нанесён" : spec.style == NukeFx.Style.Thermo ? "Объёмный взрыв «Искандер Mk2»" : "Удар «Искандер» нанесён");
    }

    // ---------- Debug (F1 overlay) ----------

    public static void DebugGrant()
    {
        var cc = Instance;
        if (cc == null) return;
        cc.SetBuilt(true);
        for (int i = 0; i < cc.stock.Length; i++) cc.stock[i] = WarheadInfo.MaxStock((WarheadKind)i);
        System.Array.Clear(cc.cooldown, 0, cc.cooldown.Length);
        Toast("Штаб построен, боеголовки выданы");
    }

    public static void DebugResetCooldown()
    {
        if (Instance == null) return;
        System.Array.Clear(Instance.cooldown, 0, Instance.cooldown.Length);
        Toast("Перезарядка шахты сброшена");
    }

    // Instant launch at a point 400 m ahead of the truck: free, ignores cooldown, 6 s flight.
    public static void DebugStrikeAhead(WarheadKind kind = WarheadKind.Nuke)
    {
        var cc = Instance;
        var game = GameManager.Instance;
        if (cc == null || game == null || game.LocalTruck == null) return;
        if (!cc.Built) cc.SetBuilt(true);
        var t = game.LocalTruck.transform;
        Vector3 target = t.position + Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized * 400f;
        cc.TryLaunch(game.LocalTruck.Id, target, 6f, true, kind);
    }

    // ---------- Placeholder model ----------

    void Mats()
    {
        if (concrete != null) return;
        Material Make(string name, Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", c);
            return Ps1Style.Born(m);
        }
        concrete = Make("CCConcrete", new Color(0.52f, 0.52f, 0.5f));
        dark = Make("CCDark", new Color(0.12f, 0.13f, 0.15f));
        metal = Make("CCMetal", new Color(0.36f, 0.4f, 0.36f));
        redLamp = Make("CCLamp", new Color(1f, 0.1f, 0.05f));
    }

    GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material m, bool collider)
    {
        var go = Ps1Style.Primitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = m;
        if (!collider) Destroy(go.GetComponent<Collider>());
        return go;
    }

    float GroundY(Vector3 p)
    {
        var ants = AntManager.Instance;
        return ants != null ? ants.GroundHeight(p) : p.y;
    }

    // The whole site is one Blender model (Resources/Base/CC_Complex, BLENDER_REQUESTS row 31): pad, HQ bunker, silo with
    // two hatch halves, three radar tiers, generator, depot, comms mast, two empty build plots. Only the first radar tier
    // is switched on for now; the other pieces stay hidden until their upgrades exist (CC_Radar_T2/T3, CC_Depot, CC_SlotA/B).
    static readonly string[] HiddenPieces = { "CC_Radar_T2", "CC_Radar_T3", "CC_Depot", "CC_SlotA", "CC_SlotB" };
    static readonly string[] SolidPieces = { "CC_Bunker", "CC_Generator", "CC_Radar_T1", "CC_Comms" };

    void BuildModel()
    {
        DestroyModel();
        var prefab = Resources.Load<GameObject>("Base/CC_Complex");
        if (prefab == null) { Debug.LogWarning("CommandCenter: Resources/Base/CC_Complex missing"); return; }
        root = new GameObject("CommandCenter");
        root.transform.SetParent(defense.transform, false);
        root.transform.localPosition = ComplexLocal;
        root.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);   // the bunker door faces the hangar
        var model = Instantiate(prefab, root.transform, false);
        model.name = "CC_Complex";
        // Stand the site on the terrain under its centre.
        Vector3 w = root.transform.position;
        root.transform.position = new Vector3(w.x, GroundY(w), w.z);

        foreach (var t in model.GetComponentsInChildren<Transform>(true))
        {
            switch (t.name)
            {
                case "CC_Dish": dish = t; break;
                case "CC_SiloHatchL": hatchA = t; break;
                case "CC_SiloHatchR": hatchB = t; break;
                case "CC_Beacon": beacon = t.GetComponent<Renderer>(); break;
            }
            if (System.Array.IndexOf(HiddenPieces, t.name) >= 0) t.gameObject.SetActive(false);
            if (System.Array.IndexOf(SolidPieces, t.name) >= 0)
            {
                var r = t.GetComponent<Renderer>();
                var mf = t.GetComponent<MeshFilter>();
                if (r != null && mf != null && mf.sharedMesh != null)
                {
                    var box = t.gameObject.AddComponent<BoxCollider>();
                    box.center = mf.sharedMesh.bounds.center;
                    box.size = mf.sharedMesh.bounds.size;
                }
            }
        }
        // Each hatch half slides away from the shaft along its own side (the mesh sits to one side of the pivot).
        hatchDirA = HatchSide(hatchA);
        hatchDirB = HatchSide(hatchB);
        hatchBaseA = hatchA != null ? hatchA.localPosition : Vector3.zero;
        hatchBaseB = hatchB != null ? hatchB.localPosition : Vector3.zero;
        hatchOpen = 0f;
        hatchTarget = 0f;
        ReplaceRadar();
        BuildPit();
        ApplyHatch();
    }

    // The radar in CC_Complex (a flat octagon on a thin lattice) is replaced by the Blender-made lattice tower with a
    // dish (Resources/Base/CC_RadarDish.fbx: RadarTower + RadarDish). The old tier-1 node keeps its box collider but
    // stops drawing; the dish spins about the world up axis.
    void ReplaceRadar()
    {
        var prefab = Resources.Load<GameObject>("Base/CC_RadarDish");
        if (prefab == null) return;
        Transform old = null;
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == "CC_Radar_T1") { old = t; break; }
        var oldR = old != null ? old.GetComponent<Renderer>() : null;
        if (oldR == null) return;
        Bounds ob = oldR.bounds;
        oldR.enabled = false;
        if (dish != null) { foreach (var r in dish.GetComponentsInChildren<Renderer>(true)) r.enabled = false; }
        var go = Instantiate(prefab, root.transform, false);
        go.name = "CC_RadarNew";
        radarNew = go;
        bool bought = BaseRadar.Instance != null && BaseRadar.Instance.Tier > 0;
        go.SetActive(bought);
        if (bought) BaseRadar.Instance.DropOwnModel();
        go.transform.position = new Vector3(ob.center.x, ob.min.y, ob.center.z);
        go.transform.rotation = Quaternion.identity;
        dish = null;
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (t.name == "RadarDish") { dish = t; break; }
        dishWorldSpin = dish != null;
    }

    // The silo is a real shaft: CC_Complex has the opening cut in the pad plus the CC_SiloPit liner (walls, floor, ribs).
    // The terrain under the pad is cut open (holes) so the shaft is not filled with ground, and an invisible collider
    // closes the opening and the hole spill so the truck keeps driving over it.
    bool[,] savedHoles;
    int savedHoleX, savedHoleY;
    TerrainData holeData;
    GameObject pitCap;

    void BuildPit()
    {
        pit = null;
        RestoreHoles();
        Transform liner = null;
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == "CC_SiloPit") { liner = t; break; }
        if (liner == null) return;
        var lr = liner.GetComponent<Renderer>();
        if (lr == null) return;
        // The liner mesh in CC_Complex.fbx was exported lying on its side (its 15.5 m depth runs along the horizontal
        // axis instead of down, so it stuck out of the pad as a raised box). Stand it up about the shaft axis (the
        // model's X axis, through the origin = pad top); whichever sign puts it below the pad wins.
        if (lr.bounds.size.y < lr.bounds.size.z)
        {
            Quaternion keep = liner.localRotation;
            liner.localRotation = Quaternion.Euler(90f, 0f, 0f) * keep;
            float up = lr.bounds.max.y;
            liner.localRotation = Quaternion.Euler(-90f, 0f, 0f) * keep;
            if (lr.bounds.max.y > up) liner.localRotation = Quaternion.Euler(90f, 0f, 0f) * keep;
        }
        // The liner's faces point outwards (it is a box seen from inside), so backface culling hid the whole shaft.
        foreach (var mat in lr.materials) if (mat != null && mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
        Bounds bb = lr.bounds;
        OpenSiloLid(bb.center);
        CutBaseFloor(bb);
        pit = liner.gameObject;
        float padTop = root.transform.position.y + 0.25f;
        Bounds cap = bb;
        var ants = AntManager.Instance;
        var terr = ants != null ? ants.terrain : null;
        if (terr != null && terr.terrainData != null)
        {
            var td = terr.terrainData;
            Vector3 o = terr.transform.position;
            int res = td.holesResolution;
            float cw = td.size.x / res, ch = td.size.z / res;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((bb.min.x - o.x) / cw)), x1 = Mathf.Min(res - 1, Mathf.FloorToInt((bb.max.x - o.x) / cw));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((bb.min.z - o.z) / ch)), y1 = Mathf.Min(res - 1, Mathf.FloorToInt((bb.max.z - o.z) / ch));
            if (x1 >= x0 && y1 >= y0)
            {
                holeData = td;
                savedHoleX = x0; savedHoleY = y0;
                savedHoles = td.GetHoles(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
                td.SetHoles(x0, y0, new bool[y1 - y0 + 1, x1 - x0 + 1]);   // false = hole
                Vector3 mn = new Vector3(o.x + x0 * cw, 0f, o.z + y0 * ch), mx = new Vector3(o.x + (x1 + 1) * cw, 0f, o.z + (y1 + 1) * ch);
                cap = new Bounds(new Vector3((mn.x + mx.x) * 0.5f, padTop, (mn.z + mx.z) * 0.5f), new Vector3(mx.x - mn.x, 0f, mx.z - mn.z));
            }
        }
        pitCap = new GameObject("SiloPitCap");
        pitCap.transform.SetParent(root.transform, true);
        pitCap.transform.position = new Vector3(cap.center.x, padTop - 0.5f, cap.center.z);
        pitCap.transform.rotation = Quaternion.identity;
        var box = pitCap.AddComponent<BoxCollider>();
        box.size = new Vector3(cap.size.x, 1f, cap.size.z);
    }

    // CC_Silo's collar carries a solid flat disc across the opening (the pad itself is cut). Drop its flat triangles
    // inside the opening radius from a private copy of the mesh so the shaft shows.
    static float Flat2(Vector3 p, Vector3 c) { float dx = p.x - c.x, dz = p.z - c.z; return dx * dx + dz * dz; }

    void OpenSiloLid(Vector3 centre)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name != "CC_Silo") continue;
            var mf = t.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;
            Mesh src = mf.sharedMesh;
            var verts = src.vertices;
            var copy = Instantiate(src);
            copy.name = src.name + "_open";
            copy.subMeshCount = src.subMeshCount;
            const float radius = 5.2f;
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var tris = src.GetTriangles(s);
                var keep = new List<int>(tris.Length);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 a = t.TransformPoint(verts[tris[i]]), b = t.TransformPoint(verts[tris[i + 1]]), c = t.TransformPoint(verts[tris[i + 2]]);
                    Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                    bool flat = Mathf.Abs(n.y) > 0.9f;
                    // All three corners inside the opening radius: the lid's outer fan triangles have centroids near the
                    // rim, so a centroid test left a ring of lid behind.
                    bool inside = Flat2(a, centre) < radius * radius && Flat2(b, centre) < radius * radius && Flat2(c, centre) < radius * radius;
                    // Lid fan triangles reach past the corner test (outer vertices beyond the radius), so also drop any flat
                    // triangle whose centroid is well inside the opening.
                    bool central = Flat2((a + b + c) / 3f, centre) < 4.6f * 4.6f;
                    if (flat && (inside || central)) continue;
                    keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]);
                }
                copy.SetTriangles(keep, s);
            }
            copy.RecalculateBounds();
            mf.sharedMesh = copy;
            return;
        }
    }

    // The base yard floor (scene object Base/Pad, one 128x128 slab 1.5 cm thick) lies across the whole site and covered
    // the shaft. Its renderer is replaced by four strips around the opening (the slab's collider stays; SiloPitCap/pad
    // colliders are unchanged).
    Renderer floorR;
    readonly List<GameObject> floorStrips = new List<GameObject>();

    void CutBaseFloor(Bounds hole)
    {
        RestoreFloor();
        var bc = defense != null ? defense.baseController : null;
        var pad = bc != null ? bc.transform.Find("Pad") : null;
        var r = pad != null ? pad.GetComponent<Renderer>() : null;
        if (r == null) return;
        Bounds pb = r.bounds;
        float y0 = pb.min.y, y1 = pb.max.y;
        float hx0 = Mathf.Max(hole.min.x - 0.1f, pb.min.x), hx1 = Mathf.Min(hole.max.x + 0.1f, pb.max.x);
        float hz0 = Mathf.Max(hole.min.z - 0.1f, pb.min.z), hz1 = Mathf.Min(hole.max.z + 0.1f, pb.max.z);
        if (hx1 <= hx0 || hz1 <= hz0) return;
        floorR = r;
        r.enabled = false;
        // x range full, z below the hole / above the hole; then x left / right of the hole within the hole's z band.
        AddFloorStrip(r, pb.min.x, pb.max.x, pb.min.z, hz0, y0, y1);
        AddFloorStrip(r, pb.min.x, pb.max.x, hz1, pb.max.z, y0, y1);
        AddFloorStrip(r, pb.min.x, hx0, hz0, hz1, y0, y1);
        AddFloorStrip(r, hx1, pb.max.x, hz0, hz1, y0, y1);
    }

    void AddFloorStrip(Renderer src, float x0, float x1, float z0, float z1, float y0, float y1)
    {
        if (x1 - x0 < 0.01f || z1 - z0 < 0.01f) return;
        var go = Ps1Style.Primitive(PrimitiveType.Cube);
        go.name = "BaseFloorStrip";
        var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
        go.transform.SetParent(src.transform.parent, true);
        go.transform.position = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
        go.transform.rotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        go.transform.localScale = new Vector3((x1 - x0) / go.transform.lossyScale.x, Mathf.Max(0.001f, y1 - y0) / go.transform.lossyScale.y, (z1 - z0) / go.transform.lossyScale.z);
        var mr = go.GetComponent<Renderer>();
        mr.sharedMaterial = src.sharedMaterial;
        // The slab's tile covers its whole 0..1 UV; a strip is a piece of it, so give the strip the matching slice (same
        // world tile size, continuous with the other strips).
        Vector3 psz = src.transform.lossyScale, pmin = src.transform.position - psz * 0.5f;   // the slab is an axis-aligned unit cube
        Vector2 k = src.sharedMaterial.GetTextureScale("_BaseMap");
        var block = new MaterialPropertyBlock();
        block.SetVector("_BaseMap_ST", new Vector4(k.x * (x1 - x0) / psz.x, k.y * (z1 - z0) / psz.z, k.x * (x0 - pmin.x) / psz.x, k.y * (z0 - pmin.z) / psz.z));
        mr.SetPropertyBlock(block);
        mr.shadowCastingMode = src.shadowCastingMode;
        mr.receiveShadows = src.receiveShadows;
        go.layer = src.gameObject.layer;
        floorStrips.Add(go);
    }

    void RestoreFloor()
    {
        foreach (var g in floorStrips) if (g != null) Destroy(g);
        floorStrips.Clear();
        if (floorR != null) floorR.enabled = true;
        floorR = null;
    }

    void RestoreHoles()
    {
        RestoreFloor();
        if (savedHoles != null && holeData != null) holeData.SetHoles(savedHoleX, savedHoleY, savedHoles);
        savedHoles = null; holeData = null;
        if (pitCap != null) Destroy(pitCap);
        pitCap = null;
    }

    static float HatchSide(Transform hatch)
    {
        // Which way the half lies from the shaft axis, in the parent's frame (the frame its localPosition slides in).
        // The mesh-local bounds are not reliable: the FBX nodes carry a 180-degree rotation after the re-export.
        var r = hatch != null ? hatch.GetComponent<Renderer>() : null;
        if (r == null || hatch.parent == null) return 1f;
        float z = hatch.parent.InverseTransformPoint(r.bounds.center).z - hatch.localPosition.z;
        return z < 0f ? -1f : 1f;
    }

    void DestroyModel()
    {
        RestoreHoles();
        if (root != null) Destroy(root);
        root = null;
        dish = hatchA = hatchB = null;
        radarNew = null;
        dishWorldSpin = false;
        pit = null;
        beacon = null;
    }

    // ---------- Missile models (procedural: lathe-turned body, nose, fins, exhaust flame, light) ----------

    static Mesh Lathe(string name, params float[] zr)
    {
        const int seg = 16;
        int rings = zr.Length / 2;
        var verts = new Vector3[rings * (seg + 1)];
        var tris = new List<int>();
        for (int i = 0; i < rings; i++)
            for (int j = 0; j <= seg; j++)
            {
                float a = j / (float)seg * Mathf.PI * 2f;
                verts[i * (seg + 1) + j] = new Vector3(Mathf.Cos(a) * zr[i * 2 + 1], Mathf.Sin(a) * zr[i * 2 + 1], zr[i * 2]);
            }
        for (int i = 0; i < rings - 1; i++)
            for (int j = 0; j < seg; j++)
            {
                int a = i * (seg + 1) + j, b = a + 1, c = a + seg + 1, d = c + 1;
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(b); tris.Add(d); tris.Add(c);
            }
        var m = new Mesh { name = name };
        m.vertices = verts;
        m.triangles = tris.ToArray();
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    static Material MissileMat(string name, Color c, bool unlit = false)
    {
        var m = new Material(Shader.Find(unlit ? "Universal Render Pipeline/Unlit" : "Universal Render Pipeline/Lit")) { name = name };
        m.SetColor("_BaseColor", c);
        if (!unlit) m.SetFloat("_Smoothness", 0.35f);
        return Ps1Style.Born(m);
    }

    // A thin flat-shaded plate from a convex (z, y) outline, thickness along x. Used for swept fins and canards.
    static Mesh PlateMesh(string name, float thick, params float[] zy)
    {
        int n = zy.Length / 2;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        float h = thick * 0.5f;
        Vector3 centre = Vector3.zero;
        for (int i = 0; i < n; i++) centre += new Vector3(0f, zy[i * 2 + 1], zy[i * 2]) / n;
        void Face(Vector3 outward, params Vector3[] pts)
        {
            Vector3 nrm = Vector3.zero;
            for (int i = 0; i < pts.Length; i++) nrm += Vector3.Cross(pts[i], pts[(i + 1) % pts.Length]);   // Newell
            bool flip = Vector3.Dot(nrm, outward) < 0f;      // Unity shows the side the right-hand normal points to
            int b0 = verts.Count;
            for (int i = 0; i < pts.Length; i++) verts.Add(pts[i]);
            for (int i = 1; i < pts.Length - 1; i++)
            {
                if (!flip) { tris.Add(b0); tris.Add(b0 + i); tris.Add(b0 + i + 1); }
                else { tris.Add(b0); tris.Add(b0 + i + 1); tris.Add(b0 + i); }
            }
        }
        var front = new Vector3[n]; var back = new Vector3[n];
        for (int i = 0; i < n; i++) { front[i] = new Vector3(-h, zy[i * 2 + 1], zy[i * 2]); back[i] = new Vector3(h, zy[i * 2 + 1], zy[i * 2]); }
        Face(Vector3.left, front);
        Face(Vector3.right, back);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Vector3 mid = new Vector3(0f, (zy[i * 2 + 1] + zy[j * 2 + 1]) * 0.5f, (zy[i * 2] + zy[j * 2]) * 0.5f);
            Face(mid - centre, front[i], front[j], back[j], back[i]);
        }
        var m = new Mesh { name = name };
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    GameObject Part(Transform parent, string name, Mesh mesh, Material m)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    // +z is forward. Nuke: long grey strategic body with a red ogive. Iskander: shorter olive body, grey nose, canards.
    // Cluster: grey body with a yellow-and-black dispenser section.
    Transform BuildMissile(WarheadKind kind)
    {
        Mats();
        var m = new GameObject("Missile_" + kind).transform;
        m.SetParent(null, false);
        Material body, nose, band = null, finMat = dark;
        float tail, bodyEnd, noseEnd, r, finR;
        switch (kind)
        {
            case WarheadKind.Iskander:
                body = MissileMat("MslIskBody", new Color(0.3f, 0.36f, 0.25f)); nose = MissileMat("MslIskNose", new Color(0.55f, 0.57f, 0.55f));
                tail = -4f; bodyEnd = 2.2f; noseEnd = 5.4f; r = 0.5f; finR = 0.9f; break;
            case WarheadKind.Cluster:
                body = MissileMat("MslCluBody", new Color(0.62f, 0.64f, 0.62f)); nose = MissileMat("MslCluNose", new Color(0.9f, 0.62f, 0.12f));
                band = MissileMat("MslCluBand", new Color(0.08f, 0.08f, 0.08f));
                tail = -5.5f; bodyEnd = 2.4f; noseEnd = 6.8f; r = 0.72f; finR = 1.2f; break;
            default:
                body = MissileMat("MslNukeBody", new Color(0.68f, 0.7f, 0.68f)); nose = MissileMat("MslNukeNose", new Color(0.72f, 0.1f, 0.08f));
                band = MissileMat("MslNukeBand", new Color(0.95f, 0.8f, 0.1f));
                tail = -6f; bodyEnd = 3.4f; noseEnd = 7.6f; r = 0.78f; finR = 1.4f; break;
        }
        Part(m, "Body", Lathe("MslBody", tail, 0f, tail, r * 0.8f, tail + 0.6f, r, bodyEnd, r, bodyEnd, 0f), body);
        float noseLen = noseEnd - bodyEnd;
        Part(m, "Nose", Lathe("MslNose", bodyEnd - 0.05f, r * 1.02f, bodyEnd + noseLen * 0.35f, r * 0.86f, bodyEnd + noseLen * 0.7f, r * 0.5f, noseEnd, 0f), nose);
        Part(m, "Nozzle", Lathe("MslNozzle", tail - 0.9f, r * 0.9f, tail + 0.1f, r * 0.55f, tail + 0.1f, 0f), dark);
        var steel = MissileMat("MslSteel", new Color(0.2f, 0.21f, 0.2f));
        var white = MissileMat("MslWhite", new Color(0.85f, 0.85f, 0.8f));
        var yellow = MissileMat("MslYellow", new Color(0.95f, 0.78f, 0.08f));

        // A raised ring (z0..z1) around the body.
        void Ring(string nm, float z0, float z1, float rad, Material mat) =>
            Part(m, nm, Lathe("Msl" + nm, z0, 0f, z0, rad, z1, rad, z1, 0f), mat);
        // Panel seams along the body.
        for (float z = tail + 2.2f; z < bodyEnd - 0.5f; z += 2.4f) Ring("Seam", z, z + 0.07f, r * 1.015f, steel);
        // Swept tail fins (root chord on the body, tip behind and out) and a small nozzle ring.
        float chord = kind == WarheadKind.Iskander ? 2.2f : 2.8f;
        var finMesh = PlateMesh("MslFin", 0.09f, 0f, 0f, 0f, finR, -chord * 0.35f, finR, -chord * 0.7f, 0f);
        for (int i = 0; i < 4; i++)
        {
            var fin = Part(m, "Fin", finMesh, finMat);
            fin.transform.localRotation = Quaternion.Euler(0f, 0f, i * 90f + 45f) * Quaternion.Euler(0f, 0f, 0f);
            fin.transform.localPosition = fin.transform.localRotation * new Vector3(0f, r * 0.95f, tail + chord + 0.1f);
        }
        // Forward strakes / canards (small swept plates just behind the nose).
        float cz = bodyEnd - 0.2f, cs = kind == WarheadKind.Iskander ? 0.85f : 0.55f;
        var canardMesh = PlateMesh("MslCanard", 0.06f, 0f, 0f, -0.9f, 0f, -0.45f, cs, 0.2f, cs * 0.75f);
        for (int i = 0; i < 4; i++)
        {
            var c = Part(m, "Canard", canardMesh, finMat);
            c.transform.localRotation = Quaternion.Euler(0f, 0f, i * 90f);
            c.transform.localPosition = c.transform.localRotation * new Vector3(0f, r * 0.95f, cz + 0.9f);
        }
        // Cable raceway on top and an antenna whip.
        Prim(PrimitiveType.Cube, "Raceway", m, new Vector3(0f, r * 1.02f, (tail + bodyEnd) * 0.5f), new Vector3(0.14f, 0.1f, bodyEnd - tail - 2.4f), steel, false);
        Prim(PrimitiveType.Cube, "Antenna", m, new Vector3(0f, r + 0.28f, tail + 1.6f), new Vector3(0.04f, 0.5f, 0.04f), steel, false);

        switch (kind)
        {
            case WarheadKind.Nuke:
                // Hazard bands (yellow/black), red-white nose stripe, warhead section collar, vernier nozzles around the tail.
                Ring("Haz1", bodyEnd - 1.8f, bodyEnd - 1.4f, r * 1.03f, yellow);
                Ring("Haz2", bodyEnd - 1.3f, bodyEnd - 0.9f, r * 1.03f, dark);
                Ring("Haz3", bodyEnd - 0.8f, bodyEnd - 0.4f, r * 1.03f, yellow);
                Ring("Stage", tail + 4.6f, tail + 4.9f, r * 1.04f, white);
                Ring("Collar", bodyEnd - 0.05f, bodyEnd + 0.18f, r * 1.05f, steel);
                for (int i = 0; i < 4; i++)
                {
                    var v = Part(m, "Vernier", Lathe("MslVernier", -0.5f, 0.1f, 0.2f, 0.17f, 0.2f, 0f), dark);
                    float an = i * Mathf.PI * 0.5f;
                    v.transform.localPosition = new Vector3(Mathf.Cos(an) * r * 1.1f, Mathf.Sin(an) * r * 1.1f, tail + 0.5f);
                }
                break;
            case WarheadKind.Iskander:
                // Seeker window on the nose, white rings, gas vanes in the nozzle.
                Part(m, "Seeker", Lathe("MslSeeker", noseEnd - 0.85f, 0f, noseEnd - 0.85f, r * 0.32f, noseEnd - 0.2f, r * 0.12f, noseEnd, 0f), dark);
                Ring("White1", bodyEnd - 1.1f, bodyEnd - 0.8f, r * 1.03f, white);
                Ring("White2", tail + 1.6f, tail + 1.9f, r * 1.03f, white);
                for (int i = 0; i < 4; i++)
                {
                    var vane = Prim(PrimitiveType.Cube, "GasVane", m, Vector3.zero, new Vector3(0.05f, 0.5f, 0.7f), dark, false);
                    vane.transform.localRotation = Quaternion.Euler(0f, 0f, i * 90f);
                    vane.transform.localPosition = vane.transform.localRotation * new Vector3(0f, r * 0.45f, tail - 0.7f);
                }
                break;
            case WarheadKind.Cluster:
                // Dispenser section: six sub-munition tubes round the body, hazard bands and separation seams.
                for (int i = 0; i < 6; i++)
                {
                    float an = i * Mathf.PI / 3f;
                    var tube = Part(m, "Tube", Lathe("MslTube", -2.4f, 0f, -2.4f, 0.2f, -2.2f, 0.22f, 2.2f, 0.22f, 2.4f, 0.12f, 2.4f, 0f), steel);
                    tube.transform.localPosition = new Vector3(Mathf.Cos(an) * r * 0.98f, Mathf.Sin(an) * r * 0.98f, bodyEnd - 2.7f);
                }
                Ring("Haz1", bodyEnd - 0.6f, bodyEnd - 0.25f, r * 1.04f, band);
                Ring("Haz2", bodyEnd - 5.6f, bodyEnd - 5.25f, r * 1.04f, yellow);
                Ring("Sep", bodyEnd - 0.05f, bodyEnd + 0.12f, r * 1.05f, steel);
                Ring("Warn", bodyEnd - 5.0f, bodyEnd - 4.7f, r * 1.04f, band);
                break;
        }
        // Exhaust flame: outer orange cone and a hot core, flickered by StepFlight.
        var flame = new GameObject("Flame").transform;
        flame.SetParent(m, false);
        flame.localPosition = new Vector3(0f, 0f, tail - 0.8f);
        float fl = kind == WarheadKind.Iskander ? 9f : 14f;
        Part(flame, "Outer", Lathe("MslFlame", 0f, r * 0.85f, -fl * 0.3f, r * 0.75f, -fl * 0.7f, r * 0.35f, -fl, 0f), MissileMat("MslFlame", new Color(1f, 0.5f, 0.1f), true));
        Part(flame, "Core", Lathe("MslCore", 0f, r * 0.5f, -fl * 0.25f, r * 0.42f, -fl * 0.55f, r * 0.15f, -fl * 0.65f, 0f), MissileMat("MslCore", new Color(1f, 0.92f, 0.6f), true));
        missileFlame = flame;
        var lightGo = new GameObject("Glow");
        lightGo.transform.SetParent(flame, false);
        lightGo.transform.localPosition = new Vector3(0f, 0f, -2f);
        missileLight = lightGo.AddComponent<Light>();
        missileLight.type = LightType.Point;
        missileLight.color = new Color(1f, 0.6f, 0.25f);
        missileLight.range = 140f;
        missileLight.intensity = 3f;
        missileLight.shadows = LightShadows.None;
        return m;
    }

    void ApplyHatch()
    {
        if (hatchA == null) return;
        float slide = hatchOpen * 5.4f;
        hatchA.localPosition = hatchBaseA + Vector3.forward * (hatchDirA * slide);
        if (hatchB != null) hatchB.localPosition = hatchBaseB + Vector3.forward * (hatchDirB * slide);
    }

    void Animate(float dt)
    {
        if (dish != null) { if (dishWorldSpin) dish.Rotate(Vector3.up, 22f * dt, Space.World); else dish.Rotate(0f, 22f * dt, 0f, Space.Self); }
        if (!Mathf.Approximately(hatchOpen, hatchTarget))
        {
            hatchOpen = Mathf.MoveTowards(hatchOpen, hatchTarget, dt / 2f);
            ApplyHatch();
        }
        if (beacon != null) beacon.enabled = Mathf.Repeat(Time.time, 1.4f) < 0.7f || Flying;
    }

    void OnDestroy()
    {
        RestoreHoles();
        if (Instance == this) Instance = null;
    }

    void OnApplicationQuit() { RestoreHoles(); }
}
