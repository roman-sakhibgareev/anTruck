using System.Collections.Generic;
using UnityEngine;

public enum GroupKind { Anthill, Raid, Expedition, Forager }

public enum ExpeditionState { Travel, Build, Stalled }

public enum RaidState { Roam, Chase, Siege }

public enum ForagerState { Out, Gather, Return }

public enum AnthillState { Intact, Damaged, Ruins }

// How a group deals with the truck it is fighting (AntTactics picks it):
// Defend   — anthill: soldiers sortie inside the territory, workers stay by the hill;
// AllHands — everybody bites (the hill itself is under fire, or no soldiers are left at home);
// Escort   — column / expedition: soldiers fight, workers carry on with their task;
// Assault  — soldiers charge first, workers follow once the soldiers are in contact;
// Surround — a big pack fans out and closes in on the truck from all sides;
// Retreat  — too weak or broken: run to the nearest anthill (and join it), bite only in reach.
public enum AntTactic { Idle, Defend, AllHands, Escort, Assault, Surround, Retreat }

// Abstract "owner" of ants. counts[role] (workers, soldiers) are the true numbers of ants in
// the group; the ones currently standing near a truck as GameObjects are listed in 'ants'
// and are part of those numbers, not extra. Killing a materialized ant lowers its count;
// despawning one (trucks drove away) does not. A group may have a queen: her health lives
// here and in the materialized queen ant (kept in sync), killing her is the group's end.
public abstract class AntGroup
{
    public int id;                     // stable entity id (EntityIds), kept in saves
    public Vector3 position;           // anchor on the ground: anthill centre / group position
    public readonly int[] counts = new int[AntRole.RegularCount];
    public bool aggro;                 // whole group is attacking a truck…
    public int targetTruckId;          // …this one
    public bool removed;
    public AnthillSystem system;
    public readonly List<AntManager.Ant> ants = new List<AntManager.Ant>();
    public float radius;               // area the group's ants keep out of (anthill dome)
    public int tier;                   // evolution tier its ants were born with (Evolution)
    public Vector3[] spawnPath;        // way out of the entrance the last SpawnSpot picked
    public bool giants;                // its soldiers are giants (an abomination hive and its raids)
    public int pendingGiant = -1;      // hive soldier about to come out: 1 giant, 0 ordinary, -1 not rolled yet (kept while it waits its turn)
    public float nextGiantOut;         // earliest time the next giant may leave the hill (they leave one by one)
    public bool allGiants;             // every soldier is a giant: the giant leaders a hive sends to a muster (the hill's own guards are only hiveGiantShare giants)
    public bool hunter;                // a lone elite roaming the map (Raid): its soldier is always elite
    public bool stand;                 // wild larva brood (Raid): no home to flee to, so it never retreats

    // Elites that are not on the map (despawned soldiers), and soldiers already rolled as plain:
    // driving away and coming back must not re-roll them (see AntManager.ApplyElite).
    public readonly List<EliteData> elites = new List<EliteData>();
    public int plainStored;
    public bool eliteBrood;            // hatched from a secret-site egg (SecretSites): every soldier is an elite
    public bool AlwaysElite => hunter || eliteBrood;
    public int giantKind;              // …of this kind (AntRole.GiantType: the hive's variant)

    // Queen
    public bool hasQueen;
    public float queenHealth;
    public float queenMaxHealth;
    public AntManager.Ant queenAnt;    // materialized queen, or null
    public float queenTrailGap = 1f;   // metres to the next drop (1.5 / 2 / 2.5 m, random)
    public Vector3 queenTrailPos;      // where the queen last dropped blood on her trail

    // Fight bookkeeping of the materialized ants (Time.time): when the group's attack began and
    // when a soldier (or the queen) last reached the truck. Workers wait for the soldiers.
    public float aggroSince = -1f;
    public float soldierContact = -100f;

    // Tactics (AntTactics): the plan, where the fight began (leash centre of roaming groups and
    // of helpers), the population then (morale), when the group was last hurt by the target.
    public AntTactic tactic;
    public bool engaged;
    public Vector3 engagePoint;
    public int engageStrength;
    public float lastHurt = -100f;
    public float retreatUntil;         // a retreat with no anthill to run to: until this time
    public float searchUntil;          // lost the truck at the leash edge: the fighters search its last position until this time
    public Vector3 lastSeenPos;
    public Vector3 lastSeenVel;        // truck velocity when it was lost: the search goes where it was heading
    public float lastAlert = -100f;    // Time.time its ants last sounded the alarm (Alert clip)
    public bool alertPending;          // …and will as soon as some of them are on the map

