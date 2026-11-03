using System.Collections.Generic;
using System.Text;
using UnityEngine;

public enum WallPhase { Guard, Sense, Broken, Form, Hold, Lowering }

// One place in the pyramid: row 0 is the bottom row; row r stands on the backs of two ants of row r-1.
public class ShieldSlot
{
    public int row, capIndex;
    public float lateral;        // sideways from the centre line of the wall, m
    public bool moving;          // the whole wall is walking round the hill
    public float wait;           // upper rows: seconds the ants below have stood and this one has not got to the foot of the wall
    public Vector3 pos;          // on the ground under the ant's pivot
    public Vector3 staging;      // where the ones for the upper rows wait / climb from (behind the wall)
    public Vector3 dir;          // facing: from the hill towards the shooter
    public readonly List<ShieldSlot> support = new List<ShieldSlot>();
    public AntManager.Ant ant;
    public int antId;
    public Vector3 Pivot(float rowRise) => pos + Vector3.up * (row * rowRise);
}

// The shield ants of one anthill: they sense a shooter, form a pyramid wall between it and the hill,
// hold it as long as it is shot at, re-form when the shooter moves round the hill, break when the
// shared pool of hit points is gone. Only the ants on the map (materialized) take part; the rest is
// numbers (a hill's quota is part of its soldiers).
public class ShieldWall
{
    public WallPhase phase;
    public float bearing;             // degrees, from the hill towards where it is shot from
    public float senseTimer, senseTotal, senseErr;
    public float lastHit = -100f;
    public float reformTimer;
    public float builtAt;
    public float stun;
    public bool reform;               // lowering is for a new bearing, not for good
    public bool cracked;
    public float pool, poolMax;
    public Vector3 threat;
    public readonly List<ShieldSlot> slots = new List<ShieldSlot>();
}

public partial class AnthillSystem
{
    readonly List<AntManager.Ant> wallAnts = new List<AntManager.Ant>();

    // ---------- Quota (who is a shield ant) ----------

    public int ShieldQuota(Anthill h)
    {
        if (h.abomination || h.IsRuins) return 0;
        int q;
        if (h.shieldDebug > 0) q = h.shieldDebug;
        else
        {
            var colony = FindColony(h.colonyId);
            q = settings.ShieldQuotaFor(h.level, colony != null && colony.shields > 0) - h.shieldLost;
            q = Mathf.Min(q, h.Soldiers / 2);
        }
        return Mathf.Max(0, q);
    }

    int MaterializedShields(AntGroup h)
    {
        int n = 0;
        for (int i = 0; i < h.ants.Count; i++) if (AntManager.IsShield(h.ants[i])) n++;
        return n;
    }

    // Soldiers a hill can send out (raids, column escorts, expedition escorts): not the guard, not the shield ants (they stay home).
    int SpareSoldiers(Anthill h) => h.Soldiers - h.guardSoldiers - ShieldQuota(h);

    // A killed shield ant is replaced slowly (the hill raises a new one).
    void UpdateShieldReplace(Anthill h, float t)
    {
        if (h.shieldLost <= 0 || !h.hasQueen) return;   // no queen, nobody raises new ones
        h.shieldReplace += t;
        if (h.shieldReplace < settings.shieldReplaceSeconds) return;
        h.shieldReplace = 0f;
        h.shieldLost--;
    }

    // The hill is in all-hands defence (queen out, or nobody but the shield ants left): no wall, they fight.
    public bool WallDissolved(Anthill h) => h.IsRuins || h.queenOut || h.Soldiers <= MaterializedShields(h);

    // ---------- Per frame ----------

