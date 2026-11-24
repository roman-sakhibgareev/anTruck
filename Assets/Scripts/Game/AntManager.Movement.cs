using System.Collections.Generic;
using UnityEngine;

public partial class AntManager
{
    // ---------- Far-ant think throttle ----------
    // Calm ants far from every truck and from the base think every second frame (alternating by id) with the time of both frames;
    // only the behaviour decision is cached. Steering, ground constraints and animation still run every frame. Anything busy (fighting, hurt, jumping, elite,
    // giant, queen, status effects) always thinks every frame.
    public static bool ThinkThrottle = true;
    const float ThrottleTruckDist = 60f, ThrottleBaseDist = 100f;
    readonly List<Vector3> throttleTrucks = new List<Vector3>();

    void PrepareThinkThrottle()
    {
        throttleTrucks.Clear();
        if (!ThinkThrottle) return;
        for (int i = 0; i < contacts.Count; i++) if (contacts[i] != null) throttleTrucks.Add(contacts[i].transform.position);
        for (int i = 0; i < targets.Count; i++) if (targets[i] != null) throttleTrucks.Add(targets[i].transform.position);
    }

    bool SkipThink(Ant a)
    {
        if (throttleTrucks.Count == 0 || ((frame + a.id) & 1) == 0) return false;
        if (a.affixes != EliteAffix.None || a.condition != 0 || a.emergeTimer > 0f || a.jumpPhase != 0 || a.shieldPhase != 0 || a.inside
            || a.stolen != 0 || a.burrow != 0 || a.actionTimer > 0f || a.rammedTimer > 0f || a.poisonStacks > 0 || a.fireStacks > 0 || a.bleedUntil > 0f
            || a.role.IsGiant || a.Radius > CellSize || a.Role == AntRoleType.Queen || a.role.type == AntRoleType.Exploder || a.role.type == AntRoleType.Spitter) return false;
        float limit = ThrottleTruckDist * ThrottleTruckDist;
        for (int i = 0; i < throttleTrucks.Count; i++) if (FlatDistanceSq(a.position, throttleTrucks[i]) < limit) return false;
        if (defense != null && FlatDistanceSq(a.position, defense.Center) < ThrottleBaseDist * ThrottleBaseDist) return false;
        return true;
    }

    // Avoid neighbours by turning and walking, never by translating the body sideways.
    void SteerAroundAnts(Ant a, ref Intent intent)
    {
        if (a.Role == AntRoleType.Hopper) return; // Hoppers move only through their jump path.
        Vector3 avoidance = Separation(a) * (separationStrength * (a.Radius > CellSize ? GiantSeparationBoost : 1f));
        float speed = intent.move.magnitude;
        float limit = speed > 0.05f ? speed : a.role.WalkSpeed;
        intent.move = Vector3.ClampMagnitude(intent.move + avoidance, limit);
    }

    // Neighbour avoidance (their radii summed), each yields half.
    // Giants (radius > one grid cell) are too big for the 3x3 cell lookup (two giants 20 m apart never saw each other and clipped):
    // they live in 'bigAnts' and every ant checks that short list as well. A giant ignores small ants (it plows through them,
    // the small ones give way fully); two giants share the push.
    const float GiantSeparationBoost = 3f;
    readonly List<Ant> bigAnts = new List<Ant>();

    Vector3 Separation(Ant a)
    {
        int cx = Cell(a.position.x), cz = Cell(a.position.z);
        Vector3 push = Vector3.zero;
        bool aBig = a.Radius > CellSize;
        if (!aBig)
        {
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (!grid.TryGetValue(Key(cx + dx, cz + dz), out var list)) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    Ant o = list[i];
                    if (o == a || !o.alive || o.Radius > CellSize) continue;   // big ones come from bigAnts
                    push += OverlapPush(a, o, 0.5f);
                }
            }
        }
        for (int i = 0; i < bigAnts.Count; i++)
        {
            Ant o = bigAnts[i];
            if (o == a || !o.alive || o.Hidden) continue;
            push += OverlapPush(a, o, aBig ? 0.5f : 1f);
        }
        return push;
    }

    Vector3 OverlapPush(Ant a, Ant o, float share)
    {
        float minDist = a.Radius + o.Radius;
        // Ants of one marching / fighting group keep their distance so one rocket does not take the whole pack.
        AntGroup ag = a.group;
        if (ag != null && ag == o.group && (ag.aggro || ag.IsTraveling) && a.Radius <= CellSize && o.Radius <= CellSize)
        {
            // Wide spacing only while the ant is still on its way. Near the truck it fades to normal body spacing: the wide push
            // shoved the ants out of bite range, they walked back in, got pushed out again (stumbling, turning on the spot).
            float k = 1f;
            if (Time.time - a.lastChase < 0.5f) k = Mathf.Clamp01((a.chaseDist - 8f) / 14f);
            minDist *= Mathf.Lerp(1f, groupSpacing, k);
        }
        Vector3 d = Flat(a.position - o.position);
        float sq = d.sqrMagnitude;
        if (sq >= minDist * minDist) return Vector3.zero;
        if (sq < 0.0001f)
        {
            d = new Vector3(Range(-1f, 1f), 0f, Range(-1f, 1f));
            sq = Mathf.Max(d.sqrMagnitude, 0.0001f);
        }
        float dist = Mathf.Sqrt(sq);
        return d / dist * ((minDist - dist) * share);
    }

}