    // Travel direction of the anchor (smoothed, flat) for the wavy march; refreshed lazily once
    // per frame by the first ant that asks (AntManager.GroupIntent).
    public Vector3 travelDir = Vector3.forward;
    public float wavePhase = UnityEngine.Random.value * 6.2832f;
    Vector3 headingLastPos;
    int headingFrame = -1;
    public void UpdateTravelDir()
    {
        if (headingFrame == Time.frameCount) return;
        headingFrame = Time.frameCount;
        Vector3 d = position - headingLastPos;
        d.y = 0f;
        headingLastPos = position;
        if (d.sqrMagnitude > 1e-6f) travelDir = Vector3.Slerp(travelDir, d.normalized, 0.1f);
    }

    // Scratch values of the materializer, refreshed every frame.
    public float playerDistance;
    public int desired;
    public bool holdAnts;   // anchor out of range but ants near the truck: neither spawn nor despawn

    public abstract GroupKind Kind { get; }
    public int Workers => counts[(int)AntRoleType.Worker];
    public int Soldiers => counts[(int)AntRoleType.Soldier];
    public int Population => counts[0] + counts[1];
    public int Materialized => ants.Count;
    public virtual bool IsTraveling => false;    // ants walk in formation around the moving anchor
    public virtual float TravelSpeed => 3f;
    // Every ant of the group attacks trucks on sight (no queen to guard any more).
    public virtual bool Enraged => false;
    // Radius of the hill (anthill or construction site) the group's ants stay off; 0 = none.
    public virtual float HillRadius => 0f;
    // The queen is seen on the map (else she stays hidden: numbers only).
    public virtual bool QueenShown => true;

    // A soldier went back into the group's numbers (despawned, not killed).
    public void StoreAnt(AntManager.Ant a)
    {
        if (a.Role != AntRoleType.Soldier) return;
        if (a.affixes != EliteAffix.None) elites.Add(new EliteData { affixes = a.affixes, name = a.eliteName });
        else plainStored++;
        TrimStored(0);
    }

    // Stored ones can't outnumber the soldiers that are not on the map.
    void TrimStored(int extra)
    {
        int cap = Mathf.Max(0, Soldiers - MaterializedOf(AntRoleType.Soldier) + extra);
        while (elites.Count + plainStored > cap)
        {
            if (plainStored > 0) plainStored--;
            else elites.RemoveAt(0);
        }
    }

    // A soldier is about to appear: 1 = it is a stored elite (data), 2 = a stored plain one, 0 = new (roll).
    public int TakeStored(out EliteData data)
    {
        data = null;
        TrimStored(1);
        if (elites.Count > 0)
        {
            data = elites[elites.Count - 1];
            elites.RemoveAt(elites.Count - 1);
            return 1;
        }
        if (plainStored > 0)
        {
            plainStored--;
            return 2;
        }
        return 0;
    }

    public int MaterializedOf(AntRoleType role)
    {
        int n = 0;
        for (int i = 0; i < ants.Count; i++) if (ants[i].Role == role) n++;
        return n;
    }

    // A materialized ant of this group was killed.
    public virtual void OnKilled(AntRoleType role)
    {
        int r = (int)role;
        if (r < counts.Length && counts[r] > 0) counts[r]--;
    }

    // Where a sitting queen stays (anthill); false = she moves with the group.
    public virtual bool QueenPose(out Vector3 position, out Vector3 heading)
    {
        position = default;
        heading = Vector3.forward;
        return false;
    }

    // Spawn spot for a newly materialized ant (anthill entrances); false = around the anchor.
    public virtual bool SpawnSpot(AntRoleType role, out Vector3 position, out Vector3 heading)
    {
        spawnPath = null;
        position = default;
        heading = Vector3.forward;
        return false;
    }
}

