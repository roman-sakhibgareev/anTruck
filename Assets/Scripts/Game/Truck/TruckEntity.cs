using System;
using System.Collections.Generic;
using UnityEngine;

// A truck in the world, and the registry of all trucks. There is no "the player": ants pick
// targets from All, the materializer works around every player's truck, and the camera / UI
// follow only the local player's one. The truck's game state lives in State (plain data);
// the components on this object are the logic working on it. Hull is the simplified box the
// gameplay code uses for contacts (ants biting / being crushed, the base gate).
public class TruckEntity : MonoBehaviour
{
    static readonly List<TruckEntity> all = new List<TruckEntity>();
    public static IReadOnlyList<TruckEntity> All => all;

    [Header("Hull (truck-local box)")]
    public Vector3 hullCenter = new Vector3(0f, 1.25f, -0.35f);
    public Vector3 hullSize = new Vector3(2f, 1.4f, 5.2f);

    public int Id { get; private set; }
    // Owning player's id; 0 = nobody (e.g. the debug dummy truck).
    public int PlayerId { get; set; }

    // Filled by the truck's input source every frame; read by CarController.
    [System.NonSerialized] public TruckCommands Commands;
    TruckActions pendingActions;

    // Set by BaseController: the truck is inside the walls / on the garage pad.
    public bool AtBase { get; set; }
    public bool InGarage { get; set; }

    TruckState state;
    public TruckState State
    {
        get
        {
            if (state == null) state = new TruckState { truckId = Id };
            return state;
        }
    }

    public CarController Car { get; private set; }
    public Rigidbody Body { get; private set; }
    public TruckHealth Health { get; private set; }
    public TruckStats Stats { get; private set; }
    public TruckLoadout Loadout { get; private set; }
    public TruckDamage Damage { get; private set; }
    public TruckCargo Cargo { get; private set; }
    public Experience Experience { get; private set; }
    public TruckWeapons Weapons { get; private set; }
    public TruckChassis Chassis { get; private set; }
    public TruckFuel Fuel { get; private set; }
    public TruckAmmo Ammo { get; private set; }
    public TruckSkills Skills { get; private set; }
    public TruckTrailers Trailers { get; private set; }
    public TruckEngine Engine { get; private set; }
    public TruckArmor Armor { get; private set; }
    public TruckDozer Dozer { get; private set; }

    public bool IsAlive => Health != null && !Health.IsDead && isActiveAndEnabled;
    // Ants neither chase nor bite a dead truck. Inside the base a truck is only safe while the
    // walls hold (ants can't get to it).
    public bool IgnoredByAnts => !IsAlive || Health.EscapeConcealed || DebugOptions.AntsIgnorePlayer || (Skills != null && Skills.Rescue.Attached);
    public float Speed => Body != null && !Body.isKinematic ? Body.linearVelocity.magnitude : 0f;
    public Vector3 Velocity => Body != null && !Body.isKinematic ? Body.linearVelocity : Vector3.zero;

    public event Action<TruckEntity> Removed;

    // Slowed (acid pools): CarController scales the engine and top speed by SlowFactor.
    float slowUntil, slowFactor = 1f;
    public float SlowFactor => Time.time < slowUntil ? slowFactor : 1f;

    public void ApplySlow(float factor, float seconds)
    {
        // Tires with more tread (and chains) shake off part of the slow.
        if (Stats != null) factor = Mathf.Lerp(factor, 1f, Stats.Tire.slowResist);
        slowFactor = Time.time < slowUntil ? Mathf.Min(slowFactor, factor) : factor;
        slowUntil = Mathf.Max(slowUntil, Time.time + seconds);
    }

    public bool Slowed => Time.time < slowUntil && slowFactor < 1f;

    // Venom (bite of a Venom elite): damage over time, refreshed by every bite.
    float venomUntil, venomDps, venomTick;
    public bool Venomed => Time.time < venomUntil;

    public void ApplyVenom(float dps, float seconds)
    {
        venomDps = Time.time < venomUntil ? Mathf.Max(venomDps, dps) : dps;
        venomUntil = Mathf.Max(venomUntil, Time.time + seconds);
    }

    // Death / respawn: no venom or slow carried over to the new life.
    public void ClearStatus()
    {
        venomUntil = 0f; venomTick = 0f;
        slowUntil = 0f; slowFactor = 1f;
    }

    void Update()
    {
        if (!Venomed || !IsAlive) return;
        venomTick -= Time.deltaTime;
        if (venomTick > 0f) return;
        venomTick = 0.5f;
        WorldActions.ApplyDamage(Id, venomDps * 0.5f, 0);
    }

