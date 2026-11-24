using System.Collections.Generic;
using UnityEngine;

// Boss support in the ant manager (Docs/Design/BOSSES.md). A boss is a puppet Ant: it exists in the ant list so that every weapon,
// turret, rocket and status effect already targets and damages it, but it is never thought for (BossActor drives it) and its own
// visual is a hidden cube; the real model is owned by BossActor. Escorts are ordinary loose feral ants tagged 'escort'.
public partial class AntManager
{
    // True while a boss arena fight freezes the world's ants (set by BossSystem).
    public static bool BossFreeze;

    readonly List<Ant> frozenAnts = new List<Ant>();

    // The puppet: a soldier-typed ant with the boss's own (runtime) role. Health is the core pool.
    public Ant SpawnBossPuppet(Vector3 pos, AntRole role, float health, BossActor boss)
    {
        maxHitReach = Mathf.Max(maxHitReach, role.HitHalfLength + role.HitRadius);
        Ant a = Spawn(pos, role);
        a.boss = boss;
        a.maxHealth = health;
        a.health = health;
        a.group = null;
        return a;
    }

    // A loose ant that fights the nearest truck (feral) at the given evolution tier; used for boss escorts and brood waves.
    public Ant SpawnLoose(AntRoleType type, Vector3 pos, int tier, bool escort)
    {
        var role = Role(type);
        if (role == null) return null;
        Ant a = Spawn(pos, role);
        SetTier(a, tier);
        a.escort = escort;
        MakeFeral(a);
        return a;
    }

    // A boss guard: a loose escort ant in the boss's colours with its boss parts on (BossGuardLook). Same AI as a normal ant.
    public Ant SpawnGuard(BossGuardDef g, Vector3 pos, int tier)
    {
        var a = SpawnLoose(g.role, pos, tier, true);
        if (a == null) return null;
        ApplyGuard(a, g);
        return a;
    }

    void ApplyGuard(Ant a, BossGuardDef g)
    {
        a.guard = g;
        a.eliteName = g.nameRu;
        if (!a.cube && a.visual != null && g.scale != 1f)
        {
            a.eliteScale *= g.scale;   // multiply: leafcutters already carry their own 1.15 (ReleaseVisual divides by the product)
            a.visual.transform.localScale *= g.scale;
        }
        a.eliteBlock = BossGuardLook.BodyBlock(a, g.tint, BaseColorId);
        ApplyTint(a);
        BossGuardLook.Attach(a);
    }

    // Freeze every ant that is not part of the fight (BossSystem.BeginFight): they stand still and their animation stops.
    public void FreezeWorld(bool on)
    {
        BossFreeze = on;
        if (on)
        {
            frozenAnts.Clear();
            for (int i = 0; i < alive.Count; i++)
            {
                var a = alive[i];
                if (a.boss != null || a.escort) continue;
                a.frozen = true;
                a.speed = 0f;
                a.velocity = Vector3.zero;
                if (a.animator != null) a.animator.speed = 0f;
                frozenAnts.Add(a);
            }
        }
        else
        {
            for (int i = 0; i < frozenAnts.Count; i++)
            {
                var a = frozenAnts[i];
                a.frozen = false;
                if (a.alive && a.animator != null) a.animator.speed = 1f;
            }
            frozenAnts.Clear();
        }
    }

    // Visual of a boss puppet: one hidden cube (never pooled, the real model belongs to BossActor).
    void AttachBossVisual(Ant a)
    {
        var go = Ps1Style.Primitive(PrimitiveType.Cube);
        go.name = "BossPuppet";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(antRoot, false);
        var r = go.GetComponent<Renderer>();
        r.enabled = false;
        a.visual = go;
        a.transform = go.transform;
        a.cube = true;
        a.animator = null;
        a.limbs = null;
        a.animFar = false;
        a.animPending = 0f;
        a.renderers = new[] { r };
    }

    // Splash damage for the boss (explosions call Damage once per ant; this keeps the boss out of the gore code).
    public bool IsBoss(Ant a) => a != null && a.boss != null;
}