public class Anthill : AntGroup, IDamageable
{
    public int level = 1;
    public int colonyId;               // the town (AntColony) it belongs to
    public bool abomination;           // mega hive (an evolved hill, Tier = giantKind + 1): lays giants, never levels up
    public int morphTier;              // > 0 while it mutates into this mega tier (not saved)
    public float morphTimer;
    public float quiet;                // seconds the player has left it alone (mega evolution, AnthillSystem.Mega)
    public AnthillState state;
    public int guardSoldiers;          // part of counts[Soldier] that stays home
    public float raidTarget;           // adaptive raid size this hill asks for (ADAPTIVE_RAIDS.md; saved, 0 = base size)
    public float raidLastTime;         // Time.time of its last raid contribution / outcome (not saved; 0 = unknown)
    public RaidMuster raidMuster;      // the muster it is currently feeding (not saved)
    public float burnUntil, burnTick; // Time.time the fire dies out (AnthillSystem.Burn; not saved)
    public int burnSource, burnStacks;
    public float productionTimer;
    public float health;               // the anthill's own hit points (the queen has hers)
    public float maxHealth;
    public float levelProgress;        // supplies towards the next level
    public float queenProgress;        // supplies towards the next young queen
    public bool queenReady;            // young queen born, waiting for her escort
    public float forageTimer;          // until the next forager column may leave
    public int outWorkers;             // workers / soldiers currently out in forager columns
    public int outSoldiers;
    public float totalSupplies;        // statistics
    public float food;                 // stored supplies that pay for laying ants (settings.foodEconomy)
    public float broodTimer;           // fought over: quiet time so far before the next wave (AnthillSystem.Brood; not saved)
    public float queenLaid;            // soldiers the queen squirted out of her own brood, grows back inside (not saved)
    public bool queenFleeing;          // out and running for her life (not saved: a reload puts her back inside)
    public Vector3 queenFleeTarget;
    public bool queenFleeToAlly;       // the target is an allied hill (else a point away from the truck)
    public Vector3 queenFleePos;       // where she was last seen while running
    public float ruinsTimer;
    public float queenYaw;             // where she looks
    public float expeditionTimer;      // retry timer while a young queen waits for a site
    // The queen lives inside the hill. Below queenEmergeThreshold of its health, while it is
    // under attack, she comes out to fight and lays an ant a second; once things calm down
    // she walks back in (queenReturning) and is hidden again.
    public bool queenOut;
    public bool queenReturning;
    public float queenSpawnTimer;
    public float queenCalmTimer;
    public int queenSpawned;
    public float lastHillHit = -100f;  // Time.time the dome was last hit by a truck
    // Last stand: hill health at or below settings.lastStandFrac, until it is back above lastStandResume.
    // Nobody heals then; ants that are inside come out and fight.
    public bool lastStand;    public AnthillView view;
    // Dirt heaps around the hill (AnthillSystem.Mounds): bit i = slot i is built.
    public int moundMask;
    public float moundProgress;        // 0..1 towards the next heap
    // Shield ants (AnthillSystem.Shield): the wall (made when it is needed), shield ants lost and not yet replaced.
    public ShieldWall wall;
    public int shieldLost;
    public float shieldReplace;
    public int shieldDebug;            // debug: this many shield ants whatever the level…
    public float shieldDebugUntil;     // …and the hill counts as shot at until this Time.time
    public readonly List<AntMound> mounds = new List<AntMound>();   // the real heaps (a truck is near)
    public int moundShownLevel;

    public override GroupKind Kind => GroupKind.Anthill;
    public override bool QueenShown => queenOut || queenReturning;
    public bool IsRuins => state == AnthillState.Ruins;
    public int Raiders => Population - guardSoldiers;
    public int TotalWorkers => Workers + outWorkers;
    public int TotalSoldiers => Soldiers + outSoldiers;
    public override bool Enraged => IsRuins;
    public override float HillRadius => radius;

    public bool IsAlive => !removed && !IsRuins;
    public int Id => id;
    public void TakeDamage(float amount, int sourceId) => system.DamageAnthill(this, amount, sourceId);
    public void Kill(int sourceId) => system.DamageAnthill(this, health + 1f, sourceId);

    public override void OnKilled(AntRoleType role)
    {
        base.OnKilled(role);
        quiet = 0f;
        // Guards defend the hill: a killed soldier is taken off the guard first.
        if (role == AntRoleType.Soldier && guardSoldiers > 0) guardSoldiers--;
        guardSoldiers = Mathf.Min(guardSoldiers, Soldiers);
    }

    public override bool SpawnSpot(AntRoleType role, out Vector3 pos, out Vector3 heading)
    {
        // The queen comes out of an entrance too (right away: she is only shown when she leaves).
        float interval = role == AntRoleType.Queen ? 0f : system.settings.entranceSpawnInterval;
        if (view != null && view.TakeEntrance(interval, out pos, out heading, out spawnPath)) return true;
        spawnPath = null;
        pos = default;
        heading = Vector3.forward;
        return false;
    }
}

// Forager column: workers carrying supplies home from a random spot of the anthill's foraging
// area, with escort soldiers. Walks Out to the spot, Gathers there for a while, then Returns and
// delivers (supplies fill the anthill's level and young-queen bars, the ants rejoin the anthill).
public class Forager : AntGroup
{
    public ForagerState state;
    public Vector3 target;
    public int sourceId;               // the anthill it belongs to
    public bool carrying;              // picked up supplies
    public float gatherTimer;
    public Vector3 heading = Vector3.forward;

