using UnityEngine;

// Mega evolution (Docs/Design/HILL_MEGA_EVOLUTION.md). A hill the player leaves alone ripens into a mega
// hive: Tier I / II / III = Brute / Titan / Horror hive (big -> bigger -> enormous). The tier is capped by
// the global ant evolution stage (Evolution.Tier) and by the hill level (3 / 6 / 9). A mega hive chains up
// without the level rule, but needs the stage and a quiet spell again. "Disturbed" = a player truck within
// megaDisturbRadius, damage to the hill, or a killed ant of its own (Anthill.quiet, saved).
public partial class AnthillSystem
{
    const float MegaStep = 5f;      // seconds between quiet updates
    const int MegaChecksPerStep = 2; // eligibility roll every this many steps (10 s)
    float megaTimer;
    int megaSteps;
    float megaCooldown;

    void ResetMega()
    {
        megaTimer = 0f;
        megaSteps = 0;
        // Also give restored worlds a grace period; reloading must not bypass the global pause.
        megaCooldown = settings != null ? settings.MegaInterval : 180f;
    }

    public static int MegaTierOf(Anthill h) => h.abomination ? h.giantKind + 1 : 0;

    // The tier the hill may reach now (0 = none): the lower of the evolution stage and what its level allows.
    int MegaTargetTier(Anthill h)
    {
        int stage = Mathf.Clamp(Evolution.Tier - 2, 0, 3);
        if (h.abomination) return stage;
        int byLevel = 0;
        for (int tier = 1; tier <= 3; tier++) if (h.level >= settings.MegaMinLevel(tier)) byLevel = tier;
        return Mathf.Min(stage, byLevel);
    }

    public int MegaCount(int tier)
    {
        int n = 0;
        for (int i = 0; i < anthills.Count; i++)
            if (!anthills[i].IsRuins && anthills[i].abomination && anthills[i].giantKind == tier - 1) n++;
        return n;
    }

