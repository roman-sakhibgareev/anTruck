using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Truck Prototype/Anthill Settings", fileName = "AnthillSettings")]
public class AnthillSettings : ScriptableObject
{
    [Serializable]
    public struct AnthillLevel
    {
        [Tooltip("Model (Anthill_L<n> prefab: Intact / Damaged / Ruins, colliders, spawn points).")]
        public GameObject prefab;
        [Tooltip("Dome diameter of the model at scale 1, m.")]
        public float diameter;
        [Tooltip("Dome height of the model at scale 1, m.")]
        public float height;
        [Tooltip("The model is built this much bigger in the world (0 = 1).")]
        public float modelScale;
        [Tooltip("Hit points of the anthill itself. The queen has the same (SetAnthillLevel); the queenHealth field below is unused.")]
        public float health;
        [Tooltip("Most workers / soldiers the anthill owns (at home and out foraging).")]
        public int workerCap;
        public int soldierCap;
        [Tooltip("Supplies needed to reach the next level.")]
        public float levelUpSupplies;
        [Tooltip("Supplies needed to raise a young queen.")]
        public float queenSupplies;
        [Tooltip("Seconds to produce one ant.")]
        public float productionInterval;
        [Tooltip("Guard soldiers: filled first, they stay at home.")]
        public int guardLimit;
        [Tooltip("Share of workers among the ants the queen lays (the caps limit each kind).")]
        [Range(0f, 1f)] public float workerShare;
        [Tooltip("Unused since the caps (workerCap / soldierCap).")]
        public int raiderCap;
        [Tooltip("The queen's own health (not the anthill's).")]
        public float queenHealth;
        [Tooltip("The queen sits on top of the dome (else next to it — she is bigger than the small hill).")]
        public bool queenOnTop;
        [Tooltip("A raid leaves when this many raiders have gathered (soldiers / workers).")]
        public int raidSoldiers;
        public int raidWorkers;
        [Tooltip("Colour on the maps.")]
        public Color color;

        public float Scale => modelScale > 0f ? modelScale : 1f;
        // Size in the world.
        public float Diameter => diameter * Scale;
        public float Height => height * Scale;
    }

    [HideInInspector] public bool suppliesMigrated;
    [HideInInspector] public bool mapV2Migrated;
    [HideInInspector] public bool mapV3Migrated;
    [HideInInspector] public bool levelsV2;
    [HideInInspector] public bool antsV4Migrated;
    [HideInInspector] public bool ringV5Migrated;

    [System.Serializable]
    public struct VillageSite
    {
        public Vector2 center;      // world x, z
        public float radius;        // the built-up area, m
        public int houses;
        public PoiKind kind;        // village, town, sanatorium, factory, research institute (Docs/Design/MAP_POI.md)
    }

    [Tooltip("Villages of the map (written by the scene builder): foraging loot and places for ant towns.")]
    public VillageSite[] villages;

    [Tooltip("Points of interest (written by the scene builder): towns and complexes whose buildings PoiSystem builds at runtime.")]
    public PoiSite[] pois;

    [Header("World")]
    [Tooltip("Use 'seed' for every new game instead of a random one (to reproduce a layout).")]
    public bool useFixedSeed;
    [Tooltip("Seed for the initial anthill layout when useFixedSeed is on.")]
    public int seed = 12345;

    [Header("Simulation")]
    [Tooltip("How often (game seconds) anthill timers, raids and expeditions are simulated.")]
    public float simTickInterval = 0.5f;

    [Header("Materialization")]
    [Tooltip("Groups closer than this to the truck appear as real ants.")]
    public float materializeRadius = 280f;
    [Tooltip("Ruins and leftovers of a destroyed anthill attack trucks this close.")]
    public float enragedRadius = 150f;
    [Tooltip("Extra distance before a materialized group is turned back into numbers.")]
    public float dematerializeHysteresis = 25f;
    public int maxMaterializedAnts = 800;
    public int maxSpawnsPerFrame = 20;
    public int maxDespawnsPerFrame = 40;
    [Tooltip("New ants of a materialized anthill come out of each entrance at most this often, s.")]
    public float entranceSpawnInterval = 0.35f;
    [Tooltip("Seconds between two giants leaving the same hill (they are huge: one by one so they do not clip).")]
    public float giantEntranceInterval = 4f;

    [Header("Ant behaviour")]
    [Tooltip("Guards wander this far from the edge of their anthill.")]
    public float guardRadius = 18f;
    [Tooltip("Truck this close to an ant or its anthill makes the whole group attack (how far ants see).")]
    public float aggroRadius = 70f;
    [Tooltip("Anthill territory: its ants stop chasing and go home when the truck is this far from the hill.")]
    public float leashRadius = 130f;
    [Tooltip("Multiplier of the fighting ants' sight (aggroRadius) AND of their give-up distances (leashRadius, escortLeash, raidLeashRadius) - sight and leash grow together. Not for enraged ruins, giants' state, foragers' finds.")]
    public float combatSightMul = 2f;
    [Tooltip("Fighting groups do not start or keep a chase of a truck within tower range + this many m of the base (or of its walls): no luring them under the guns.")]
    public float baseLureMargin = 40f;
    [Tooltip("Spread of ants walking together in a group.")]
    public float formationRadius = 5f;

    [Header("Tactics (AntTactics)")]
    [Tooltip("A group in a fight calls the groups this close to it for help.")]
    public float helpRadius = 160f;
    [Tooltip("Escort soldiers of a column / expedition leave it for a truck at most this far.")]
    public float escortLeash = 60f;
    [Tooltip("Retreating ants run to an anthill at most this far away (else they just run away from the truck).")]
    public float refugeRadius = 450f;
    [Tooltip("Worker courage: how much a worker counts in a group's fighting strength (a soldier is 1).")]
    public float workerStrength = 0.6f;
    [Tooltip("A group this close to its refuge (anthill or soldiers) always runs for it, whatever the truck does.")]
    public float courageSafeDist = 25f;
    [Tooltip("Assumed truck speed (m/s) when judging whether a retreat is outrun, if the truck is slower or stopped.")]
    public float courageTruckSpeedFloor = 12f;
    [Tooltip("Speed of a retreating group, m/s.")]
    public float retreatSpeed = 7f;
    [Tooltip("Fighting strength (soldiers + 0.3 x workers, helpers on the way count half) below which a group retreats.")]
    public float retreatStrength = 5f;
    [Tooltip("A group that has lost this share of its numbers since the fight began breaks and retreats (unless helped).")]
    [Range(0f, 1f)] public float moraleBreak = 0.55f;
    [Tooltip("Base judgment: fighting strength a raid needs per live tower to storm the base (when the truck dies or hides near it) instead of backing off.")]
    public float baseJudgeStrengthPerTower = 4f;
    [Tooltip("Base judgment: a raid that lost this share of its ants since coming into tower range breaks off the chase.")]
    [Range(0f, 1f)] public float baseJudgeLossFrac = 0.3f;
    [Tooltip("Soldiers needed for a pack to surround the truck instead of charging straight at it.")]
    public int surroundSoldiers = 8;
    [Tooltip("Being shot extends a group's leash this many times (it goes after the shooter).")]
    public float hurtLeashFactor = 1.4f;
    [Tooltip("An anthill hit (its ants or its dome) within huntMemory s hunts a shooter up to huntLeash m from the hill, however far the leash normally is.")]
    public float huntLeash = 300f;
    public float huntMemory = 20f;

    [Header("Healing at the hill (AntManager.WantsHeal)")]
    [Tooltip("Hill ants heal inside their anthill; below lastStandFrac of the hill's health they come out and fight to the death.")]
    public bool healEnabled = true;
    [Tooltip("A hill ant below this share of its health goes home to heal.")]
    [Range(0f, 1f)] public float healBelow = 0.6f;
    [Tooltip("…and comes out again at this share.")]
    [Range(0f, 1f)] public float healDoneFrac = 0.95f;
    [Tooltip("Share of max health regained per second inside the hill.")]
    public float healPerSecond = 0.08f;
    [Tooltip("Only ants this close to their hill (m) go home to heal; farther ones keep fighting.")]
    public float healSeekRadius = 150f;
    [Tooltip("A wounded ant with a truck this close does not run for the hill (it fights on). 0 = always runs.")]
    public float healSafeRadius = 25f;
    [Tooltip("Hill health share at or below which nobody heals and everybody fights (last stand).")]
    [Range(0f, 1f)] public float lastStandFrac = 0.3f;
    [Tooltip("The last stand ends when the hill is back above this share.")]
    [Range(0f, 1f)] public float lastStandResume = 0.4f;

