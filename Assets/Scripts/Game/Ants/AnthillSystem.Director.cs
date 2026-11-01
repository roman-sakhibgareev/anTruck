using UnityEngine;

// Ant Director (Docs/Design/ANT_DIRECTOR.md). Standard / Very easy only (Difficulty.Directed);
// Hardcore keeps the old timers. Every sim tick it reads what the player does:
//   stress    - recent damage to the truck and the base, recent deaths (the player is hurting)
//   dominance - recent kills and hills destroyed (the player is winning)
//   rating    - how dangerous the truck is (weapon DPS, max HP, armour tier)
// and turns that into a pressure 0..1. Pressure sets the attack budget: how many raiding ants may be
// out on the map at once (new raids and musters only fit into what is left). After a big wave or
// when stress runs high the director relaxes: no new raids, no evolution, until the player has
// recovered. Base assaults stay off until the player provokes the ants (kills, a hill, a strong truck).
public partial class AnthillSystem
{
    // Tuning.
    const float DirTruckHalfLife = 45f, DirBaseHalfLife = 60f, DirDeathHalfLife = 150f;
    const float DirKillHalfLife = 90f, DirHillHalfLife = 240f;
    const float DirKillsFull = 80f;              // recent kills for full dominance from kills
    const float DirRelaxEnter = 0.6f, DirRelaxExit = 0.15f;
    const float DirRelaxMin = 60f, DirRelaxMax = 180f;
    const float DirBudgetMin = 30f;            // one L1 raid (28 soldiers) always fits
    const int DirProvokeKills = 25;
    const float DirProvokeRating = 0.35f;
    const float DirDpsLow = 30f, DirDpsHigh = 1500f;

    float dirTruckHurt, dirBaseHurt, dirDeaths, dirKillHeat, dirHillHeat;
    int dirLastKills = -1, dirLastHills = -1;
    bool dirWasDead;
    float dirRelaxUntil = -1f, dirRelaxPeak;
    bool dirRelaxing;
    bool dirProvoked;        // saved
    float dirPeakRating;     // saved: evolution counts kills by the best truck seen (never drops)
    float dirRating, dirRatingTimer;
    TruckHealth dirHealth;
    BaseDefense dirDefense;
    int dirAttackers;
    float dirBudget = DirBudgetMin;

    public float Stress => dirWasDead ? 1f : Mathf.Clamp01(dirTruckHurt + 0.8f * dirBaseHurt + 0.7f * dirDeaths);
    public float Dominance => Mathf.Clamp01(dirKillHeat / DirKillsFull + 0.3f * dirHillHeat);
    public float TruckRating => dirRating;
    public float Pressure => Mathf.Clamp01(0.15f + 0.45f * Dominance + 0.4f * dirRating) * (1f - Stress) * Difficulty.PressureMul;
    public float AttackBudget => dirBudget;
    public int Attackers => dirAttackers;
    public bool Relaxing => dirRelaxing;
    // Base assaults are allowed once the player has picked a fight (or on Hardcore by the grace timer).
    public bool Provoked => dirProvoked;
    float BudgetRoom => Mathf.Max(0f, dirBudget - dirAttackers);
    // Evolution / mega hives wait while the director relaxes the ants.
    bool EvolutionHeld => Difficulty.Directed && dirRelaxing;
    // Anger (map spread) while left alone: half speed, and not while the player is hurting.
    float DirectorSpreadMul => Difficulty.Directed ? 0.5f * (1f - Stress) : 1f;

    void ResetDirector()
    {
        dirTruckHurt = dirBaseHurt = dirDeaths = dirKillHeat = dirHillHeat = 0f;
        dirLastKills = dirLastHills = -1;
        dirWasDead = dirRelaxing = dirProvoked = false;
        dirRelaxUntil = -1f; dirRelaxPeak = 0f;
        dirPeakRating = dirRating = 0f; dirRatingTimer = 0f;
        dirAttackers = 0; dirBudget = DirBudgetMin;
        AntAdaptation.Reset();
        HookEvolution();
    }

