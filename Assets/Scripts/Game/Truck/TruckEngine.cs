using UnityEngine;

// What the engine adds to the truck: multipliers on top of the chassis' own engine (1 = stock).
public struct EngineBoost
{
    public float torque;   // engine torque (the garage shows it as power, hp)
    public float speed;    // top speed (gearing)
    public float fuel;     // fuel burn
    public float mass;     // extra kg carried at the front

    public static readonly EngineBoost None = new EngineBoost { torque = 1f, speed = 1f, fuel = 1f, mass = 0f };
}

// ALL numbers of the Engine garage category live here (ENGINE_UPGRADES.md). Change prices / bonuses in this class only.
// A stage bonus is additive on top of the engine's base, and stages add up: after stage 3 the stock engine is
// torque x(1 + 0.20 + 0.30 + 0.50) = x2.0, top speed x(1 + 0 + 0.05 + 0.10) = x1.15 (2026-11-07: torque doubled, speed halved).
public static class EngineConfig
{
    public class EngineDef
    {
        public string name;
        public float torque, speed, fuel, mass;     // base multipliers of this engine (stock = 1, 1, 1, 0)
        public int baseSwapPrice;
        public int swapPrice { get => Balance.Price(baseSwapPrice); set => baseSwapPrice = value; }
        //                  // price of switching TO this engine (0 = the stock one)
        public int extraCylinders;                  // > 0 = a swap engine: the sound and passport use the fields below, not the chassis'
        public bool turboSound;                     // engine sound: turbo hum even without stage 3
        // Swap engine data (ENGINE_SPECS.md); unused for the stock engine (the chassis' TruckSpec has the real one).
        public int cylinders;
        public bool vee = true, diesel = true;
        public float displacementL;
    }

    public class StageDef
    {
        public string name, what;
        public int basePrice;
        public int price { get => Balance.Price(basePrice); set => basePrice = value; }
        public float torque, speed, fuel, mass;     // additive deltas (fuel and mass are added to the engine's)
        public bool turbo;                          // placeholder turbo + whistle in the engine sound
    }

    public static readonly EngineDef[] Engines =
    {
        new EngineDef { name = "Штатный двигатель", torque = 1f, speed = 1f, fuel = 1f, mass = 0f, swapPrice = 0 },
        new EngineDef { name = "Дизель ТД-10 «Мамонт»", torque = 1.80f, speed = 1.04f, fuel = 1.18f, mass = 180f, swapPrice = 1050, extraCylinders = 2, turboSound = false,
            cylinders = 10, vee = true, diesel = true, displacementL = 18.5f },
    };

    public static readonly StageDef[] Stages =
    {
        new StageDef { name = "Ступень 1 — доводка", what = "расточка, форсунки, фильтр", price = 50, torque = 0.20f, speed = 0f, fuel = 0.03f, mass = 0f },
        new StageDef { name = "Ступень 2 — впуск и выхлоп", what = "свободный впуск и прямоточный выхлоп", price = 150, torque = 0.30f, speed = 0.05f, fuel = 0.05f, mass = 10f },
        new StageDef { name = "Ступень 3 — турбонаддув", what = "турбина, интеркулер", price = 300, torque = 0.50f, speed = 0.10f, fuel = 0.08f, mass = 40f, turbo = true },
    };

    public static int StageCount => Stages.Length;
    public static int EngineCount => Engines.Length;

    // The engine 'engine' with 'stage' stages installed (0..StageCount).
    public static EngineBoost Boost(int engine, int stage)
    {
        var e = Engines[Mathf.Clamp(engine, 0, Engines.Length - 1)];
        float t = 0f, s = 0f, f = 0f, m = 0f;
        for (int i = 0; i < Mathf.Clamp(stage, 0, Stages.Length); i++)
        {
            t += Stages[i].torque; s += Stages[i].speed; f += Stages[i].fuel; m += Stages[i].mass;
        }
        return new EngineBoost { torque = e.torque * (1f + t), speed = e.speed * (1f + s), fuel = e.fuel + f, mass = e.mass + m };
    }
}

