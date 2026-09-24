using System;
using UnityEngine;

// Player base: biomass storage, auto-unload and repair inside, the garage pad and the gate.
// Bugs are kept out by BugManager (they never enter baseBlockRadius), so the gate only has
// to deal with the truck: it sinks into the ground while the truck is near it and rises
// once the truck is clear of the opening.
public class BaseController : MonoBehaviour
{
    public EconomySettings economy;
    public Transform truck;
    public TruckEntity truckEntity;
    public TruckHealth truckHealth;
    public TruckCargo cargo;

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
    [Tooltip("Truck within this zone (half width, depth each side of the gate) opens it.")]
    public Vector2 gateZone = new Vector2(8f, 13f);

    Rigidbody gateBody;
    BoxCollider gateCollider;
    Vector3 gateClosedLocal;
    float gateHeight;
    float gateOpen;           // 0 closed .. 1 fully sunk
    bool wasInside;

    public int Storage { get; set; }
    public bool TruckInside { get; private set; }
    public bool TruckInGarage { get; private set; }
    public float GateOpen => gateOpen;

    // Amount unloaded when the truck drove in.
    public event Action<int> Unloaded;

    void Awake()
    {
        gateBody = gate.GetComponent<Rigidbody>();
        gateCollider = gate.GetComponent<BoxCollider>();
        gateClosedLocal = gate.localPosition;
        gateHeight = gate.localScale.y;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 local = transform.InverseTransformPoint(truck.position);
        bool alive = !truckHealth.IsDead;
        TruckInside = alive && Mathf.Abs(local.x) < innerHalfSize.x && Mathf.Abs(local.z) < innerHalfSize.y;
        TruckInGarage = TruckInside
            && Mathf.Abs(local.x - garageCenter.x) < garageSize.x * 0.5f
            && Mathf.Abs(local.z - garageCenter.y) < garageSize.y * 0.5f;

        if (TruckInside && !wasInside) OnTruckEntered();
        wasInside = TruckInside;

        if (TruckInside) truckHealth.Heal(truckHealth.Max / economy.repairTime * dt);

        UpdateGate(dt, local);
    }

    void OnTruckEntered()
    {
        int amount = cargo.Unload();
        Storage += amount;
        Unloaded?.Invoke(amount);
    }

    void UpdateGate(float dt, Vector3 truckLocal)
    {
        Vector3 gateLocal = gateClosedLocal;
        bool nearGate = !truckHealth.IsDead
            && Mathf.Abs(truckLocal.x - gateLocal.x) < gateZone.x
            && Mathf.Abs(truckLocal.z - gateLocal.z) < gateZone.y;
        // Never close onto the truck, even if it stopped inside the opening.
        bool wantOpen = nearGate || TruckOverlapsGate();

        gateOpen = Mathf.MoveTowards(gateOpen, wantOpen ? 1f : 0f, gateSpeed / gateHeight * dt);
        Vector3 target = transform.TransformPoint(gateClosedLocal + Vector3.down * (gateHeight + 0.1f) * gateOpen);
        if (gateBody != null) gateBody.MovePosition(target);
        else gate.position = target;
    }

    bool TruckOverlapsGate()
    {
        Bounds closed = new Bounds(transform.TransformPoint(gateClosedLocal), Vector3.Scale(gateCollider.size, gate.lossyScale));
        closed.Expand(new Vector3(0.5f, 0f, 0.5f));
        return truckEntity.HullBounds.Intersects(closed);
    }

    public bool TrySpend(int amount)
    {
        if (Storage < amount) return false;
        Storage -= amount;
        return true;
    }

    public Vector3 SpawnPosition => spawnPoint != null ? spawnPoint.position : transform.position + Vector3.up * 0.3f;
    public Quaternion SpawnRotation => spawnPoint != null ? spawnPoint.rotation : transform.rotation;
}
