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
    static readonly Vector3 BuildingLocal = new Vector3(40f, 0f, 34f);
    static readonly Vector3 SiloLocal = new Vector3(-40f, 0f, 34f);
    const float PreLaunch = 3f;             // siren and opening hatch before the missile moves

    BaseDefense defense;
    GameObject root;
    Transform dish, hatchA, hatchB;
    Renderer beacon;
    float hatchOpen, hatchTarget;
    Material concrete, dark, metal, redLamp;

    public bool Built { get; private set; }
    // Warhead stock per kind (WarheadKind index) and the kind the next launch uses.
    readonly int[] stock = new int[WarheadInfo.Count];
    public WarheadKind Selected = WarheadKind.Nuke;
    public int Warheads { get { int n = 0; for (int i = 0; i < stock.Length; i++) n += stock[i]; return n; } }
    public int Stock(WarheadKind k) => stock[(int)k];
    public WarheadKind FlightKind => flightKind;
    public float CooldownLeft { get; private set; }
    public bool Flying { get; private set; }

    // Missile in flight (not saved).
    Vector3 from, to;
    float clock, duration, trailTimer;
    int launcherId;
    WarheadKind flightKind;
    Vector3 lastTrail;
    bool hasTrail;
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

    public void FinishCooldown() => CooldownLeft = 0f;

    public void AddWarhead(WarheadKind k) => stock[(int)k] = Mathf.Min(WarheadInfo.MaxStock(k), stock[(int)k] + 1);

    public void ResetAll()
    {
        CancelFlight();
        SetBuilt(false);
        for (int i = 0; i < stock.Length; i++) stock[i] = 0;
        CooldownLeft = 0f;
        TargetingRequested = false;
        ClearBomblets();
        NukeFx.ClearAll();
    }

    public void Capture(BaseState state)
    {
        state.commandCenter = Built;
        state.nukeWarheads = stock[0];
        state.iskanderWarheads = stock[1];
        state.clusterWarheads = stock[2];
        state.nukeCooldown = CooldownLeft;
    }

    public void Restore(BaseState state)
    {
        CancelFlight();
        SetBuilt(state.commandCenter);
        stock[0] = Mathf.Clamp(state.nukeWarheads, 0, WarheadInfo.MaxStock(WarheadKind.Nuke));
        stock[1] = Mathf.Clamp(state.iskanderWarheads, 0, WarheadInfo.MaxStock(WarheadKind.Iskander));
        stock[2] = Mathf.Clamp(state.clusterWarheads, 0, WarheadInfo.MaxStock(WarheadKind.Cluster));
        CooldownLeft = Mathf.Clamp(state.nukeCooldown, 0f, BaseUpgrades.NukeCooldown);
    }

    // ---------- Checks ----------

    static void Toast(string text)
    {
        var game = GameManager.Instance;
        if (game != null && game.ui != null) game.ui.ShowToast(text);
    }

    // Is this point a legal target (on the map, far from the base and from every truck)?
    public bool CheckTarget(Vector3 target, out string reason)
    {
        reason = null;
        var terrain = Terrain.activeTerrain;
        if (terrain != null)
        {
            Vector3 o = terrain.transform.position, size = terrain.terrainData.size;
            if (target.x < o.x || target.z < o.z || target.x > o.x + size.x || target.z > o.z + size.z) { reason = "Цель за пределами карты"; return false; }
        }
        if (Flat(target, defense.Center) < BaseUpgrades.NukeMinDistance) { reason = $"Цель слишком близко к базе (нужно от {BaseUpgrades.NukeMinDistance:0} м)"; return false; }
        foreach (var truck in TruckEntity.All)
            if (truck != null && truck.IsAlive && Flat(target, truck.transform.position) < BaseUpgrades.NukeMinDistance)
            { reason = $"Цель слишком близко к грузовику (нужно от {BaseUpgrades.NukeMinDistance:0} м)"; return false; }
        return true;
    }

    // Why a launch is not possible right now (null = possible), ignoring the target.
    public string LaunchBlocker()
    {
        if (!Built) return "Штаб не построен";
        if (Flying) return "Ракета уже в полёте";
        if (Stock(Selected) <= 0) return $"Нет боеголовки «{WarheadInfo.Name(Selected)}»: купите в штабе";
        if (CooldownLeft > 0f) return $"Перезарядка шахты: {FormatTime(CooldownLeft)}";
        return null;
    }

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
            if (!CheckTarget(target, out string reason)) { Toast(reason); return false; }
        }
        else if (Flying) CancelFlight();
        var k = kind ?? Selected;
        flightKind = k;
        if (!free) stock[(int)k]--;
        CooldownLeft = free ? CooldownLeft : WarheadInfo.Cooldown(k);
        launcherId = launcherTruckId;
        from = SiloPosition + Vector3.up * 1f;
        to = target;
        var ants = AntManager.Instance;
        if (ants != null) to.y = ants.GroundHeight(target);
        float dist = Flat(from, to);
        duration = flightOverride > 0f ? flightOverride : Mathf.Clamp(dist / WarheadInfo.Speed(k), k == WarheadKind.Iskander ? 8f : 12f, 45f);
        var range = WarheadInfo.ApexRange(k);
        apex = Mathf.Clamp(dist * WarheadInfo.ApexShare(k), range.x, range.y);
        clock = -PreLaunch;
        hasTrail = false;
        nextToast = Mathf.CeilToInt(duration);
        Flying = true;
        hatchTarget = 1f;
        if (missile != null) Destroy(missile.gameObject);
        missile = BuildMissile(k);
        missile.gameObject.SetActive(false);
        if (k == WarheadKind.Nuke) NukeFx.StartSiren(SiloPosition, PreLaunch + duration);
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
        if (CooldownLeft > 0f) CooldownLeft = Mathf.Max(0f, CooldownLeft - dt);
        if (Built) Animate(dt);
        if (Flying) StepFlight(dt, game);
        if (bomblets.Count > 0) UpdateBomblets(dt);
        HandleKey(game);
    }

    void HandleKey(GameManager game)
    {
        var kb = Keyboard.current;
        if (kb == null || !kb.kKey.wasPressedThisFrame || game.IsPaused || game.IsDefeated) return;
        if (game.garage != null && game.garage.IsOpen) return;
        // A missile in the air (or the camera still watching the blast): K toggles the missile camera.
        if (Flying || NukeCam.Active) { NukeCam.Toggle(); return; }
        RequestTargeting(game);
    }

    // Opens the big map in targeting mode (K, or the button of the "Штаб" tab).
    public void RequestTargeting(GameManager game)
    {
        if (!Built) { Toast("Штаб не построен (гараж → База → Штаб)"); return; }
        var truck = game.LocalTruck;
        if (truck == null || !truck.IsAlive || !defense.NearBase(truck.transform.position, 12f)) { Toast("Пуск возможен только с базы"); return; }
        string blocker = LaunchBlocker();
        if (blocker != null) { Toast(blocker); return; }
        TargetingRequested = true;
    }

    void StepFlight(float dt, GameManager game)
    {
        clock += dt;
        if (clock < 0f) return;
        float s = clock / duration;
        bool burst = flightKind == WarheadKind.Cluster && s >= ClusterBurstAt;
        if (s >= 1f || burst)
        {
            Vector3 at = burst ? MissileAt(s) : to;
            Flying = false;
            hatchTarget = 0f;
            missile.gameObject.SetActive(false);
            NukeFx.StopSirenNow();
            if (burst) BurstCluster(at); else Detonate(to, flightKind);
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
    const int BombletCount = 28;

    class Bomblet
    {
        public Vector3 from, to;
        public float t, dur;
        public Transform body;
    }

    void ClearBomblets()
    {
        foreach (var b in bomblets) if (b.body != null) Destroy(b.body.gameObject);
        bomblets.Clear();
    }

    // The carrier opens above the target and scatters bomblets over a disc of the warhead radius.
    void BurstCluster(Vector3 at)
    {
        float radius = WarheadInfo.Radius(WarheadKind.Cluster);
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetColor("_BaseColor", new Color(0.18f, 0.2f, 0.16f));
        for (int i = 0; i < BombletCount; i++)
        {
            Vector2 o = Random.insideUnitCircle;
            Vector3 dest = to + new Vector3(o.x, 0f, o.y) * radius * Mathf.Sqrt(Random.value);
            dest.y = GroundY(dest);
            var body = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
            Destroy(body.GetComponent<Collider>());
            body.localScale = new Vector3(0.7f, 0.7f, 1.1f);
            body.GetComponent<Renderer>().sharedMaterial = mat;
            body.gameObject.SetActive(false);
            bomblets.Add(new Bomblet { from = at + Random.insideUnitSphere * 5f, to = dest, t = -Random.Range(0f, 0.6f), dur = Random.Range(1.6f, 3.2f), body = body });
        }
        NukeFx.Burst(at, to);
        Sfx.Play(Sfx.Id.Explosion, at, 0.8f, 1.2f);
        NukeCam.OnDetonate();
        Toast("Кассетная боеголовка раскрылась");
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
                Explode(b.to, BombletSpec, false);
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
        public NukeFx.Style style;
    }

    static readonly Spec NukeSpec = new Spec { radius = BaseUpgrades.NukeRadius, giantNear = BaseUpgrades.NukeGiantDamageNear, giantFar = BaseUpgrades.NukeGiantDamageFar, hillPower = 1f,
        propCaliber = 400f, propPower = 30f, truckNear = 1.5f, truckFar = 0.6f, fireRadius = 115f, fireSeconds = 150f, style = NukeFx.Style.Nuke };
    static readonly Spec IskanderSpec = new Spec { radius = 75f, giantNear = 0.8f, giantFar = 0.3f, hillPower = 0.8f,
        propCaliber = 300f, propPower = 22f, truckNear = 1.2f, truckFar = 0.5f, fireRadius = 48f, fireSeconds = 70f, style = NukeFx.Style.Heavy };
    static readonly Spec BombletSpec = new Spec { radius = 24f, giantNear = 0.3f, giantFar = 0.12f, hillPower = 0.14f,
        propCaliber = 120f, propPower = 9f, truckNear = 0.25f, truckFar = 0.05f, fireRadius = 14f, fireSeconds = 28f, style = NukeFx.Style.Bomblet };

    void Detonate(Vector3 point, WarheadKind kind)
    {
        Explode(point, kind == WarheadKind.Iskander ? IskanderSpec : NukeSpec, true);
        NukeCam.OnDetonate();
    }

    // One blast: kills and damages ants, hills, props, wrecks, trucks inside the radius, shows the effects, leaves burning ground.
    void Explode(Vector3 point, Spec spec, bool announce)
    {
        float radius = spec.radius;
        bool big = spec.style != NukeFx.Style.Bomblet;
        var source = TruckEntity.Find(launcherId);
        int sourceId = source != null ? source.Id : 0;
        var ants = AntManager.Instance;
        if (ants != null)
        {
            var hits = new List<AntManager.Ant>();
            ants.QueryRadius(point, radius, hits);
            AntManager.ExplosiveDamage = true;
            AntManager.BlastOrigin = point;
            AntManager.BlastPower = big ? 1f : 0.4f;
            DamageNumbersFx.Context = DamageNumbersFx.Kind.Explosion;
            int blood = 0;
            foreach (var a in hits)
            {
                if (!a.alive) continue;
                float k = Mathf.Clamp01(Flat(a.position, point) / radius);
                float damage = a.role.IsGiant
                    ? a.maxHealth * Mathf.Lerp(spec.giantNear, spec.giantFar, k)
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
        if (hills != null) hills.NukeBlast(point, radius, sourceId, spec.hillPower);

        MapDestructibles.Blast(point, radius, spec.propCaliber, spec.propPower);
        TruckWreck.Blast(point, radius, spec.propCaliber, spec.propPower);
        PoiSystem.Blast(point, radius, spec.propCaliber, spec.propPower);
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
        NukeFx.AddFire(point, spec.fireRadius, spec.fireSeconds, sourceId);
        if (announce) Toast(spec.style == NukeFx.Style.Nuke ? "Ядерный удар нанесён" : "Удар «Искандер» нанесён");
    }

    // ---------- Debug (F1 overlay) ----------

    public static void DebugGrant()
    {
        var cc = Instance;
        if (cc == null) return;
        cc.SetBuilt(true);
        for (int i = 0; i < cc.stock.Length; i++) cc.stock[i] = WarheadInfo.MaxStock((WarheadKind)i);
        cc.CooldownLeft = 0f;
        Toast("Штаб построен, боеголовки выданы");
    }

    public static void DebugResetCooldown()
    {
        if (Instance == null) return;
        Instance.CooldownLeft = 0f;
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
            return m;
        }
        concrete = Make("CCConcrete", new Color(0.52f, 0.52f, 0.5f));
        dark = Make("CCDark", new Color(0.12f, 0.13f, 0.15f));
        metal = Make("CCMetal", new Color(0.36f, 0.4f, 0.36f));
        redLamp = Make("CCLamp", new Color(1f, 0.1f, 0.05f));
    }

    GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material m, bool collider)
    {
        var go = GameObject.CreatePrimitive(type);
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

    void BuildModel()
    {
        Mats();
        DestroyModel();
        root = new GameObject("CommandCenter");
        root.transform.SetParent(defense.transform, false);

        // Bunker with a roof slab, windows and a door facing the hangar.
        var bunkerPos = BuildingLocal;
        var bunker = new GameObject("Bunker").transform;
        bunker.SetParent(root.transform, false);
        bunker.localPosition = bunkerPos;
        Prim(PrimitiveType.Cube, "Walls", bunker, new Vector3(0f, 3f, 0f), new Vector3(14f, 6f, 10f), concrete, true);
        Prim(PrimitiveType.Cube, "Roof", bunker, new Vector3(0f, 6.3f, 0f), new Vector3(14.8f, 0.6f, 10.8f), metal, false);
        for (int i = -2; i <= 2; i++)
            Prim(PrimitiveType.Cube, "Window", bunker, new Vector3(-7.05f, 3.8f, i * 2.2f), new Vector3(0.2f, 1.1f, 1.4f), dark, false);
        Prim(PrimitiveType.Cube, "Door", bunker, new Vector3(-7.05f, 1.3f, -3.6f), new Vector3(0.25f, 2.6f, 1.8f), dark, false);

        // Radar dish on a mast (turns slowly).
        Prim(PrimitiveType.Cylinder, "RadarMast", bunker, new Vector3(3f, 8.2f, 2f), new Vector3(0.5f, 1.9f, 0.5f), metal, false);
        dish = new GameObject("RadarSpin").transform;
        dish.SetParent(bunker, false);
        dish.localPosition = new Vector3(3f, 10.2f, 2f);
        var bowl = Prim(PrimitiveType.Sphere, "Dish", dish, new Vector3(0f, 0.8f, 0f), new Vector3(5.5f, 0.6f, 5.5f), metal, false);
        bowl.transform.localRotation = Quaternion.Euler(55f, 0f, 0f);
        Prim(PrimitiveType.Cylinder, "Feed", dish, new Vector3(0f, 1.9f, 1.2f), new Vector3(0.12f, 1.0f, 0.12f), dark, false).transform.localRotation = Quaternion.Euler(35f, 0f, 0f);

        // Antenna mast with a red beacon.
        Prim(PrimitiveType.Cylinder, "Antenna", bunker, new Vector3(-4.5f, 12f, -2.5f), new Vector3(0.25f, 6f, 0.25f), metal, false);
        beacon = Prim(PrimitiveType.Sphere, "Beacon", bunker, new Vector3(-4.5f, 18.2f, -2.5f), Vector3.one * 0.7f, redLamp, false).GetComponent<Renderer>();

        // Missile silo: rim, dark shaft, two sliding hatch halves.
        var silo = new GameObject("Silo").transform;
        silo.SetParent(root.transform, false);
        silo.localPosition = SiloLocal;
        Prim(PrimitiveType.Cylinder, "Rim", silo, new Vector3(0f, 0.3f, 0f), new Vector3(13f, 0.3f, 13f), concrete, true);
        Prim(PrimitiveType.Cylinder, "Shaft", silo, new Vector3(0f, 0.62f, 0f), new Vector3(10f, 0.02f, 10f), dark, false);
        hatchA = Prim(PrimitiveType.Cube, "HatchA", silo, new Vector3(0f, 0.9f, -2.6f), new Vector3(9.4f, 0.5f, 5.2f), metal, false).transform;
        hatchB = Prim(PrimitiveType.Cube, "HatchB", silo, new Vector3(0f, 0.9f, 2.6f), new Vector3(9.4f, 0.5f, 5.2f), metal, false).transform;
        for (int i = 0; i < 8; i++)
        {
            float a = i * 45f * Mathf.Deg2Rad;
            Prim(PrimitiveType.Cube, "Stripe", silo, new Vector3(Mathf.Cos(a) * 6.8f, 0.66f, Mathf.Sin(a) * 6.8f), new Vector3(1.2f, 0.06f, 0.5f), redLamp, false).transform.localRotation = Quaternion.Euler(0f, -i * 45f, 0f);
        }

        // Ground the two parts on the terrain under the base pad.
        foreach (var part in new[] { bunker, silo })
        {
            Vector3 w = part.position;
            part.position = new Vector3(w.x, GroundY(w), w.z);
        }
        hatchOpen = 0f;
        hatchTarget = 0f;
        ApplyHatch();
    }

    void DestroyModel()
    {
        if (root != null) Destroy(root);
        root = null;
        dish = hatchA = hatchB = null;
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
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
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
        if (band != null)
            Part(m, "Band", Lathe("MslBand", bodyEnd - 0.7f, 0f, bodyEnd - 0.7f, r * 1.03f, bodyEnd - 0.2f, r * 1.03f, bodyEnd - 0.2f, 0f), band);
        Part(m, "Nozzle", Lathe("MslNozzle", tail - 0.9f, r * 0.9f, tail + 0.1f, r * 0.55f, tail + 0.1f, 0f), dark);
        for (int i = 0; i < 4; i++)
        {
            var fin = Prim(PrimitiveType.Cube, "Fin", m, Vector3.zero, new Vector3(0.1f, finR, 1.8f), finMat, false);
            fin.transform.localRotation = Quaternion.Euler(0f, 0f, i * 90f + 45f);
            fin.transform.localPosition = fin.transform.localRotation * new Vector3(0f, r + finR * 0.4f, tail + 1.1f);
        }
        if (kind == WarheadKind.Iskander)
            for (int i = 0; i < 4; i++)
            {
                var c = Prim(PrimitiveType.Cube, "Canard", m, Vector3.zero, new Vector3(0.07f, 0.7f, 0.6f), dark, false);
                c.transform.localRotation = Quaternion.Euler(0f, 0f, i * 90f);
                c.transform.localPosition = c.transform.localRotation * new Vector3(0f, r + 0.25f, bodyEnd + 0.5f);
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
        var a = hatchA.localPosition; a.z = -2.6f - slide; hatchA.localPosition = a;
        var b = hatchB.localPosition; b.z = 2.6f + slide; hatchB.localPosition = b;
    }

    void Animate(float dt)
    {
        if (dish != null) dish.Rotate(0f, 22f * dt, 0f, Space.Self);
        if (!Mathf.Approximately(hatchOpen, hatchTarget))
        {
            hatchOpen = Mathf.MoveTowards(hatchOpen, hatchTarget, dt / 2f);
            ApplyHatch();
        }
        if (beacon != null) beacon.enabled = Mathf.Repeat(Time.time, 1.4f) < 0.7f || Flying;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
