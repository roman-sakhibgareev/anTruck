using System.Collections.Generic;
using UnityEngine;

public partial class AntManager
{
    // Poison / fire ammo: +1 stack (max AmmoInfo.MaxStacks), the duration restarts.
    public void ApplyStatus(Ant a, AmmoType type, int sourceId, float hitDamage = 0f)
    {
        if (!a.alive) return;
        a.dotSource = sourceId;
        // Damage per stack = a flat base + a share of the hit that applied it (hitDamage already includes the weapon's
        // damage cards / level bonus); the difficulty bonus is applied per tick inside Damage(). The duration multiplier
        // is the hook for the future "DoT duration" card.
        float seconds = ShooterDotDuration(sourceId);
        if (type == AmmoType.Poison)
        {
            CaptureDotSource(ref a.poisonLogKind, ref a.poisonLogId);
            a.poisonStacks = Mathf.Min(AmmoInfo.MaxStacks, a.poisonStacks + 1);
            a.poisonUntil = Time.time + AmmoInfo.PoisonSeconds * seconds;
            a.poisonStackDps = Mathf.Max(a.poisonStackDps, AmmoInfo.PoisonDps + AmmoInfo.PoisonWeaponShare * hitDamage);
        }
        else if (type == AmmoType.Fire)
        {
            CaptureDotSource(ref a.fireLogKind, ref a.fireLogId);
            a.fireStacks = Mathf.Min(AmmoInfo.MaxStacks, a.fireStacks + 1);
            a.fireUntil = Time.time + AmmoInfo.FireSeconds * seconds;
            a.fireStackDps = Mathf.Max(a.fireStackDps, AmmoInfo.FireDps + AmmoInfo.FireWeaponShare * hitDamage);
            AmmoVfx.Burn(a);
        }
        else if (type == AmmoType.Frozen) { a.slowUntil = Time.time + AmmoInfo.FrozenSeconds; AmmoVfx.Chill(a); return; }
        else return;
        // The first tick lands on the next frame (poison and fire alike), later hits just feed the running tick.
        if (a.dotTick <= 0f) a.dotTick = 0.0001f;
    }

    static void CaptureDotSource(ref string kind, ref string id)
    {
        string nextKind = SessionLog.SourceKind ?? "status", nextId = SessionLog.SourceId ?? "unknown";
        if (kind == null) { kind = nextKind; id = nextId; }
        else if (kind != nextKind || id != nextId) { kind = "status"; id = "mixed"; }
    }

    static float ShooterDotDuration(int sourceId)
    {
        var truck = sourceId != 0 ? TruckEntity.Find(sourceId) : null;
        return truck != null && truck.Ammo != null ? truck.Ammo.DotDurationMultiplier : 1f;
    }

    // Truck skills (SkillSystem): bleeding damage over time, stun, daze and frost slow. Each only ever extends.
    public void ApplyBleed(Ant a, float seconds, int sourceId)
    {
        if (!a.alive) return;
        a.bleedSource = sourceId;
        a.bleedUntil = Mathf.Max(a.bleedUntil, Time.time + seconds);
    }

    // Fire nova: one burning stack (the fire-ammo DoT) for 'seconds', damage times 'scale'.
    public void ApplyBurn(Ant a, float seconds, float scale, int sourceId)
    {
        if (!a.alive) return;
        a.dotSource = sourceId;
        CaptureDotSource(ref a.fireLogKind, ref a.fireLogId);
        a.fireStacks = Mathf.Max(a.fireStacks, 1);
        a.fireUntil = Mathf.Max(a.fireUntil, Time.time + seconds);
        a.fireStackDps = Mathf.Max(a.fireStackDps, AmmoInfo.FireDps * scale);
        AmmoVfx.Burn(a);
        if (a.dotTick <= 0f) a.dotTick = 0.0001f;
    }

    public void ApplyStun(Ant a, float seconds)
    {
        if (!a.alive || a.role.type == AntRoleType.Shield) return;
        a.stunUntil = Mathf.Max(a.stunUntil, Time.time + seconds);
        a.moveSpeed = 0f;
        if (a.actionTimer > 0f) a.actionTimer = 0f;
    }

    public void ApplyDaze(Ant a, float seconds)
    {
        if (a.alive) a.dazeUntil = Mathf.Max(a.dazeUntil, Time.time + seconds);
    }

    public void ApplySlow(Ant a, float seconds)
    {
        if (a.alive) a.slowUntil = Mathf.Max(a.slowUntil, Time.time + seconds);
    }

