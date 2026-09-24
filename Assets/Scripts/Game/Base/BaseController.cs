using System;
using UnityEngine;

// Player base, shared by all players: biomass storage (BaseState), auto-unload and repair of
// every truck inside, the garage pad and the gate. Ants are kept out by AntManager (they
// never enter baseBlockRadius), so the gate only has to deal with trucks: it sinks into the
// ground while any truck is near it and rises once the opening is clear.
public class BaseController : MonoBehaviour
{
    public EconomySettings economy;

    [Header("Layout (base-local, metres)")]
    [Tooltip("Half size of the area inside the walls.")]
    public Vector2 innerHalfSize = new Vector2(17f, 17f);
    public Transform spawnPoint;
    [Tooltip("Garage pad: centre and size on the XZ plane.")]
    public Vector2 garageCenter = new Vector2(-9f, -8f);
    public Vector2 garageSize = new Vector2(10f, 12f);

    [Header("Gate")]
    public Transform gate;
    public float gateSpeed = 4f;
    [Tooltip("A truck within this zone (half width, depth each side of the gate) opens it.")]
    public Vector2 gateZone = new Vector2(8f, 13f);

    Rigidbody gateBody;
    BoxCollider gateCollider;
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

    // (truck, biomass unloaded when it drove in)
    public event Action<TruckEntity, int> Unloaded;

    void Awake()
    {
        gateBody = gate.GetComponent<Rigidbody>();
        gateCollider = gate.GetComponent<BoxCollider>();
        gateClosedLocal = gate.localPosition;
        gateHeight = gate.localScale.y;
    }

    public void SetState(BaseState state) => State = state ?? new BaseState();

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        bool wantOpen = false;
        foreach (var truck in TruckEntity.All)
        {
            Vector3 local = transform.InverseTransformPoint(truck.transform.position);
            bool alive = truck.IsAlive;
            bool inside = alive && Mathf.Abs(local.x) < innerHalfSize.x && Mathf.Abs(local.z) < innerHalfSize.y;
            if (inside && !truck.AtBase) OnTruckEntered(truck);
            truck.AtBase = inside;
            truck.InGarage = inside
                && Mathf.Abs(local.x - garageCenter.x) < garageSize.x * 0.5f
                && Mathf.Abs(local.z - garageCenter.y) < garageSize.y * 0.5f;

            if (inside) WorldActions.Repair(truck.Id, truck.Health.Max / economy.repairTime * dt);

            // Never close onto a truck, even if it stopped inside the opening.
            if (alive && (NearGate(local) || OverlapsGate(truck))) wantOpen = true;
        }
        UpdateGate(dt, wantOpen);
    }

    void OnTruckEntered(TruckEntity truck)
    {
        if (truck.Cargo == null) return;
        int amount = truck.Cargo.Unload();
        Storage += amount;
        Unloaded?.Invoke(truck, amount);
    }

    bool NearGate(Vector3 truckLocal) =>
        Mathf.Abs(truckLocal.x - gateClosedLocal.x) < gateZone.x && Mathf.Abs(truckLocal.z - gateClosedLocal.z) < gateZone.y;

    bool OverlapsGate(TruckEntity truck)
    {
        Bounds closed = new Bounds(transform.TransformPoint(gateClosedLocal), Vector3.Scale(gateCollider.size, gate.lossyScale));
        closed.Expand(new Vector3(0.5f, 0f, 0.5f));
        return truck.HullBounds.Intersects(closed);
    }

    void UpdateGate(float dt, bool wantOpen)
    {
        gateOpen = Mathf.MoveTowards(gateOpen, wantOpen ? 1f : 0f, gateSpeed / gateHeight * dt);
        Vector3 target = transform.TransformPoint(gateClosedLocal + Vector3.down * (gateHeight + 0.1f) * gateOpen);
        if (gateBody != null) gateBody.MovePosition(target);
        else gate.position = target;
    }

    // Spending goes through WorldActions.TryPurchasePart.
    public bool TrySpend(int amount)
    {
        if (Storage < amount) return false;
        Storage -= amount;
        return true;
    }

    public Vector3 SpawnPosition => spawnPoint != null ? spawnPoint.position : transform.position + Vector3.up * 0.3f;
    public Quaternion SpawnRotation => spawnPoint != null ? spawnPoint.rotation : transform.rotation;
}