    [Header("Night (see NightMods; every multiplier is blended in by DayNightCycle.Night 0..1)")]
    [Tooltip("Sight and leash radius of the ants at full night.")]
    public float nightAggroMul = 1.25f;
    [Tooltip("Speed of raids and hunters at full night.")]
    public float nightSpeedMul = 1.15f;
    [Tooltip("Foraging columns leave their hill only while Night is below this (columns already out go on and come home).")]
    [Range(0f, 1f)] public float nightForageStop = 0.6f;
    [Tooltip("Soldiers a raid needs to leave at full night, as a share of the daytime number (smaller raids, sooner).")]
    [Range(0.2f, 1f)] public float nightRaidSizeMul = 0.7f;
    [Tooltip("Hunters alive at once at full night, times the daytime maximum.")]
    public float nightHunterMaxMul = 1.5f;
    [Tooltip("Time between hunters at full night, times the daytime time (< 1 = sooner).")]
    public float nightHunterRespawnMul = 0.6f;
    [Tooltip("Elite chance at full night, times the daytime chance.")]
    public float nightEliteChanceMul = 1.3f;

    [Header("Anthills")]
    public AnthillLevel[] levels =
    {
        new AnthillLevel { diameter = 13f, height = 5f, modelScale = 1f, productionInterval = 12f, guardLimit = 6, workerShare = 0.58f, queenHealth = 150f, queenOnTop = false, raidSoldiers = 14, raidWorkers = 0,
            health = 1500f, workerCap = 35, soldierCap = 25, levelUpSupplies = 250f, queenSupplies = 500f, color = new Color(0.8f, 0.55f, 0.3f) },
        new AnthillLevel { diameter = 24f, height = 9f, modelScale = 1f, productionInterval = 10.7f, guardLimit = 9, workerShare = 0.58f, queenHealth = 200f, queenOnTop = true, raidSoldiers = 20, raidWorkers = 0,
            health = 3000f, workerCap = 55, soldierCap = 40, levelUpSupplies = 700f, queenSupplies = 600f, color = new Color(0.85f, 0.35f, 0.2f) },
        new AnthillLevel { diameter = 40f, height = 14f, modelScale = 1f, productionInterval = 9.6f, guardLimit = 12, workerShare = 0.58f, queenHealth = 250f, queenOnTop = true, raidSoldiers = 28, raidWorkers = 0,
            health = 5200f, workerCap = 80, soldierCap = 60, levelUpSupplies = 1400f, queenSupplies = 700f, color = new Color(0.75f, 0.12f, 0.1f) },
        new AnthillLevel { diameter = 59f, height = 21f, modelScale = 1f, productionInterval = 8.7f, guardLimit = 16, workerShare = 0.55f, queenHealth = 320f, queenOnTop = true, raidSoldiers = 40, raidWorkers = 0,
            health = 8500f, workerCap = 110, soldierCap = 85, levelUpSupplies = 2600f, queenSupplies = 800f, color = new Color(0.5f, 0.1f, 0.55f) },
        // Levels 5-9: placeholder model = the L4 hill scaled (modelScale), until Blender H06..H10 exist (Docs/Blender/REQUESTS.md).
        new AnthillLevel { diameter = 59f, height = 21f, modelScale = 1.2f, productionInterval = 8f, guardLimit = 20, workerShare = 0.55f, queenHealth = 400f, queenOnTop = true, raidSoldiers = 52, raidWorkers = 0,
            health = 12000f, workerCap = 140, soldierCap = 110, levelUpSupplies = 4200f, queenSupplies = 900f, color = new Color(0.35f, 0.15f, 0.65f) },
        new AnthillLevel { diameter = 59f, height = 21f, modelScale = 1.4f, productionInterval = 7.4f, guardLimit = 24, workerShare = 0.55f, queenHealth = 500f, queenOnTop = true, raidSoldiers = 64, raidWorkers = 0,
            health = 16500f, workerCap = 170, soldierCap = 135, levelUpSupplies = 6500f, queenSupplies = 1000f, color = new Color(0.2f, 0.2f, 0.7f) },
        new AnthillLevel { diameter = 59f, height = 21f, modelScale = 1.6f, productionInterval = 6.9f, guardLimit = 28, workerShare = 0.55f, queenHealth = 620f, queenOnTop = true, raidSoldiers = 78, raidWorkers = 0,
            health = 22000f, workerCap = 200, soldierCap = 160, levelUpSupplies = 9500f, queenSupplies = 1100f, color = new Color(0.1f, 0.35f, 0.75f) },
        new AnthillLevel { diameter = 59f, height = 21f, modelScale = 1.8f, productionInterval = 6.4f, guardLimit = 32, workerShare = 0.55f, queenHealth = 760f, queenOnTop = true, raidSoldiers = 92, raidWorkers = 0,
            health = 29000f, workerCap = 235, soldierCap = 190, levelUpSupplies = 13500f, queenSupplies = 1200f, color = new Color(0.1f, 0.55f, 0.7f) },
        new AnthillLevel { diameter = 59f, height = 21f, modelScale = 2f, productionInterval = 6f, guardLimit = 36, workerShare = 0.55f, queenHealth = 900f, queenOnTop = true, raidSoldiers = 108, raidWorkers = 0,
            health = 38000f, workerCap = 270, soldierCap = 220, levelUpSupplies = 0f, queenSupplies = 1300f, color = new Color(0.1f, 0.7f, 0.55f) },
    };
    [Tooltip("Anthill below this share of its health: the hill shows its Damaged model.")]
    public float damagedThreshold = 0.5f;
    [Header("Queen (lives inside the hill)")]
    [Tooltip("Under attack with less than this share of the hill's health left: the queen comes out and fights.")]
    [Range(0f, 1f)] public float queenEmergeThreshold = 0.25f;
    [Tooltip("The queen out of the hill lays one ant this often, s.")]
    public float queenSpawnInterval = 1f;
    [Tooltip("She stops laying at this multiple of the level's worker + soldier caps.")]
    public float queenSpawnCapMultiplier = 1.5f;
    [Tooltip("The hill left in peace this long: she walks back in, s.")]
    public float queenReturnDelay = 8f;

    [Header("Queen escape and her own brood (Docs/Design/BROOD_WAVES.md)")]
    [Tooltip("On: the queen who comes out runs to the nearest allied hill (else away from the truck); saved, she founds a new hill.")]
    public bool queenFlees = true;
    public float queenFleeSpeedMult = 1.4f;
    [Tooltip("She is saved once no truck is within this distance of her, m.")]
    public float queenEscapeDistance = 350f;
    [Tooltip("...and only once she is at least this far from her old hill, m (allied hills nearer than this are not refuges).")]
    public float queenEscapeMinRun = 400f;
    [Tooltip("...or once she reaches an allied hill (within its radius + this), m.")]
    public float queenAllyReach = 12f;
    [Tooltip("Allied hills farther than this are not worth running to: she runs straight away from the truck instead, m.")]
    public float queenAllyRange = 1200f;
    [Tooltip("With no ally: how far away from the truck she aims, m.")]
    public float queenFleeDistance = 450f;
    [Tooltip("Workers that come along with the saved queen to build her new hill.")]
    public int queenEscapeRetinue = 4;
    [Tooltip("Open ground for her new hill is searched this far from where she was saved, m.")]
    public float queenSiteMin = 40f, queenSiteMax = 220f;
    [Tooltip("Soldiers the queen herself can squirt out (her own limit, apart from the hill's food): base x hill level (6 at L1, 54 at L9).")]
    public int queenBroodBase = 6;
    [Tooltip("Inside and left in peace, she grows back this many of them a second.")]
    public float queenBroodRegen = 0.1f;
    [Tooltip("The queen's model grows this much per hill level above 1 (L2 x1.1, L3 x1.2 ... L9 x1.8).")]
    public float queenSizePerLevel = 0.1f;

