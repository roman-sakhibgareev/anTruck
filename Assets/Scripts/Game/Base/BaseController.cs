using System;
using UnityEngine;

// Player base, shared by all players: biomass storage (BaseState), auto-unload and repair of
// every truck inside, the garage (Hangar: a truck inside it can open the upgrade view) and the gate. Walls, gate segments, towers and the HQ
// (their health, breaches, what stops the ants) are BaseDefense. The gate sinks into the
// ground while any truck is near it and rises once the opening is clear. While ants are
// inside the walls trucks are not repaired (everything else keeps working).
public class BaseController : MonoBehaviour
{
    public EconomySettings economy;
    public BaseDefense defense;

    [Header("Layout (base-local, metres)")]
    [Tooltip("Half size of the area inside the walls.")]
    public Vector2 innerHalfSize = new Vector2(28f, 28f);
    public Transform spawnPoint;
    [Tooltip("The garage. Trucks start (and respawn) on its turntable.")]
    public Hangar hangar;

    [Header("Gate")]
    public float gateTravelSpeed = 30f; // renamed from gateSpeed so the scene's serialized 10 no longer overrides it
    [Tooltip("A truck within this zone (half width, depth each side of the gate) opens it.")]
    public Vector2 gateZone = new Vector2(8f, 13f);
    [Tooltip("The zone's depth grows by truck speed (m/s) x this many seconds.")]
    public float gateLeadTime = 2f;

    Transform gate;
    Rigidbody gateBody;
    Vector3 gateClosedLocal;
    float gateHeight;
    float gateOpen;           // 0 closed .. 1 fully sunk
    [Tooltip("Ants within this many metres of the gate (or inside the walls) lock it for a truck that is inside the base.")]
    public float gateEnemyRadius = 45f;
    [Tooltip("A truck inside the base this close to the gate (metres, along the wall) can open it with E.")]
    public float gateInteractDepth = 14f;
    bool gateManual;          // opened with E from inside, held while a truck stays near the gate
    bool enemiesNearGate;
    const float EnemyLockHysteresis = 10f; // the lock releases only when ants are this much farther than gateEnemyRadius
    float enemyCheckTimer;

    public BaseState State { get; private set; } = new BaseState();
    public int Storage
    {
        get => State.storage;
        set => State.storage = Mathf.Max(0, value);
    }
    public float GateOpen => gateOpen;
    public bool EnemiesNearGate => enemiesNearGate;

    public enum GatePrompt { None, CanOpen, Blocked }
    // What the HUD shows the local truck: nothing, "E - open" or "locked, enemies near".
    public GatePrompt GatePromptFor(TruckEntity truck)
    {
        if (truck == null || !truck.IsAlive || gate == null || gateOpen > 0.05f) return GatePrompt.None;
        if (!InsideGateReach(transform.InverseTransformPoint(truck.transform.position))) return GatePrompt.None;
        return enemiesNearGate ? GatePrompt.Blocked : GatePrompt.CanOpen;
    }

    // E pressed: opens the gate for a truck inside the base next to it. True when E was used for the gate.
    public bool TryOpenGate(TruckEntity truck)
    {
        if (GatePromptFor(truck) == GatePrompt.None) return false;
        RefreshEnemiesNearGate();
        if (!enemiesNearGate) gateManual = true;
        return true;
    }

    bool InsideGateReach(Vector3 local)
    {
        if (Mathf.Abs(local.x) >= innerHalfSize.x || local.z >= innerHalfSize.y || local.z <= -innerHalfSize.y) return false;
        return Mathf.Abs(local.x - gateClosedLocal.x) < gateZone.x && innerHalfSize.y - local.z < gateInteractDepth;
    }

    void RefreshEnemiesNearGate()
    {
        enemyCheckTimer = 0.2f;
        bool wasNear = enemiesNearGate;
        enemiesNearGate = Invaded;
        var ants = AntManager.Instance;
        if (enemiesNearGate || ants == null || defense == null) return;
        Vector3 c = defense.GateClosedBounds.center;
        // Hysteresis: ants wandering on the edge of the radius must not flip the lock (and the HUD prompt) every check.
        float r = gateEnemyRadius + (wasNear ? EnemyLockHysteresis : 0f);
        float r2 = r * r;
        var list = ants.Alive;
        for (int i = 0; i < list.Count; i++)
        {
            Vector3 d = list[i].position - c;
            if (d.x * d.x + d.z * d.z < r2) { enemiesNearGate = true; return; }
        }
    }
    // Ants inside the walls: the only thing blocked is healing the truck (see Docs/Design/BASE_SERVICES.md).
    public bool Invaded => defense != null && defense.Invaded;

