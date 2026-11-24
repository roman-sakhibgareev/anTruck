using System;
using UnityEngine;

// Player base, shared by all players: biomass storage (BaseState), auto-unload and repair of
// every truck inside, the garage (Hangar: a truck inside it can open the upgrade view) and the gate. Walls, gate segments, towers and the garage (as target)
// (their health, breaches, what stops the ants) are BaseDefense. The gate sinks into the
// ground while any truck is near it and rises once the opening is clear. While ants are
// inside the walls trucks are not repaired (everything else keeps working).
public class BaseController : MonoBehaviour
{
    public EconomySettings economy;
    public BaseDefense defense;

    [Header("Layout (base-local, metres)")]
    [Tooltip("Half size of the area inside the walls: x across (short side, the gates), y along the 1:2 rectangle.")]
    public Vector2 innerHalfSize = new Vector2(64f, 64f);
    public Transform spawnPoint;
    [Tooltip("The garage. Trucks start (and respawn) on its turntable.")]
    public Hangar hangar;

    [Header("Gate")]
    public float gateTravelSpeed = 30f; // renamed from gateSpeed so the scene serialized 10 no longer overrides it
    // New field names on purpose: the scene serialized the old gateZone (8, 13) / gateLeadTime / gateInteractDepth, which would override the defaults.
    [Tooltip("Half width of the auto-open zone along the wall.")]
    public float gateHalfWidth = 9f;
    [Tooltip("A truck this close to a gate (metres from the wall, either side) opens it when no enemies are near.")]
    public float gateApproachDepth = 28f;
    [Tooltip("The depth grows by truck speed (m/s) x this many seconds.")]
    public float gateLeadSeconds = 1.5f;
    [Tooltip("A gate stays open this long after the last truck left its zone, so it never slams on the tail.")]
    public float gateCloseDelay = 2f;
    [Tooltip("E next to a locked gate keeps it open this long (seconds), enemies or not.")]
    public float gateManualSeconds = 8f;
    [Tooltip("Ants within this many metres of a gate (or inside the walls) lock it for a truck that is inside the base.")]
    public float gateEnemyRadius = 45f;
    const float EnemyLockHysteresis = 10f; // the lock releases only when ants are this much farther than gateEnemyRadius

    // The base has two gates (north and south end), each with its own state.
    class GateRun
    {
        public BaseDefense.GateUnit unit;
        public float open;                 // 0 closed .. 1 fully sunk
        public float hold, manual;
        public bool enemiesNear;
    }
    readonly System.Collections.Generic.List<GateRun> gates = new System.Collections.Generic.List<GateRun>();
    float gateHeight;
    float enemyCheckTimer;

    public BaseState State { get; private set; } = new BaseState();
    public int Storage
    {
        get => State.storage;
        set => State.storage = Mathf.Max(0, value);
    }
    // Most open gate / gate by index (BaseDefense: passable gate leaves let ants through).
    public float GateOpen { get { float m = 0f; foreach (var g in gates) m = Mathf.Max(m, g.open); return m; } }
    public float GateOpenAt(int i) => i >= 0 && i < gates.Count ? gates[i].open : 0f;
    public int GateCount => gates.Count;
    public bool EnemiesNearGate { get { foreach (var g in gates) if (g.unit.layer == 0 && g.enemiesNear) return true; return false; } }

    public enum GatePrompt { None, CanOpen }
    // The locked gate a truck inside the base is within reach of (null = none).
    GateRun LockedGateFor(TruckEntity truck)
    {
        if (truck == null || !truck.IsAlive || !IsInside(truck.transform.position)) return null;
        Vector3 local = transform.InverseTransformPoint(truck.transform.position);
        foreach (var g in gates)
            if (g.unit.layer == 0 && g.open <= 0.05f && g.enemiesNear && InsideGateReach(g, local)) return g;
        return null;
    }

    // What the HUD shows the local truck: "E - open" when a gate is locked by enemies and the truck inside is within reach.
    // Outside trucks are never locked out, so only a truck inside needs the key.
    public GatePrompt GatePromptFor(TruckEntity truck) => LockedGateFor(truck) != null ? GatePrompt.CanOpen : GatePrompt.None;

    // E pressed next to a locked gate: opens it for gateManualSeconds even with enemies near.
    public bool TryOpenGate(TruckEntity truck)
    {
        RefreshEnemiesNearGate();
        var g = LockedGateFor(truck);
        if (g == null) return false;
        g.manual = gateManualSeconds;
        foreach (var o in gates) if (o.unit.side == g.unit.side) o.manual = gateManualSeconds;   // ring gates on the same line too
        return true;
    }