    [Tooltip("Seconds the ruins of a destroyed anthill stay on the map.")]
    public float ruinsLifetime = 90f;
    public int maxAnthills = 60;

    [Header("Raids")]
    [Tooltip("Walking speed of raids, m/s.")]
    public float raidSpeed = 3f;
    [Tooltip("Speed of a raid's anchor while it chases a truck (not materialized), m/s.")]
    public float raidChaseSpeed = 6f;
    [Tooltip("Length of one roaming leg, m.")]
    public Vector2 raidStep = new Vector2(40f, 90f);
    [Tooltip("0 = roam at random, 1 = walk straight to the base.")]
    [Range(0f, 1f)] public float raidBaseBias = 0.45f;
    [Tooltip("A raid gives up a truck that got this far from where the fight began.")]
    public float raidLeashRadius = 120f;
    [Tooltip("Roaming raids closer than this merge.")]
    public float raidMergeRadius = 35f;
    [Tooltip("A raid this close to the base storms it (if big enough and after the grace period).")]
    public float siegeRadius = 250f;
    public int siegeMinSize = 10;
    [Header("Adaptive pooled raids (ADAPTIVE_RAIDS.md)")]
    [Tooltip("On = every hill sends its own raid as before (no pooling / adaptive size).")]
    public bool legacyRaids = false;
    [Tooltip("Total ants of the first raid (a hill whose level raid is bigger uses that).")]
    public int raidBaseSize = 20;
    [Tooltip("Target size multiplier after a failed raid.")]
    public float raidGrowth = 1.2f;
    [Tooltip("Global cap of the target size.")]
    public int raidMaxSize = 200;
    [Tooltip("Target size multiplier after a successful raid (breached the base).")]
    public float raidSuccessDecay = 0.9f;
    [Tooltip("A hill with no raid for this many seconds goes back to the base size.")]
    public float raidCalmReset = 1500f;
    [Tooltip("Hills closer than this to a gathering muster pool their ants into it, m.")]
    public float musterRadius = 450f;
    [Tooltip("A gathering muster actively requests spare raid units from eligible hills within this radius, m.")]
    public float musterReinforceRadius = 1200f;
    [Tooltip("Seconds a muster waits for more hills before it leaves (if at least musterMinFill full; else up to 3x).")]
    public float musterGatherTime = 60f;
    [Range(0f, 1f)] public float musterMinFill = 0.7f;
    [Tooltip("Ants per sub-raid: sub-raids = total / this, 2..4, each on its own bearing around the base.")]
    public int musterAntsPerGroup = 40;
    [Tooltip("Staging points are siegeRadius + this from the base centre, m.")]
    public float musterStageMargin = 25f;
    [Tooltip("After the first sub-raid is in place the others get this long (s) before all storm.")]
    public float musterStageWait = 45f;
    [Tooltip("Hard cap of the staging phase, s.")]
    public float musterStageMax = 600f;
    [Tooltip("An assault that neither breached nor broke after this long (s) is closed as neutral/failed.")]
    public float musterOutMax = 600f;
    // Zero-safe readers: an AnthillSettings asset saved before these fields existed may show 0.
    public int RaidBase => raidBaseSize > 0 ? raidBaseSize : 20;
    // Difficulty-scaled (Standard / Very easy are softer, Hardcore = as set here; DIFFICULTY.md).
    public float RaidGrowth => Difficulty.RaidGrowth(raidGrowth > 1f ? raidGrowth : 1.2f);
    public int RaidMax => Difficulty.RaidMax(raidMaxSize > 0 ? raidMaxSize : 200);
    public int GiantWaveBase => giantWaveBase > 0 ? giantWaveBase : 1;
    public int GiantWaveMax => Mathf.Max(GiantWaveBase, giantWaveMax > 0 ? giantWaveMax : 6);
    public int GiantLeadEvery => giantLeadEvery > 0 ? giantLeadEvery : 20;
    public float GiantJoinRadius => giantJoinRadius > 0f ? giantJoinRadius : 1200f;
    public float RaidDecay => raidSuccessDecay > 0f ? raidSuccessDecay : 0.9f;
    public float RaidCalm => raidCalmReset > 0f ? raidCalmReset : 1500f;
    public float MusterRadius => musterRadius > 0f ? musterRadius : 450f;
    public float MusterReinforceRadius => Mathf.Max(MusterRadius, musterReinforceRadius > 0f ? musterReinforceRadius : 1200f);
    public float MusterGather => musterGatherTime > 0f ? musterGatherTime : 60f;
    public float MusterFill => musterMinFill > 0f ? musterMinFill : 0.5f;
    public int MusterPerGroup => musterAntsPerGroup > 0 ? musterAntsPerGroup : 40;
    public float MusterStageWait => musterStageWait > 0f ? musterStageWait : 45f;
    public float MusterStageMax => musterStageMax > 0f ? musterStageMax : 600f;
    public float MusterOutMax => musterOutMax > 0f ? musterOutMax : 600f;
    [Tooltip("During the grace period raids keep at least this far from the base.")]
    public float graceKeepOut = 320f;

    [Header("Foraging (supplies)")]
    [Tooltip("Foraging spots lie at most this far from the anthill (and only where it is the nearest anthill).")]
    public float forageMaxRadius = 800f;
    [Tooltip("...and at least this far from its centre.")]
    public float forageMinRadius = 40f;
    [Tooltip("Higher = more trips close to home (distance = min + (max - min) x u^bias).")]
    public float forageDistanceBias = 1.6f;
    [Tooltip("No foraging this close to the player's base.")]
    public float forageBaseKeepOut = 130f;
    [Tooltip("Walking speed of a forager column, m/s.")]
    public float forageSpeed = 2.4f;
    [Tooltip("Seconds the column picks up supplies at the spot.")]
    public float forageGatherTime = 8f;
    [Tooltip("Supplies one worker brings home.")]
    public float carryPerWorker = 3f;
    public int squadWorkers = 8;
    public int squadMinWorkers = 4;
    [Tooltip("One escort soldier per this many workers.")]
    public int workersPerEscort = 4;
    [Tooltip("Seconds between two columns leaving the same anthill.")]
    public float forageRest = 6f;

    [Header("Food store (pays for every ant, Docs/Design/ANT_FOOD_ECONOMY.md)")]
    [Tooltip("Off = the old free production (an ant every productionInterval, the queen out of the hill one a second).")]
    public bool foodEconomy = true;
    [Tooltip("Food one laid ant costs (workers and soldiers alike; a light soldier is half a soldier, so it costs half).")]
    public float antFoodCost = 2f;
    [Tooltip("The queen out of the hill (emergency laying) pays this times antFoodCost per ant.")]
    public float queenSpawnFoodMult = 1f;
    [Tooltip("Food a hill starts with (new game, a newly founded hill, an old save): a few ants' worth, then it lives on its workers.")]
    public float startFood = 30f;
    [Tooltip("The store holds at most this much per hill level (a cleared rich hill cannot refill forever).")]
    public float foodStorePerLevel = 40f;

    [Header("Brood waves (a hill under attack, Docs/Design/BROOD_WAVES.md)")]
    [Tooltip("Off = the old drip: an ant every productionInterval and the queen out of the hill one a second, also while fought over.")]
    public bool broodWaves = true;
    [Tooltip("A hill counts as fought over while aggro or this many s after its dome or its ants were last hurt.")]
    public float broodSiegeMemory = 20f;
    [Tooltip("Quiet time once the home guard is down below one wave, s (at level 1).")]
    public float broodWaveRest = 25f;
    [Tooltip("Rest change per level above 1, s (negative = shorter).")]
    public float broodWaveRestPerLevel = -1f;
    public float broodWaveRestMin = 14f;
    [Tooltip("Soldiers in one wave at level 1, plus this per level above 1.")]
    public int broodWaveSize = 4;
    public float broodWaveSizePerLevel = 0.5f;
    [Tooltip("Laying under fire is wasteful: a wave ant costs this times its normal food.")]
    public float broodSiegeCostMult = 3f;

    [Header("Mutants (hopper = ant x grasshopper)")]
    [Tooltip("Share of an anthill's soldiers that are hoppers, per evolution tier 0..3.")]
    public float[] hopperShare = { 0.12f, 0.2f, 0.3f, 0.4f };