    void UpdateMega(float t)
    {
        if (!settings.megaEnabled) return;
        megaCooldown = Mathf.Max(0f, megaCooldown - t);
        // Mutations in progress (every sim tick).
        for (int i = anthills.Count - 1; i >= 0; i--)
        {
            var h = anthills[i];
            if (h.morphTier <= 0) continue;
            if (h.IsRuins) { h.morphTier = 0; h.view.EndMorph(); continue; }
            h.morphTimer -= t;
            if (h.morphTimer <= 0f) FinishMorph(h);
        }
        megaTimer += t;
        if (megaTimer < MegaStep) return;
        float step = megaTimer;
        megaTimer = 0f;
        bool roll = ++megaSteps % MegaChecksPerStep == 0;

        var trucks = TruckEntity.All;
        float r2 = settings.megaDisturbRadius * settings.megaDisturbRadius;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.IsRuins || h.morphTier > 0) continue;
            bool near = false;
            for (int k = 0; k < trucks.Count && !near; k++)
            {
                var tr = trucks[k];
                if (tr == null || tr.IgnoredByAnts) continue;
                Vector3 d = tr.transform.position - h.position;
                near = d.x * d.x + d.z * d.z < r2;
            }
            if (near || h.aggro || Evolution.Tier < 3) h.quiet = 0f;
            else h.quiet += step;
            // Not while the director holds evolution (player under stress, ANT_DIRECTOR.md).
            if (roll && h.quiet >= settings.megaQuietSeconds && h.hasQueen && !EvolutionHeld) TryMegaEvolve(h);
        }
    }

    void TryMegaEvolve(Anthill h)
    {
        int current = MegaTierOf(h);
        if (megaCooldown > 0f) return;
        if (!MegaPlaceOk(h)) return;
        // Always grow one tier at a time, even when the world already unlocked later giants.
        for (int tier = Mathf.Min(MegaTargetTier(h), current + 1); tier > current; tier--)
        {
            int reserved = MegaCount(tier);
            for (int i = 0; i < anthills.Count; i++)
                if (!anthills[i].IsRuins && anthills[i].morphTier == tier) reserved++;
            if (reserved >= settings.MegaMax(tier)) continue;
            if (!MegaRoom(h, tier)) continue;
            if (Range(0f, 1f) > settings.MegaChance) return;
            StartMorph(h, tier);
            megaCooldown = settings.MegaInterval;
            return;
        }
    }

    // Where a mega hive may rise: never the centre (black) zone; the middle zone only after the edge holds megaEdgeFirst
    // of them; and ordinary hills of the zone next inwards must stand between it and the base (layers of standard hills).
    bool MegaPlaceOk(Anthill h)
    {
        if (!BandsOn) return true;
        int b = BandOf(h.position);
        if (b <= 0) return false;
        if (b < BandCount - 1)
        {
            int edgeMega = 0;
            for (int i = 0; i < anthills.Count; i++)
                if (!anthills[i].IsRuins && anthills[i].abomination && BandOf(anthills[i].position) == BandCount - 1) edgeMega++;
            if (edgeMega < settings.megaEdgeFirst) return false;
        }
        Vector3 v = h.position - BaseCenter;
        float bearing = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        int cover = 0;
        for (int i = 0; i < anthills.Count; i++)
        {
            var o = anthills[i];
            if (o.IsRuins || o.abomination || BandOf(o.position) != b - 1) continue;
            Vector3 w = o.position - BaseCenter;
            if (Mathf.Abs(Mathf.DeltaAngle(bearing, Mathf.Atan2(w.x, w.z) * Mathf.Rad2Deg)) <= settings.megaCoverArc) cover++;
        }
        return cover >= settings.megaCoverHills;
    }

    // Other MEGA hives are never eaten: no living one within the share of the hive's diameter the hill needs.
    // Ordinary hills in the way are consumed when the hive appears (ConsumeNeighbours).
    bool MegaRoom(Anthill h, int tier)
    {
        float need = Mathf.Max(h.radius, settings.Hive(tier - 1).Diameter * settings.MegaRoom);
        for (int i = 0; i < anthills.Count; i++)
        {
            var o = anthills[i];
            if (o == h || o.IsRuins || (!o.abomination && o.morphTier <= 0)) continue;
            float dx = o.position.x - h.position.x, dz = o.position.z - h.position.z;
            float otherRadius = o.morphTier > 0 ? Mathf.Max(o.radius, settings.Hive(o.morphTier - 1).Diameter * 0.5f) : o.radius;
            float d = need + otherRadius;
            if (dx * dx + dz * dz < d * d) return false;
        }
        return true;
    }

    // The mutation starts: the hill shakes for megaMorphSeconds, then FinishMorph.
    void StartMorph(Anthill h, int tier)
    {
        h.morphTier = tier;
        h.morphTimer = settings.MegaMorph;
        h.view.BeginMorph(h.morphTimer);
    }

    void FinishMorph(Anthill h)
    {
        int tier = h.morphTier;
        h.morphTier = 0;
        h.view.EndMorph();
        ConsumeNeighbours(h, tier);
        EvolveHill(h, tier);
        h.view.PlayPop(2.5f);
        float size = h.radius * 2f;
        ImpactFx.Puff(h.position, size * 0.25f, new Color(0.45f, 0.35f, 0.28f, 0.85f), 24, 8f, 3f, 7f);
        StructureViews.Burst(h.position, h.radius * 0.6f, h.view.RuinsMaterial(), 30);
        var g = GameManager.Instance;
        if (g != null && g.ui != null)
            g.ui.ShowToast($"Холм мутировал в улей {(tier == 1 ? "I" : tier == 2 ? "II" : "III")} уровня, в {FlatDistance(h.position, BaseCenter):0} м от базы");
    }

    // Ordinary hills whose dome reaches into the new hive are eaten: their supplies and workers feed the hive, the
    // hill falls to ruins (no kill, no reward). Mega hives stay (MegaRoom keeps them away).
    void ConsumeNeighbours(Anthill h, int tier)
    {
        float reach = settings.Hive(tier - 1).Diameter * 0.5f * settings.MegaConsume;
        for (int i = anthills.Count - 1; i >= 0; i--)
        {
            var o = anthills[i];
            if (o == h || o.IsRuins || o.abomination || o.morphTier > 0) continue;
            float dx = o.position.x - h.position.x, dz = o.position.z - h.position.z;
            float d = reach + o.radius;
            if (dx * dx + dz * dz >= d * d) continue;
            h.food = Mathf.Min(h.food + o.food, FoodCap(h));
            h.counts[(int)AntRoleType.Worker] += o.counts[(int)AntRoleType.Worker];
            o.counts[(int)AntRoleType.Worker] = 0;
            for (int k = o.ants.Count - 1; k >= 0; k--)
                if (o.ants[k].Role == AntRoleType.Worker) ants.AssignGroup(o.ants[k], h, o.ants[k].position - h.position);
            o.health = 0f;
            o.state = AnthillState.Ruins;
            o.ruinsTimer = 3f;
            o.queenReady = false;
            o.queenProgress = o.levelProgress = 0f;
            o.queenOut = o.queenReturning = false;
            if (o.queenAnt != null) { ants.Despawn(o.queenAnt); o.queenAnt = null; }
            o.hasQueen = false;
            o.queenHealth = 0f;
            UpdateAnthillState(o);
            StructureViews.Burst(o.position, o.radius, o.view.RuinsMaterial(), 20);
        }
    }

    // The hill turns into the mega hive of this tier: new model, size, stats and giants.
    void EvolveHill(Anthill h, int tier)
    {
        h.abomination = true;
        h.giants = true;
        h.giantKind = Mathf.Clamp(tier - 1, 0, settings.HiveVariants - 1);
        h.quiet = 0f;
        h.moundMask = 0;
        h.moundProgress = 0f;
        h.levelProgress = 0f;
        h.view.SetAbomination(true);
        SetAnthillLevel(h, h.level);
        h.view.transform.position = SunkViewPosition(h.position, 22f);
        UpdateColonies();
        HillEvolved?.Invoke(h, tier);
    }

    public event System.Action<Anthill, int> HillEvolved;

    // Debug: the hill starts mutating into a mega hive of this tier (no conditions; the animation plays).
    public void DebugEvolve(Anthill h, int tier)
    {
        if (h == null || h.IsRuins || h.morphTier > 0 || tier < 1 || tier > 3) return;
        StartMorph(h, tier);
    }

    // Debug: the living hill nearest to 'pos' evolves one tier up (to Tier I when it is an ordinary hill; Tier III is the top).
    public void DebugEvolveNearest(Vector3 pos)
    {
        Anthill best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.IsRuins || MegaTierOf(h) >= 3) continue;
            float d = FlatDistance(pos, h.position);
            if (d < bestDist) { bestDist = d; best = h; }
        }
        if (best != null) DebugEvolve(best, MegaTierOf(best) + 1);
    }

    // Debug: the requirements for this hill's next mega tier and what is met (one line per requirement).
    public string MegaRequirements(Anthill h)
    {
        int cur = MegaTierOf(h), next = cur + 1;
        if (h.IsRuins) return "  мега-эволюция: руины\n";
        if (cur >= 3) return "  мега-эволюция: максимальный тир III\n";
        if (h.morphTier > 0) return $"  мега-эволюция: мутирует в тир {h.morphTier}, {h.morphTimer:0.0} с\n";
        string Ok(bool v) => v ? "да" : "НЕТ";
        int stage = Evolution.Tier;
        var sb = new System.Text.StringBuilder();
        sb.Append($"  мега-эволюция в тир {next}:\n");
        sb.Append($"    стадия эволюции {stage} (нужна {next + 2}): {Ok(stage >= next + 2)}\n");
        sb.Append($"    общая пауза мутаций: {megaCooldown:0} с\n");
        if (!h.abomination)
            sb.Append($"    уровень холма {h.level} (нужен {settings.MegaMinLevel(next)}): {Ok(h.level >= settings.MegaMinLevel(next))}\n");
        sb.Append($"    тишина {h.quiet:0}/{settings.megaQuietSeconds:0} с: {Ok(h.quiet >= settings.megaQuietSeconds)}\n");
        sb.Append($"    королева: {Ok(h.hasQueen)}\n");
        sb.Append($"    мест в тире {MegaCount(next)}/{settings.MegaMax(next)}: {Ok(MegaCount(next) < settings.MegaMax(next))}, место вокруг: {Ok(MegaRoom(h, next))}\n");
        sb.Append($"    бросок {settings.MegaChance:P0} каждые {MegaStep * MegaChecksPerStep:0} с\n");
        return sb.ToString();
    }

    public int MegaEligibleCount()
    {
        int n = 0;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (!h.IsRuins && h.hasQueen && h.quiet >= settings.megaQuietSeconds && MegaTargetTier(h) > MegaTierOf(h)) n++;
        }
        return n;
    }
}
