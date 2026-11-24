using System.Collections.Generic;
using UnityEngine;

// Testing switches. Toggle them in the inspector or with the buttons in the F1 overlay.
// Gameplay code reads the static properties, which are all false when there's no instance.
public class DebugOptions : MonoBehaviour
{
    static DebugOptions instance;

    [Tooltip("XP still accumulates, but no upgrade choice pops up.")]
    public bool noLevelUps;
    [Tooltip("Ants never aggro on the truck and don't bite.")]
    public bool antsIgnorePlayer;
    public bool turretIgnoresAnts;
    [Tooltip("Truck rigidbody becomes kinematic: it can't roll away (and can't drive).")]
    public bool freezeTruck;
    public bool invulnerable;
    [Tooltip("Draw spread cones, elevation limit, aim line and mount point of every weapon.")]
    public bool showWeaponDebug;
    public bool showEvolution;
    [Tooltip("Ants are drawn as plain cubes instead of animated models (performance comparison).")]
    public bool antsAsCubes;
    [Tooltip("Base towers don't shoot.")]
    public bool towersHoldFire;
    [Tooltip("Arrows and labels: where every ant group is going and what it is doing.")]
    public bool showIntents;
    [Tooltip("The engine burns no fuel.")]
    public bool infiniteFuel;
    [Tooltip("Obsolete since the ammo belt (no rounds are counted); kept so debug presets still load.")]
    public bool infiniteAmmo;
    [Tooltip("Walls, gates, towers and the garage take no damage.")]
    public bool baseInvincible;
    [Tooltip("Raids never storm the base (sieging raids go back to roaming).")]
    public bool antsIgnoreBase;
    [Tooltip("The big map shows everything (fog of war off; the explored area is kept as is).")]
    public bool revealMap;

    public GameManager game;

    // Debug tools act on the local player's truck.
    TruckEntity Truck => game != null ? game.LocalTruck : null;
    Rigidbody truckBody => Truck != null ? Truck.Body : null;

    [Header("Autopilot (drives the truck to a point, for tests)")]
    public bool autopilot;
    public Vector3 autopilotTarget;
    public float autopilotStopDistance = 3f;

    [Header("Scripted pedals (tests: set from CLI eval; replaces the keyboard while on)")]
    public bool manualOverride;
    public float manualThrottle, manualSteer;
    public bool manualBrake;

    bool appliedFreeze;

    public static bool NoLevelUps => instance != null && instance.noLevelUps;
    public static bool AntsIgnorePlayer => instance != null && instance.antsIgnorePlayer;
    public static bool TurretIgnoresAnts => instance != null && instance.turretIgnoresAnts;
    public static bool Invulnerable => instance != null && instance.invulnerable;
    public static bool ShowWeaponDebug => instance != null && instance.showWeaponDebug;
    public static bool AntsAsCubes => instance != null && instance.antsAsCubes;
    public static bool TowersHoldFire => instance != null && instance.towersHoldFire;
    public static bool InfiniteFuel => instance != null && instance.infiniteFuel;
    public static bool BaseInvincible => instance != null && instance.baseInvincible;
    public static bool AntsIgnoreBase => instance != null && instance.antsIgnoreBase;
    public static bool RevealMap => instance != null && instance.revealMap;
    public static bool ShowIntents => instance != null && instance.showIntents;

    // ---------- automated-test switches (Claude's CLI tests turn both on: AGENTS.md "Testing") ----------

    static bool muted, mouseBlocked;
    static float volumeBeforeMute = 1f;

    // All game audio off (AudioListener volume 0; the previous volume comes back when switched off).
    public static bool MuteAll
    {
        get => muted;
        set
        {
            if (value == muted) return;
            muted = value;
            if (value) { volumeBeforeMute = AudioListener.volume; AudioListener.volume = 0f; }
            else AudioListener.volume = volumeBeforeMute > 0f ? volumeBeforeMute : 1f;
        }
    }

    // The game ignores the real mouse (Input System mouse device disabled), so the person's mouse cannot steer the camera,
    // aim or click while a test runs. Turned back on when this component goes away (play mode exit).
    public static bool BlockMouse
    {
        get => mouseBlocked;
        set
        {
            if (value == mouseBlocked) return;
            mouseBlocked = value;
            var m = UnityEngine.InputSystem.Mouse.current;
            if (m == null) return;
            if (value) UnityEngine.InputSystem.InputSystem.DisableDevice(m);
            else UnityEngine.InputSystem.InputSystem.EnableDevice(m);
        }
    }

    // One call for CLI tests: DebugOptions.TestMode(true) at the start, TestMode(false) at the end.
    public static void TestMode(bool on) { MuteAll = on; BlockMouse = on; SessionLog.MarkTest(on); }

    void OnDestroy()
    {
        if (instance != this) return;
        TestMode(false);
    }

