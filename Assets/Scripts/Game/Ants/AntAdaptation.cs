using UnityEngine;

// Counter-mutations (Docs/Design/ANT_DIRECTOR.md): the ants adapt to the damage type the player
// leans on. Damage dealt by trucks is sorted into kinds; a slow running share per kind drives an
// adaptation level 0..1 per kind. Adaptation gives a resistance to that kind (stronger at higher
// evolution tiers), more elites, and elites that tend to roll the affix that answers that kind.
// Mixing damage types keeps every share low, so nothing adapts. Saved in AntWorldSave.
public static class AntAdaptation
{
    public enum DamageKind { Kinetic, Explosive, Fire, Poison, Electric, Ram }
    public const int KindCount = 6;

    public static readonly string[] names = { "пулям", "взрывам", "огню", "яду", "электричеству", "тарану" };

    // Tuning.
    const float ShareHalfLife = 360f;     // s: damage older than this counts half in the share
    const float ShareFloor = 0.35f;       // a kind below this share of the damage does not adapt
    const float MinTotal = 1500f;         // no adaptation before this much (decayed) damage was dealt
    const float RiseTime = 600f;          // s from 0 to full adaptation at a 100% share
    const float FallTime = 900f;          // s from full back to 0 once the player stops using it
    const float ResistBase = 0.15f, ResistPerTier = 0.05f;   // full adaptation: -15% damage at tier 0, -35% at tier 4
    const float EliteBonus = 0.6f;        // elite chance x(1 + this * max adaptation)
    const float CounterPick = 0.6f;       // chance per affix roll to take the counter affix (x adaptation)

    static readonly float[] pending = new float[KindCount];   // damage since the last tick
    static readonly float[] total = new float[KindCount];     // decayed damage per kind (saved)
    static readonly float[] adapt = new float[KindCount];     // 0..1 (saved)
    static readonly int[] announced = new int[KindCount];     // last announced step 0..3 (not saved: re-derived)

    public static float Adapt(DamageKind k) => adapt[(int)k];

    public static float Share(DamageKind k)
    {
        float sum = 0f;
        for (int i = 0; i < KindCount; i++) sum += total[i];
        return sum > 0f ? total[(int)k] / sum : 0f;
    }

    public static float MaxAdapt
    {
        get { float m = 0f; for (int i = 0; i < KindCount; i++) m = Mathf.Max(m, adapt[i]); return m; }
    }

    public static DamageKind KindOf(bool explosive, bool ram, DamageNumbersFx.Kind context)
    {
        if (ram) return DamageKind.Ram;
        if (explosive || context == DamageNumbersFx.Kind.Explosion) return DamageKind.Explosive;
        switch (context)
        {
            case DamageNumbersFx.Kind.Fire: return DamageKind.Fire;
            case DamageNumbersFx.Kind.Poison: return DamageKind.Poison;
            case DamageNumbersFx.Kind.Electric: return DamageKind.Electric;
            default: return DamageKind.Kinetic;
        }
    }

    public static void Record(DamageKind k, float amount)
    {
        if (amount <= 0f) return;
        pending[(int)k] += amount;
        recentAll += amount;
        if (k == DamageKind.Ram) recentRam += amount;
    }

    // Damage dealt since the director last asked (driving style: ram share, fighting or not).
    static float recentRam, recentAll;
    public static void TakeRecent(out float ram, out float all)
    {
        ram = recentRam; all = recentAll;
        recentRam = recentAll = 0f;
    }

    // Driving style from the director (0..1): fast roaming / ramming, or standing off in one spot.
    // Elites answer it: Berserker / Exploder catch a fast truck; Burrower / AcidBlood punish a parked one.
    public static float StyleFast, StyleStatic;
    const float StylePick = 0.35f;

    static EliteAffix StyleAffix(System.Random rng)
    {
        float fast = StyleFast, still = StyleStatic;
        if (rng.NextDouble() >= StylePick * Mathf.Max(fast, still)) return EliteAffix.None;
        bool pickFast = rng.NextDouble() * (fast + still) < fast;
        if (pickFast) return rng.Next(2) == 0 ? EliteAffix.Berserker : EliteAffix.Exploder;
        return rng.Next(2) == 0 ? EliteAffix.Burrower : EliteAffix.AcidBlood;
    }

    public static float ResistMul(DamageKind k)
    {
        float a = adapt[(int)k];
        if (a <= 0f) return 1f;
        return 1f - (ResistBase + ResistPerTier * Evolution.Tier) * a;
    }

    public static float EliteChanceMul => 1f + EliteBonus * MaxAdapt;