    [Header("Light soldier (Docs/Design/LIGHT_SOLDIER.md)")]
    [Tooltip("Share of the plain soldiers (after the mutants, shields, hunters, giants took theirs) that are light soldiers.")]
    [Range(0f, 1f)] public float lightSoldierShare = 0.8f;
    [Tooltip("Soldier counts (caps, guard, raids, start garrisons, escorts, surround size) are multiplied by this: the light soldier is weaker, so there are more of them.")]
    public float lightSoldierCountMult = 2f;
    [Tooltip("Extra swarm size (2026-11-12): ordinary soldiers (not shields, not giants) are this many times more numerous everywhere; per-ant strength and food cost shrink to match, so thresholds stay as tuned.")]
    public float soldierCountBoost = 1.5f;
    [Tooltip("Same for workers (caps, start garrisons, escorts, squads).")]
    public float workerCountBoost = 1.5f;
    // What a group's soldier is worth in fighting strength: 1 / (count mult x boost) keeps every strength threshold as tuned.
    public float SoldierStrength => 1f / Mathf.Max(0.1f, lightSoldierCountMult * Mathf.Max(0.1f, soldierCountBoost));
    public float WorkerStrength => workerStrength / Mathf.Max(0.1f, workerCountBoost);
    public int ScaleSoldiers(int n) => n <= 0 ? n : Mathf.Max(1, Mathf.RoundToInt(n * lightSoldierCountMult * Mathf.Max(0.1f, soldierCountBoost)));
    public int ScaleWorkers(int n) => n <= 0 ? n : Mathf.Max(1, Mathf.RoundToInt(n * Mathf.Max(0.1f, workerCountBoost)));
    public int EscortWorkers => ScaleWorkers(escortWorkers);
    public int EscortSoldiers => ScaleSoldiers(escortSoldiers);
    public int SurroundSoldiers => ScaleSoldiers(surroundSoldiers);
    public int StartSoldiers(System.Random rng) => ScaleSoldiers(rng.Next(startSoldiers.x, startSoldiers.y + 1));

    [Header("Start population (level 1 anthills at the start of a game)")]
    public Vector2Int startWorkers = new Vector2Int(15, 25);
    public Vector2Int startSoldiers = new Vector2Int(10, 20);

    [Header("Expeditions (young queens, born from supplies)")]
    [Tooltip("Anthills of this level or higher raise young queens.")]
    public int expeditionMinLevel = 1;
    [Tooltip("Workers and soldiers (beyond the guard) that walk with the young queen.")]
    public int escortSoldiers = 5;
    public int escortWorkers = 10;
    [Tooltip("The new anthill is this far from its parent, m.")]
    public Vector2 expeditionDistance = new Vector2(110f, 260f);
    [Tooltip("No new anthill closer than this to the base.")]
    public float expeditionMinBaseDistance = 220f;
    [Tooltip("Retry period when no free site is found, s.")]
    public float expeditionRetry = 15f;
    [Tooltip("Build progress per second per living worker (6 workers × 1/300 = 50 seconds).")]
    public float buildRatePerWorker = 1f / 300f;
    [Tooltip("Without workers the expedition waits for the parent's workers this long, then falls apart.")]
    public float stallTimeout = 150f;

    [Header("Grace period")]
    [Tooltip("Game seconds at the start of a new game without base assaults (expeditions are allowed).")]
    public float gracePeriod = 600f;

    [Header("Player base")]
    public Vector3 baseCenter = Vector3.zero;
    [Tooltip("Initial anthills are at least this far from the base.")]
    public float baseExclusionRadius = 300f;

    [Header("Start of map")]
    public int initialAnthills = 14;
    [Tooltip("Initial anthills try to be at least this far apart.")]
    public float initialAnthillSpacing = 250f;
    [Tooltip("Min distance between anthills (and expedition targets), on top of their radii.")]
    public float anthillMinSpacing = 40f;
    [Tooltip("Max terrain slope (degrees) for an anthill spot.")]
    public float maxAnthillSlope = 20f;

    [Header("Elites (random perks)")]
    [Tooltip("Chance that a soldier-class ant is elite, by evolution tier 0..3.")]
    public float[] eliteChance = { 0.015f, 0.04f, 0.08f, 0.12f };
    public int[] eliteMinAffixes = { 1, 1, 1, 2 };
    public int[] eliteMaxAffixes = { 1, 2, 3, 4 };
    [Tooltip("Raids roll elites this many times more often than the hills.")]
    public float raidEliteFactor = 2f;
    [Tooltip("No new random elites while this many are on the map (hunters and elite broods ignore it).")]
    public int maxElites = 14;
    public float eliteHealthMult = 1.5f;
    public float eliteSizeMult = 1.2f;
    [Tooltip("XP and biomass x (1 + this per affix).")]
    public float eliteRewardPerAffix = 0.75f;
    [Header("Affixes")]
    [Tooltip("Armored: damage taken x this (bullets) / x this (explosions).")]
    public float armoredFactor = 0.4f;
    public float armoredExplosiveFactor = 0.75f;
    [Tooltip("Regenerating: share of max health per second for a soldier-sized ant (small ants faster, giants slower), hits do not pause it.")]
    public float regenPerSecond = 0.005f;
    [Tooltip("Regenerating: total heal pool as a multiple of max health (soldier-sized); when used up, the affix is off for regenCooldown seconds.")]
    public float regenPoolFactor = 2f;
    public float regenCooldown = 120f;
    [Tooltip("Role HP that counts as size 1 for Regenerating.")]
    public float regenRefHealth = 90f;
    [Tooltip("Berserker: up to +this speed / damage at 0 health.")]
    public float berserkSpeed = 0.8f;
    public float berserkDamage = 0.8f;
    [Tooltip("Splitter: small ants it bursts into.")]
    public Vector2Int splitCount = new Vector2Int(3, 4);
    [Tooltip("Acid blood: pool radius, lifetime, damage per second to a truck inside and its speed factor.")]
    public float acidRadius = 7f;
    public float acidSeconds = 8f;
    public float acidDps = 12f;
    [Range(0.2f, 1f)] public float acidSlow = 0.5f;
    [Tooltip("Spiked: damage to a truck that rams it.")]
    public float spikeDamage = 25f;
    [Tooltip("Commander: aura radius, extra speed / damage share for the ants in it, and the distance at which it runs from a truck.")]
    public float commanderRadius = 45f;
    public float commanderBuff = 0.25f;
    public float commanderFlee = 35f;
    [Tooltip("Exploder (affix and the exploding ant): blast damage and radius, fuse start range / time, speed factor while lit, puddle of the exploding ant.")]
    public float exploderDamage = 60f;
    public float exploderRadius = 7f;
    public float fuseRange = 11f;
    public float fuseTime = 0.9f;
    public float fuseSpeed = 1.5f;
    public float exploderPuddle = 4f;
    [Tooltip("Exploder friendly fire: share of the blast damage dealt to OTHER ants in the radius (same falloff as on trucks). 0 = off. Kills give no reward.")]
    [Range(0f, 1f)] public float exploderAntDamageShare = 1f;
    [Tooltip("Max exploder blasts applied to ants per frame (rest wait for the next frame).")]
    public int maxBlastsPerFrame = 8;
    [Tooltip("Share of soldiers that are exploding ants, by evolution tier 0..3.")]
    public float[] exploderShare = { 0f, 0.06f, 0.1f, 0.15f };
    [Tooltip("Shielded: the shell is this share of max health (broken before the body takes damage).")]
    public float shellShare = 0.5f;
    [Tooltip("Bulk: health and size factors. Flash: health and speed factors.")]
    public float bulkHealth = 1.5f;
    public float bulkSize = 1.5f;
    public float flashHealth = 0.5f;
    public float flashSpeed = 1.5f;
    [Tooltip("Neo: blinks per charge set, delay between blinks (s), recharge after the last blink (s), blink distance (m), and how close a line of fire must pass (m).")]
    public int neoBlinks = 3;
    public float neoBlinkCooldown = 0.5f;
    public float neoRecharge = 30f;
    public float neoDistance = 4f;
    public float neoTriggerRadius = 1.6f;
    [Tooltip("Venom: damage per second to the truck, and how long it lasts after a bite.")]
    public float venomDps = 4f;
    public float venomSeconds = 8f;
    [Tooltip("Thief affix: share of carried biomass stolen without a flat cap. Leafcutters without the affix use leafcutterCarry, capped by thiefMax. Delivered biomass feeds the nearest living ordinary anthill with a queen (supplies x thiefSupplyPerUnit); with none, escape this far from every truck.")]
    public float thiefShare = 0.2f;
    public int thiefMax = 30;
    public float thiefSupplyPerUnit = 3f;
    public float thiefEscapeDistance = 250f;
    [Tooltip("Leafcutter: share of soldiers by evolution tier 0..3, damage taken x this, cargo share it takes.")]
    public float[] leafcutterShare = { 0f, 0.04f, 0.06f, 0.08f };
    public float leafcutterArmor = 0.5f;
    public float leafcutterCarry = 0.6f;
    [Tooltip("Burrower (affix and the role): share of soldiers by evolution tier 0..3.")]
    public float[] burrowerShare = { 0f, 0.03f, 0.05f, 0.08f };
    [Tooltip("It dives when its truck is between these distances (m), or when hurt below burrowHurt of its health with the truck closer; never again before burrowCooldown s.")]
    public float burrowMinRange = 20f;
    public float burrowMaxRange = 100f;
    [Range(0.2f, 1f)] public float burrowHurt = 0.65f;
    public float burrowCooldown = 20f;
    [Tooltip("Speed underground (m/s), how long the ground heaves before it comes up, and where it comes up (m from the truck, followed while it digs).")]
    public float burrowSpeed = 40f;
    public float burrowTelegraph = 1.5f;
    [Tooltip("Time scale of every underground phase (dive, tunnel, heave, rise): 1.4 = it shows up 1.4x faster.")]
    public float burrowRate = 1.4f;
    public float burrowOffset = 9f;

