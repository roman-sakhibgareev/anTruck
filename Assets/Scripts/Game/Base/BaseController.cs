using System;
using UnityEngine;

// Player base, shared by all players: biomass storage (BaseState), auto-unload and repair of
// every truck inside, the garage (Hangar: a truck inside it can open the upgrade view) and the gate. Walls, gate segments, towers and the HQ
// (their health, breaches, what stops the ants) are BaseDefense. The gate sinks into the
// ground while any truck is near it and rises once the opening is clear. While ants are
// inside the walls nothing is unloaded or repaired.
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
    public float gateSpeed = 4f;
    [Tooltip("A truck within this zone (half width, depth each side of the gate) opens it.")]
    public Vector2 gateZone = new Vector2(8f, 13f);

    Transform gate;
    Rigidbody gateBody;
    Vector3 gateClosedLocal;
    float gateHeight;
    float gateOpen;           // 0 closed .. 1 fully sunk

    public BaseState State { get; private set; } = new BaseState();
    public int Storage
    {
        get => State.storage;
        set => State.storage = Mathf.Max(0, value);
    }
    public float GateOpen => gateOpen;
    // Ants inside the walls: no unloading, no repairs.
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
        foreach (var truck in TruckEntity.All)
        {
            Vector3 local = transform.InverseTransformPoint(truck.transform.position);
            bool alive = truck.IsAlive;
            bool inside = alive && Mathf.Abs(local.x) < innerHalfSize.x && Mathf.Abs(local.z) < innerHalfSize.y;
            // With ants inside a truck only counts as arrived once they are gone (then it unloads).
            bool arrived = inside && !invaded;
            if (arrived && !truck.AtBase) OnTruckEntered(truck);
            truck.AtBase = arrived;
            truck.InGarage = inside && hangar != null && hangar.IsInside(truck.transform.position);

            if (inside && !invaded) WorldActions.Repair(truck.Id, truck.Health.Max / economy.repairTime * dt);
            // Ammo packs refill for free at the base (a price can hook in here later).
            if (arrived && truck.Ammo != null) truck.Ammo.RefillAll();

            // Never close onto a truck, even if it stopped inside the opening.
            if (alive && (NearGate(local) || OverlapsGate(truck))) wantOpen = true;
        }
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

    bool NearGate(Vector3 truckLocal) =>
        Mathf.Abs(truckLocal.x - gateClosedLocal.x) < gateZone.x && Mathf.Abs(truckLocal.z - (innerHalfSize.y + defense.settings.wallThickness * 0.5f)) < gateZone.y;

    bool OverlapsGate(TruckEntity truck)
    {
        Bounds closed = defense.GateClosedBounds;
        closed.Expand(new Vector3(0.5f, 0f, 0.5f));
        return truck.HullBounds.Intersects(closed);
    }

    void UpdateGate(float dt, bool wantOpen)
    {
        gateOpen = Mathf.MoveTowards(gateOpen, wantOpen ? 1f : 0f, gateSpeed / gateHeight * dt);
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
