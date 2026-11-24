using UnityEngine;

// Group-level fighting decisions (every frame: targets and leashes; every PlanInterval: plans
// and calls for help).
//
// Sight and leash: a group goes for a truck that comes within aggroRadius of its anchor (or of
// any of its ants, AntManager) and gives it up beyond its leash — anthills defend their
// territory (leashRadius around the hill), columns and expeditions keep their escort close
// (escortLeash around the moving column), raids don't follow a truck more than
// raidLeashRadius from the moving pack. Being shot stretches the leash a little.
//
// Help: a group in a fight calls the groups within helpRadius. Anthills send their soldiers
// out if the truck is inside their territory, roaming raids come and fight (leashed to the
// fight's spot, so they don't chase across the map either), a column's escort helps only right
// next to it; expeditions mind their queen.
//
// Plans (AntTactic) by the group's kind, size, soldiers / workers and losses:
// anthills Defend (soldiers sortie, workers stay at the door) or AllHands (the dome is being
// shot, the queen is out, no soldiers left); columns and travelling expeditions Escort
// (soldiers fight, workers carry on — the column hurries on), a column without soldiers or
// broken retreats home; raids Surround the truck when they have the soldiers for it, else
// Assault (soldiers first); a weak raid, or one that has lost too much without help in sight,
// Retreats to the nearest anthill (and joins its defenders) — or, with none near, runs away.
public partial class AnthillSystem
{
    const float PlanInterval = 0.5f;
    const float HurtMemory = 4f;          // s: a shot group goes after the shooter a little further
    const float HillHitMemory = 6f;       // s: the dome was hit — everybody out
    const float LoneRetreatTime = 15f;    // s: running away with no anthill to run to
    const float AlertCooldown = 15f;      // s between two alarms of one group
    const float SearchTime = 18f;          // s the soldiers of a group that lost the truck search its last position

    float planTimer;

    // Last stand (see AnthillSettings.lastStandFrac): a hill this hurt does not heal its ants any
    // more, everybody fights. Hysteresis so it doesn't flicker around the threshold.
    void UpdateLastStand(Anthill h)
    {
        float frac = h.maxHealth > 0f ? h.health / h.maxHealth : 1f;
        if (!h.lastStand && frac <= settings.lastStandFrac) h.lastStand = true;
        else if (h.lastStand && frac > settings.lastStandResume) h.lastStand = false;
    }