    void UpdateWalls(float dt)
    {
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.abomination || h.IsRuins)
            {
                if (h.wall != null) DropWall(h, h.wall);
                continue;
            }
            if (h.Materialized == 0 && h.wall == null) continue;
            wallAnts.Clear();
            for (int k = 0; k < h.ants.Count; k++) if (AntManager.IsShield(h.ants[k])) wallAnts.Add(h.ants[k]);
            if (wallAnts.Count == 0 && h.wall == null) continue;
            UpdateWall(h, dt);
        }
    }

    static float ThreatBearing(Anthill h, Vector3 pos)
    {
        Vector3 d = pos - h.position;
        return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
    }

    void UpdateWall(Anthill h, float dt)
    {
        var w = h.wall ??= new ShieldWall();
        float now = Time.time;
        bool hit = now - h.lastHillHit < 0.8f || now - h.lastHurt < 0.8f || now < h.shieldDebugUntil;
        TruckEntity truck = hit ? TruckEntity.Find(h.targetTruckId) : null;
        if (truck != null && truck.IgnoredByAnts) truck = null;
        if (truck != null)
        {
            w.threat = truck.transform.position;
            w.lastHit = now;
        }
        if (WallDissolved(h) || wallAnts.Count == 0)
        {
            if (w.phase != WallPhase.Guard || w.slots.Count > 0)
            {
                if (DebugOptions.ShowIntents) Debug.Log($"[wall] dropped: ants={wallAnts.Count} queenOut={h.queenOut} soldiers={h.Soldiers} ruins={h.IsRuins} at {Time.time:0.0}");
                DropWall(h, w);
            }
            return;
        }

        switch (w.phase)
        {
            case WallPhase.Guard:
                RegenPool(h, w, dt);
                if (truck != null) BeginSense(h, w);
                break;
            case WallPhase.Sense:
                // Sizing the shooter up: the bearing is off at first and settles.
                w.senseTimer -= dt;
                w.bearing = ThreatBearing(h, w.threat) + w.senseErr * Mathf.Clamp01(w.senseTimer / Mathf.Max(0.1f, w.senseTotal));
                if (now - w.lastHit > settings.wallLinger) w.phase = WallPhase.Guard;
                else if (w.senseTimer <= 0f)
                {
                    w.bearing = ThreatBearing(h, w.threat);
                    BuildSlots(h, w);
                }
                break;
            case WallPhase.Form:
            case WallPhase.Hold:
                UpdateStanding(h, w, truck, dt);
                break;
            case WallPhase.Lowering:
                UpdateLowering(h, w);
                break;
            case WallPhase.Broken:
                w.stun -= dt;
                if (w.stun <= 0f)
                {
                    DropWall(h, w);
                    w.pool = w.poolMax = 0f;
                }
                break;
        }
    }

    void RegenPool(Anthill h, ShieldWall w, float dt)
    {
        if (w.poolMax <= 0f) return;
        w.pool = Mathf.Min(w.poolMax, w.pool + w.poolMax * settings.wallRegen * dt);
        if (w.cracked && w.pool > w.poolMax * 0.8f) SetCracked(w, false);
    }

    void BeginSense(Anthill h, ShieldWall w)
    {
        w.phase = WallPhase.Sense;
        w.senseTotal = w.senseTimer = Range(settings.senseTime.x, settings.senseTime.y);
        w.senseErr = Range(-settings.senseError, settings.senseError);
        w.reformTimer = 0f;
        w.bearing = ThreatBearing(h, w.threat) + w.senseErr;
    }

    // ---------- The pyramid ----------

    bool SlotValid(Anthill h, ShieldSlot s) =>
        s.ant != null && s.ant.alive && s.ant.id == s.antId && s.ant.group == h && s.ant.shieldSlot == s;

    // Pyramid size for n ants: the smallest base b with b(b+1)/2 >= n.
    static int BaseFor(int n)
    {
        int b = 1;
        while (b * (b + 1) / 2 < n) b++;
        return b;
    }

    void BuildSlots(Anthill h, ShieldWall w)
    {
        for (int i = 0; i < w.slots.Count; i++) if (w.slots[i].ant != null) ants.ShieldRelease(w.slots[i].ant);
        w.slots.Clear();
        int n = wallAnts.Count;
        if (n == 0)
        {
            w.phase = WallPhase.Guard;
            return;
        }
        // One pyramid, as high as the ants are many (the base is the smallest that holds them all in a triangle).
        int b = BaseFor(n);
        var rows = new List<List<ShieldSlot>>();
        int remaining = n;
        for (int r = 0; r < b && remaining > 0; r++)
        {
            int cap = b - r;
            int cnt = Mathf.Min(cap, remaining);
            remaining -= cnt;
            // Centre-out: the middle slots of a row first (they have two ants below them).
            var order = new List<int>();
            for (int i = 0; i < cap; i++) order.Add(i);
            float mid = (cap - 1) * 0.5f;
            order.Sort((x, y) => Mathf.Abs(x - mid).CompareTo(Mathf.Abs(y - mid)));
            order = order.GetRange(0, cnt);
            order.Sort();
            var row = new List<ShieldSlot>();
            foreach (int i in order)
            {
                var slot = new ShieldSlot { row = r, capIndex = i, lateral = (i - (b - 1) * 0.5f + r * 0.5f) * settings.wallPitch };
                if (r > 0)
                    foreach (var below in rows[r - 1])
                        if (below.capIndex == i || below.capIndex == i + 1) slot.support.Add(below);
                row.Add(slot);
                w.slots.Add(slot);
            }
            rows.Add(row);
        }
        PlaceSlots(h, w);
        // Ants to slots: the bottom row first, each slot takes the nearest ant still free.
        var free = new List<AntManager.Ant>(wallAnts);
        w.slots.Sort((a, b) => a.row.CompareTo(b.row));
        foreach (var slot in w.slots)
        {
            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < free.Count; i++)
            {
                float d = FlatDistance(free[i].position, slot.row == 0 ? slot.pos : slot.staging);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = i;
                }
            }
            if (best < 0) break;
            slot.ant = free[best];
            slot.antId = free[best].id;
            slot.ant.shieldSlot = slot;
            slot.ant.shieldPhase = 0;
            free.RemoveAt(best);
        }
        w.slots.RemoveAll(s => s.ant == null);
        float frac = w.poolMax > 0f ? w.pool / w.poolMax : 1f;
        int members = w.slots.Count;
        w.poolMax = settings.discHp * members * (1f + settings.poolSynergy * (members - 1)) * Evolution.HpMult(h.tier);
        w.pool = w.poolMax * Mathf.Clamp(frac, 0.2f, 1f);
        w.reformTimer = 0f;
        w.builtAt = Time.time;
        w.phase = WallPhase.Form;
    }

    // Positions of the slots for the wall's current bearing (called every frame while it walks round the hill).
    void PlaceSlots(Anthill h, ShieldWall w)
    {
        Vector3 dir = Quaternion.Euler(0f, w.bearing, 0f) * Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        float distance = h.radius + settings.wallStandoff;
        for (int i = 0; i < w.slots.Count; i++)
        {
            var slot = w.slots[i];
            Vector3 pos = h.position + dir * distance + right * slot.lateral;
            pos.y = ants.GroundHeight(pos);
            Vector3 staging = pos - dir * 2.2f;
            staging.y = ants.GroundHeight(staging);
            slot.pos = pos;
            slot.staging = staging;
            slot.dir = dir;
        }
    }

    // Forming and holding: the walkers arrive, the climbers go up once the ants below stand; the wall
    // comes down when it is left alone, is shot at from elsewhere, has lost a member or has no pool left.
    void UpdateStanding(Anthill h, ShieldWall w, TruckEntity truck, float dt)
    {
        float now = Time.time;
        for (int i = 0; i < w.slots.Count; i++)
        {
            if (!SlotValid(h, w.slots[i]))
            {
                var bad = w.slots[i];
                if (DebugOptions.ShowIntents) Debug.Log($"[wall] slot invalid row {bad.row}: ant={(bad.ant != null)} alive={(bad.ant != null && bad.ant.alive)} idOk={(bad.ant != null && bad.ant.id == bad.antId)} group={(bad.ant != null && bad.ant.group == h)} slotOk={(bad.ant != null && bad.ant.shieldSlot == bad)}");
                BeginLowering(w, true);
                return;
            }
        }
        // More shield ants have come out since the wall was drawn up and nobody has climbed yet: draw it up again.
        if (w.phase == WallPhase.Form && wallAnts.Count > w.slots.Count && now - w.builtAt > 1f)
        {
            bool climbing = false;
            for (int i = 0; i < w.slots.Count; i++)
                if (w.slots[i].row > 0 && w.slots[i].ant.shieldPhase != (int)ShieldPhase.Free) climbing = true;
            if (!climbing)
            {
                BuildSlots(h, w);
                return;
            }
        }
        bool allHold = true;
        for (int i = 0; i < w.slots.Count; i++)
        {
            var s = w.slots[i];
            var a = s.ant;
            if (a.shieldPhase == (int)ShieldPhase.Hold) continue;
            allHold = false;
            if (a.shieldPhase != (int)ShieldPhase.Free || a.emergeTimer > 0f) continue;
            Vector3 goal = s.row == 0 ? s.pos : s.staging;
            // (the climbers wait behind the wall, where the dome and the ants of the bottom row crowd them: close enough is
            // enough, and after a few seconds with the ants below standing they go up from wherever they are)
            if (s.row > 0 && SupportsHold(s)) s.wait += dt;
            if (FlatDistance(a.position, goal) > (s.row == 0 ? 1.2f : 3.2f) && !(s.row > 0 && s.wait > 4f)) continue;
            if (s.row == 0)
            {
                ants.ShieldRaise(a);
                continue;
            }
            bool ready = true;
            for (int k = 0; k < s.support.Count; k++)
                if (s.support[k].ant == null || s.support[k].ant.shieldPhase != (int)ShieldPhase.Hold) ready = false;
            if (ready) ants.ShieldClimbUp(a, a.position, s.Pivot(settings.rowRise), s.row * settings.climbTime);
        }
        w.phase = allHold ? WallPhase.Hold : WallPhase.Form;

        // The wall follows the shooter round the hill (the bottom row walks, the rest ride on it).
        float want = ThreatBearing(h, w.threat);
        float delta = Mathf.DeltaAngle(w.bearing, want);
        bool moving = Mathf.Abs(delta) > 2f && w.phase == WallPhase.Hold;
        if (Mathf.Abs(delta) > 0.05f && (w.phase == WallPhase.Hold || Mathf.Abs(delta) > 2f))
        {
            float radius = h.radius + settings.wallStandoff;
            float maxStep = settings.wallMoveSpeed / Mathf.Max(3f, radius) * Mathf.Rad2Deg * dt;
            w.bearing += Mathf.Clamp(delta, -maxStep, maxStep);
            PlaceSlots(h, w);
        }
        for (int i = 0; i < w.slots.Count; i++) w.slots[i].moving = moving;
        if (now - w.lastHit > settings.wallLinger)
        {
            BeginLowering(w, false);
            return;
        }
        if (w.pool <= 0f && w.phase == WallPhase.Hold) BreakWall(h, w);
    }

    static bool SupportsHold(ShieldSlot s)
    {
        for (int k = 0; k < s.support.Count; k++)
            if (s.support[k].ant == null || s.support[k].ant.shieldPhase != (int)ShieldPhase.Hold) return false;
        return true;
    }

    void BeginLowering(ShieldWall w, bool reform)
    {
        if (DebugOptions.ShowIntents) Debug.Log($"[wall] lowering (reform {reform}) at {Time.time:0.0}");
        w.phase = WallPhase.Lowering;
        w.reform = reform;
    }

    // The top rows come down first, then the bottom row lowers its discs.
    void UpdateLowering(Anthill h, ShieldWall w)
    {
        bool upperBusy = false, anyBusy = false;
        for (int i = 0; i < w.slots.Count; i++)
        {
            var s = w.slots[i];
            if (!SlotValid(h, s)) continue;
            var a = s.ant;
            if (s.row > 0 && a.shieldPhase == (int)ShieldPhase.Hold)
                ants.ShieldLower(a, s.staging, s.row * settings.climbTime * 0.85f);
            else if (a.shieldPhase == (int)ShieldPhase.Free) ants.ShieldRelease(a);
            if (a.shieldSlot != null && a.shieldPhase != 0)
            {
                anyBusy = true;
                if (s.row > 0) upperBusy = true;
            }
        }
        for (int i = 0; i < w.slots.Count; i++)
        {
            var s = w.slots[i];
            if (!SlotValid(h, s) || s.row != 0) continue;
            if (s.ant.shieldPhase == (int)ShieldPhase.Hold && !upperBusy) ants.ShieldLower(s.ant, s.staging, 0f);
            if (s.ant.shieldPhase != 0) anyBusy = true;
        }
        // Climbers that have not started yet (waiting, climbing up) finish first: they are Hold later.
        if (anyBusy) return;
        bool again = w.reform && Time.time - w.lastHit < settings.wallLinger;
        for (int i = 0; i < w.slots.Count; i++) if (w.slots[i].ant != null) ants.ShieldRelease(w.slots[i].ant);
        w.slots.Clear();
        if (again)
        {
            wallAnts.Clear();
            for (int k = 0; k < h.ants.Count; k++) if (AntManager.IsShield(h.ants[k])) wallAnts.Add(h.ants[k]);
            w.bearing = ThreatBearing(h, w.threat);
            BuildSlots(h, w);
        }
        else w.phase = WallPhase.Guard;
    }

    // The pool is empty: the wall collapses, everybody stunned. The discs survive (each breaks only on its own hit count).
    void BreakWall(Anthill h, ShieldWall w)
    {
        w.phase = WallPhase.Broken;
        w.stun = settings.stunTime;
        for (int i = 0; i < w.slots.Count; i++)
            if (SlotValid(h, w.slots[i]))
                ants.ShieldBreak(w.slots[i].ant, settings.stunTime);
        Sfx.Play(Sfx.Id.Explosion, h.position + Vector3.up * 2f, 0.5f, 0.6f);
    }

    // Wall given up at once (no hill / no ants / all-hands): everybody is a plain ant again.
    void DropWall(Anthill h, ShieldWall w)
    {
        for (int i = 0; i < w.slots.Count; i++) if (w.slots[i].ant != null) ants.ShieldRelease(w.slots[i].ant);
        w.slots.Clear();
        if (w.cracked) SetCracked(w, false);
        w.phase = WallPhase.Guard;
    }

    void SetCracked(ShieldWall w, bool on)
    {
        w.cracked = on;
        for (int i = 0; i < w.slots.Count; i++) if (w.slots[i].ant != null) ants.SetDiscCracked(w.slots[i].ant, on);
    }

    // ---------- Cover (projectiles) ----------

    // The first disc of a standing wall the segment crosses, in front of the wall (flank shots go round).
    public Anthill SweepWalls(Vector3 from, Vector3 to, out float tHit, out AntManager.Ant disc)
    {
        tHit = 1f;
        disc = null;
        Anthill best = null;
        Vector3 d = to - from;
        float len = d.magnitude;
        if (len < 1e-5f) return null;
        Vector3 dn = d / len;
        float cosFlank = Mathf.Cos(settings.flankAngle * Mathf.Deg2Rad);
        float r2 = settings.discRadius * settings.discRadius;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            var w = h.wall;
            if (w == null || w.phase != WallPhase.Hold && w.phase != WallPhase.Form) continue;
            if (FlatDistance(from, h.position) > h.radius + 400f && FlatDistance(to, h.position) > h.radius + 400f) continue;
            for (int k = 0; k < w.slots.Count; k++)
            {
                var a = w.slots[k].ant;
                if (a == null || !a.alive || a.discBroken || a.shieldPhase != (int)ShieldPhase.Hold) continue;
                Vector3 n = a.heading;
                float denom = Vector3.Dot(d, n);
                if (denom >= -1e-5f) continue;
                Vector3 pivot = a.position + Vector3.up * a.yOffset;
                Vector3 c = pivot + n * 2.3f + Vector3.up * 1.6f;
                float t = Vector3.Dot(c - from, n) / denom;
                if (t < 0f || t > 1f || t >= tHit) continue;
                if (Vector3.Dot(-dn, n) < cosFlank) continue;
                if ((from + d * t - c).sqrMagnitude > r2) continue;
                tHit = t;
                best = h;
                disc = a;
            }
        }
        return best;
    }

    // A shot stopped on a disc: the pool takes it, the hill knows who shoots.
    // weight = how many bullets this hit counts as (a rocket 15); countDisc false when the blast already hit the disc ant itself.
    public void WallHit(Anthill h, AntManager.Ant disc, float damage, int sourceId, int weight = 1, bool countDisc = true)
    {
        var w = h.wall;
        if (w == null) return;
        // Each disc also wears out on its own: after enough hits (or one huge one) it shatters and that slot stops covering.
        bool shattered = countDisc && ants.ShieldDiscHit(disc, damage, weight);
        w.pool -= shattered ? damage : damage * settings.shieldDamageTaken * weight;
        w.lastHit = Time.time;
        var source = TruckEntity.Find(sourceId);
        if (source != null && !source.IgnoredByAnts)
        {
            h.aggro = true;
            h.targetTruckId = source.Id;
            h.lastHillHit = h.lastHurt = Time.time;
        }
        ants.HitFlash(disc);
        if (!w.cracked && w.poolMax > 0f && w.pool < w.poolMax * 0.5f) SetCracked(w, true);
        if (w.pool <= 0f && w.phase == WallPhase.Hold) BreakWall(h, w);
    }

    // ---------- Debug ----------

    // The hill nearest to 'pos' keeps 'count' shield ants whatever its level; its ants are sent back into the
    // numbers so they come out again with the quota, and the hill is "shot" so the wall forms at once.
    public Anthill DebugShieldWall(Vector3 pos, int count, TruckEntity truck)
    {
        Anthill best = null;
        float bestDist = float.MaxValue;
        foreach (var h in anthills)
        {
            if (h.IsRuins || h.abomination) continue;
            float d = FlatDistance(h.position, pos);
            if (d < bestDist) { bestDist = d; best = h; }
        }
        if (best == null) return null;
        best.shieldDebug = count;
        if (best.Soldiers < count * 2 + 12) best.counts[(int)AntRoleType.Soldier] = count * 2 + 12;
        best.guardSoldiers = Mathf.Min(best.guardSoldiers, best.Soldiers);
        for (int i = best.ants.Count - 1; i >= 0; i--) ants.Despawn(best.ants[i]);
        if (best.wall != null) DropWall(best, best.wall);
        if (truck != null)
        {
            best.aggro = true;
            best.targetTruckId = truck.Id;
            best.shieldDebugUntil = Time.time + 90f;
        }
        return best;
    }

    public string ShieldReport()
    {
        var sb = new StringBuilder();
        int hills = 0, ants = 0, walls = 0;
        foreach (var h in anthills)
        {
            if (h.IsRuins || h.abomination) continue;
            int q = ShieldQuota(h);
            int m = MaterializedShields(h);
            if (q > 0) hills++;
            ants += m;
            if (h.wall != null && h.wall.phase != WallPhase.Guard)
            {
                walls++;
                var w = h.wall;
                sb.Append($"\n  hill {h.id} L{h.level}: {w.phase} bearing {w.bearing:0} slots {w.slots.Count} pool {w.pool:0}/{w.poolMax:0}{(w.cracked ? " cracked" : "")}");
            }
        }
        return $"shield hills {hills}, on the map {ants}, walls up {walls}{sb}";
    }
}