    void Awake()
    {
        instance = this;
        // Release build without -dev: a cheat flag accidentally saved on in the scene must not ship.
        if (!DevMode.Enabled)
        {
            noLevelUps = antsIgnorePlayer = turretIgnoresAnts = freezeTruck = invulnerable = false;
            showWeaponDebug = showEvolution = antsAsCubes = towersHoldFire = showIntents = false;
            infiniteFuel = infiniteAmmo = baseInvincible = antsIgnoreBase = revealMap = false;
            autopilot = manualOverride = manualBrake = false;
        }
        // Player-build visual checks: "-quickstart -dev -tp <x> <z>" starts a game and drops the truck at x,z.
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i + 2 < args.Length; i++)
            if (args[i] == "-tp" && DevMode.Enabled
                && float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float tx)
                && float.TryParse(args[i + 2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float tz))
                StartCoroutine(TeleportWhenStarted(new Vector3(tx, 0f, tz)));
    }

    System.Collections.IEnumerator TeleportWhenStarted(Vector3 p)
    {
        while (GameManager.Instance == null || !GameManager.Instance.IsStarted || truckBody == null) yield return null;
        yield return new WaitForSecondsRealtime(2f);
        TeleportTruck(p);
        // Player visual checks: a screenshot once the truck has settled (persistentDataPath/tp_shot.png).
        yield return new WaitForSecondsRealtime(6f);
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.persistentDataPath, "tp_shot.png"));
        var t = Terrain.activeTerrain;
        if (t != null && truckBody != null)
        {
            var d = t.terrainData; var pos = truckBody.position - t.transform.position;
            int ax = Mathf.Clamp((int)(pos.x / d.size.x * d.alphamapWidth), 0, d.alphamapWidth - 1);
            int az = Mathf.Clamp((int)(pos.z / d.size.z * d.alphamapHeight), 0, d.alphamapHeight - 1);
            var a = d.GetAlphamaps(ax, az, 1, 1);
            var sb = new System.Text.StringBuilder("[DebugOptions] tp at " + truckBody.position + " splat:");
            for (int i = 0; i < d.alphamapLayers; i++) sb.Append(' ').Append(a[0, 0, i].ToString("0.00"));
            Debug.Log(sb.ToString());
        }
    }

    void Update()
    {
        // Apply only on toggle changes: the game itself also makes the truck kinematic (death).
        if (truckBody != null && appliedFreeze != freezeTruck)
        {
            appliedFreeze = freezeTruck;
            if (!game.IsTruckDead) truckBody.isKinematic = freezeTruck;
        }
    }

    public static bool TryGetManual(out TruckCommands commands)
    {
        commands = default;
        if (instance == null || !instance.manualOverride) return false;
        commands.throttle = instance.manualThrottle;
        commands.steer = instance.manualSteer;
        commands.brake = instance.manualBrake;
        return true;
    }

    public void DriveTo(Vector3 target)
    {
        autopilotTarget = target;
        autopilot = true;
    }

    // Throttle/steering for CarController while the autopilot is on.
    public static bool TryGetAutopilot(Transform truck, out float vertical, out float horizontal)
    {
        vertical = horizontal = 0f;
        if (instance == null || !instance.autopilot) return false;
        Vector3 local = truck.InverseTransformPoint(instance.autopilotTarget);
        local.y = 0f;
        float dist = local.magnitude;
        if (dist < instance.autopilotStopDistance)
        {
            instance.autopilot = false;
            return false;
        }
        float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
        bool reverse = Mathf.Abs(angle) > 120f && dist < 15f;
        horizontal = Mathf.Clamp(angle / 30f, -1f, 1f) * (reverse ? -1f : 1f);
        vertical = reverse ? -0.6f : dist > 15f ? 1f : 0.45f;
        return true;
    }

    // ---------- Bosses (BOSSES.md) ----------
    public static BossActor SpawnBoss(int index, float distance = 120f) => BossSystem.Instance != null ? BossSystem.Instance.DebugSpawn(index, distance) : null;
    public static void KillBoss() { var b = BossSystem.Instance != null ? BossSystem.Instance.Active : null; if (b != null) b.DebugKill(); }
    public static void ClearBosses() { if (BossSystem.Instance != null) BossSystem.Instance.DebugClear(); }
    public static void SetBossHp(float fraction) { var b = BossSystem.Instance != null ? BossSystem.Instance.Active : null; if (b != null && b.puppet != null) b.puppet.health = b.puppet.maxHealth * Mathf.Clamp01(fraction); }

    public void TeleportTruck(Vector3 position, bool exactHeight = false)
    {
        if (truckBody == null) return;
        var ants = AntManager.Instance;
        if (exactHeight) position.y += 1.5f;
        else if (ants != null) position.y = ants.GroundHeight(position) + 1f;
        truckBody.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, truckBody.transform.eulerAngles.y, 0f));
        truckBody.position = truckBody.transform.position;
        truckBody.rotation = truckBody.transform.rotation;
        if (!truckBody.isKinematic)
        {
            truckBody.linearVelocity = Vector3.zero;
            truckBody.angularVelocity = Vector3.zero;
        }
    }

    // Puts the truck ~35 m from the nearest anthill (outside its guard ring, inside aggro range).
    public void TeleportToNearestAnthill()
    {
        var anthills = AnthillSystem.Instance;
        if (anthills == null || !anthills.Active || truckBody == null) return;
        Vector3 from = truckBody.position;
        Anthill nearest = null;
        float best = float.MaxValue;
        foreach (var h in anthills.Anthills)
        {
            float d = Vector3.Distance(from, h.position);
            if (d < best)
            {
                best = d;
                nearest = h;
            }
        }
        if (nearest == null) return;
        Vector3 dir = from - nearest.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
        TeleportTruck(nearest.position + dir.normalized * (nearest.radius + 30f));
    }

    List<HiddenTruckSite> HiddenSorted()
    {
        var system = game != null ? game.hiddenTrucks : null;
        var list = new List<HiddenTruckSite>();
        if (system != null) list.AddRange(system.Sites);
        list.Sort((a, b) => a.transform.position.magnitude.CompareTo(b.transform.position.magnitude));
        return list;
    }

    // Overlay label for hidden truck 'index' (by distance from the base): model, spot, phase.
    public string HiddenTruckLabel(int index)
    {
        var list = HiddenSorted();
        if (index < 0 || index >= list.Count) return "Скрытый грузовик: —";
        var s = list[index];
        var p = s.transform.position;
        return $"Скрытый {index + 1}: {s.truckId} ({p.x:0}, {p.z:0}) {p.magnitude:0} м, {s.PhaseNow}";
    }

    // Writes every hidden truck's spot and why it was chosen to the console.
    public void LogHiddenTrucks()
    {
        var list = HiddenSorted();
        for (int i = 0; i < list.Count; i++)
        {
            var s = list[i];
            var p = s.transform.position;
            Debug.Log($"Hidden truck {i + 1}: {s.truckId} at ({p.x:0.0}, {p.y:0.0}, {p.z:0.0}), {p.magnitude:0} m from base, yaw {s.Yaw:0}, cover {s.coverName}, {s.PhaseNow} [{s.PlacementNote}]");
        }
    }

    // Puts the truck in front of hidden truck 'index' (0 = nearest to the base), facing the same way,
    // with the rear hitch about 'gap' metres from the truck's front eyes.
    public void TeleportToHiddenTruck(int index, float gap = 6f)
    {
        var system = game != null ? game.hiddenTrucks : null;
        if (system == null || truckBody == null || index < 0 || index >= system.Sites.Length) return;
        var sorted = new System.Collections.Generic.List<HiddenTruckSite>(system.Sites);
        sorted.Sort((a, b) => a.transform.position.magnitude.CompareTo(b.transform.position.magnitude));
        var site = sorted[index];
        var spec = site.Spec;
        var tower = TruckSpecs.Get(game.LocalTruck.State.modelId);
        Vector3 yawFwd = Quaternion.Euler(0f, site.transform.eulerAngles.y, 0f) * Vector3.forward;
        Vector3 eye = site.truck.TransformPoint(spec.eyeMid);
        TeleportTruck(eye + yawFwd * (gap - tower.pintle.z));
        truckBody.transform.rotation = Quaternion.LookRotation(yawFwd);
        truckBody.rotation = truckBody.transform.rotation;
    }

    // Debug: every truck model counts as delivered.
    public void UnlockAllTrucks()
    {
        if (game == null) return;
        foreach (var spec in TruckSpecs.All) game.baseController.UnlockTruck(spec.id);
        if (game.hiddenTrucks != null) game.hiddenTrucks.Refresh();
    }

    // Debug: puts the truck on a chassis right away (no garage visit needed).
    public void SetChassis(string id)
    {
        if (game != null && game.LocalTruck.Chassis != null) game.LocalTruck.Chassis.Select(id);
    }

    // Debug: on the hangar turntable (the spawn point), facing the door.
    public void TeleportToBase()
    {
        if (game == null) return;
        TeleportTruck(game.baseController.SpawnPosition);
        truckBody.transform.rotation = game.baseController.SpawnRotation;
        truckBody.rotation = game.baseController.SpawnRotation;
    }

    // Debug: tank to a fraction of its capacity.
    public void SetFuel(float fraction)
    {
        var fuel = Truck != null ? Truck.Fuel : null;
        if (fuel != null) Truck.State.fuel = fuel.Capacity * Mathf.Clamp01(fraction);
    }

    // Debug: every truck skill bought (free) with the cooldowns reset.
    public void GiveSkills()
    {
        var skills = Truck != null ? Truck.Skills : null;
        if (skills == null) return;
        for (int i = 0; i < SkillInfo.Count; i++) skills.Grant((SkillType)i);
        skills.ResetCooldowns();
    }

    public void UseSkill(SkillType t)
    {
        var skills = Truck != null ? Truck.Skills : null;
        if (skills == null) return;
        if (!skills.Owns(t)) skills.Grant(t);
        skills.SetCooldown(t, 0f);
        skills.Activate(t);
    }

    // Debug: every special kind the weapons accept is bought (free) and the belts are filled with them.
    public void GiveAmmoBelts()
    {
        var ammo = Truck != null ? Truck.Ammo : null;
        if (ammo != null) ammo.DebugGiveAll();
    }

    // Debug: fires 'shots' belt slots of a mount and returns the kinds, e.g. "Fire,Frozen,Standard,Standard,..." (does not shoot).
    public string DebugBeltShots(int mount, int shots)
    {
        var ammo = Truck != null ? Truck.Ammo : null;
        if (ammo == null) return "";
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < shots; i++) sb.Append(i > 0 ? "," : "").Append(ammo.Resolve(mount));
        return sb.ToString();
    }

    // Debug: teleports into the hangar and opens the garage view.
    public void OpenGarage()
    {
        if (game == null) return;
        TeleportToBase();
        StartCoroutine(OpenGarageNextFrame());
    }

    System.Collections.IEnumerator OpenGarageNextFrame()
    {
        yield return new WaitForFixedUpdate();
        yield return null;
        if (game.LocalTruck.InGarage) game.garage.Open();
    }

    public void DamageWalls()
    {
        if (BaseDefense.Instance != null) BaseDefense.Instance.DebugDamageWalls(0.4f);
    }

    public void TowersLevelUp()
    {
        var t = BaseDefense.Instance != null ? BaseDefense.Instance.Towers : null;
        if (t == null) return;
        var guns = t.Weapons();
        if (guns.Count == 0) return;
        int next = (guns.FindIndex(g => g.id == t.Towers[0].WeaponId) + 1) % guns.Count;
        foreach (var tw in t.Towers) t.SetGun(tw, guns[next]);       // all towers to the next gun
    }

    public void WallsTierUp()
    {
        var d = BaseDefense.Instance;
        if (d != null) d.SetWallTier(d.WallTier >= d.MaxWallTier ? 1 : d.WallTier + 1);
    }

    public void RepairBase()
    {
        if (BaseDefense.Instance != null) BaseDefense.Instance.DebugRepairAll();
    }

    // Ring of full level-3 anthills around the truck — for stress testing materialization.
    public void SpawnAnthillsAroundTruck(int count = 6, float distance = 60f)
    {
        var anthills = AnthillSystem.Instance;
        if (anthills == null || !anthills.Active || truckBody == null) return;
        for (int i = 0; i < count; i++)
        {
            float a = i * Mathf.PI * 2f / count;
            Vector3 pos = truckBody.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * distance;
            anthills.DebugSpawnAnthill(pos, anthills.settings.MaxLevel, true);
        }
    }

    // ---------- Economy / truck ----------

    public void AddStorage(int amount)
    {
        var game = GameManager.Instance;
        if (game != null) game.baseController.Storage = Mathf.Max(0, game.baseController.Storage + amount);
    }

    public void AddCargo(int amount)
    {
        if (Truck == null) return;
        if (amount > 0) Truck.Cargo.Add(amount);
        else Truck.Cargo.Set(Truck.Cargo.Amount + amount);
    }

    // Second truck without a player or input (weapons off), 'distance' m to the right of the
    // local truck — to check that ants pick the nearest of several trucks. Dies like any truck.
    public TruckEntity SpawnDummyTruck(float distance = 12f)
    {
        var source = Truck;
        if (source == null) return null;
        Vector3 pos = source.transform.position + source.transform.right * distance + Vector3.up * 0.5f;
        var ants = AntManager.Instance;
        if (ants != null) pos.y = ants.GroundHeight(pos) + 0.5f;
        var rot = Quaternion.Euler(0f, source.transform.eulerAngles.y, 0f);

        var clone = Instantiate(source.gameObject, pos, rot);
        clone.name = "DummyTruck";
        // The copied weapon models are driven by the source's slots: drop them, a fresh default
        // weapon is built by the clone's own loadout (and stays silent).
        foreach (var mount in clone.GetComponent<TruckWeapons>().mounts)
            for (int i = mount.childCount - 1; i >= 0; i--) DestroyImmediate(mount.GetChild(i).gameObject);

        var dummy = clone.GetComponent<TruckEntity>();
        dummy.PlayerId = 0;
        dummy.SetState(new TruckState());
        dummy.Weapons.SetFiring(false);
        dummy.Health.Revive();
        dummy.Body.isKinematic = false;
        dummy.Car.inputEnabled = true;
        foreach (var r in clone.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
        if (game != null) game.Watch(dummy);
        return dummy;
    }

    // Debris / ruins tests (DEBRIS_AND_RUINS.md): throws a kind's debris 14 m ahead of the truck, with a ruin for houses and sheds.
    public static readonly string[] DebrisKinds = { "Забор", "Дерево", "Бочка", "Ящик", "Камень", "Столб", "Стог", "Дом", "Сарай", "Машина", "Куст", "Ворота", "Хлам", "Предмет", "Бетонный забор", "Земляной холм" };

    public void SpawnDebrisAhead(int kind)
    {
        if (truckBody == null) return;
        Vector3 fwd = truckBody.transform.forward; fwd.y = 0f; fwd.Normalize();
        Vector3 pos = truckBody.position + fwd * 14f;
        if (Physics.Raycast(pos + Vector3.up * 50f, Vector3.down, out var hit, 200f)) pos = hit.point;
        MapDestructibles.DebugBurst((DestructKind)kind, pos, fwd, MapDestructibles.AnyMaterial());
    }

    // Breaks the closest real prop (of a kind, -1 = any) within 40 m of the truck, as if rammed from behind.
    public bool BreakNearestProp(int kind)
    {
        if (truckBody == null) return false;
        Vector3 fwd = truckBody.transform.forward; fwd.y = 0f;
        return MapDestructibles.DebugBreakNearest(truckBody.position + fwd.normalized * 14f, 40f, kind, fwd.normalized);
    }

    // Truck wreck tests (TRUCK_WRECKS.md): a burning copy of the current truck 14 m ahead.
    public void SpawnWreckAhead()
    {
        if (truckBody == null) return;
        Vector3 fwd = truckBody.transform.forward; fwd.y = 0f; fwd.Normalize();
        Vector3 pos = truckBody.position + fwd * 14f;
        if (Physics.Raycast(pos + Vector3.up * 50f, Vector3.down, out var hit, 200f, ~(1 << MapLayers.Scenery))) pos = hit.point + Vector3.up * 0.3f;
        TruckWreck.SpawnCopy(Truck, pos, Quaternion.LookRotation(Quaternion.Euler(0f, 70f, 0f) * fwd));
    }

    public void RemoveAllWrecks() => TruckWreck.ResetWorld(null, null);

    // Brings every destroyed prop back and removes ruins / debris (cleanup after tests).
    public void RestoreAllProps() => MapDestructibles.ResetWorld(null);

    // ---- POIs (MAP_POI.md) ----

    public string PoiLabel(int i)
    {
        var s = PoiSystem.Sites;
        if (s.Length == 0) return "POI: нет (пересобрать сцену)";
        i = Mathf.Clamp(i, 0, s.Length - 1);
        return $"POI {i + 1}/{s.Length}: {s[i].name}";
    }

    // Truck to the main entrance side of a POI, facing its centre.
    public void TeleportToPoi(int i)
    {
        var s = PoiSystem.Sites;
        if (s.Length == 0 || truckBody == null) return;
        var site = s[Mathf.Clamp(i, 0, s.Length - 1)];
        Vector2 d = site.dir.sqrMagnitude > 1e-4f ? site.dir.normalized : Vector2.up;
        Vector2 p = site.center + d * (site.radius + 25f);
        TeleportTruck(new Vector3(p.x, 0f, p.y));
        truckBody.transform.rotation = Quaternion.LookRotation(new Vector3(-d.x, 0f, -d.y));
        truckBody.rotation = truckBody.transform.rotation;
    }

    // Knocks a quarter of max HP off the nearest standing POI building (walks it through the damage stages).
    public void DamageNearestPoi()
    {
        if (truckBody == null) return;
        var b = PoiSystem.Nearest(truckBody.position);
        if (b == null) return;
        Vector3 dir = b.transform.position - truckBody.position; dir.y = 0f;
        b.Hurt(b.MaxHp * 0.25f + 0.01f, b.transform.position + Vector3.up * 3f, dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.forward);
    }

    public void RestorePois() => PoiSystem.ResetWorld(null);

    // ---- secret sites (SECRET_SITES.md) ----

    public string SecretLabel(int i)
    {
        var all = SecretSites.All;
        if (all.Count == 0) return "Секретные объекты: нет";
        var s = all[Mathf.Clamp(i, 0, all.Count - 1)];
        return $"{s.name}: яйца {s.total - s.popped}/{s.total}{(s.open ? ", открыт" : "")}";
    }

    public void TeleportToSecret(int i)
    {
        var all = SecretSites.All;
        if (all.Count == 0 || truckBody == null) return;
        var s = all[Mathf.Clamp(i, 0, all.Count - 1)];
        Vector2 d = s.dir.sqrMagnitude > 1e-4f ? s.dir.normalized : Vector2.up;
        Vector3 p = s.center + new Vector3(d.x, 0f, d.y) * (s.radius + 60f);
        TeleportTruck(new Vector3(p.x, 0f, p.z));
        truckBody.transform.rotation = Quaternion.LookRotation(new Vector3(-d.x, 0f, -d.y));
        truckBody.rotation = truckBody.transform.rotation;
    }

    // Pops the eggs one by one (all = whole site, else one) so the brood and the "half popped" rule can be tested.
    public void PopSecretEggs(int i, bool all)
    {
        var list = SecretSites.All;
        if (list.Count == 0) return;
        var s = list[Mathf.Clamp(i, 0, list.Count - 1)];
        foreach (var e in s.eggs.ToArray())
        {
            if (e == null || e.Popped) continue;
            e.Pop();
            if (!all) break;
        }
    }

    public void RestoreSecretSites() => SecretSites.ResetWorld(null);

    // Climbs into a secret vehicle right where the truck stands (no trip to the site): unlocks it, switches, full tank.
    public void BoardSecret(string id)
    {
        if (game == null || game.LocalTruck == null || game.LocalTruck.Chassis == null) return;
        game.baseController.UnlockTruck(id);
        game.LocalTruck.Chassis.Select(id);
        if (game.LocalTruck.Fuel != null) game.LocalTruck.Fuel.Fill();
    }

    public void RemoveDummyTrucks()
    {
        if (AntManager.Instance != null) AntManager.Instance.RemoveDummyAnts();
        for (int i = TruckEntity.All.Count - 1; i >= 0; i--)
            if (TruckEntity.All[i].PlayerId == 0) Destroy(TruckEntity.All[i].gameObject);
    }

    // Puts any weapon on the local truck's first mount, free of charge.
    // Weapon parts of the catalog by index (debug overlay stepper); ignores the chassis weight rule.
    public string WeaponName(int index)
    {
        var list = Truck != null ? Truck.Loadout.catalog.ForSlot(PartSlot.Weapon) : null;
        return list != null && list.Count > 0 ? list[Mathf.Clamp(index, 0, list.Count - 1)].displayName : "-";
    }

    public int StepWeapon(int index, int dir)
    {
        var list = Truck != null ? Truck.Loadout.catalog.ForSlot(PartSlot.Weapon) : null;
        return list == null || list.Count == 0 ? 0 : ((index + dir) % list.Count + list.Count) % list.Count;
    }

    public void GiveWeaponIndex(int index)
    {
        var list = Truck != null ? Truck.Loadout.catalog.ForSlot(PartSlot.Weapon) : null;
        if (list != null && list.Count > 0) Truck.Loadout.InstallWeapon(0, list[Mathf.Clamp(index, 0, list.Count - 1)]);
    }

    public void GiveWeapon(string partId)
    {
        if (Truck == null) return;
        var part = Truck.Loadout.catalog.Find(partId);
        if (part != null && part.slot == PartSlot.Weapon) Truck.Loadout.InstallWeapon(0, part);
    }

    // Wheels slot part by id (e.g. "wheels_chains", "wheels_tracks"); installs it without paying. Tracks: TRACKED_WHEELS.md.
    public void GiveWheels(string partId)
    {
        if (Truck == null) return;
        var part = Truck.Loadout.catalog.Find(partId);
        if (part != null && part.slot == PartSlot.Wheels) Truck.Loadout.Install(part);
    }

    // Upgrade cards without the level-up panel (null = every card).
    // 'tier' fixes the rolled tier (null = the normal odds).
    public void AddCards(UpgradeType? type, int count = 1, CardTier? tier = null)
    {
        if (Truck == null) return;
        for (int n = 0; n < count; n++)
            foreach (UpgradeType t in System.Enum.GetValues(typeof(UpgradeType)))
                if (type == null || type == t) Truck.Stats.ApplyPick(Cards.Roll(debugRng, t, tier));
    }

    readonly System.Random debugRng = new System.Random();

    // Gives exactly the XP the next level needs: the real level-up card choice opens (levels = 1 or more).
    public void AddLevels(int levels = 1)
    {
        if (Truck == null || Truck.Experience == null) return;
        for (int i = 0; i < levels; i++) Truck.Experience.Add(Truck.Experience.XpToNext - Truck.Experience.Xp);
    }

    public void ResetCards()
    {
        if (Truck != null) Truck.Stats.SetCardLevels(null);
    }

    public void KillTruck()
    {
        if (Truck != null) WorldActions.Kill(Truck.Id, 0);
    }

    public void SaveNow()
    {
        var game = GameManager.Instance;
        if (game == null) return;
        game.Save(true);
        game.ui.ShowToast($"Сохранено (слот {SaveSystem.CurrentSlot}): " + SaveSystem.FilePath);
    }

    public void LoadNow()
    {
        var game = GameManager.Instance;
        if (game != null && SaveSystem.Exists) game.ReloadFromSave();
    }

    // Loose ants (no group) around the truck: they wander slowly, for looking at animation.
    public void SpawnLooseAnts(AntRoleType role, int count, float distance = 25f)
    {
        var ants = AntManager.Instance;
        if (ants == null || truckBody == null) return;
        for (int i = 0; i < count; i++)
        {
            float a = i * Mathf.PI * 2f / Mathf.Max(1, count);
            ants.DebugSpawn(role, truckBody.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * distance);
        }
    }

    // Test dummy: a soldier that stands still ahead of the truck and never dies (burn / poison / damage-number tests).
    public AntManager.Ant SpawnDummyAnt(float distance = 15f)
    {
        var ants = AntManager.Instance;
        if (ants == null || truckBody == null) return null;
        var fwd = Vector3.ProjectOnPlane(truckBody.transform.forward, Vector3.up).normalized;
        var ant = ants.DebugSpawn(AntRoleType.Soldier, truckBody.position + fwd * distance);
        if (ant != null) { ant.dummy = true; ant.health = ant.maxHealth = 1e9f; }
        return ant;
    }

    // Loose ants that attack trucks on sight (feral): for looking at fighting, limbs, leaps.
    public void SpawnFeralAnts(AntRoleType role, int count, float distance = 30f)
    {
        var ants = AntManager.Instance;
        if (ants == null || truckBody == null) return;
        for (int i = 0; i < count; i++)
        {
            float a = i * Mathf.PI * 2f / Mathf.Max(1, count);
            var ant = ants.DebugSpawn(role, truckBody.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * distance);
            ants.MakeFeral(ant);
        }
    }

    // Cuts 'legs' legs off every ant within 'radius' of the truck (hurt / dying animation sets).
    public void MaimNearbyAnts(int legs, float radius = 60f)
    {
        var ants = AntManager.Instance;
        if (ants == null || truckBody == null) return;
        foreach (var a in new List<AntManager.Ant>(ants.Alive))
            if (Vector3.Distance(a.position, truckBody.position) < radius) ants.MaimLegs(a, legs);
    }

    // Cuts these legs (Leg_L1..R3) off every ant within 120 m (cripple walks; giants are big).
    public void MaimNearbyAnts(params string[] legs)
    {
        var ants = AntManager.Instance;
        if (ants == null || truckBody == null) return;
        foreach (var a in new List<AntManager.Ant>(ants.Alive))
            if (Vector3.Distance(a.position, truckBody.position) < 120f) ants.MaimLegs(a, legs);
    }

    // Every anthill sends a forager column now (to see loot being carried).
    public void ForceForagers()
    {
        var anthills = AnthillSystem.Instance;
        if (anthills == null) return;
        foreach (var h in anthills.Anthills) h.forageTimer = 0f;
    }

    // Raid of 'soldiers' + 'workers' 'distance' m in front of the truck.
    public void SpawnRaidAhead(int soldiers = 10, int workers = 4, float distance = 70f)
    {
        var anthills = AnthillSystem.Instance;
        if (anthills == null || truckBody == null) return;
        Vector3 fwd = Vector3.ProjectOnPlane(truckBody.transform.forward, Vector3.up).normalized;
        anthills.DebugSpawnRaid(truckBody.position + fwd * distance, soldiers, workers);
    }

    // Loose elites around the truck (they attack on sight); affixes None = random ones.
    public void SpawnElite(int count = 1, EliteAffix affixes = EliteAffix.None, AntRoleType role = AntRoleType.Soldier, float distance = 40f)
    {
        var ants = AntManager.Instance;
        if (ants == null || truckBody == null) return;
        var rng = new System.Random();
        for (int i = 0; i < count; i++)
        {
            float a = i * Mathf.PI * 2f / Mathf.Max(1, count);
            var af = affixes != EliteAffix.None ? affixes : Elites.Roll(rng.Next(1, 4), rng);
            ants.DebugSpawnElite(role, truckBody.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * distance, af, Elites.MakeName(rng));
        }
    }

    // One elite with every affix at once.
    public void SpawnMaxElite()
    {
        // Every affix except the ones that exclude each other (Commander runs away, Exploder bursts).
        EliteAffix all = EliteAffix.None;
        foreach (var f in Elites.All) if (f != EliteAffix.Commander && f != EliteAffix.Exploder && f != EliteAffix.Thief) all |= f;
        SpawnElite(1, all);
    }

    // A hunter (lone roaming elite) in front of the truck.
    public void SpawnHunterAhead(float distance = 120f)
    {
        var anthills = AnthillSystem.Instance;
        if (anthills == null || truckBody == null) return;
        Vector3 fwd = Vector3.ProjectOnPlane(truckBody.transform.forward, Vector3.up).normalized;
        anthills.DebugSpawnHunter(truckBody.position + fwd * distance);
    }

    // Elites on the map and hunters (CLI eval).
    public static string EliteReport(float radius = 400f)
    {
        var ants = AntManager.Instance;
        var anthills = AnthillSystem.Instance;
        var game = GameManager.Instance;
        if (ants == null) return "no ants";
        Vector3 p = game != null && game.LocalTruck != null ? game.LocalTruck.transform.position : Vector3.zero;
        var sb = new System.Text.StringBuilder();
        sb.Append($"elites alive={ants.EliteCount} hunters={(anthills != null ? anthills.HunterCount : 0)} acidPools={AcidPools.Active}");
        foreach (var a in ants.Alive)
        {
            if (a.affixes == EliteAffix.None) continue;
            float d = Vector3.Distance(a.position, p);
            if (d > radius) continue;
            sb.Append($"\n  {a.eliteName} [{a.role.type}] {Elites.Describe(a.affixes)} hp {a.health:0}/{a.maxHealth:0} {d:0} m group={(a.group != null ? a.group.Kind.ToString() : "feral")}");
        }
        return sb.ToString();
    }

    // Young queen with escort 'distance' m in front of the truck, heading for the base.
    public void SpawnExpeditionAhead(float distance = 60f)
    {
        var anthills = AnthillSystem.Instance;
        if (anthills == null || truckBody == null) return;
        Vector3 fwd = Vector3.ProjectOnPlane(truckBody.transform.forward, Vector3.up).normalized;
        anthills.DebugSpawnExpedition(truckBody.position + fwd * distance);
    }

    public void SiegeNow()
    {
        if (AnthillSystem.Instance != null) AnthillSystem.Instance.DebugSiegeNow(14, 6);
    }

    // The town nearest to the truck gets its abomination hive right away.
    public void BuildHiveNearest()
    {
        if (AnthillSystem.Instance != null && truckBody != null) AnthillSystem.Instance.DebugBuildHive(truckBody.position);
    }

    // The hill nearest to the truck turns into the next mega-hive tier (no conditions).
    public void EvolveHillNearest()
    {
        if (AnthillSystem.Instance != null && truckBody != null) AnthillSystem.Instance.DebugEvolveNearest(truckBody.position);
    }

    // Next to the nearest living hive (or nowhere).
    public void TeleportToHive()
    {
        var anthills = AnthillSystem.Instance;
        if (anthills == null || truckBody == null) return;
        Anthill best = null;
        float bestDist = float.MaxValue;
        foreach (var h in anthills.Anthills)
        {
            if (!h.abomination || h.IsRuins) continue;
            float d = (h.position - truckBody.position).sqrMagnitude;
            if (d < bestDist)
            {
                bestDist = d;
                best = h;
            }
        }
        if (best == null) return;
        // From the side (behind it is often the map edge, in front the town), facing the hive.
        Vector3 back = best.position - anthills.BaseCenter;
        back.y = 0f;
        Vector3 side = Vector3.Cross(Vector3.up, back.normalized);
        TeleportTruck(best.position + side * (best.radius + 60f));
        truckBody.transform.rotation = truckBody.rotation = Quaternion.LookRotation(-side);
    }

    // Finishes the dirt heaps around the nearest hill (or all hills).
    public void BuildMounds(bool all)
    {
        var a = AnthillSystem.Instance;
        if (a != null) a.DebugBuildMounds(all ? null : NearestAnthill());
    }

    // Next to the nearest village (the closest one that is a town, if any).
    public void TeleportToVillage()
    {
        var a = AnthillSystem.Instance;
        if (a == null || truckBody == null) return;
        if (a.NearestVillage(truckBody.position, out Vector3 spot)) TeleportTruck(spot);
    }

    // The nearest hill gets shield ants (pyramid of 'count') and is "shot" from the truck's side.
    public void ShieldWallNearest(int count)
    {
        var a = AnthillSystem.Instance;
        if (a == null || truckBody == null) return;
        var truck = TruckEntity.Nearest(truckBody.position, t => !t.IgnoredByAnts, out float _);
        a.DebugShieldWall(truckBody.position, count, truck);
    }

    public static string ShieldReport() => AnthillSystem.Instance != null ? AnthillSystem.Instance.ShieldReport() : "no anthills";

    public static string EncircleReport() => AnthillSystem.Instance != null ? AnthillSystem.Instance.EncircleReport() : "no anthills";
    public void TightenRing() { if (AnthillSystem.Instance != null) AnthillSystem.Instance.DebugTightenRing(); }
    public static string BandReport() => AnthillSystem.Instance != null ? AnthillSystem.Instance.BandReport() : "no anthills";
    public void AddAnger(float amount) { if (AnthillSystem.Instance != null) AnthillSystem.Instance.DebugAddAnger(amount); }
    public static string MoundReport() => AnthillSystem.Instance != null ? AnthillSystem.Instance.MoundReport() : "no anthills";
    public static string VillageReport() => AnthillSystem.Instance != null ? AnthillSystem.Instance.VillageReport() : "no anthills";

    public static string ColonyReport() => AnthillSystem.Instance != null ? AnthillSystem.Instance.ColonyReport() : "no anthills";

    // Nearest living anthill to the local truck.
    Anthill NearestAnthill()
    {
        var anthills = AnthillSystem.Instance;
        if (anthills == null || truckBody == null) return null;
        Anthill best = null;
        float bestDist = float.MaxValue;
        foreach (var h in anthills.Anthills)
        {
            if (h.IsRuins) continue;
            float d = (h.position - truckBody.position).sqrMagnitude;
            if (d < bestDist)
            {
                bestDist = d;
                best = h;
            }
        }
        return best;
    }

    // Supplies delivered to every anthill right now (fills the level and young-queen bars).
    public void AddSupplies(float amount)
    {
        if (AnthillSystem.Instance != null) AnthillSystem.Instance.DebugAddSupplies(amount);
    }

    // The nearest anthill's young-queen bar is full (she leaves as soon as the escort is ready).
    public void ForceQueenBirth()
    {
        if (AnthillSystem.Instance != null) AnthillSystem.Instance.DebugForceQueenBirth(NearestAnthill());
    }

    // The nearest anthill drops to 20% of its health (the truck is the attacker): the queen comes out.
    public void HurtNearestAnthill()
    {
        var h = NearestAnthill();
        if (h == null || AnthillSystem.Instance == null) return;
        var truck = TruckEntity.Nearest(h.position, t => !t.IgnoredByAnts, out _);
        AnthillSystem.Instance.DamageAnthill(h, Mathf.Max(0f, h.health - h.maxHealth * 0.2f), truck != null ? truck.Id : 0);
    }

    public void LevelUpNearestAnthill()
    {
        if (AnthillSystem.Instance != null) AnthillSystem.Instance.DebugLevelUp(NearestAnthill());
    }

    public void SkipGrace()
    {
        if (AnthillSystem.Instance != null) AnthillSystem.Instance.GraceSkipped = true;
    }

    // Day-night / weather testing: DebugOptions.SetHour(22), SetWeather("Storm"), SetWeather("") to release.
    public void SetHour(float hour)
    {
        if (DayNightCycle.Instance != null) DayNightCycle.Instance.SetHour(hour);
    }

    public void SetWeather(string type)
    {
        if (WeatherSystem.Instance == null) return;
        if (System.Enum.TryParse(type, true, out WeatherType t)) WeatherSystem.Instance.forced = t;
        else WeatherSystem.Instance.forced = null;
        WeatherSystem.Instance.Snap();
    }

    // What night currently does to the ants (CLI eval: DebugOptions.NightReport()).
    public static string NightReport() => NightMods.Report(AnthillSystem.Instance != null ? AnthillSystem.Instance.settings : null);

    public void FillAnthills()
    {
        if (AnthillSystem.Instance != null) AnthillSystem.Instance.DebugFillAnthills();
    }

    // One-line state dump, handy from the Editor console / CLI eval.
    public static string Report()
    {
        var ants = AntManager.Instance;
        var anthills = AnthillSystem.Instance;
        var game = GameManager.Instance;
        string s = $"t={(game != null ? game.GameTime : 0f) / 60f:0.0}min x{Time.timeScale:0.##} fps={1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f):0}";
        if (game != null)
        {
            var t = game.LocalTruck;
            s += $" started={game.IsStarted} hp={t.Health.Current:0}/{t.Health.Max:0} dead={game.IsTruckDead} lvl={t.Experience.Level} kills={game.Kills} paused={game.IsPaused}"
               + $" cargo={t.Cargo.Amount}/{t.Cargo.Capacity} storage={game.baseController.Storage} inBase={t.AtBase} gate={game.baseController.GateOpen:0.00} trucks={TruckEntity.All.Count}";
        }
        if (DayNightCycle.Instance != null && WeatherSystem.Instance != null)
        {
            var w = WeatherSystem.Instance;
            s += $" clock={DayNightCycle.Clock(DayNightCycle.Instance.Hour)} night={DayNightCycle.Instance.Night:0.00} weather={w.Current} cloud={w.Cloud:0.00} rain={w.Rain:0.00} fog={w.Fog:0.00} grip={WeatherSystem.GripMultiplier:0.00}";
        }
        if (ants != null) s += $" onScene={ants.AliveCount} feral={ants.FeralCount}";
        if (anthills != null && anthills.Active)
        {
            int storming = 0;
            foreach (var r in anthills.Raids) if (r.Storming) storming++;
            s += $" raids={anthills.Raids.Count} storming={storming} grace={anthills.GraceLeft:0} expeditions={anthills.Expeditions.Count}";
            s += $" anthills={anthills.Anthills.Count} pop={anthills.TotalPopulation} foragers={anthills.Foragers.Count} supplies={anthills.SuppliesDelivered} built={anthills.AnthillsBuilt} destroyed={anthills.AnthillsDestroyed} cancelled={anthills.ExpansionsCancelled}";
        }
        return s;
    }

    static int InsideCount(AntGroup g)
    {
        int n = 0;
        for (int i = 0; i < g.ants.Count; i++) if (g.ants[i].inside) n++;
        return n;
    }

    // Groups within 'radius' of the local truck: kind, tactic, target, numbers (CLI eval).
    public static string TacticsReport(float radius = 300f)
    {
        var anthills = AnthillSystem.Instance;
        var game = GameManager.Instance;
        if (anthills == null || game == null || game.LocalTruck == null) return "no game";
        Vector3 p = game.LocalTruck.transform.position;
        var sb = new System.Text.StringBuilder();
        foreach (var g in anthills.Groups)
        {
            Vector3 d = g.position - p;
            d.y = 0f;
            if (d.magnitude > radius) continue;
            string extra = g is Raid r ? $" {r.state}{(r.destination != null ? " ->" + r.destination.Kind : "")}"
                : g is Forager f ? $" {f.state}" : g is Anthill h ? $" L{h.level} hp={h.health:0}/{h.maxHealth:0} lastStand={h.lastStand} inside={InsideCount(h)}" : "";
            sb.AppendLine($"{g.Kind}#{g.id}{extra} d={d.magnitude:0} tactic={g.tactic} aggro={g.aggro} S{g.Soldiers} W{g.Workers} mat={g.Materialized} engaged@{g.engageStrength}");
        }
        return sb.ToString();
    }
}