// The truck's engine upgrades (garage category "Двигатель", ENGINE_UPGRADES.md). State is TruckState.engineIndex /
// engineStages (stages are counted per engine, buying the next engine starts its stages from 0); the state is read
// lazily so save loads and new games need no hook. Lost with the truck (GameManager.ResetTruck -> Clear), like parts
// and skills. Added to the truck by TruckEntity.Awake, no scene rebuild.
public class TruckEngine : MonoBehaviour
{
    TruckEntity entity;
    TruckEntity Entity => entity != null ? entity : entity = GetComponent<TruckEntity>();
    TruckState State => Entity.State;

    int appliedEngine = -1, appliedStage = -1;
    string appliedChassis;
    TruckState appliedState;

    public event System.Action Changed;

    public int EngineIndex => Mathf.Clamp(State.engineIndex, 0, EngineConfig.EngineCount - 1);
    public EngineConfig.EngineDef Def => EngineConfig.Engines[EngineIndex];

    public int Stage
    {
        get
        {
            var s = State.engineStages;
            int i = EngineIndex;
            return s != null && i < s.Length ? Mathf.Clamp(s[i], 0, EngineConfig.StageCount) : 0;
        }
    }

    public EngineBoost Boost => EngineConfig.Boost(EngineIndex, Stage);
    public bool HasNextEngine => EngineIndex + 1 < EngineConfig.EngineCount;
    public bool HasTurbo => Def.turboSound || Stage >= EngineConfig.StageCount;
    public int ExtraCylinders => Def.extraCylinders;
    public bool Swapped => Def.extraCylinders > 0;

    // The engine as it stands (ENGINE_SPECS.md): a swap engine's own layout, else the chassis' factory engine.
    public int Cylinders(TruckSpec spec) => Swapped ? Def.cylinders : spec.cylinders;
    public bool Vee(TruckSpec spec) => Swapped ? Def.vee : spec.vee;
    public bool Diesel(TruckSpec spec) => Swapped ? Def.diesel : spec.diesel;
    public float Displacement(TruckSpec spec) => Swapped ? Def.displacementL : spec.displacementL;

    // Real power of the model on this chassis with the engine, hp (display only).
    public float Horsepower(EngineBoost b)
    {
        var spec = TruckSpecs.Get(Entity.Chassis != null ? Entity.Chassis.Current : null);
        return spec.powerHp * b.torque;
    }

    // No payment here: WorldActions does that.
    public void GrantStage(int count = 1)
    {
        EnsureArray();
        int i = EngineIndex;
        State.engineStages[i] = Mathf.Clamp(State.engineStages[i] + count, 0, EngineConfig.StageCount);
        Apply();
        Changed?.Invoke();
    }

    // Replaces the engine with the next one; its stages start from zero (the old engine's stages are gone).
    public void SwapToNext()
    {
        if (!HasNextEngine) return;
        EnsureArray();
        State.engineIndex = EngineIndex + 1;
        State.engineStages[State.engineIndex] = 0;
        Apply();
        Changed?.Invoke();
    }

    public void Clear()
    {
        State.engineIndex = 0;
        State.engineStages = new int[EngineConfig.EngineCount];
        Apply();
        Changed?.Invoke();
    }

    void EnsureArray()
    {
        if (State.engineStages == null || State.engineStages.Length < EngineConfig.EngineCount)
            System.Array.Resize(ref State.engineStages, EngineConfig.EngineCount);
    }

    void Update()
    {
        // The state object is swapped by a save load / new game; the chassis changes the mount point of the weight.
        string chassis = Entity.Chassis != null ? Entity.Chassis.Current : null;
        if (appliedState != State || appliedEngine != EngineIndex || appliedStage != Stage || appliedChassis != chassis) Apply();
    }

    void Apply()
    {
        appliedState = State;
        appliedEngine = EngineIndex;
        appliedStage = Stage;
        appliedChassis = Entity.Chassis != null ? Entity.Chassis.Current : null;
        var b = Boost;
        if (Entity.Stats != null) Entity.Stats.SetEngine(b);
        if (Entity.Car != null)
        {
            var spec = TruckSpecs.Get(appliedChassis);
            Entity.Car.SetPayload("engine", b.mass, new Vector3(0f, 1.0f, spec.zFront - 1.2f));
        }
        Changed?.Invoke();
    }
}