    void Awake()
    {
        Car = GetComponent<CarController>();
        Body = GetComponent<Rigidbody>();
        // At x20/x40 game speed a fast truck would pass through a dome or heap in one physics step.
        if (Body != null && !Body.isKinematic) Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        Health = GetComponent<TruckHealth>();
        Stats = GetComponent<TruckStats>();
        Loadout = GetComponent<TruckLoadout>();
        Cargo = GetComponent<TruckCargo>();
        Experience = GetComponent<Experience>();
        Weapons = GetComponent<TruckWeapons>();
        Chassis = GetComponent<TruckChassis>();
        Fuel = GetComponent<TruckFuel>();
        // Added here, not by the scene builder: no scene rebuild needed.
        Ammo = GetComponent<TruckAmmo>() ?? gameObject.AddComponent<TruckAmmo>();
        Skills = GetComponent<TruckSkills>() ?? gameObject.AddComponent<TruckSkills>();
        if (GetComponent<HelicopterRescue>() == null) gameObject.AddComponent<HelicopterRescue>();
        Trailers = GetComponent<TruckTrailers>() ?? gameObject.AddComponent<TruckTrailers>();
        Engine = GetComponent<TruckEngine>() ?? gameObject.AddComponent<TruckEngine>();
        Damage = GetComponent<TruckDamage>() ?? gameObject.AddComponent<TruckDamage>();
        Armor = GetComponent<TruckArmor>() ?? gameObject.AddComponent<TruckArmor>();
        Dozer = GetComponent<TruckDozer>() ?? gameObject.AddComponent<TruckDozer>();
        if (GetComponent<TruckSupaCards>() == null) gameObject.AddComponent<TruckSupaCards>();
        if (GetComponent<TruckDamageFx>() == null) gameObject.AddComponent<TruckDamageFx>();
        if (GetComponent<TruckDent>() == null) gameObject.AddComponent<TruckDent>();
        if (GetComponent<TruckParts>() == null) gameObject.AddComponent<TruckParts>();
        if (GetComponent<EngineVisuals>() == null) gameObject.AddComponent<EngineVisuals>();
        if (GetComponent<TruckMudflaps>() == null) gameObject.AddComponent<TruckMudflaps>();
        if (GetComponent<AmmoPackVisuals>() == null) gameObject.AddComponent<AmmoPackVisuals>();
        if (Id == 0) SetId(EntityIds.Next());
    }

    void OnEnable()
    {
        if (!all.Contains(this)) all.Add(this);
    }

    void OnDisable() => all.Remove(this);

    void OnDestroy()
    {
        all.Remove(this);
        WorldActions.Unregister(Id);
        Removed?.Invoke(this);
    }

    // New or restored id (the truck keeps it in saves).
    public void SetId(int id)
    {
        if (Id != 0) WorldActions.Unregister(Id);
        Id = id;
        EntityIds.Reserve(id);
        State.truckId = id;
        if (Health != null) WorldActions.Register(Health);
    }

    // Replaces the state object (loading a save / fresh truck).
    public void SetState(TruckState newState)
    {
        state = newState ?? new TruckState();
        state.truckId = Id;
        GetComponent<HelicopterRescue>()?.Restore();
    }

    public void QueueAction(TruckActions action) => pendingActions |= action;

    public TruckActions ConsumeActions()
    {
        var a = pendingActions;
        pendingActions = TruckActions.None;
        return a;
    }

    public static TruckEntity Find(int id)
    {
        if (id == 0) return null;
        for (int i = 0; i < all.Count; i++)
            if (all[i].Id == id) return all[i];
        return null;
    }

    // Nearest truck (flat distance) that passes 'filter'; null if none.
    public static TruckEntity Nearest(Vector3 position, Func<TruckEntity, bool> filter, out float distance)
    {
        TruckEntity best = null;
        float bestSq = float.MaxValue;
        for (int i = 0; i < all.Count; i++)
        {
            var t = all[i];
            if (filter != null && !filter(t)) continue;
            Vector3 d = t.transform.position - position;
            float sq = d.x * d.x + d.z * d.z;
            if (sq < bestSq)
            {
                bestSq = sq;
                best = t;
            }
        }
        distance = best != null ? Mathf.Sqrt(bestSq) : float.MaxValue;
        return best;
    }

    // Closest point of the hull box to 'point', in world space.
    public Vector3 ClosestHullPoint(Vector3 point)
    {
        Vector3 half = hullSize * 0.5f;
        Vector3 local = transform.InverseTransformPoint(point) - hullCenter;
        local = new Vector3(
            Mathf.Clamp(local.x, -half.x, half.x),
            Mathf.Clamp(local.y, -half.y, half.y),
            Mathf.Clamp(local.z, -half.z, half.z));
        return transform.TransformPoint(local + hullCenter);
    }

    // World-space axis-aligned bounds of the hull box.
    public Bounds HullBounds
    {
        get
        {
            Vector3 c = transform.TransformPoint(hullCenter);
            Vector3 half = hullSize * 0.5f;
            Vector3 r = transform.right * half.x, u = transform.up * half.y, f = transform.forward * half.z;
            Vector3 ext = new Vector3(
                Mathf.Abs(r.x) + Mathf.Abs(u.x) + Mathf.Abs(f.x),
                Mathf.Abs(r.y) + Mathf.Abs(u.y) + Mathf.Abs(f.y),
                Mathf.Abs(r.z) + Mathf.Abs(u.z) + Mathf.Abs(f.z));
            return new Bounds(c, ext * 2f);
        }
    }
}