    // Affix answering a kind: kinetic -> armour, explosive -> shield / burrow, fire & poison -> regeneration,
    // electric -> shield, ram -> spikes.
    static EliteAffix Counter(DamageKind k, System.Random rng)
    {
        switch (k)
        {
            case DamageKind.Kinetic: return EliteAffix.Armored;
            case DamageKind.Explosive: return rng.Next(2) == 0 ? EliteAffix.Shielded : EliteAffix.Burrower;
            case DamageKind.Fire:
            case DamageKind.Poison: return EliteAffix.Regenerating;
            case DamageKind.Electric: return EliteAffix.Shielded;
            default: return EliteAffix.Spiked;
        }
    }

    // One affix roll: the counter affix of a random adapted kind (weighted by adaptation), or None (= uniform roll).
    public static EliteAffix CounterAffix(System.Random rng)
    {
        var style = StyleAffix(rng);
        if (style != EliteAffix.None) return style;
        float sum = 0f;
        for (int i = 0; i < KindCount; i++) sum += adapt[i];
        if (sum <= 0f) return EliteAffix.None;
        if (rng.NextDouble() >= CounterPick * MaxAdapt) return EliteAffix.None;
        float pick = (float)rng.NextDouble() * sum;
        for (int i = 0; i < KindCount; i++)
        {
            pick -= adapt[i];
            if (pick <= 0f) return Counter((DamageKind)i, rng);
        }
        return Counter((DamageKind)(KindCount - 1), rng);
    }

    // Ram adaptation: more shield ants march with raids.
    public static float RaidShieldBonus => 0.5f * adapt[(int)DamageKind.Ram];

    // Sim tick (AnthillSystem director). hold = the director holds evolution: adaptation does not rise.
    public static void Tick(float dt, bool hold)
    {
        float decay = Mathf.Pow(0.5f, dt / ShareHalfLife);
        float sum = 0f;
        for (int i = 0; i < KindCount; i++)
        {
            total[i] = total[i] * decay + pending[i];
            pending[i] = 0f;
            sum += total[i];
        }
        for (int i = 0; i < KindCount; i++)
        {
            float share = sum > 0f ? total[i] / sum : 0f;
            float target = sum >= MinTotal ? Mathf.Clamp01((share - ShareFloor) / (1f - ShareFloor)) : 0f;
            if (target > adapt[i]) { if (!hold) adapt[i] = Mathf.Min(target, adapt[i] + dt / RiseTime); }
            else adapt[i] = Mathf.Max(target, adapt[i] - dt / FallTime);
            Announce(i);
        }
    }

    static void Announce(int i)
    {
        int step = adapt[i] >= 0.95f ? 3 : adapt[i] >= 0.6f ? 2 : adapt[i] >= 0.3f ? 1 : 0;
        if (step == announced[i]) return;
        bool up = step > announced[i];
        announced[i] = step;
        var ui = GameManager.Instance != null ? GameManager.Instance.ui : null;
        if (ui == null) return;
        if (up) ui.ShowToast(step >= 3 ? $"Муравьи почти невосприимчивы к {names[i]}" : $"Муравьи привыкают к {names[i]}");
        else if (step == 0) ui.ShowToast($"Муравьи теряют стойкость к {names[i]}");
    }

    public static void Reset()
    {
        for (int i = 0; i < KindCount; i++) pending[i] = total[i] = adapt[i] = 0f;
        for (int i = 0; i < KindCount; i++) announced[i] = 0;
        recentRam = recentAll = 0f;
        StyleFast = StyleStatic = 0f;
    }

    public static float[] SaveAdapt() => (float[])adapt.Clone();
    public static float[] SaveTotals() => (float[])total.Clone();

    public static void Load(float[] a, float[] t)
    {
        Reset();
        for (int i = 0; i < KindCount; i++)
        {
            if (a != null && i < a.Length) adapt[i] = Mathf.Clamp01(a[i]);
            if (t != null && i < t.Length) total[i] = Mathf.Max(0f, t[i]);
            announced[i] = adapt[i] >= 0.95f ? 3 : adapt[i] >= 0.6f ? 2 : adapt[i] >= 0.3f ? 1 : 0;   // no toast for old news
        }
    }

    public static string Report()
    {
        var sb = new System.Text.StringBuilder("adapt:");
        for (int i = 0; i < KindCount; i++)
            sb.Append($" {(DamageKind)i} {Share((DamageKind)i) * 100f:0}%/{adapt[i]:0.00}");
        return sb.ToString();
    }

    // Debug: set every kind's adaptation (e.g. to see the toasts / resistances).
    public static void DebugSet(DamageKind k, float value) => adapt[(int)k] = Mathf.Clamp01(value);
}