    // (truck, biomass unloaded when it drove in)
    public event Action<TruckEntity, int> Unloaded;

    void Start()
    {
        gate = defense.GateRoot;
        gateBody = gate.GetComponent<Rigidbody>();
        gateClosedLocal = gate.localPosition;
        gateHeight = defense.settings.wallHeight;
    }

    public void SetState(BaseState state) => State = state ?? new BaseState();

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || gate == null) return;

        bool invaded = Invaded;
        bool wantOpen = false;
        enemyCheckTimer -= dt;
        if (enemyCheckTimer <= 0f) RefreshEnemiesNearGate();
        if (enemiesNearGate) gateManual = false;
        bool anyNearGate = false;
        foreach (var truck in TruckEntity.All)
        {
            Vector3 local = transform.InverseTransformPoint(truck.transform.position);
            bool alive = truck.IsAlive;
            bool inside = alive && Mathf.Abs(local.x) < innerHalfSize.x && Mathf.Abs(local.z) < innerHalfSize.y;
            // Ants inside the walls block only the truck's repair; unloading, ammo and the rest keep working.
            bool arrived = inside;
            if (arrived && !truck.AtBase) OnTruckEntered(truck);
            truck.AtBase = arrived;
            truck.InGarage = inside && hangar != null && hangar.IsInside(truck.transform.position);

            if (inside && !invaded) WorldActions.Repair(truck.Id, truck.Health.Max / economy.repairTime * dt);
            // Ammo packs refill for free at the base (a price can hook in here later).
            if (arrived && truck.Ammo != null) truck.Ammo.RefillAll();

            // Never close onto a truck, even if it stopped inside the opening.
            // A truck outside opens it by itself; one inside needs E, and not while enemies are near.
            if (!alive) continue;
            bool overlaps = OverlapsGate(truck);
            if (overlaps) wantOpen = true;
            // The E reach (gateInteractDepth) can be wider than the auto zone; both count as "near" so the hold is not dropped the frame after E.
            if (NearGate(local, truck) || (inside && InsideGateReach(local)))
            {
                anyNearGate = true;
                if (!inside || gateManual) wantOpen = true;
            }
        }
        if (!anyNearGate) gateManual = false;
        UpdateGate(dt, wantOpen);
    }

    // Inside the walls, whether or not ants are there too.
    public bool IsInside(Vector3 position)
    {
        Vector3 local = transform.InverseTransformPoint(position);
        return Mathf.Abs(local.x) < innerHalfSize.x && Mathf.Abs(local.z) < innerHalfSize.y;
    }

    void OnTruckEntered(TruckEntity truck)
    {
        if (truck.Cargo == null) return;
        int amount = truck.Cargo.Unload();
        Storage += amount;
        Unloaded?.Invoke(truck, amount);
    }

    // The zone grows with speed so a fast truck triggers the gate early enough to find it open.
    bool NearGate(Vector3 truckLocal, TruckEntity truck)
    {
        float speed = truck.Car != null ? truck.Car.SpeedKmh / 3.6f : 0f;
        // Slightly larger while the gate is already moving, so a truck creeping on the zone edge does not toggle it.
        float margin = gateOpen > 0f ? 2f : 0f;
        float depth = gateZone.y + speed * gateLeadTime + margin;
        return Mathf.Abs(truckLocal.x - gateClosedLocal.x) < gateZone.x + speed * 0.25f + margin
            && Mathf.Abs(truckLocal.z - (innerHalfSize.y + defense.settings.wallThickness * 0.5f)) < depth;
    }

    bool OverlapsGate(TruckEntity truck)
    {
        Bounds closed = defense.GateClosedBounds;
        closed.Expand(new Vector3(0.5f, 0f, 0.5f));
        return truck.HullBounds.Intersects(closed);
    }

    void UpdateGate(float dt, bool wantOpen)
    {
        gateOpen = Mathf.MoveTowards(gateOpen, wantOpen ? 1f : 0f, gateTravelSpeed / gateHeight * dt);
        Vector3 target = gate.parent.TransformPoint(gateClosedLocal + Vector3.down * (gateHeight + 0.1f) * gateOpen);
        if (gateBody != null) gateBody.MovePosition(target);
        else gate.position = target;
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
    public bool TrySpend(int amount)
    {
        if (Storage < amount) return false;
        Storage -= amount;
        return true;
    }

    Transform Spawn => hangar != null && hangar.Spot != null ? hangar.Spot : spawnPoint;
    public Vector3 SpawnPosition => Spawn != null ? Spawn.position + Vector3.up * 0.3f : transform.position + Vector3.up * 0.3f;
    public Quaternion SpawnRotation => Spawn != null ? Spawn.rotation : transform.rotation;
}
