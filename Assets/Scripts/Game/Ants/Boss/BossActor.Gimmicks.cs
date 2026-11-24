using System.Collections.Generic;
using UnityEngine;

// Signature mechanics of the boss duels (Docs/Design/BOSSES.md "Redesign"): the burrow (Leviathan) and the arena pillars
// a charging boss can be lured into (Ironback). A stunned boss takes extra core damage (ExposedMult).
public partial class BossActor
{
    public const float ExposedMult = 1.8f;

    // ---------- burrow ----------
    // BossAttack: windup = sinking time, effectTime = underground time, speed = tunnelling speed, radius = eruption radius.
    bool burrowed;
    bool burrowLocked;
    Vector3 burrowGoal;
    BossFx.Telegraph burrowTg;
    float dustT;

    bool TickBurrow(float dt)
    {
        float sink = curAtk.windup;
        float under = Mathf.Max(2.5f, curAtk.effectTime);
        float lockAt = sink + under - 1.3f;            // the eruption spot is fixed 1.3 s before it happens
        Color dust = new Color(0.5f, 0.42f, 0.32f);
        if (attackT < sink)
        {
            if (target != null) SteerTo(Flat(target.transform.position - Pos), 180f, dt);
            modelLift = -def.centerHeight * 0.5f * Mathf.Clamp01(attackT / sink);
            if (Random.value < 0.5f) BossFx.Puff(Pos, dust, 5, 5f, 1.2f, 0.9f);
            return true;
        }
        if (!burrowed)
        {
            burrowed = true; burrowLocked = false;
            SetModelVisible(false);
            BossFx.Shockwave(Pos, 16f, 0.7f, dust);
            BossFx.Puff(Pos + Vector3.up, dust, 50, 9f, 1.6f, 1.1f);
            Sfx.Play(Sfx.Id.ExplosionBig, Pos, 0.7f, 0.6f);
        }
        walkSpeedNow = 0f;
        if (attackT < lockAt)
        {
            // Tunnel after the truck, leaving a trail of dust.
            Vector3 d = target != null ? Flat(target.transform.position - Pos) : Vector3.zero;
            if (d.sqrMagnitude > 1f) { heading = d.normalized; MoveBy(heading * curAtk.speed * dt, dt); }
            dustT -= dt;
            if (dustT <= 0f) { dustT = 0.12f; BossFx.Puff(Pos, dust, 6, 3.5f, 1.4f, 1f); }
            return true;
        }
        if (!burrowLocked)
        {
            burrowLocked = true;
            Vector3 v = target != null ? Flat(target.Velocity) : Vector3.zero;
            Vector3 g = (target != null ? target.transform.position : Pos) + v * 1.1f;
            Vector3 off = Flat(g - ArenaCenter);
            float lim = ArenaRadius - 6f;
            if (ArenaActive && off.magnitude > lim) g = ArenaCenter + off.normalized * lim;
            burrowGoal = ConstrainWorldPosition(g);
            burrowTg = BossFx.DiscTelegraph(burrowGoal, curAtk.radius, 1.3f, new Color(1f, 0.25f, 0.1f));
            ShowWarning("Подкоп! Уезжайте с метки!", 1.6f);
        }
        if (attackT < sink + under)
        {
            Vector3 d = Flat(burrowGoal - Pos);
            float step = Mathf.Min(d.magnitude, curAtk.speed * 1.6f * dt);
            if (d.sqrMagnitude > 0.01f) MoveBy(d.normalized * step, dt);
            if (Random.value < 0.4f) BossFx.Puff(Pos, dust, 6, 4f, 1.4f, 0.9f);
            return true;
        }
        // Eruption.
        TeleportTo(burrowGoal);
        burrowed = false;
        if (burrowTg != null) { burrowTg.Flash(); burrowTg = null; }
        SetModelVisible(true);
        modelLift = 0f;
        strikeFlash = 1f;
        Strike(burrowGoal, curAtk.radius, true);
        BossFx.Puff(burrowGoal + Vector3.up, dust, 80, 14f, 2f, 1.3f);
        foreach (var t in TruckEntity.All)
            if (t != null && t.IsAlive && InCircle(t, burrowGoal, curAtk.radius))
                HurtTruck(t, curAtk.damage, burrowGoal, curAtk.effect == AtkEffect.None ? AtkEffect.Knock : curAtk.effect, curAtk.effectTime);
        stunT = 3.6f;
        ShowWarning(def.nameRu + " застрял — бейте в открытую!", 3.4f);
        FinishAttack();
        return true;
    }

    void CancelBurrow()
    {
        burrowed = false;
        if (burrowTg != null) { Destroy(burrowTg.gameObject); burrowTg = null; }
    }

    // ---------- arena pillars (bullfight) ----------
    readonly List<GameObject> pillars = new List<GameObject>();
    const float PillarRadius = 4f;

    void SpawnPillars()
    {
        DestroyPillars();
        if (def.pillars <= 0) return;
        var ants = GameManager.Instance.ants;
        float ring = ArenaRadius * 0.45f;
        float a0 = Random.Range(0f, 360f);
        for (int i = 0; i < def.pillars; i++)
        {
            float a = (a0 + i * 360f / def.pillars) * Mathf.Deg2Rad;
            Vector3 p = ArenaCenter + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * ring;
            p.y = ants.GroundHeight(p);
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "BossPillar";
            go.transform.position = p + Vector3.up * 6f;
            go.transform.localScale = new Vector3(PillarRadius * 2f, 6f, PillarRadius * 2f);
            var r = go.GetComponent<Renderer>();
            r.material.color = new Color(0.38f, 0.34f, 0.3f);
            pillars.Add(go);
            BossFx.Puff(p, new Color(0.5f, 0.45f, 0.4f), 30, 8f, 2f, 1.2f);
        }
    }

    void DestroyPillars()
    {
        foreach (var p in pillars) if (p != null) Destroy(p);
        pillars.Clear();
    }

    // A charge that reaches a pillar: the pillar shatters and the boss is stunned.
    bool ChargeHitsPillar()
    {
        for (int i = 0; i < pillars.Count; i++)
        {
            var p = pillars[i];
            if (p == null) continue;
            Vector3 c = p.transform.position;
            if (Flat(c - Pos).magnitude > PillarRadius + def.collisionRadius * 0.8f) continue;
            BossFx.Puff(c + Vector3.up * 4f, new Color(0.6f, 0.55f, 0.5f), 80, 12f, 2.2f, 1.4f);
            BossFx.Shockwave(c, 14f, 0.7f, new Color(0.7f, 0.65f, 0.55f));
            Sfx.Play(Sfx.Id.ExplosionBig, c, 0.9f, 0.7f);
            Destroy(p); pillars.RemoveAt(i);
            return true;
        }
        return false;
    }
}