    void HookEvolution()
    {
        Evolution.KillScale = () => Difficulty.Directed ? 1f + 0.5f * dirPeakRating : 1f;
        Evolution.Hold = () => EvolutionHeld;
    }

    static float Decay(float v, float t, float halfLife) => v * Mathf.Pow(0.5f, t / halfLife);

    void UpdateDirector(float t)
    {
        if (Evolution.Hold == null) HookEvolution();
        dirTruckHurt = Decay(dirTruckHurt, t, DirTruckHalfLife);
        dirBaseHurt = Decay(dirBaseHurt, t, DirBaseHalfLife);
        dirDeaths = Decay(dirDeaths, t, DirDeathHalfLife);
        dirKillHeat = Decay(dirKillHeat, t, DirKillHalfLife);
        dirHillHeat = Decay(dirHillHeat, t, DirHillHalfLife);

        // Inputs.
        var gm = GameManager.Instance;
        var truck = gm != null ? gm.LocalTruck : null;
        var health = truck != null ? truck.Health : null;
        if (health != dirHealth)
        {
            if (dirHealth != null) dirHealth.Damaged -= OnDirTruckDamaged;
            dirHealth = health;
            if (dirHealth != null) dirHealth.Damaged += OnDirTruckDamaged;
        }
        if (Defense != dirDefense)
        {
            if (dirDefense != null) dirDefense.Damaged -= OnDirBaseDamaged;
            dirDefense = Defense;
            if (dirDefense != null) dirDefense.Damaged += OnDirBaseDamaged;
        }
        bool dead = health != null && health.IsDead;
        if (dead && !dirWasDead) dirDeaths += 1f;
        dirWasDead = dead;

        int kills = Evolution.Kills, hills = AnthillsDestroyed;
        if (dirLastKills >= 0 && kills > dirLastKills) dirKillHeat += kills - dirLastKills;
        if (dirLastHills >= 0 && hills > dirLastHills) dirHillHeat += hills - dirLastHills;
        dirLastKills = kills; dirLastHills = hills;

        dirRatingTimer -= t;
        if (dirRatingTimer <= 0f)
        {
            dirRatingTimer = 5f;
            dirRating = RateTruck(truck);
            dirPeakRating = Mathf.Max(dirPeakRating, dirRating);
        }

        if (!dirProvoked && (kills >= DirProvokeKills || hills > 0 || dirRating >= DirProvokeRating)) dirProvoked = true;

        // Rhythm: relax after a wave or while the player is hurting.
        float stress = Stress;
        if (stress >= DirRelaxEnter) EnterRelax(stress);
        if (dirRelaxing)
        {
            dirRelaxPeak = Mathf.Max(dirRelaxPeak, stress);
            if (stress >= DirRelaxEnter) dirRelaxUntil = Mathf.Max(dirRelaxUntil, GameTime + DirRelaxMin);
            if (GameTime >= dirRelaxUntil && stress < DirRelaxExit) dirRelaxing = false;
        }

        // Budget and who is out.
        dirBudget = Mathf.Lerp(DirBudgetMin, Mathf.Max(DirBudgetMin, settings.RaidMax), Pressure);
        int out_ = 0;
        for (int i = 0; i < raids.Count; i++)
        {
            var r = raids[i];
            if (r.removed || r.sourceId == 0 || r.tactic == AntTactic.Retreat) continue;
            out_ += r.Population;
        }
        dirAttackers = out_;

        AntAdaptation.Tick(t, EvolutionHeld);
        Evolution.Poll();
    }

    void EnterRelax(float peak)
    {
        if (!Difficulty.Directed) return;
        if (!dirRelaxing) dirRelaxPeak = 0f;
        dirRelaxing = true;
        dirRelaxPeak = Mathf.Max(dirRelaxPeak, peak);
        dirRelaxUntil = Mathf.Max(dirRelaxUntil, GameTime + Mathf.Lerp(DirRelaxMin, DirRelaxMax, Mathf.Clamp01(dirRelaxPeak)));
    }