    bool InsideGateReach(GateRun g, Vector3 local)
    {
        if (Mathf.Abs(local.x) >= innerHalfSize.x || Mathf.Abs(local.z) >= innerHalfSize.y || !WithinBaseHeight(local.y)) return false;
        float side = g.unit.wallLocalZ >= 0f ? 1f : -1f;
        return Mathf.Abs(local.x - g.unit.centerX) < gateHalfWidth && innerHalfSize.y - local.z * side < gateApproachDepth;
    }

    void RefreshEnemiesNearGate()
    {
        enemyCheckTimer = 0.2f;
        var ants = AntManager.Instance;
        foreach (var g in gates)
        {
            if (g.unit.layer > defense.WallLayers) continue;
            bool wasNear = g.enemiesNear;
            g.enemiesNear = Invaded;
            if (g.enemiesNear || ants == null || defense == null) continue;
            Vector3 c = g.unit.closedBounds.center;
            // Hysteresis: ants wandering on the edge of the radius must not flip the lock (and the HUD prompt) every check.
            float r = gateEnemyRadius + (wasNear ? EnemyLockHysteresis : 0f);
            float r2 = r * r;
            var list = ants.Alive;
            for (int i = 0; i < list.Count; i++)
            {
                Vector3 d = list[i].position - c;
                if (d.x * d.x + d.z * d.z < r2) { g.enemiesNear = true; break; }
            }
        }
    }
    // Ants inside the walls: the only thing blocked is healing the truck (see Docs/Design/BASE_SERVICES.md).
    public bool Invaded => defense != null && defense.Invaded;

    // (truck, biomass unloaded when it drove in)
    public event Action<TruckEntity, int> Unloaded;

    void Start()
    {
        gateHeight = defense.settings.wallHeight;
        foreach (var u in defense.Gates) gates.Add(new GateRun { unit = u });
    }

    public void SetState(BaseState state) => State = state ?? new BaseState();

    [Header("Hangar service (GARAGE_EQUIPMENT.md)")]
    [Tooltip("Seconds from empty to full tank inside the hangar, whatever the tank size (replaced the fuel station).")]
    public float refuelSeconds = 8f;
    [Tooltip("Seconds in the hangar to mend a fully dented truck.")]
    public float dentRepairSeconds = 6f;

    // Inside the hangar: free refuelling (the old fuel station's rate) and dent repair.
    void ServiceInHangar(TruckEntity truck, float dt)
    {
        if (truck.Damage != null && !Invaded) truck.Damage.RepairStep(dt / Mathf.Max(0.5f, dentRepairSeconds));
        if (truck.Fuel == null) return;
        float want = Mathf.Min(truck.Fuel.Capacity / Mathf.Max(0.5f, refuelSeconds) * TownSystem.RefuelSpeedMul * dt, truck.Fuel.Capacity - truck.Fuel.Amount);
        if (want > 0f) WorldActions.Refuel(truck.Id, want);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || gates.Count == 0) return;