    // Electric ammo: the hit ant already took the round as electric damage; from it the charge jumps to the nearest ant
    // not yet hit, up to ElectricArcTargets times, each jump ElectricArcFactor of the previous one (chain lightning).
    public void Shock(Ant a, float damage, int sourceId)
    {
        if (!a.alive) return;
        AmmoVfx.Spark(a.AimPoint, 8);
        // Shared scratch lists (a nested Shock from inside Damage gets its own), no closures: this runs per electric hit.
        bool outer = !shocking;
        var near = outer ? shockScratch : new List<Ant>();
        var visited = outer ? shockVisited : new List<Ant>();
        visited.Clear();
        visited.Add(a);
        Ant from = a;
        float dmg = damage;
        shocking = true;
        try
        {
            for (int jump = 0; jump < AmmoInfo.ElectricArcTargets; jump++)
            {
                near.Clear();
                QueryRadius(from.position, AmmoInfo.ElectricArcRadius, near);
                Ant best = null;
                float bestSqr = float.MaxValue;
                for (int i = 0; i < near.Count; i++)
                {
                    var c = near[i];
                    if (!c.alive || visited.Contains(c)) continue;
                    float d = (c.position - from.position).sqrMagnitude;
                    if (d < bestSqr) { bestSqr = d; best = c; }
                }
                if (best == null) break;
                dmg *= AmmoInfo.ElectricArcFactor;
                AmmoVfx.Arc(from.AimPoint, best.AimPoint);
                DamageNumbersFx.Context = DamageNumbersFx.Kind.Electric;
                Damage(best, dmg, sourceId);
                DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
                visited.Add(best);
                from = best;
            }
        }
        finally { if (outer) { shocking = false; near.Clear(); visited.Clear(); } }
    }

    // Damage over time every AmmoInfo.DotTick seconds (not every frame: each hit flashes the ant and can cut limbs).
    void UpdateStatus(Ant a, float dt)
    {
        if (a.poisonStacks > 0 && Time.time >= a.poisonUntil) { a.poisonStacks = 0; a.poisonLogKind = a.poisonLogId = null; a.poisonStackDps = AmmoInfo.PoisonDps; }
        if (a.fireStacks > 0 && Time.time >= a.fireUntil) { a.fireStacks = 0; a.fireLogKind = a.fireLogId = null; a.fireStackDps = AmmoInfo.FireDps; }
        if (a.bleedUntil > 0f)
        {
            if (Time.time >= a.bleedUntil) a.bleedUntil = 0f;
            else
            {
                a.bleedTick -= dt;
                if (a.bleedTick <= 0f)
                {
                    a.bleedTick = AmmoInfo.DotTick;
                    DamageNumbersFx.Context = DamageNumbersFx.Kind.Fire;
                    BypassDisc = true;
                    var source = TruckEntity.Find(a.bleedSource);
                    float scale = source != null && source.Skills != null ? source.Skills.CaltropsDamageFactor : 1f;
                    using (SessionLog.Source("skill", "Caltrops"))
                        Damage(a, SkillInfo.BleedDps * scale * AmmoInfo.DotTick, a.bleedSource);
                    BypassDisc = false;
                    DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
                    if (!a.alive) return;
                }
            }
        }
        if (a.poisonStacks == 0 && a.fireStacks == 0) { a.dotTick = 0f; return; }
        a.dotTick -= dt;
        if (a.dotTick > 0f) return;
        a.dotTick = AmmoInfo.DotTick;
        float poisonDps = a.poisonStacks * a.poisonStackDps, fireDps = a.fireStacks * a.fireStackDps;
        float dps = poisonDps + fireDps;
        DamageNumbersFx.Context = fireDps >= poisonDps ? DamageNumbersFx.Kind.Fire : DamageNumbersFx.Kind.Poison;
        BypassDisc = true;      // fire and poison burn the body through a shield ant's disc at full strength
        // Poison ignores the Armored reduction: scale its share up so the reduction cancels out.
        float dotDamage = dps * AmmoInfo.DotTick;
        if ((a.affixes & EliteAffix.Armored) != 0 && settings.armoredFactor > 0.01f)
            dotDamage += poisonDps * AmmoInfo.DotTick * (1f / settings.armoredFactor - 1f);
        bool mixed = poisonDps > 0f && fireDps > 0f && (a.fireLogKind != a.poisonLogKind || a.fireLogId != a.poisonLogId);
        using (SessionLog.Source(mixed ? "status" : fireDps > 0f ? a.fireLogKind : a.poisonLogKind,
            mixed ? "mixed" : fireDps > 0f ? a.fireLogId : a.poisonLogId))
            Damage(a, dotDamage, a.dotSource);
        BypassDisc = false;
        DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
    }

}
