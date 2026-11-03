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
    public int Warheads { get; private set; }
    public float CooldownLeft { get; private set; }
    public bool Flying { get; private set; }

    // Missile in flight (not saved).
    Vector3 from, to;
    float clock, duration, trailTimer;
    int launcherId;
    Transform missile;
    int nextToast;
    float apex;

    public Vector3 SiloPosition => defense.transform.TransformPoint(SiloLocal);
    public Vector3 Target => to;
    public bool MissileDescending => Flying && clock > duration * 0.5f;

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

    public void AddWarhead() => Warheads = Mathf.Min(BaseUpgrades.MaxWarheads, Warheads + 1);

    public void ResetAll()
    {
        CancelFlight();
        SetBuilt(false);
        Warheads = 0;
        CooldownLeft = 0f;
        TargetingRequested = false;
        NukeFx.ClearAll();
    }

    public void Capture(BaseState state)
    {
        state.commandCenter = Built;
        state.nukeWarheads = Warheads;
        state.nukeCooldown = CooldownLeft;
    }

    public void Restore(BaseState state)
    {
        CancelFlight();
        SetBuilt(state.commandCenter);
        Warheads = Mathf.Clamp(state.nukeWarheads, 0, BaseUpgrades.MaxWarheads);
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
        if (Warheads <= 0) return "Нет боеголовки: купите в штабе";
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
    public bool TryLaunch(int launcherTruckId, Vector3 target, float flightOverride = -1f, bool free = false)
    {
        if (!free)
        {
            string blocker = LaunchBlocker();
            if (blocker != null) { Toast(blocker); return false; }
            if (!CheckTarget(target, out string reason)) { Toast(reason); return false; }
        }
        else if (Flying) CancelFlight();
        if (!free) Warheads--;
        CooldownLeft = free ? CooldownLeft : BaseUpgrades.NukeCooldown;
        launcherId = launcherTruckId;
        from = SiloPosition + Vector3.up * 1f;
        to = target;
        var ants = AntManager.Instance;
        if (ants != null) to.y = ants.GroundHeight(target);
        float dist = Flat(from, to);
        duration = flightOverride > 0f ? flightOverride : Mathf.Clamp(dist / BaseUpgrades.NukeMissileSpeed, 12f, 45f);
        apex = Mathf.Clamp(dist * 0.3f, 250f, 1200f);
        clock = -PreLaunch;
        trailTimer = 0f;
        nextToast = Mathf.CeilToInt(duration);
        Flying = true;
        hatchTarget = 1f;
        if (missile == null) missile = BuildMissile();
        missile.gameObject.SetActive(false);
        NukeFx.StartSiren(SiloPosition, PreLaunch + duration);
        Toast($"ПУСК! Тревога на базе. Удар через {Mathf.CeilToInt(duration + PreLaunch)} с. K — камера ракеты");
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

    // Smoothstep along the ground (slow, near-vertical start and finish), sine arc in height.
    Vector3 MissileAt(float s)
    {
        s = Mathf.Clamp01(s);
        float h = s * s * (3f - 2f * s);
        Vector3 p = Vector3.Lerp(from, to, h);
        p.y = Mathf.Lerp(from.y, to.y, h) + apex * Mathf.Pow(Mathf.Sin(Mathf.PI * s), 0.8f);
        return p;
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
        if (s >= 1f)
        {
            Flying = false;
            hatchTarget = 0f;
            missile.gameObject.SetActive(false);
            NukeFx.StopSirenNow();
            Detonate(to);
            return;
        }
        if (!missile.gameObject.activeSelf) missile.gameObject.SetActive(true);
        Vector3 pos = MissileAt(s);
        Vector3 ahead = MissileAt(s + 0.004f);
        Vector3 dir = (ahead - pos);
        if (dir.sqrMagnitude < 1e-6f) dir = Vector3.down;
        missile.SetPositionAndRotation(pos, Quaternion.LookRotation(dir.normalized));
        trailTimer -= dt;
        if (trailTimer <= 0f)
        {
            trailTimer = 0.04f;
            NukeFx.Trail(pos - dir.normalized * 4f, dir.normalized);
        }
        // Countdown toasts for the last seconds.
        int left = Mathf.CeilToInt(duration - clock);
        if (left < nextToast && (left == 10 || left <= 5))
        {
            nextToast = left;
            Toast($"Удар через {left} с");
        }
        else if (left < nextToast && left > 10) nextToast = left;
    }

    // ---------- Blast ----------

    void Detonate(Vector3 point)
    {
        float radius = BaseUpgrades.NukeRadius;
        var source = TruckEntity.Find(launcherId);
        int sourceId = source != null ? source.Id : 0;
        var ants = AntManager.Instance;
        if (ants != null)
        {
            var hits = new List<AntManager.Ant>();
            ants.QueryRadius(point, radius, hits);
            AntManager.ExplosiveDamage = true;
            AntManager.BlastOrigin = point;
            AntManager.BlastPower = 1f;
            DamageNumbersFx.Context = DamageNumbersFx.Kind.Explosion;
            int blood = 0;
            foreach (var a in hits)
            {
                if (!a.alive) continue;
                float k = Mathf.Clamp01(Flat(a.position, point) / radius);
                float damage = a.role.IsGiant
                    ? a.maxHealth * Mathf.Lerp(BaseUpgrades.NukeGiantDamageNear, BaseUpgrades.NukeGiantDamageFar, k)
                    : a.maxHealth * 20f + 1000f;
                WorldActions.ApplyDamage(a.id, damage, sourceId);
                if (blood < 60)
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
        if (hills != null) hills.NukeBlast(point, radius, sourceId);

        MapDestructibles.Blast(point, radius, 400f, 30f);
        TruckWreck.Blast(point, radius, 400f, 30f);
        PoiSystem.Blast(point, radius, 400f, 30f);
        MapGrass.Clear(point, radius);

        // Trucks caught inside (the player can drive into the zone during the flight).
        foreach (var truck in new List<TruckEntity>(TruckEntity.All))
        {
            if (truck == null || !truck.IsAlive) continue;
            float d = Flat(truck.transform.position, point);
            if (d > radius) continue;
            float max = truck.Health != null ? truck.Health.Max : 1000f;
            WorldActions.ApplyDamage(truck.Id, max * Mathf.Lerp(1.5f, 0.6f, d / radius), 0);
        }
        // The base is never inside the zone (targets keep NukeMinDistance), nothing to do for it.

        NukeFx.Detonate(point, radius);
        NukeCam.OnDetonate();
        Toast("Ядерный удар нанесён");
    }

    // ---------- Debug (F1 overlay) ----------

    public static void DebugGrant()
    {
        var cc = Instance;
        if (cc == null) return;
        cc.SetBuilt(true);
        cc.Warheads = BaseUpgrades.MaxWarheads;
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
    public static void DebugStrikeAhead()
    {
        var cc = Instance;
        var game = GameManager.Instance;
        if (cc == null || game == null || game.LocalTruck == null) return;
        if (!cc.Built) cc.SetBuilt(true);
        var t = game.LocalTruck.transform;
        Vector3 target = t.position + Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized * 400f;
        cc.TryLaunch(game.LocalTruck.Id, target, 6f, true);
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

    Transform BuildMissile()
    {
        Mats();
        var m = new GameObject("NukeMissile").transform;
        m.SetParent(null, false);
        var body = Prim(PrimitiveType.Capsule, "Body", m, Vector3.zero, new Vector3(1.4f, 3.5f, 1.4f), metal, false);
        body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        Prim(PrimitiveType.Sphere, "Nose", m, new Vector3(0f, 0f, 3.6f), new Vector3(1.4f, 1.4f, 2.4f), redLamp, false);
        for (int i = 0; i < 4; i++)
        {
            var fin = Prim(PrimitiveType.Cube, "Fin", m, Vector3.zero, new Vector3(0.12f, 2.2f, 1.6f), dark, false);
            fin.transform.localRotation = Quaternion.Euler(0f, 0f, i * 90f);
            fin.transform.localPosition = fin.transform.localRotation * new Vector3(0f, 0.9f, -2.8f);
        }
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
