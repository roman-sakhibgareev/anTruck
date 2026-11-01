using UnityEngine;

// Brood waves (Docs/Design/BROOD_WAVES.md). A hill that is fought over does not drip an ant every
// productionInterval: once its home guard is down below one wave it rests broodWaveRest seconds,
// then lays a whole wave of soldiers at once. Wave ants cost broodSiegeCostMult times their food,
// so a raided hill visibly runs dry (the brood bar under its health bar, GameUI.UpdateHillBars).
// The queen has a brood of her own (queenBroodBase + per level), apart from the hill's food: what
// she squirts out on the field (AntManager.QueenLayDefenders) comes from it, and it grows back
// slowly while she is inside. Hives (abomination) keep the old laying.
public partial class AnthillSystem
{
    public bool UsesBroodWaves(Anthill h) => settings.broodWaves && settings.foodEconomy && !h.abomination;

    public bool FoughtOver(Anthill h) => h.aggro || Time.time - h.lastHurt < settings.broodSiegeMemory;

    float WaveSoldierCost => AntFoodCost(false) * settings.broodSiegeCostMult;

    int WaveSize(Anthill h) => Mathf.Max(1, settings.broodWaveSize + Mathf.FloorToInt(settings.broodWaveSizePerLevel * (h.level - 1)));

    float WaveRest(Anthill h) => Mathf.Max(settings.broodWaveRestMin, settings.broodWaveRest + settings.broodWaveRestPerLevel * (h.level - 1));

    // Soldiers the store can still pay for under fire.
    public int BroodLeft(Anthill h) => Mathf.FloorToInt(h.food / Mathf.Max(0.01f, WaveSoldierCost));

    // Seconds to the next wave, or -1 when none is coming (not fought over, guard still up, or broke).
    public float BroodWaveIn(Anthill h)
    {
        if (!UsesBroodWaves(h) || !h.hasQueen || h.queenFleeing || !FoughtOver(h) || BroodLeft(h) <= 0) return -1f;
        if (h.Soldiers >= WaveSize(h)) return -1f;
        return Mathf.Max(0f, WaveRest(h) - h.broodTimer);
    }

    // Called from Produce: true = the hill is fought over and waves replace the normal laying.
    bool UpdateBroodWaves(Anthill h, float t)
    {
        if (!UsesBroodWaves(h) || !FoughtOver(h))
        {
            h.broodTimer = 0f;
            return false;
        }
        var level = LevelOf(h);
        int size = WaveSize(h);
        // The rest only runs once the guard at home is thinner than a wave.
        if (h.Soldiers >= size) { h.broodTimer = 0f; return true; }
        h.broodTimer += t;
        if (h.broodTimer < WaveRest(h)) return true;
        h.broodTimer = 0f;

        if (h.tier < Evolution.Tier) SetAnthillTier(h, Evolution.Tier);
        float cost = WaveSoldierCost;
        for (int i = 0; i < size; i++)
        {
            if (h.TotalSoldiers >= level.soldierCap) break;
            if (!TryPayFood(h, cost)) break;
            h.counts[(int)AntRoleType.Soldier]++;
            if (h.guardSoldiers < level.guardLimit) h.guardSoldiers++;
        }
        return true;
    }

    // ---------- The queen's own brood ----------

    public int QueenBroodMax(Anthill h) => settings.queenBroodBase + Mathf.FloorToInt(settings.queenBroodPerLevel * (h.level - 1));

    public int QueenBroodLeft(Anthill h) => Mathf.Max(0, QueenBroodMax(h) - Mathf.CeilToInt(h.queenLaid));

    // The queen on the field squirting soldiers out (AntManager.QueenLayDefenders): up to what is left of her own brood.
    public int PayQueenSoldiers(Anthill h, int wanted)
    {
        int n = Mathf.Min(wanted, QueenBroodLeft(h));
        h.queenLaid += n;
        return n;
    }

    // Inside and not fought over: her brood grows back.
    void RegrowQueenBrood(Anthill h, float t)
    {
        if (h.queenLaid > 0f && !FoughtOver(h)) h.queenLaid = Mathf.Max(0f, h.queenLaid - settings.queenBroodRegen * t);
    }
}