    [Header("Queen defence")]
    [Tooltip("An aggressive queen lays soldiers out of her rear while the truck is within this range (m), every queenSpitInterval s, queenSpit soldiers at a time.")]
    public float queenSpitRange = 60f;
    public float queenSpitIntervalMin = 6f, queenSpitIntervalMax = 14f;
    public int queenSpitMin = 2, queenSpitMax = 4;
    [Tooltip("Soldiers the queen laid guard her: they fight any truck within this range of her (m) to the death - no leash, retreat or healing - else they run along with her.")]
    public float queenGuardRadius = 90f;
    [Tooltip("Size of the dirt burst when it comes up (visual only, no damage).")]
    public float burrowPopRadius = 4f;
    [Tooltip("Acid spitter: share of soldiers by evolution tier 0..3.")]
    public float[] spitterShare = { 0f, 0.03f, 0.05f, 0.07f };
    [Tooltip("It spits at a truck up to spitRange m away, backs off when it comes within spitFlee m, and spits every spitInterval s (after a spitWindup s wind-up).")]
    public float spitRange = 48f;
    public float spitFlee = 15f;
    public float spitInterval = 2.8f;
    public float spitWindup = 0.9f;
    [Tooltip("The glob: flight speed (m/s), direct damage within spitRadius of where it lands, and the puddle it leaves (radius, seconds; uses acidDps / acidSlow).")]
    public float spitSpeed = 20f;
    [Tooltip("Share of the truck's velocity the spit leads by (0 = aims where it is now, 1 = perfect lead), and the random landing spread in metres.")]
    [Range(0f, 1f)] public float spitLead = 0.35f;
    public float spitSpread = 3.5f;
    public float spitDamage = 14f;
    public float spitRadius = 3f;
    public float spitPuddle = 3.5f;
    public float spitPuddleSeconds = 4f;
    [Tooltip("Share of the acid pool damage (acidDps) the spitters' puddles deal; the slow is the same.")]
    [Range(0f, 1f)] public float spitPuddleDamage = 0.5f;
    [Header("Elite hunters (lone elites roaming everywhere)")]
    [Tooltip("Hunters alive at once, by evolution tier 0..3.")]
    public int[] hunterMax = { 2, 3, 4, 6 };
    [Tooltip("Seconds between a hunter's death and the next one.")]
    public Vector2 hunterRespawn = new Vector2(90f, 180f);
    [Tooltip("They appear at least this far from every truck (not in view) and from the base.")]
    public float hunterMinPlayerDistance = 450f;
    public float hunterBaseKeepOut = 500f;

    [Header("Colonies (towns and the front line)")]
    [Tooltip("Towns at the start of a game, nearColonies of them close to the centre, the rest spread over the whole map in random directions (initialAnthills is no longer used).")]
    public int initialColonies = 11;
    [Tooltip("How many of the starting towns are near: at colonyNearDistance from the base.")]
    public int nearColonies = 2;
    [Tooltip("Distance from the base (min, max) of the near starting towns, m.")]
    public Vector2 colonyNearDistance = new Vector2(520f, 1100f);
    [Tooltip("Anthills a near starting town begins with (fewer: it is the first one the player meets).")]
    public Vector2Int nearColonyHills = new Vector2Int(1, 2);
    [Tooltip("Anthills each starting town begins with.")]
    public Vector2Int initialHillsPerColony = new Vector2Int(2, 3);
    [Tooltip("The other (far) starting towns are at least this far from the base (the map is ±3200 m).")]
    public float colonyStartDistance = 1700f;
    [Tooltip("Anthills one town grows to before its young queens go one step closer to the base.")]
    public int townMaxHills = 6;
    [Tooltip("Hills of a town stand within this distance of its centre.")]
    public float townRadius = 140f;
    [Tooltip("Gap between two hills of the same town (at their biggest), m.")]
    public float townGap = 12f;
    [Tooltip("A new town is founded this much closer to the base than the town its queen came from.")]
    public float frontStep = 300f;
    [Tooltip("...and at most this far to the side of the line from the base to the old town, m.")]
    public float frontSideways = 220f;
    [Tooltip("Centres of two towns are at least this far apart.")]
    public float colonySpacing = 330f;
    [Tooltip("A town shields another one when it is at least this much closer to the base...")]
    public float shieldMinGap = 150f;
    [Tooltip("...and at most this far to the side of the line from the base to it.")]
    public float shieldWidth = 420f;

    [Header("Encirclement (Docs/Design/ANT_ENCIRCLEMENT.md)")]
    [Tooltip("Single hills scattered over the map at the start of a game, anywhere from scatterMinDistance out to the edge. They never grow into towns.")]
    public int scatteredHills = 24;
    public float scatterMinDistance = 700f;
    [Tooltip("The ants surround the base with single hills on a ring that tightens from the map's edge inwards. Off = old behaviour.")]
    public bool ringEnabled = true;
    [Tooltip("Radius of the first ring (clamped to the map edge), m.")]
    public float ringStart = 3000f;
    [Tooltip("Hills within this much of the ring count as being on it, m.")]
    public float ringBand = 250f;
    [Tooltip("The ring moves this much closer when it is covered, m.")]
    public float ringStep = 350f;
    [Tooltip("The innermost ring (the siege), m.")]
    public float ringMin = 450f;
    [Tooltip("Compass sectors of the ring: a hill on the ring covers its sector.")]
    public int ringSectors = 16;
    [Tooltip("Share of the sectors that must be covered before the ring tightens.")]
    [Range(0.2f, 1f)] public float ringCoverage = 0.7f;
    [Tooltip("...for this long (s); and the ring tightens anyway after ringPatience s without being covered.")]
    public float ringHold = 60f;
    public float ringPatience = 900f;
    [Tooltip("A young queen walks at most this far to a ring spot, m.")]
    public float ringMaxTravel = 1400f;
    [Tooltip("Hills outside the ring (further than its inner edge + this) hold their soldiers and do not raid, m. At the innermost ring everything raids.")]
    public float raidReach = 0f;