    void UpdateTactics(float dt)
    {
        for (int i = 0; i < groups.Count; i++)
        {
            UpdateTarget(groups[i]);
            if (groups[i].alertPending) SoundAlarm(groups[i]);
        }
        planTimer -= dt;
        if (planTimer > 0f) return;
        planTimer = PlanInterval;
        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            if (g.aggro)
            {
                CallForHelp(g);
                Plan(g);
            }
            else if (g.tactic != AntTactic.Retreat)
            {
                g.tactic = AntTactic.Idle;
            }
        }
    }

    // Keeps or drops the group's target, picks a new one in sight.
    void UpdateTarget(AntGroup g)
    {
        if (g.tactic == AntTactic.Retreat)
        {
            // Running: no new fights (the ants bite only what is in reach). A column runs until it
            // is home, a raid until it joins its refuge, or for a while when it had none.
            Disengage(g);
            if (g is Raid r && r.destination == null && Time.time >= r.retreatUntil) g.tactic = AntTactic.Idle;
            return;
        }
        if (g.aggro)
        {
            var target = TruckEntity.Find(g.targetTruckId);
            if (target != null && !target.IgnoredByAnts && InLeash(g, target.transform.position))
            {
                if (!g.engaged) Engage(g, g.position);
                return;
            }
            // Storming raids keep their focus even if the truck disappears or goes behind walls.
            if (g is Raid raid && raid.Storming)
            {
                // Keep engaged but let them switch to base structures as targets.
                return;
            }
            // Truck is dead, hidden, or out of leash: disengage and reset.
            Disengage(g);
            bool truckGone = target == null || target.IgnoredByAnts;
            // The truck got out of the leash alive: the fighters go and look where it was (AntManager.GroupIntent).
            if (!truckGone)
            {
                g.lastSeenPos = target.transform.position;
                g.lastSeenVel = Vector3.ClampMagnitude(new Vector3(target.Velocity.x, 0f, target.Velocity.z), 30f);
                g.searchUntil = Time.time + SearchTime;
            }
            // A live truck that sits in the base's kill zone is a lure: raids break off (the hill
            // groups just go home), they do not storm after it.
            if (!truckGone && g is Raid lured && !LureExempt(lured) && InBaseDanger(target.transform.position))
            {
                StartRetreat(lured);
                return;
            }
            // The truck is gone (dead, hidden, out of the leash) near the base: storm or back off.
            if (g is Raid lost && lost.destination == null && !lost.Storming && !Hunting(lost)
                && FlatDistance(lost.position, BaseCenter) < settings.siegeRadius)
            {
                ApplyBaseVerdict(lost, BaseVerdict(lost, true));
                return;
            }
        }
        float sight = PassiveSight(g);
        var nearest = TruckEntity.Nearest(g.position, t => !t.IgnoredByAnts, out float d);
        if (nearest != null && g.IsTraveling) g.UpdateTravelDir();
        if (nearest != null && d < sight && InLeash(g, nearest.transform.position)
            && (!g.IsTraveling || Time.time < g.searchUntil || Time.time - g.lastHurt < HurtMemory
                || AntManager.InFieldOfView(g.travelDir, g.position, nearest.transform.position, d * d, sight, nearest.Speed)))
        {
            g.aggro = true;
            g.targetTruckId = nearest.Id;
            Engage(g, g.position);
        }
    }

    // The fight begins: remember where (leash of roaming groups) and how many we were (morale);
    // a few ants sound the alarm (not again for AlertCooldown) once the group is on the map.
    void Engage(AntGroup g, Vector3 point)
    {
        g.searchUntil = 0f;
        g.engaged = true;
        g.engagePoint = point;
        g.engageStrength = Mathf.Max(1, g.Population);
        Plan(g);
        if (g.aggro && Time.time - g.lastAlert > AlertCooldown) g.alertPending = true;
    }

    void SoundAlarm(AntGroup g)
    {
        var truck = TruckEntity.Find(g.targetTruckId);
        if (!g.aggro || truck == null)
        {
            g.alertPending = false;
            return;
        }
        if (g.Materialized == 0) return;
        g.alertPending = false;
        g.lastAlert = Time.time;
        ants.AlertGroup(g, truck.transform.position);
    }

    void Disengage(AntGroup g)
    {
        // Only clear the fight here: Engage calls Plan, which can call StartRetreat -> Disengage.
        // UpdateTarget handles acquisition on a later tick, respecting retreat and leash rules.
        g.aggro = false;
        g.targetTruckId = 0;
        g.engaged = false;
        if (g.tactic != AntTactic.Retreat) g.tactic = AntTactic.Idle;
    }

    // Blood scent: a nearly dead truck makes every group hunt it to the end, as if enraged - no leash
    // limit, no retreat, no breaking off under the towers, whatever their numbers or losses.
    const float BloodScentHealth = 0.3f;   // truck health share below which ants smell it
    const float BloodScentRange = 300f;    // m from the group
    public bool Hunting(AntGroup g)
    {
        if (g.Enraged) return true;
        foreach (var t in TruckEntity.All)
        {
            if (!t.IsAlive || t.IgnoredByAnts || t.Health == null || t.Health.Max <= 0f) continue;
            if (t.Health.Current / t.Health.Max >= BloodScentHealth) continue;
            if (FlatDistance(g.position, t.transform.position) < BloodScentRange) return true;
        }
        return false;
    }

    // Is 'pos' inside the area the group fights in?
    public bool InLeash(AntGroup g, Vector3 pos)
    {
        Vector3 center = g.position;
        float r;
        bool hunting = Hunting(g);
        if (hunting) r = settings.enragedRadius + settings.dematerializeHysteresis;
        else if (g is Anthill) r = settings.leashRadius;
        else if (g is Raid)
        {
            r = settings.raidLeashRadius;
            // A moving pack gives up when the truck outruns the pack, not when it crosses
            // the arbitrary point where the chase first began.
        }
        else r = settings.escortLeash;
        // Sight grows by combatSightMul, so does the give-up distance (else they would see and drop at once).
        if (!hunting) r *= settings.combatSightMul;
        r *= NightMods.Leash(settings);
        float sinceHurt = Time.time - g.lastHurt;
        if (sinceHurt < HurtMemory) r *= settings.hurtLeashFactor;
        // A hill that is being shot from afar (manual fire reaches 700 m) hunts the shooter, up to huntLeash.
        if (g is Anthill && sinceHurt < settings.huntMemory) r = Mathf.Max(r, settings.huntLeash);
        if (g is Raid response && response.retaliation) r = Mathf.Max(r, Mathf.Max(settings.huntLeash, response.retaliationRange));
        if (FlatDistance(center, pos) > r) return false;
        // A truck outside the perimeter remains reachable, including directly beside a wall.
        // Only entering the base ends a normal chase; tower range is not a movement barrier.
        return LureExempt(g) || (g is Raid counterattack && counterattack.retaliation)
            || Defense == null || !Defense.IsInside(pos) || !InBaseDanger(pos);
    }

    public float PassiveSight(AntGroup g)
    {
        bool hunting = Hunting(g);
        return NightMods.Sight(settings, hunting) * (g is Anthill && !hunting ? 0.75f : 1f);
    }

    // A static hill outside materialization range cannot move its defenders toward a shooter.
    // Send one real, bounded soldier group instead; the abstract raid can close that distance.
    void RespondToHillAttack(Anthill h, TruckEntity source)
    {
        Raid response = null;
        foreach (var r in raids)
            if (r.retaliation && r.sourceId == h.id && r.Population > 0)
            {
                if (r.tactic == AntTactic.Retreat || r.destination != null) return;
                response = r;
                break;
            }
        if (response == null)
        {
            int reserve = Mathf.CeilToInt(h.guardSoldiers * 0.5f);
            int n = Mathf.Min(Mathf.Max(1, LevelOf(h).raidSoldiers), h.Soldiers - reserve);
            if (n <= 0) return;
            response = CreateRaid(h.position + RandomOffset(h.radius + 6f), n, 0, h.id);
            response.retaliation = true;
            h.counts[(int)AntRoleType.Soldier] -= n;
            h.guardSoldiers = Mathf.Min(h.guardSoldiers, h.Soldiers);
            MoveExcess(h, response);
            RaidsLaunched++;
        }
        response.aggro = true;
        response.targetTruckId = source.Id;
        response.retaliationRange = Mathf.Max(response.retaliationRange,
            FlatDistance(response.position, source.transform.position) + settings.dematerializeHysteresis);
        response.lastHurt = Time.time;
        response.state = RaidState.Chase;
        if (!response.engaged) Engage(response, response.position);
    }

    // Groups near a fight join it (each by its own rules, see the top).
    void CallForHelp(AntGroup g)
    {
        var truck = TruckEntity.Find(g.targetTruckId);
        if (truck == null) return;
        Vector3 fight = g.position;
        Vector3 tp = truck.transform.position;
        for (int i = 0; i < groups.Count; i++)
        {
            var h = groups[i];
            if (h == g || h.aggro || h.removed || h.tactic == AntTactic.Retreat || h.Population <= 0) continue;
            if (FlatDistance(h.position, fight) > settings.helpRadius) continue;
            Vector3 leashPoint = h.position;
            switch (h)
            {
                case Anthill hill:
                    if (!InLeash(hill, tp)) continue;
                    break;
                case Raid r:
                    if (r.Storming || r.destination != null) continue;
                    leashPoint = fight;
                    break;
                case Forager f:
                    if (f.Soldiers == 0 || !InLeash(f, tp)) continue;
                    break;
                default:
                    continue;
            }
            h.aggro = true;
            h.targetTruckId = truck.Id;
            Engage(h, leashPoint);
        }
    }

    // Fighting strength: soldiers count fully (a giant like a whole squad), workers a little.
    float Strength(AntGroup g) => g.Soldiers * (g.giants ? Mathf.Lerp(settings.SoldierStrength, 10f, ants.HiveGiantChance(g)) : g.hunter ? 6f : settings.SoldierStrength)
        + g.Workers * settings.WorkerStrength + BossSystem.RaidWeight(g as Raid) * settings.SoldierStrength;

    // Is there a safe place (an anthill, or a group with soldiers) the group reaches before the
    // truck catches it? Workers only run when it is; a cornered group fights instead.
    bool TryEscape(AntGroup g, out Anthill hill, out Vector3 dest)
    {
        hill = Refuge(g.position);
        dest = hill != null ? hill.position : g.position;
        float best = hill != null ? FlatDistance(g.position, hill.position) : float.MaxValue;
        for (int i = 0; i < groups.Count; i++)
        {
            var h = groups[i];
            if (h == g || h.removed || h.Soldiers <= 0 || h.tactic == AntTactic.Retreat || h is Anthill) continue;
            if (h is Raid r && (r.Storming || r.destination != null)) continue;
            float d = FlatDistance(h.position, g.position);
            if (d >= best || d > settings.helpRadius) continue;
            best = d;
            hill = null;
            dest = h.position;
        }
        if (best == float.MaxValue) return false;
        if (best <= settings.courageSafeDist) return true;
        var truck = TruckEntity.Find(g.targetTruckId);
        if (truck == null) return true;
        float truckDist = FlatDistance(g.position, truck.transform.position);
        float tAnt = best / Mathf.Max(1f, settings.retreatSpeed);
        float tTruck = truckDist / Mathf.Max(truck.Speed, settings.courageTruckSpeedFloor);
        return tAnt < tTruck;
    }

    // Lost too many since the fight began.
    bool Broken(AntGroup g) => g.Population < g.engageStrength * (1f - settings.moraleBreak);

    // Strength of the other groups around that fight or would (anthill soldiers at home count).
    float AlliedStrength(AntGroup g)
    {
        float sum = 0f;
        for (int i = 0; i < groups.Count; i++)
        {
            var h = groups[i];
            if (h == g || h.removed || h.tactic == AntTactic.Retreat) continue;
            if (h is Anthill hill && hill.IsRuins) continue;
            if (h is Raid r && (r.Storming || r.destination != null)) continue;
            if (FlatDistance(h.position, g.position) > settings.helpRadius) continue;
            sum += h is Anthill ? h.Soldiers * settings.SoldierStrength : Strength(h);
        }
        return sum;
    }

    void Plan(AntGroup g)
    {
        switch (g)
        {
            case Anthill h:
                bool hillHit = Time.time - h.lastHillHit < HillHitMemory;
                g.tactic = h.IsRuins || hillHit || h.queenOut || h.Soldiers == 0 ? AntTactic.AllHands : AntTactic.Defend;
                return;
            case Expedition e:
                g.tactic = !e.Building ? AntTactic.Escort : e.Soldiers == 0 ? AntTactic.AllHands : AntTactic.Defend;
                return;
            case Forager f:
                if ((f.Soldiers == 0 || (Broken(f) && AlliedStrength(f) < Strength(f))) && TryEscape(f, out _, out _)) StartRetreat(f);
                else g.tactic = f.Soldiers == 0 ? AntTactic.AllHands : AntTactic.Escort; // cornered workers fight
                return;
            case Raid r:
                if (r.Storming || r.destination != null)
                {
                    g.tactic = AntTactic.Assault;
                    return;
                }
                // Pursuing a reachable truck outside the wall is not a base assault.
                var chasedTruck = TruckEntity.Find(r.targetTruckId);
                bool outsideChase = r.aggro && chasedTruck != null && Defense != null
                    && !Defense.IsInside(chasedTruck.transform.position);
                if (!outsideChase && !Hunting(r) && Defense != null && InTowerRange(r.position))
                {
                    if (r.judgeStart == 0) r.judgeStart = Mathf.Max(1, r.Population);
                    var verdict = BaseVerdict(r, false);
                    if (verdict != BaseCall.Stay)
                    {
                        ApplyBaseVerdict(r, verdict);
                        return;
                    }
                }
                else r.judgeStart = 0;
                // Giants don't run.
                if (!Hunting(r) && !r.giants && !r.hunter && !r.stand && !r.retaliation)
                {
                    float own = Strength(r), allies = AlliedStrength(r);
                    if ((own + allies * 0.5f < settings.retreatStrength || (Broken(r) && allies < own)) && TryEscape(r, out _, out _))
                    {
                        StartRetreat(r);
                        return;
                    }
                }
                g.tactic = r.Soldiers >= settings.SurroundSoldiers ? AntTactic.Surround : AntTactic.Assault;
                return;
        }
    }

    enum BaseCall { Stay, Storm, BreakOff }

    // The base's kill zone for a lure: in range of a live tower, or at the walls (plus baseLureMargin).
    // Fighting groups neither start nor keep a chase of a truck standing here (InLeash), so a wide
    // sight cannot be used to pull them under the guns. Storming raids, enraged groups, giants and
    // hunters are exempt (they are meant to attack the base / do not run).
    bool InBaseDanger(Vector3 pos)
    {
        if (Defense == null || Defense.HeadquartersLost) return false;
        return InTowerRange(pos, settings.baseLureMargin) || Defense.NearBase(pos, settings.baseLureMargin);
    }

    bool LureExempt(AntGroup g) =>
        Hunting(g) || g.giants || g.hunter || (g is Raid r && (r.Storming || r.destination != null));

    bool InTowerRange(Vector3 pos, float extra = 0f)
    {
        var towers = Defense != null ? Defense.Towers : null;
        if (towers == null) return false;
        foreach (var tw in towers.Towers)
            if (!tw.structure.destroyed && FlatDistance(tw.structure.center, pos) <= tw.Range + settings.formationRadius + extra) return true;
        return false;
    }

    // A raid sizing up the base. lostTarget: the truck is gone, so there is nothing to chase —
    // strong raids storm, the others leave. While chasing, only a raid that is too weak or is
    // losing ants to the towers breaks off; the rest keeps chasing.
    BaseCall BaseVerdict(Raid r, bool lostTarget)
    {
        var bd = Defense;
        if (bd == null || bd.HeadquartersLost) return BaseCall.Stay;
        int live = 0;
        if (bd.Towers != null)
            foreach (var tw in bd.Towers.Towers) if (!tw.structure.destroyed) live++;
        bool strong = r.giants || r.hunter || live == 0
            || Strength(r) + AlliedStrength(r) * 0.5f >= live * settings.baseJudgeStrengthPerTower;
        bool bleeding = r.judgeStart > 0 && r.Population <= r.judgeStart * (1f - settings.baseJudgeLossFrac);
        if (strong && !bleeding) return lostTarget && !GraceActive ? BaseCall.Storm : BaseCall.Stay;
        // Giants and hunters don't run (as everywhere else).
        if (r.giants || r.hunter) return BaseCall.Stay;
        return BaseCall.BreakOff;
    }

    void ApplyBaseVerdict(Raid r, BaseCall call)
    {
        r.judgeStart = 0;
        if (call == BaseCall.Storm && DebugOptions.AntsIgnoreBase) return;
        if (call == BaseCall.Storm)
        {
            r.state = RaidState.Siege;
            r.tactic = AntTactic.Assault;
        }
        else if (call == BaseCall.BreakOff)
        {
            StartRetreat(r);
            if (r.destination == null && r.tactic == AntTactic.Retreat && r.retreatUntil <= Time.time)
            {
                // No refuge to run to: just get away from the base for a while.
                Vector3 away = r.position - BaseCenter;
                away.y = 0f;
                if (away.sqrMagnitude < 1f) away = Vector3.forward;
                Vector3 wp = r.position + away.normalized * settings.raidStep.y;
                wp.y = ants.GroundHeight(wp);
                r.waypoint = wp;
                r.retreatUntil = Time.time + LoneRetreatTime;
            }
        }
    }

    void StartRetreat(AntGroup g)
    {
        var truck = TruckEntity.Find(g.targetTruckId);
        g.tactic = AntTactic.Retreat;
        Disengage(g);
        if (g is Forager f)
        {
            // Home, with the find or without it.
            f.state = ForagerState.Return;
            return;
        }
        if (g is Raid r)
        {
            r.state = RaidState.Roam;
            if (!TryEscape(r, out var refuge, out var dest)) return;
            if (refuge != null)
            {
                // Joins the hill's defenders (MoveRaid → JoinGroup).
                r.destination = refuge;
                return;
            }
            // Runs to the nearest group with soldiers.
            dest.y = ants.GroundHeight(dest);
            r.waypoint = dest;
            r.retreatUntil = Time.time + LoneRetreatTime;
        }
    }

    // Nearest living anthill within refugeRadius.
    Anthill Refuge(Vector3 pos)
    {
        Anthill best = null;
        float bestDist = settings.refugeRadius;
        for (int i = 0; i < anthills.Count; i++)
        {
            var h = anthills[i];
            if (h.IsRuins || h.abomination) continue;
            float d = FlatDistance(pos, h.position);
            if (d < bestDist)
            {
                bestDist = d;
                best = h;
            }
        }
        return best;
    }
}