    public override GroupKind Kind => GroupKind.Forager;
    public override bool IsTraveling => state != ForagerState.Gather;
    public override float TravelSpeed => system == null ? 2.4f
        : tactic == AntTactic.Retreat ? system.settings.retreatSpeed
        : aggro ? system.settings.forageSpeed * 1.3f   // under attack: hurry on
        : system.settings.forageSpeed;
}

// Raid: raiders sent out by an anthill (or what is left of one whose queen died). Roams the
// map with a drift towards the player's base, attacks trucks it meets, storms the base when
// close enough (after the grace period), merges with other raids it meets.
public class Raid : AntGroup
{
    // Pin the marker to a living ant near the formation's centre, never empty space between wings.
    public Vector3 MapPosition
    {
        get
        {
            Vector3 centre = Vector3.zero;
            int count = 0;
            foreach (var ant in ants)
                if (ant.alive) { centre += ant.position; count++; }
            if (count == 0) return position;
            centre /= count;
            Vector3 result = position;
            float best = float.PositiveInfinity;
            foreach (var ant in ants)
            {
                if (!ant.alive) continue;
                Vector3 delta = ant.position - centre;
                float distance = delta.x * delta.x + delta.z * delta.z;
                if (distance < best) { best = distance; result = ant.position; }
            }
            return result;
        }
    }

    public RaidState state;
    public Vector3 waypoint;
    public int sourceId;               // anthill it came from (0 = none)
    public AntGroup destination;       // reinforcement: walks to this group and joins it
    public bool enraged;               // leftovers of a destroyed anthill: attack everything
    public int shields;                // of its soldiers this many are shield ants (1-2, rolled at the launch; they fight as soldiers)
    public bool insideBase;            // storming: got through the walls
    public int siegeTarget = -1;       // abstract storming: structure being attacked (-1 = none)
    public float siegeDamage;          // abstract storming: tower damage not yet turned into dead ants
    public int judgeStart;             // ants it had when it came into tower range (0 = not in range); not saved
    public RaidMuster muster;          // pooled adaptive raid it belongs to (not saved)
    public Vector3 stagePoint;         // muster: where it waits for the other sub-raids
    public bool staged;                // muster: it is at its staging point

    public override GroupKind Kind => GroupKind.Raid;
    public override bool IsTraveling => true;
    public override float TravelSpeed => system == null ? 3f : tactic == AntTactic.Retreat ? system.settings.retreatSpeed : system.settings.raidSpeed * NightMods.Speed(system.settings);
    public override bool Enraged => enraged;
    public bool Storming => state == RaidState.Siege;
    public bool openingQuestRaid;      // scripted opening squad: must remain distinct until wiped
    public bool retaliation;           // soldiers sent specifically after an anthill's attacker
    public float retaliationRange;     // initial attacker distance plus room to close the gap
    public bool IsRaidSquad => !hunter && !stand && !eliteBrood && !enraged;
}

// Expedition: a young queen with an escort walking to a spot closer to the player's base,
// where the workers build a new anthill (the L1 model rising out of the ground; the more
// workers, the faster). Queen killed → cancelled, the escort becomes a raid. No workers left
// → the building stops, the parent is asked for workers; after a timeout the expedition falls
// apart. Built → an L1 anthill with this queen, the surviving soldiers are its guard.
public class Expedition : AntGroup
{
    public ExpeditionState state;
    public Vector3 target;
    public int parentId;
    public string reason;              // why it left (SessionLog only, not saved): young-queen, timeline, queen-escape, debug
    public int colonyId;               // town the new hill joins (a new town is created at launch)
    public bool abomination;           // builds the colony's abomination hive
    public float progress;             // 0..1 building
    public float stallTimer;           // time left waiting for workers
    public bool reinforcementSent;
    public float queenYaw;
    public AnthillView view;           // construction site (from Build on)

    public override GroupKind Kind => GroupKind.Expedition;
    public bool Building => state != ExpeditionState.Travel;
    public override bool IsTraveling => state == ExpeditionState.Travel;
    public override float TravelSpeed => system != null ? system.YoungQueenSpeed : 1.5f;
    public override float HillRadius => Building ? radius : 0f;

    public override bool QueenPose(out Vector3 pos, out Vector3 heading)
    {
        heading = Quaternion.Euler(0f, queenYaw, 0f) * Vector3.forward;
        pos = position;
        // On the way she walks with the escort; at the site she waits next to it.
        if (!Building || view == null) return false;
        return view.QueenPose(queenYaw, system.QueenWidth, out pos, out heading);
    }
}