    [Header("Ant rings (Docs/Design/ANT_RINGS.md). On = replaces the single tightening ring above.")]
    [Tooltip("Concentric bands around the base, one every bandStep m: the innermost raids the base, the ones between expand inwards and cover the outer one, the outermost builds the horror hives.")]
    public bool bandsEnabled = true;
    [Tooltip("Radius of the innermost (raid) band's centre line, m.")]
    public float bandFirst = 900f;
    [Tooltip("Distance between two bands' centre lines, m. Beyond the orange one come green, purple, ... as far as the map goes.")]
    public float bandStep = 900f;
    [Tooltip("Number of bands; 0 = as many as fit up to the map's edge.")]
    public int bandCount = 0;
    [Tooltip("Free space kept to the map edge when counting the bands automatically, m.")]
    public float bandEdgeMargin = 250f;
    [Tooltip("A hill is placed this far (share of bandStep, both ways) off the band's centre line: never strictly on the circle.")]
    [Range(0f, 0.5f)] public float bandJitter = 0.4f;
    [Tooltip("Share of the far starting towns per band (index 0 = red/raid band; bands past the end get 1). Near towns always start in the red band.")]
    public float[] startBandWeights = { 0f, 1f, 1.6f, 1f, 1f };
    [Tooltip("START OF A GAME (band model): anthills inside the red ring, 1..3 (1 preferred), placed startRedDistance (min, max) m from the base. Nothing else near the player.")]
    [Range(1, 3)] public int startRedHills = 1;
    public Vector2 startRedDistance = new Vector2(600f, 1000f);
    [Tooltip("Seconds between the timeline's new hills (one per tick, in the outermost zone that is not full yet), out of the player's sight.")]
    public float bandSpawnInterval = 40f;
    [Header("Edge-first expansion (Docs/Design/ANT_RINGS.md, 'Edge first')")]
    [Tooltip("Zone borders, m from the nearest map edge: edge frame (red) < [0] <= middle (blue) < [1] <= centre (black). Band index: 0 = centre, last = edge.")]
    public float[] zoneEdges = { 1100f, 1900f };
    [Tooltip("Hills each zone grows to, by band index (0 = centre/black, 1 = middle/blue, 2 = edge/red).")]
    public int[] zoneHills = { 12, 24, 44 };
    [Tooltip("UNUSED since the strict outside-in order: an inner zone starts only when every zone outside it is full or has no free spot.")]
    [Range(0.1f, 1f)] public float zoneOpenShare = 0.7f;
    [Tooltip("Level range of the hills the timeline founds, by band index (0 = centre, 1 = middle, 2 = edge): the old edge is full of big hills.")]
    public Vector2Int[] zoneLevels = { new Vector2Int(1, 3), new Vector2Int(2, 4), new Vector2Int(3, 5) };
    [Tooltip("Level range of the hills the game starts with on the map edge.")]
    public Vector2Int startEdgeLevels = new Vector2Int(2, 3);
    [Tooltip("Ants prefer to found hills at points of interest (inside their buildings): chance per founding, hills per POI = 1 + radius / poiHillArea, spacing between such hills.")]
    [Range(0f, 1f)] public float poiPriority = 0.8f;
    public float poiHillArea = 70f;
    public float poiHillSpacing = 36f;
    [Tooltip("Minimum distance between two hills of the timeline, m.")]
    public float zoneSpacing = 650f;
    [Tooltip("START OF A GAME: hills spread along the map edge (corners and side middles), the rest of the map starts empty.")]
    public int startEdgeHills = 8;
    public float startEdgeInset = 550f;
    [Tooltip("Anger at which the ants reach full strength from time alone: seconds of play.")]
    public float angerTimeFull = 2400f;
    [Tooltip("...and from the player's ant kills (Evolution.Kills); both add up (max 1).")]
    public float angerKillsFull = 700f;
    [Tooltip("Anger at which the band after the red one wakes up (raids, steps inwards), and the extra each further band needs.")]
    public float bandWakeFirst = 0.3f;
    public float bandWakeStep = 0.25f;
    [Tooltip("Over this much anger after waking, a band's raids ramp up from nothing to full.")]
    public float bandWakeRamp = 0.15f;
    [Tooltip("Share of its own band's sectors an expansion band must hold before it spends queens on the next band inwards.")]
    [Range(0f, 1f)] public float bandInwardCoverage = 0.5f;
    [Tooltip("Hives only in the outermost band, and only when that many hills of the next band inwards stand within hiveCoverArc degrees of the town. Off = the old shields rule anywhere.")]
    public bool hiveOuterOnly = true;
    public int hiveCoverHills = 2;
    public float hiveCoverArc = 60f;

    [Header("Abomination (monster hive in the rear)")]
    [Tooltip("Towns shielded by this many towns in front of them build an abomination hive behind them.")]
    public int abominationShields = 2;
    [Tooltip("...if they have at least this many living anthills.")]
    public int abominationMinHills = 2;
    [Tooltip("HARD cap of living + building hives at full progress (the live cap grows from hiveCapStart, see HiveCap).")]
    public int maxAbominations = 20;
    [Header("Hill mega evolution (Docs/Design/HILL_MEGA_EVOLUTION.md)")]
    [Tooltip("Off = hills never turn into mega hives (Tier I / II / III = Brute / Titan / Horror hive).")]
    public bool megaEnabled = true;
    [Tooltip("The old rule: a young queen builds a separate hive at the map edge. Off by default (mega hills replace it).")]
    public bool legacyEdgeHives = false;
    [Tooltip("A hill must stay undisturbed this long (s) before it may turn into a mega hive.")]
    public float megaQuietSeconds = 240f;
    [Tooltip("Mega hives only in the edge or middle zone (never the black centre), only with this many ordinary hills of the zone next inwards within megaCoverArc degrees (layers between hive and base).")]
    public int megaCoverHills = 3;
    public float megaCoverArc = 45f;
    [Tooltip("A middle-zone mega hive needs this many mega hives already standing in the edge zone (edge first).")]
    public int megaEdgeFirst = 3;
    [Tooltip("A player truck closer than this (m) disturbs the hill; so does damage to it, and a killed ant of its own.")]
    public float megaDisturbRadius = 300f;
    [Tooltip("Hill level needed for Tier I / II / III (a mega hive of a lower tier may chain up without it). 0 = 3 / 6 / 9.")]
    public int[] megaMinLevels = { 3, 6, 9 };
    [Tooltip("Model scale of a hive by tier (Tier I / II / III): big -> bigger -> enormous. 0 = 0.7 / 1 / 1.5.")]
    public float[] megaTierScale = { 0.7f, 1f, 1.5f };
    [Tooltip("Most living mega hives of Tier I / II / III at once (0 = no cap). 0 = 16 / 8 / 4.")]
    public int[] megaMaxPerTier = { 16, 8, 4 };
    [Tooltip("Share of the hive's diameter that must be free of other MEGA hives around the hill (ordinary hills are eaten instead, see megaConsumeShare). 0 = 0.2.")]
    public float megaRoomFactor = 0.2f;
    [Tooltip("The mutation lasts this long (s): the hill shakes and spits dust, then the new hive pops out. 0 = 8.")]
    public float megaMorphSeconds = 8f;
    [Tooltip("Ordinary hills whose dome reaches within this share of the new hive's radius are consumed (supplies and workers go to the hive). 0 = 0.5.")]
    public float megaConsumeShare = 0.5f;
    [Tooltip("Chance per check (every 10 s) that an eligible hill evolves, so they do not all change at once (0 = 0.3).")]
    public float megaChance = 0.3f;
    [Tooltip("Minimum seconds between mega mutations anywhere in the world, including tier upgrades. Zero uses 180 s.")]
    public float megaMutationInterval = 180f;

