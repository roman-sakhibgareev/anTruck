using UnityEngine;

// Ant Director (Docs/Design/ANT_DIRECTOR.md). Standard / Very easy only (Difficulty.Directed);
// Hardcore keeps the old timers. Every sim tick it reads what the player does:
//   stress    - recent damage to the truck and the base, recent deaths (the player is hurting)
//   dominance - recent kills and hills destroyed (the player is winning)
//   rating    - how dangerous the truck is (effective DPS with ammo/splash/reloads, HP and armour incl. trailers)
//   behaviour - hiding at base (bolder ants, faster spread, provokes), fast/ramming or static driving
//               (pressure and style counter-affixes), night (bolder while the truck is out)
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
    const float DirProvokeRating = 2f;           // truck strength no longer provokes (2 = never; it is 0..1)
    // How much the truck's own strength raises the pressure (was 0.4: buying guns turned the game into tower defence).
    const float DirRatingWeight = 0.1f;
    const float DirDpsLow = 30f, DirDpsHigh = 3700f;   // effective DPS (splash, ammo, reloads counted)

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
    int blockedRaidMin, blockedRaidMax;
    float blockedRoomMin, blockedRoomMax;

    void RecordBlockedRaid(int size)
    {
        float room = BudgetRoom;
        if (blockedRaidMin == 0) { blockedRaidMin = size; blockedRoomMin = blockedRoomMax = room; }
        blockedRaidMin = Mathf.Min(blockedRaidMin, size);
        blockedRaidMax = Mathf.Max(blockedRaidMax, size);
        blockedRoomMin = Mathf.Min(blockedRoomMin, room);
        blockedRoomMax = Mathf.Max(blockedRoomMax, room);
    }

    // Behaviour (not saved: it is about the last minutes).
    const float DirCampFill = 240f;            // s at base (day) from 0 to full "hiding"
    const float DirCampHalfLife = 90f;         // fades once the truck is out
    const float DirStyleTau = 40f;             // s, smoothing of speed / ram share / standing still
    const float DirFastSpeed = 22f;            // m/s average that counts as fully fast driving
    float dirCamp, dirSpeedAvg, dirRamShare, dirStill, dirNight;
    bool dirCampWarned;

    public float Stress => dirWasDead ? 1f : Mathf.Clamp01(dirTruckHurt + 0.8f * dirBaseHurt + 0.7f * dirDeaths);
    public float Dominance => Mathf.Clamp01(dirKillHeat / DirKillsFull + 0.3f * dirHillHeat);
    public float TruckRating => dirRating;
    // 0..1: the truck has been sitting at the base (the ants grow bold and come to the walls).
    public float Camping => dirCamp;
    // 0..1: fast roaming and ramming / slow standing-off in the field.
    public float StyleFast => Mathf.Clamp01(0.65f * Mathf.Clamp01(dirSpeedAvg / DirFastSpeed) + 0.35f * Mathf.Clamp01(dirRamShare * 3f));
    public float StyleStatic => dirStill;
    // Night: bolder ants while the truck is out (x1.25); a truck sheltering at base at night is not pushed.
    float NightMul => 1f + 0.25f * dirNight * (1f - dirCamp);
    // Overall anger multiplier on the raw pressure (x1.5 since 2026-11-02).
    const float DirAnger = 1.5f;
    // POIs held by ants embolden them. Measured 2026-11-03 (untouched game): share 0 at start, 0.2 by ~20 min,
    // plateau 0.3 for 5+ h. 0.35 -> about +0.16 pressure at the plateau, 0 when the player has cleared them all.
    const float DirPoiWeight = 0.35f;
    public float Pressure => Mathf.Clamp01((0.15f + 0.45f * Dominance + DirRatingWeight * dirRating + 0.3f * dirCamp + 0.15f * StyleFast + DirPoiWeight * TownSystem.InfestedShare) * NightMul * DirAnger * Balance.Anger)
                             * (1f - Stress) * Difficulty.PressureMul;
    // Telemetry: every term of Pressure and the gates that stop or allow raids (SessionLog "dir" event, each snap).
    // Term values are the contributions before the NightMul / anger / (1 - stress) factors.
    public void LogDirector()
    {
        float poi = DirPoiWeight * TownSystem.InfestedShare;
        string gate = dirRelaxing ? "relax" : (GameTime < dirWaveGapUntil && musters.Count == 0) ? "wavegap" : !dirProvoked ? "unprovoked" : dirAttackers >= dirBudget ? "budget" : "open";
        SessionLog.Event("dir",
            "base", 0.15f, "dom", 0.45f * Dominance, "rate", DirRatingWeight * dirRating, "camp", 0.3f * dirCamp,
            "style", 0.15f * StyleFast, "poi", poi, "night", NightMul, "anger", DirAnger * Balance.Anger, "diffMul", Difficulty.PressureMul,
            "angerExtra", AngerExtra, "killHeat", dirKillHeat, "hillHeat", dirHillHeat, "hurt", dirTruckHurt, "baseHurt", dirBaseHurt, "deaths", dirDeaths,
            "speed", dirSpeedAvg, "ram", dirRamShare, "still", dirStill, "stress", Stress, "press", Pressure,
            "budget", dirBudget, "out", dirAttackers, "waveSize", dirWaveSize, "gap", Mathf.Max(0f, dirWaveGapUntil - GameTime),
            "perf", dirPerf, "musters", musters.Count, "provoked", dirProvoked ? 1 : 0, "gate", gate,
            "extermination", Extermination);
        // Why hills did not raid since the last line: counts per gate (SkipNames), only non-zero ones.
        var skip = new System.Text.StringBuilder();
        for (int i = 0; i < raidSkip.Length; i++)
        {
            if (raidSkip[i] > 0) { if (skip.Length > 0) skip.Append(' '); skip.Append(SkipNames[i]).Append('=').Append(raidSkip[i]); }
            raidSkip[i] = 0;
        }
        if (skip.Length > 0) SessionLog.Event("raid_skip", "why", skip.ToString(), "hills", anthills.Count, "provoked", dirProvoked ? 1 : 0,
            "requiredMin", blockedRaidMin, "requiredMax", blockedRaidMax, "roomMin", blockedRoomMin, "roomMax", blockedRoomMax);
        blockedRaidMin = blockedRaidMax = 0; blockedRoomMin = blockedRoomMax = 0f;
    }

    public float AttackBudget => dirBudget;
    public int Attackers => dirAttackers;
    public bool Relaxing => dirRelaxing;
    // Base assaults are allowed once the player has picked a fight (or on Hardcore by the grace timer).
    public bool Provoked => dirProvoked;
    float BudgetRoom => Mathf.Max(0f, dirBudget - dirAttackers);
    // Evolution / mega hives wait while the director relaxes the ants.
    bool EvolutionHeld => Difficulty.Directed && dirRelaxing;
    // Anger (map spread) while left alone: half speed, and not while the player is hurting;
    // full speed again while the player hides at base.
    float DirectorSpreadMul => Difficulty.Directed ? Mathf.Lerp(0.5f, 1f, dirCamp) * (1f - Stress) : 1f;

    void ResetDirector()
    {
        dirTruckHurt = dirBaseHurt = dirDeaths = dirKillHeat = dirHillHeat = 0f;
        dirLastKills = dirLastHills = -1;
        dirWasDead = dirRelaxing = dirProvoked = false; dirWaveSize = 0f; dirWaveGapUntil = -1f; dirPerf = dirWaveStress = dirWaveBaseHurt = 0f;
        dirRelaxUntil = -1f; dirRelaxPeak = 0f;
        dirPeakRating = dirRating = 0f; dirRatingTimer = 0f;
        dirAttackers = 0; dirBudget = DirBudgetMin;
        blockedRaidMin = blockedRaidMax = 0; blockedRoomMin = blockedRoomMax = 0f;
        dirCamp = dirSpeedAvg = dirRamShare = dirStill = dirNight = 0f;
        dirCampWarned = false;
        DrivingStyle.Reset();
        HookEvolution();
    }

    void HookEvolution()
    {
        Evolution.KillScale = () => (Difficulty.Directed ? 1f + 0.5f * dirPeakRating : 1f) * (1f + AngerEvolveBonus * AngerExtra);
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

        UpdateBehaviour(truck, dead, t);

        // Provoked by a fight, a strong truck, or by hiding at base long enough for the ants to grow bold.
        if (!dirProvoked && (kills >= DirProvokeKills || hills > 0 || dirRating >= DirProvokeRating || dirCamp >= 0.99f)) dirProvoked = true;

        // Rhythm: relax after a wave or while the player is hurting.
        float stress = Stress;
        if (stress >= DirRelaxEnter) EnterRelax(stress);
        if (dirRelaxing)
        {
            dirRelaxPeak = Mathf.Max(dirRelaxPeak, stress);
            if (stress >= DirRelaxEnter) dirRelaxUntil = Mathf.Max(dirRelaxUntil, GameTime + DirRelaxMin);
            if (GameTime >= dirRelaxUntil && stress < DirRelaxExit) dirRelaxing = false;
        }

        // Damage the player takes while a wave is out (for the performance signal).
        if (musters.Count > 0) { dirWaveStress = Mathf.Max(dirWaveStress, Stress); dirWaveBaseHurt = Mathf.Max(dirWaveBaseHurt, dirBaseHurt); }

        // Budget and who is out.
        dirBudget = Mathf.Lerp(DirBudgetMin, Mathf.Max(DirBudgetMin, settings.RaidMax) * (1f + AngerRaidBonus * AngerExtra), Pressure);
        int out_ = 0;
        for (int i = 0; i < raids.Count; i++)
        {
            var r = raids[i];
            if (r.removed || r.sourceId == 0 || r.tactic == AntTactic.Retreat) continue;
            out_ += r.Population + BossSystem.RaidWeight(r);
        }
        dirAttackers = out_;

        Evolution.Poll();
    }

    // Hiding at base, driving style, night.
    void UpdateBehaviour(TruckEntity truck, bool dead, float t)
    {
        dirNight = DayNightCycle.Instance != null ? DayNightCycle.Instance.Night : 0f;
        bool home = truck != null && !dead && (truck.AtBase || truck.InGarage);
        if (home)
        {
            // Sheltering at night is normal: hiding fills 4x slower in the dark.
            dirCamp = Mathf.Min(1f, dirCamp + t / DirCampFill * (1f - 0.75f * dirNight));
            if (dirCamp >= 0.8f && !dirCampWarned && Difficulty.Directed)
            {
                dirCampWarned = true;
                var ui = GameManager.Instance != null ? GameManager.Instance.ui : null;
                if (ui != null) ui.ShowToast("Муравьи осмелели: грузовик засиделся на базе");
            }
        }
        else
        {
            dirCamp = Decay(dirCamp, t, DirCampHalfLife);
            if (dirCamp < 0.3f) dirCampWarned = false;
        }

        // Style is read only out in the field.
        float k = 1f - Mathf.Exp(-t / DirStyleTau);
        DrivingStyle.TakeRecent(out float ram, out float all);
        if (truck != null && !dead && !home)
        {
            float speed = truck.Speed;
            dirSpeedAvg += (speed - dirSpeedAvg) * k;
            // Standing off: slow while the truck is dealing damage (turret fighting from one spot).
            bool fighting = all > 0f;
            if (fighting || speed >= 3f) dirStill += ((speed < 3f ? 1f : 0f) - dirStill) * k;
            if (all > 0f) dirRamShare += (Mathf.Clamp01(ram / all) - dirRamShare) * k;
        }
        DrivingStyle.StyleFast = Difficulty.Directed ? StyleFast : 0f;
        DrivingStyle.StyleStatic = Difficulty.Directed ? StyleStatic : 0f;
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
    // Waves, not a stream: a failed wave of N ants is followed (after a long pause) by one of N + 20%; a won wave
    // lets the size fall back a little. Not saved (a loaded game starts again from the base size).
    float dirWaveSize, dirWaveGapUntil = -1f;
    const float DirWaveGrowth = 1.2f, DirWaveGapMin = 300f, DirWaveGapMax = 600f;

    // Player performance (0 = struggling, 1 = crushing the waves), learned from how the last waves went (ANT_DIRECTOR.md,
    // "Skill scaling"). A strong player gets the next wave sooner (gap x1 -> x0.5) and bigger (growth x1.1 -> x1.5 after a
    // failed wave); the attack budget, the relax phase and "stress pauses everything" still cap it. Not saved.
    public static bool SkillScaling = true;
    float dirPerf, dirWaveStress, dirWaveBaseHurt;
    public float Performance => dirPerf;
    const float PerfGapMulBest = 0.5f, PerfGapMulHurt = 1.3f, PerfGrowthMin = 1.1f, PerfGrowthMax = 1.5f, PerfSmooth = 0.6f;

    void DirectorWaveEnded(int launched, int outcome, int left = -1, bool breached = false, float seconds = 0f)
    {
        // How easily the wave went: share of the wave killed, less the damage taken meanwhile (truck stress, base damage); a breach spoils it.
        float killedFrac = launched > 0 && left >= 0 ? Mathf.Clamp01(1f - left / (float)launched) : (outcome < 0 ? 1f : 0f);
        float damage = Mathf.Clamp01(Mathf.Max(dirWaveStress, dirWaveBaseHurt));
        float ease = killedFrac * (1f - damage) * (breached ? 0.3f : 1f);
        if (launched > 0) dirPerf = Mathf.Lerp(dirPerf, ease, PerfSmooth);
        float perf = SkillScaling ? Mathf.Clamp01(dirPerf + 0.2f * Mathf.Clamp01(dirHillHeat)) : 0f;
        float sizeFrac = Mathf.Clamp01(launched / Mathf.Max(1f, (float)settings.RaidMax));
        float gapMul = SkillScaling ? Mathf.Lerp(1f, PerfGapMulBest, perf) * (1f + (PerfGapMulHurt - 1f) * damage * (1f - perf)) : 1f;
        float growth = SkillScaling ? Mathf.Lerp(PerfGrowthMin, PerfGrowthMax, perf) : DirWaveGrowth;
        float gap = Mathf.Lerp(DirWaveGapMin, DirWaveGapMax, sizeFrac) * gapMul;
        SessionLog.Event("wave", "size", launched, "outcome", outcome < 0 ? "failed" : outcome > 0 ? "won" : "other",
            "left", left, "breached", breached ? 1 : 0, "dur", (int)seconds, "killedFrac", killedFrac, "damage", damage, "ease", ease,
            "perf", perf, "gapMul", gapMul, "growth", growth, "gap", (int)gap);
        dirWaveStress = dirWaveBaseHurt = 0f;
        if (!Difficulty.Directed) return;
        EnterRelax(sizeFrac);
        float cap = Mathf.Max(settings.RaidBase, settings.RaidMax);
        if (outcome < 0) dirWaveSize = Mathf.Min(cap, Mathf.Max(launched, dirWaveSize) * growth);
        else if (outcome > 0) dirWaveSize = Mathf.Max(settings.RaidBase, launched * settings.RaidDecay);
        dirWaveGapUntil = GameTime + gap;
    }

    // Size of the next wave: the grown size after failures, never below what the hill itself would send.
    float DirectorWaveTarget(float hillTarget) => Mathf.Max(hillTarget, dirWaveSize);

    // Standard / Very easy: may a raid of this many ants set off now?
    bool DirectorAllowsRaid(int size)
    {
        if (dirRelaxing) return false;
        // The pause between waves; ants of a wave that is still gathering may keep joining it.
        if (GameTime < dirWaveGapUntil && musters.Count == 0) return false;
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

    // 0..1: effective DPS on a log scale (60%), HP incl. trailers (20%), armour incl. trailers and dozer (20%).
    static float RateTruck(TruckEntity truck)
    {
        if (truck == null) return 0f;
        float dps = TruckDps(truck);
        float dpsN = dps <= DirDpsLow ? 0f : Mathf.Clamp01(Mathf.Log(dps / DirDpsLow) / Mathf.Log(DirDpsHigh / DirDpsLow));
        float hp = truck.Stats != null ? truck.Stats.MaxHealth : 0f;
        float armor = truck.Armor != null ? Mathf.Clamp01(truck.Armor.CommittedTier / 4f) : 0f;
        var tr = truck.Trailers;
        if (tr != null && tr.Count > 0)
        {
            // Trailers soak hits for the truck: half their HP counts, their armour averages in.
            float trArmor = 0f;
            for (int i = 0; i < tr.Count; i++)
            {
                hp += 0.5f * TruckTrailers.MaxHealthOf(tr.KindOf(i), 0);   // own base only: the truck share of its max HP is already counted in 'hp'
                trArmor += Mathf.Clamp01(tr.ArmorOf(i) / (float)TruckTrailers.MaxArmor);
            }
            armor = (armor + trArmor) / (1 + tr.Count);
        }
        if (truck.Dozer != null) armor = Mathf.Clamp01(armor + 0.08f * truck.Dozer.Tier);
        float hpN = Mathf.Clamp01((hp - 100f) / 900f);
        return 0.6f * dpsN + 0.2f * hpN + 0.2f * armor;
    }

    // Sustained damage per second of every gun (truck + trailer mounts): cards, pellets, the gun's own
    // splash and piercing, the loaded ammo belt, and magazine reload pauses (rocket pods, MLRS).
    public static float TruckDps(TruckEntity truck)
    {
        float dps = 0f;
        var w = truck != null ? truck.Weapons : null;
        if (w == null) return 0f;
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
            int pellets = Mathf.Max(1, def.pellets);
            // Assets store cadence per firing unit; the mount shares one reload cycle.
            int barrels = def.FiringUnitCount;
            float gun = dmg * pellets * barrels * rate;
            if (truck.Stats != null) gun *= truck.Stats.ExpectedCritMultiplier;
            if (def.splashRadius > 0f) gun *= 1f + 0.35f * (1f - 0.5f * (1f - ProjectileSystem.BlastEdge(def.splashRadius))) * Mathf.Min(def.splashRadius, 10f);   // ants caught per burst, at the average blast strength (centre 100%, edge BlastEdge: 50% small .. 25% big blasts)
            gun *= 1f + def.piercingChance;
            // Ship cannon: the ball plows through up to pierceTargets ants (same weight as the piercing pack).
            if (def.pierceTargets > 1) gun *= 1f + 0.5f * def.pierceTargets;
            // Falloff (shotgun): about half-way between full damage and the far-range minimum is what a typical fight sees.
            if (def.HasFalloff) gun *= 0.5f * (1f + def.FalloffMin);
            if (def.magazine > 0 && rate > 0f)
            {
                float magazine = def.magazine * (truck.Stats != null ? truck.Stats.MagazineFactor : 1f);
                float reload = def.reloadTime / (truck.Stats != null ? truck.Stats.ReloadSpeed : 1f);
                float burst = magazine / (barrels * rate);
                gun *= burst / (burst + Mathf.Max(0f, reload));
            }
            gun *= BeltFactor(truck.Ammo, i, def, dmg, pellets);
            gun *= HandlingFactor(truck, def);
            dps += gun;
            // ZU-23 coaxial PKTs: their own belt and reload, plain damage.
            if (def.coaxCount > 0 && def.coaxRate > 0f)
            {
                float coax = def.coaxDamage * def.coaxRate * def.coaxCount;
                coax *= dmg / Mathf.Max(0.01f, def.damage);
                if (truck.Stats != null) coax *= truck.Stats.ExpectedCritMultiplier;
                float coaxBurst = def.coaxMagazine / (def.coaxRate * def.coaxCount);
                dps += coax * coaxBurst / (coaxBurst + Mathf.Max(0f, def.coaxReload));
            }
        }
        return dps + SkillDps(truck) + DozerDps(truck);
    }

    // Hit rate / crowd control of a gun: spread (up to -18%), slow turret (-10%..+10%), knockback (+15%),
    // guided rockets land far more of their damage (homing +20%, top-attack +30%).
    static float HandlingFactor(TruckEntity truck, WeaponDefinition def)
    {
        float spread = truck.Stats != null ? truck.Stats.GetWeapon(def, StatType.Spread) : def.EffectiveSpread;
        float turn = truck.Stats != null ? truck.Stats.GetWeapon(def, StatType.TurnSpeed) : def.TurnSpeed;
        float f = 1f - 0.015f * Mathf.Clamp(spread, 0f, 12f);
        f *= 0.9f + 0.2f * Mathf.Clamp01(turn / 90f);
        if (def.knockback > 0f) f *= 1f + 0.15f * Mathf.Clamp01(def.knockback / 10f);
        if (def.guidance == WeaponDefinition.Guidance.Homing) f *= 1.2f;
        else if (def.guidance == WeaponDefinition.Guidance.TopAttack) f *= 1.3f;
        return f;
    }

    // Owned damage skills as DPS averaged over their cooldown, with the area they hit (~4 ants in a nova, ~8 in the thunder).
    static float SkillDps(TruckEntity truck)
    {
        var sk = truck.Skills;
        if (sk == null) return 0f;
        float dps = 0f;
        if (sk.Owns(SkillType.Thunder))
        {
            float cd = sk.CooldownTotal(SkillType.Thunder);
            if (cd > 0f) dps += sk.ThunderDamage * 8f / cd;
        }
        if (sk.Owns(SkillType.Caltrops))
        {
            float cd = sk.CooldownTotal(SkillType.Caltrops);
            if (cd > 0f) dps += SkillInfo.CaltropsDps * sk.CaltropsDamageFactor * sk.CaltropsSeconds * 3f * (SkillInfo.CaltropsPatchLife / SkillInfo.CaltropsSpacing) / cd * 0.25f;
        }
        if (sk.Owns(SkillType.FireNova))
        {
            float cd = sk.CooldownTotal(SkillType.FireNova);
            if (cd > 0f) dps += SkillInfo.FireNovaDps * sk.FireNovaDamageFactor * sk.FireNovaSeconds * 4f / cd;
        }
        if (sk.Owns(SkillType.FrostNova))
        {
            float cd = sk.CooldownTotal(SkillType.FrostNova);   // stun + slow is worth about 40 DPS of control while it lasts
            if (cd > 0f) dps += 40f * (SkillInfo.FrostStun + SkillInfo.FrostSlow) * sk.FrostFactor / cd;
        }
        return dps;
    }

    // Ram bars / blades: a sustained ram is worth a few hundred DPS-equivalents at tier 3 (damage x1.6..4 over the plain hull ram).
    static float DozerDps(TruckEntity truck)
    {
        int tier = truck.Dozer != null ? truck.Dozer.Tier : 0;
        return tier <= 0 ? 0f : 12f * TruckDozer.DamageMul[Mathf.Clamp(tier, 0, 3)];
    }

    // Barrels of a weapon model (its _Muzzle_ nodes), cached; 1 when the model is missing.
    static readonly System.Collections.Generic.Dictionary<WeaponDefinition, int> barrelCache = new System.Collections.Generic.Dictionary<WeaponDefinition, int>();
    static int BarrelsOf(WeaponDefinition def)
    {
        if (def == null || def.model == null) return 1;
        if (barrelCache.TryGetValue(def, out int n)) return n;
        n = 0;
        foreach (var t in def.model.GetComponentsInChildren<Transform>(true)) if (t.name.Contains("_Muzzle_")) n++;
        n = Mathf.Max(1, n);
        barrelCache[def] = n;
        return n;
    }

    // Average damage factor of the 4 belt slots of a mount.
    static float BeltFactor(TruckAmmo ammo, int mount, WeaponDefinition def, float dmg, int pellets)
    {
        if (ammo == null) return 1f;
        float sum = 0f;
        for (int s = 0; s < AmmoInfo.BeltSlots; s++)
            sum += AmmoFactor(ammo.Effective(mount, s), def, dmg, pellets);
        return sum / AmmoInfo.BeltSlots;
    }

    static float AmmoFactor(AmmoType t, WeaponDefinition def, float dmg, int pellets)
    {
        if (!def.Accepts(t)) return 1f;
        float hit = Mathf.Max(1f, dmg);
        switch (t)
        {
            case AmmoType.Explosive:
                return def.splashRadius > 0f ? 1f : 1f + 0.6f * AmmoInfo.ExplosiveBlastFactor * (pellets > 1 ? AmmoInfo.ExplosivePelletFactor : 1f);
            case AmmoType.Piercing: return 1f + 0.5f * AmmoInfo.PierceTargets;
            // Damage over time: one stack's worth per hit (flat base + a share of the hit), so it is worth a lot on light guns and little on cannons.
            case AmmoType.Poison: return 1f + Mathf.Min(1.5f, (AmmoInfo.PoisonDps + AmmoInfo.PoisonWeaponShare * hit) * AmmoInfo.PoisonSeconds / (hit * pellets));
            case AmmoType.Fire: return 1f + Mathf.Min(1.5f, (AmmoInfo.FireDps + AmmoInfo.FireWeaponShare * hit) * AmmoInfo.FireSeconds / (hit * pellets));
            case AmmoType.Electric: return 1f + 0.6f * AmmoInfo.ElectricChainTotal();
            case AmmoType.Frozen: return 1.15f;
            default: return 1f;
        }
    }

    // One-word ant mood for the F6 readout, from the director's pressure (and the relax phase).
    public string DirectorMood()
    {
        if (!Difficulty.Directed) return "HARDCORE TIMERS";
        if (dirRelaxing) return "RELAXED";
        float p = Pressure;
        return p < 0.20f ? "CALM" : p < 0.40f ? "NORMAL" : p < 0.60f ? "ALERT" : p < 0.80f ? "ANGRY" : p < 0.95f ? "VERY ANGRY" : "FURIOUS";
    }

    public string DirectorReport() =>
        !Difficulty.Directed ? "director: off (Hardcore timers)" :
        $"ants: {DirectorMood()}\n" +
        $"director: pressure {Pressure:0.00} (stress {Stress:0.00}, dominance {Dominance:0.00}, truck {dirRating:0.00}/peak {dirPeakRating:0.00}), " +
        $"attackers {dirAttackers}/{dirBudget:0}, {(dirRelaxing ? $"RELAX {Mathf.Max(0f, dirRelaxUntil - GameTime):0} s" : "active")}, " +
        $"{(dirProvoked ? "provoked" : "not provoked")}{(EvolutionHeld ? ", evolution held" : "")}, POI infested {TownSystem.InfestedShare:0.00}\n" +
        $"behaviour: camping {dirCamp:0.00}, fast {StyleFast:0.00} (speed {dirSpeedAvg:0} m/s, ram {dirRamShare * 100f:0}%), static {dirStill:0.00}, night {dirNight:0.00} (x{NightMul:0.00}), truck dps {TruckDps(GameManager.Instance != null ? GameManager.Instance.LocalTruck : null):0}";

    void SaveDirector(AntWorldSave save)
    {
        save.directorProvoked = dirProvoked;
        save.directorPeakRating = dirPeakRating;
    }

    void LoadDirector(AntWorldSave save)
    {
        dirProvoked = save.directorProvoked;
        dirPeakRating = Mathf.Clamp01(save.directorPeakRating);
    }

    // Debug.
    public void DebugDirectorStress(float add) { dirTruckHurt += add; }
    public void DebugDirectorRelax(bool on) { if (on) EnterRelax(1f); else { dirRelaxing = false; dirRelaxUntil = -1f; } }
    public void DebugProvoke() => dirProvoked = true;
}