    // A muster wave that set off is over: a breather, longer after a big wave.
    void DirectorWaveEnded(int launched)
    {
        if (!Difficulty.Directed) return;
        EnterRelax(Mathf.Clamp01(launched / Mathf.Max(1f, (float)settings.RaidMax)));
    }

    // Standard / Very easy: may a raid of this many ants set off now?
    bool DirectorAllowsRaid(int size)
    {
        if (dirRelaxing) return false;
        return dirAttackers + size <= dirBudget;
    }

    void OnDirTruckDamaged(float amount, int source)
    {
        if (dirHealth == null || dirHealth.Max <= 0f) return;
        dirTruckHurt += amount / dirHealth.Max;
    }

    void OnDirBaseDamaged(BaseStructure s, float amount, int source)
    {
        if (s == null || s.maxHealth <= 0f) return;
        dirBaseHurt += amount / s.maxHealth;
    }

    // 0..1: weapon DPS on a log scale (60%), max HP (20%), armour tier (20%).
    static float RateTruck(TruckEntity truck)
    {
        if (truck == null) return 0f;
        float dps = 0f;
        var w = truck.Weapons;
        if (w != null)
        {
            for (int i = 0; i < w.MountCount; i++)
            {
                var slot = w.GetSlot(i);
                var def = slot != null ? slot.weapon : null;
                if (def == null) continue;
                float dmg = def.damage, rate = def.fireRate;
                if (truck.Stats != null)
                {
                    dmg = truck.Stats.GetWeapon(def, StatType.Damage);
                    rate = truck.Stats.GetWeapon(def, StatType.FireRate);
                }
                dps += dmg * Mathf.Max(1, def.pellets) * rate;
            }
        }
        float dpsN = dps <= DirDpsLow ? 0f : Mathf.Clamp01(Mathf.Log(dps / DirDpsLow) / Mathf.Log(DirDpsHigh / DirDpsLow));
        float hp = truck.Stats != null ? truck.Stats.MaxHealth : 0f;
        float hpN = Mathf.Clamp01((hp - 100f) / 900f);
        float armorN = truck.Armor != null ? Mathf.Clamp01(truck.Armor.CommittedTier / 4f) : 0f;
        return 0.6f * dpsN + 0.2f * hpN + 0.2f * armorN;
    }

    public string DirectorReport() =>
        !Difficulty.Directed ? "director: off (Hardcore timers)" :
        $"director: pressure {Pressure:0.00} (stress {Stress:0.00}, dominance {Dominance:0.00}, truck {dirRating:0.00}/peak {dirPeakRating:0.00}), " +
        $"attackers {dirAttackers}/{dirBudget:0}, {(dirRelaxing ? $"RELAX {Mathf.Max(0f, dirRelaxUntil - GameTime):0} s" : "active")}, " +
        $"{(dirProvoked ? "provoked" : "not provoked")}{(EvolutionHeld ? ", evolution held" : "")}\n{AntAdaptation.Report()}";

    void SaveDirector(AntWorldSave save)
    {
        save.directorProvoked = dirProvoked;
        save.directorPeakRating = dirPeakRating;
        save.adaptation = AntAdaptation.SaveAdapt();
        save.adaptTotals = AntAdaptation.SaveTotals();
    }

    void LoadDirector(AntWorldSave save)
    {
        dirProvoked = save.directorProvoked;
        dirPeakRating = Mathf.Clamp01(save.directorPeakRating);
        AntAdaptation.Load(save.adaptation, save.adaptTotals);
    }

    // Debug.
    public void DebugDirectorStress(float add) { dirTruckHurt += add; }
    public void DebugDirectorRelax(bool on) { if (on) EnterRelax(1f); else { dirRelaxing = false; dirRelaxUntil = -1f; } }
    public void DebugProvoke() => dirProvoked = true;
}