    [Header("Giant hive progression (Docs/Design/GIANT_HIVE_PROGRESSION.md)")]
    [Tooltip("No hive is started before this many game seconds (0 = no gate).")]
    public float hiveFirstSeconds = 1200f;
    [Tooltip("Seconds of play for hive progress to reach 1 (kills add up to +0.5). 0 = 4200. Cap and hive toughness follow it.")]
    public float hiveRampSeconds = 4200f;
    [Tooltip("Hive cap right after hiveFirstSeconds; it grows linearly to maxAbominations as progress goes 0..1.")]
    public int hiveCapStart = 2;
    [Tooltip("Progress at which towns of the EXPANSION bands (not only the outer one) may also build hives. The red band never does.")]
    public float hiveInnerProgress = 0.5f;
    [Tooltip("A town whose hive was destroyed waits this long (s) before it may build another.")]
    public float hiveRebuildCooldown = 300f;
    [Tooltip("At least this many seconds between two hive starts anywhere (so they do not all appear at once).")]
    public float hiveBuildInterval = 90f;
    [Tooltip("Hive kind by progress: Titan is allowed from the first value, Horror from the second (Brute always).")]
    public float hiveTitanProgress = 0.2f;
    public float hiveHorrorProgress = 0.5f;
    [Tooltip("Giant raids on the map at once (0 = no cap) and the most giants one raid may merge into (0 = no cap).")]
    public int maxGiantRaids = 3;
    public int giantRaidMax = 2;
    [Tooltip("Per giant type (Brute, Titan, Horror): most hives alive at once, and most giants of that type one hill sends in a wave.")]
    public int[] hiveKindMax = { 12, 5, 2 };
    public int[] giantKindWaveMax = { 6, 2, 1 };
    [Tooltip("Giants never raid alone, they join ordinary musters as leaders: giants one hive sends at first, most giants in one wave, one giant per this many ants of the wave at most, and how far (m) from the muster a giant hive still sends them.")]
    public int giantWaveBase = 1;
    public int giantWaveMax = 6;
    public int giantLeadEvery = 20;
    public float giantJoinRadius = 1200f;
    [Tooltip("A giant wave grows by 1 giant after this many failed waves of the hill (random between the two).")]
    public int giantStepFailsMin = 2;
    public int giantStepFailsMax = 4;
    [Tooltip("Giants walk to the base with this base bias (raidBaseBias is the floor; 0 = same as ordinary raids).")]
    [Range(0f, 1f)] public float giantBaseBias = 0.85f;
    [Tooltip("Multiplier of the HP of all giants (Brute / Titan / Horror). 0.2 = five times less.")]
    public float giantHealthMult = 0.2f;
    [Tooltip("Share of a giant hive's (and its raids') whole population that are giants; the rest of the soldiers are ordinary soldiers.")]
    [Range(0f, 1f)] public float hiveGiantShare = 0.1f;
    [Tooltip("The brood mother of a hive lays a giant this many times slower than an ordinary queen lays an ant (was 8).")]
    public float hiveLayMult = 14f;
    [Tooltip("Giants the player must kill for the hives to be fully angry (GiantAnger 1); at that point a hive lays hiveLayMultAngry times slower than an ordinary queen instead of hiveLayMult.")]
    public float giantAngerFull = 30f;
    public float hiveLayMultAngry = 4f;
    [Tooltip("The hive is built this many times slower than an anthill.")]
    public float abominationBuildFactor = 0.3f;
    [Tooltip("The hive's balance values (model and size come from hiveModels). Its soldiers are giants.")]
    public AnthillLevel abomination = new AnthillLevel
    {
        diameter = 59f, height = 21f, modelScale = 1.6f, productionInterval = 50f, guardLimit = 2, workerShare = 0.6f, queenHealth = 900f,
        queenOnTop = true, raidSoldiers = 1, raidWorkers = 0, health = 40000f, workerCap = 14, soldierCap = 5, levelUpSupplies = 0f,
        queenSupplies = 0f, color = new Color(0.25f, 0.9f, 0.35f),
    };

    [Header("Shield ants (door-head wall, Docs/Design/SHIELD_ANT.md)")]
    [Tooltip("Shield ants an anthill of level 1..4 keeps (rounded down to a pyramid size 1, 3, 6, 10, 15, 21, 28...). They all stack into ONE pyramid, as high as they are many.")]
    public int[] shieldQuota = { 0, 6, 15, 28, 36, 45, 55, 66, 78 };
    [Tooltip("Hills of a town shielded by other towns keep this many times more (rounded down to a pyramid size).")]
    public float shieldFrontMult = 1.5f;
    [Tooltip("Chance that a raid takes shield ants along (1 to raidShieldMax of its soldiers; they fight like soldiers, no wall).")]
    [Range(0f, 1f)] public float raidShieldChance = 0.3f;
    public int raidShieldMax = 2;
    [Tooltip("A killed shield ant is replaced by the hill after this many seconds.")]
    public float shieldReplaceSeconds = 75f;
    [Tooltip("They size up the shooter this long (random between) before the wall forms, with up to senseError degrees of error that fades away.")]
    public Vector2 senseTime = new Vector2(1f, 2f);
    public float senseError = 8f;
    [Tooltip("The shooter moves this many degrees round the hill for this long: the wall comes down and re-forms.")]
    public float reformAngle = 25f;
    public float reformHysteresis = 4f;
    [Tooltip("The wall stands this far from the dome's foot; no hit for wallLinger s and it comes down.")]
    public float wallStandoff = 2.5f;
    public float wallLinger = 12f;
    [Tooltip("Disc radius (cover), hit points of one disc, extra pool per further member, share of the pool that regenerates per second at rest.")]
    public float discRadius = 1.75f;
    public float discHp = 160f;
    [Range(0f, 1f)] public float poolSynergy = 0.1f;
    public float wallRegen = 0.05f;
    [Tooltip("Shots from further off the wall's facing than this (degrees) get round the disc.")]
    public float flankAngle = 70f;
    [Tooltip("Share of the damage that the wall's pool takes per disc hit (pool empty = wall collapses, everybody stunned; discs stay).")]
    [Range(0f, 1f)] public float shieldDamageTaken = 0.05f;
    [Tooltip("Share of the damage a shield ant's body takes while its disc is whole (0 = the disc stops it all).")]
    [Range(0f, 1f)] public float shieldBodyDamageTaken = 0f;
    [Tooltip("A shield ant's disc shatters after this many hits (then it takes full damage).")]
    public int shieldHitsToShatter = 300;
    [Tooltip("...or at once on a single hit of at least this x the ant's max health (that hit goes through in full).")]
    public float shieldShatterHpMult = 5f;
    [Tooltip("The wall follows the shooter round the hill: its speed, m/s (the bottom row walks, the rest ride on it).")]
    public float wallMoveSpeed = 1.3f;
    [HideInInspector] public bool shieldV2Migrated;
    [Tooltip("A broken wall's ants are stunned this long.")]
    public float stunTime = 2.5f;
    [Tooltip("Spacing of the bottom row, rise per row (a Climb clip's rise) and time of one climb, s.")]
    public float wallPitch = 3f;
    public float rowRise = 2.4f;
    public float climbTime = 1.2f;

    [Header("Ruined towns (the map's abandoned villages)")]
    [Tooltip("Of the far starting towns this many are founded in a village.")]
    public int villageStartTowns = 5;
    [Tooltip("Chance that a young queen who would found a new front town takes a village instead (if one is in reach).")]
    [Range(0f, 1f)] public float villageSettleChance = 0.6f;
    [Tooltip("A village is a candidate for a new front town when it is within frontStep x this of the ideal spot.")]
    public float villageReach = 0.9f;
    [Tooltip("Chance that a forager column goes to a village (when one is in range and not looted lately).")]
    [Range(0f, 1f)] public float villageForageChance = 0.4f;
    [Tooltip("Villages up to this far from the anthill are looted.")]
    public float villageForageRadius = 1100f;
    [Tooltip("Supplies a worker brings from a village x this.")]
    public float villageLootMult = 2f;
    [Tooltip("A looted village yields nothing for this many game seconds.")]
    public float villageLootCooldown = 240f;

    [Header("Dirt mounds (walls around the hills)")]
    [Tooltip("Heaps a hill of level 1..4 can have around it (at most 16).")]
    public int[] moundSlots = { 5, 8, 11, 14, 16, 16, 16, 16, 16 };
    [Tooltip("Seconds for 10 workers to pile up one heap.")]
    public float moundBuildSeconds = 55f;
    [Tooltip("A hill with fewer workers at home builds nothing.")]
    public int moundMinWorkers = 4;
    [Tooltip("Hit points of one heap (shots and blasts wear it down; the workers pile it up again).")]
    public float moundHealth = 260f;
    [Tooltip("Gap between the foot of the dome and the heaps, m; and size: height, thickness, share of the slot's arc a heap covers.")]
    public float moundGap = 10f;
    public float moundHeight = 2.6f;
    public float moundThickness = 4.5f;
    [Range(0.3f, 0.85f)] public float moundArcShare = 0.72f;
    [Tooltip("Heaps are only made real (model + collider) when a truck is this near.")]
    public float moundViewRadius = 450f;
    public Color moundColor = new Color(0.45f, 0.31f, 0.2f);
    [Tooltip("Optional heap models (Blender W01_Mound_*): a length-1 m, depth-1 m, height-1 m unit model each, scaled per heap.")]
    public GameObject[] moundModels;
    [Tooltip("Worn heap model (W01_Mound_Worn, half as high): shown below half health.")]
    public GameObject moundWornModel;