        bool invaded = Invaded;
        enemyCheckTimer -= dt;
        if (enemyCheckTimer <= 0f) RefreshEnemiesNearGate();
        if (wantOpen == null || wantOpen.Length != gates.Count) wantOpen = new bool[gates.Count];
        else System.Array.Clear(wantOpen, 0, wantOpen.Length);
        foreach (var truck in TruckEntity.All)
        {
            Vector3 local = transform.InverseTransformPoint(truck.transform.position);
            bool alive = truck.IsAlive;
            bool inside = alive && Mathf.Abs(local.x) < innerHalfSize.x && Mathf.Abs(local.z) < innerHalfSize.y && WithinBaseHeight(local.y);
            // Ants inside the walls block only the truck's repair; unloading, ammo and the rest keep working.
            bool arrived = inside;
            // Instant unload: on entry and every frame inside (orbs picked up in the base go straight to storage).
            if (arrived) UnloadTruck(truck);
            truck.AtBase = arrived;
            truck.InGarage = inside && hangar != null && hangar.IsInside(truck.transform.position);
            if (truck.InGarage) ServiceInHangar(truck, dt);

            if (inside && !invaded) WorldActions.Repair(truck.Id, truck.Health.Max / economy.repairTime * dt);

            // Never close onto a truck, even if it stopped inside the opening.
            // A truck outside opens it by itself; one inside needs E, and not while enemies are near.
            if (!alive) continue;
            bool hasTrailers = truck.Trailers != null && truck.Trailers.Count > 0;
            for (int i = 0; i < gates.Count; i++)
            {
                var g = gates[i];
                if (g.unit.layer > defense.WallLayers) continue;
                if (OverlapsGate(truck, g) || (hasTrailers && GateTrailerOverlap(truck, g))) wantOpen[i] = true;
                // Outside: always opens (a chased player must get in). Inside: only while no enemies are near the gate.
                if (NearGate(local, truck, g) && (!inside || !g.enemiesNear)) wantOpen[i] = true;
            }
        }
        for (int i = 0; i < gates.Count; i++)
        {
            var g = gates[i];
            // Hold it open for a moment after the last truck is through.
            if (wantOpen[i]) g.hold = gateCloseDelay;
            else g.hold -= dt;
            if (g.manual > 0f) { g.manual -= dt; wantOpen[i] = true; }
            UpdateGate(g, dt, wantOpen[i] || g.hold > 0f);
        }
    }

    // Inside the walls, whether or not ants are there too.
    public bool IsInside(Vector3 position)
    {
        Vector3 local = transform.InverseTransformPoint(position);
        return Mathf.Abs(local.x) < innerHalfSize.x && Mathf.Abs(local.z) < innerHalfSize.y && WithinBaseHeight(local.y);
    }

    // The test polygon (y=600) lies right above the base: without a height limit a truck up there counted as
    // at the base (instant unload, free repair), which skewed cargo and damage tests.
    static bool WithinBaseHeight(float localY) => localY > -20f && localY < 60f;

    void UnloadTruck(TruckEntity truck)
    {
        if (truck.Cargo == null || truck.Cargo.Amount <= 0) return;
        int amount = truck.Cargo.Unload();
        Storage += amount;
        Unloaded?.Invoke(truck, amount);
    }

    // The zone grows with speed so a fast truck triggers the gate early enough to find it open.
    bool NearGate(Vector3 truckLocal, TruckEntity truck, GateRun g)
    {
        float speed = truck.Car != null ? truck.Car.SpeedKmh / 3.6f : 0f;
        // Slightly larger while the gate is already moving, so a truck creeping on the zone edge does not toggle it.
        float margin = g.open > 0f ? 2f : 0f;
        float depth = gateApproachDepth + speed * gateLeadSeconds + margin;
        return Mathf.Abs(truckLocal.x - g.unit.centerX) < gateHalfWidth + speed * 0.25f + margin
            && Mathf.Abs(truckLocal.z - g.unit.wallLocalZ) < depth;
    }

    // A gun trailer still in the gate opening keeps it open (TRAILERS.md).
    bool GateTrailerOverlap(TruckEntity truck, GateRun g)
    {
        Bounds closed = g.unit.closedBounds;
        closed.Expand(new Vector3(1.5f, 4f, 1.5f));
        return truck.Trailers.Overlaps(closed);
    }

    bool OverlapsGate(TruckEntity truck, GateRun g)
    {
        Bounds closed = g.unit.closedBounds;
        closed.Expand(new Vector3(0.5f, 0f, 0.5f));
        return truck.HullBounds.Intersects(closed);
    }

    bool[] wantOpen;   // per-gate scratch for Update, reused to avoid a per-frame allocation

    void UpdateGate(GateRun g, float dt, bool wantOpen)
    {
        g.open = Mathf.MoveTowards(g.open, wantOpen ? 1f : 0f, gateTravelSpeed / gateHeight * dt);
        var u = g.unit;
        Vector3 target = u.root.parent.TransformPoint(u.closedLocal + Vector3.down * (gateHeight + 0.1f) * g.open);
        if (u.body != null) u.body.MovePosition(target);
        else u.root.position = target;
    }

    public bool IsTruckUnlocked(string id)
    {
        if (id == TruckSpecs.StartingTruck) return true;
        return System.Array.IndexOf(State.unlockedTrucks ?? new string[0], id) >= 0;
    }

    // True when the model is new to the player.
    public bool UnlockTruck(string id)
    {
        if (IsTruckUnlocked(id)) return false;
        var list = new System.Collections.Generic.List<string>(State.unlockedTrucks ?? new string[0]) { id };
        State.unlockedTrucks = list.ToArray();
        return true;
    }

    // Spending goes through WorldActions.
    // Boss rewards (BossRewards): while set, upgrades cost nothing.
    public static bool FreeUpgrade;

    public bool TrySpend(int amount, [System.Runtime.CompilerServices.CallerMemberName] string what = "", string item = null)
    {
        if (FreeUpgrade) { SessionLog.Event("buy", "what", what, "item", item, "price", 0, "listedPrice", amount, "left", Storage, "free", true); return true; }
        if (Storage < amount) return false;
        Storage -= amount;
        if (amount > 0) SessionLog.Event("buy", "what", what, "item", item, "price", amount, "left", Storage);
        return true;
    }

    Transform Spawn => hangar != null && hangar.Spot != null ? hangar.Spot : spawnPoint;
    public Vector3 SpawnPosition => Spawn != null ? Spawn.position + Vector3.up * 0.3f : transform.position + Vector3.up * 0.3f;
    public Quaternion SpawnRotation => Spawn != null ? Spawn.rotation : transform.rotation;
}