    [System.Serializable]
    public struct HiveModel
    {
        public GameObject prefab;
        [Tooltip("Diameter (with the tongue ramps) and height of the model at scale 1, m.")]
        public float diameter;
        public float height;
    }

    [Tooltip("Hive variants A Brood Mound / B Bone Spire / C Hive Maw (Blender H05_Abomination_*); variant i lays giant kind i (Brute / Titan / Horror).")]
    public HiveModel[] hiveModels;
    [HideInInspector] public bool hiveModelsV1;

    static int At(int[] a, int tier, int fallback) => a == null || a.Length == 0 ? fallback : a[Mathf.Clamp(tier, 0, a.Length - 1)];
    public float EliteChance(int tier) => eliteChance == null || eliteChance.Length == 0 ? 0f : eliteChance[Mathf.Clamp(tier, 0, eliteChance.Length - 1)];
    public int EliteMin(int tier) => At(eliteMinAffixes, tier, 1);
    public int EliteMax(int tier) => Mathf.Max(EliteMin(tier), At(eliteMaxAffixes, tier, 1));
    public int HunterMax(int tier) => At(hunterMax, tier, 2);
    public float LeafcutterShare(int tier) => leafcutterShare == null || leafcutterShare.Length == 0 ? 0f : leafcutterShare[Mathf.Clamp(tier, 0, leafcutterShare.Length - 1)];
    public float BurrowerShare(int tier) => burrowerShare == null || burrowerShare.Length == 0 ? 0f : burrowerShare[Mathf.Clamp(tier, 0, burrowerShare.Length - 1)];
    public float SpitterShare(int tier) => spitterShare == null || spitterShare.Length == 0 ? 0f : spitterShare[Mathf.Clamp(tier, 0, spitterShare.Length - 1)];
    public float ExploderShare(int tier) => exploderShare == null || exploderShare.Length == 0 ? 0f : exploderShare[Mathf.Clamp(tier, 0, exploderShare.Length - 1)];

    // Retained for old settings/save compatibility; anthill perimeter walls are retired.
    public int MoundSlots(int level) => 0;
    // Shield ants of a hill of this level (a front-line town keeps more); triangular numbers 0, 1, 3, 6, 10, 15 only.
    public int ShieldQuotaFor(int level, bool front)
    {
        if (shieldQuota == null || shieldQuota.Length == 0) return 0;
        float q = shieldQuota[Mathf.Clamp(level, 1, shieldQuota.Length) - 1] * (front ? shieldFrontMult : 1f);
        int best = 0;
        for (int b = 1; b * (b + 1) / 2 <= q; b++) best = b * (b + 1) / 2;
        return best;
    }

    // Soldier numbers are scaled for the light soldier (lightSoldierCountMult); the stored table stays as tuned.
    public AnthillLevel GetLevel(int level)
    {
        var l = levels[Mathf.Clamp(level, 1, levels.Length) - 1];
        l.workerCap = ScaleWorkers(l.workerCap);
        l.soldierCap = ScaleSoldiers(l.soldierCap);
        l.guardLimit = ScaleSoldiers(l.guardLimit);
        l.raidSoldiers = ScaleSoldiers(l.raidSoldiers);
        return l;
    }
    // Zero-safe readers of the hive progression fields (old assets load them as 0).
    public float HiveRamp => hiveRampSeconds > 0f ? hiveRampSeconds : 4200f;
    public float HiveTitanAt => hiveTitanProgress > 0f ? hiveTitanProgress : 0.2f;
    public float HiveHorrorAt => hiveHorrorProgress > 0f ? hiveHorrorProgress : 0.5f;
    public int MegaMinLevel(int tier) => megaMinLevels != null && megaMinLevels.Length >= 3 && megaMinLevels[tier - 1] > 0 ? megaMinLevels[tier - 1] : 3 * tier;
    public float MegaScale(int kind) => megaTierScale != null && megaTierScale.Length >= 3 && megaTierScale[Mathf.Clamp(kind, 0, 2)] > 0f ? megaTierScale[Mathf.Clamp(kind, 0, 2)] : (kind <= 0 ? 0.7f : kind == 1 ? 1f : 1.5f);
    public int MegaMax(int tier)
    {
        int m = megaMaxPerTier != null && megaMaxPerTier.Length >= 3 && megaMaxPerTier[tier - 1] > 0 ? megaMaxPerTier[tier - 1] : (tier == 1 ? 16 : tier == 2 ? 8 : 4);
        return Mathf.Min(m, HiveKindMax(tier - 1));
    }
    public int HiveKindMax(int kind) => hiveKindMax != null && kind >= 0 && kind < hiveKindMax.Length && hiveKindMax[kind] > 0 ? hiveKindMax[kind] : (kind == 0 ? 12 : kind == 1 ? 5 : 2);
    public int GiantKindWave(int kind) => giantKindWaveMax != null && kind >= 0 && kind < giantKindWaveMax.Length && giantKindWaveMax[kind] > 0 ? giantKindWaveMax[kind] : (kind == 0 ? 6 : kind == 1 ? 2 : 1);
    public float MegaRoom => megaRoomFactor > 0f ? megaRoomFactor : 0.2f;
    public float MegaMorph => megaMorphSeconds > 0f ? megaMorphSeconds : 8f;
    public float MegaConsume => megaConsumeShare > 0f ? megaConsumeShare : 0.5f;
    public float MegaChance => megaChance > 0f ? megaChance : 0.3f;
    public float MegaInterval => megaMutationInterval > 0f ? megaMutationInterval : 180f;
    public float GiantBias => Mathf.Max(raidBaseBias, giantBaseBias);
    public int HiveVariants => hiveModels != null && hiveModels.Length > 0 ? hiveModels.Length : 1;

    // Which hive grows on a spot: fixed by the position (saves keep it without a field).
    public int HiveVariantAt(Vector3 pos)
    {
        int h = Mathf.RoundToInt(pos.x) * 73856093 ^ Mathf.RoundToInt(pos.z) * 19349663;
        return (h & 0x7fffffff) % HiveVariants;
    }

    // The hive of one variant: the abomination balance with that model and size.
    public AnthillLevel Hive(int variant)
    {
        var a = abomination;
        if (hiveModels != null && hiveModels.Length > 0)
        {
            var m = hiveModels[Mathf.Clamp(variant, 0, hiveModels.Length - 1)];
            if (m.prefab != null)
            {
                a.prefab = m.prefab;
                a.diameter = m.diameter;
                a.height = m.height;
            }
            // The tiers differ in size: Tier I < Tier II < Tier III.
            a.modelScale = (a.modelScale > 0f ? a.modelScale : 1f) * MegaScale(variant);
        }
        if (a.prefab == null) a.prefab = levels[levels.Length - 1].prefab;
        if (a.diameter <= 0f) { a.diameter = levels[levels.Length - 1].diameter; a.height = levels[levels.Length - 1].height; }
        return a;
    }

    // The biggest hive (room planning).
    public AnthillLevel Abomination
    {
        get
        {
            var best = Hive(0);
            for (int i = 1; i < HiveVariants; i++)
            {
                var h = Hive(i);
                if (h.Diameter > best.Diameter) best = h;
            }
            return best;
        }
    }
    public int MaxLevel => levels.Length;
    // Hills of levels above this are grown in place (never planned for): site spacing and room checks
    // use the size of this level, and a hill only grows past it if the room around it is free (AnthillSystem.CanGrow).
    public const int PlacementLevels = 4;
    public float MaxDiameter => levels[Mathf.Min(levels.Length, PlacementLevels) - 1].Diameter;
    public float TopDiameter => levels[levels.Length - 1].Diameter;
}
