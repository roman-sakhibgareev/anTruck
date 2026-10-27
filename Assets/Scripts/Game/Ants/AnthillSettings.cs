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
        [Tooltip("Hit points of the anthill itself (the queen has her own, small, amount).")]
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
    }

    [Tooltip("Villages of the map (written by the scene builder): foraging loot and places for ant towns.")]
    public VillageSite[] villages;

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
        new AnthillLevel { diameter = 24f, height = 9f, modelScale = 1f, productionInterval = 9f, guardLimit = 9, workerShare = 0.58f, queenHealth = 200f, queenOnTop = true, raidSoldiers = 20, raidWorkers = 0,
            health = 3000f, workerCap = 55, soldierCap = 40, levelUpSupplies = 700f, queenSupplies = 600f, color = new Color(0.85f, 0.35f, 0.2f) },
        new AnthillLevel { diameter = 40f, height = 14f, modelScale = 1f, productionInterval = 6f, guardLimit = 12, workerShare = 0.58f, queenHealth = 250f, queenOnTop = true, raidSoldiers = 28, raidWorkers = 0,
            health = 5200f, workerCap = 80, soldierCap = 60, levelUpSupplies = 1400f, queenSupplies = 700f, color = new Color(0.75f, 0.12f, 0.1f) },
        new AnthillLevel { diameter = 59f, height = 21f, modelScale = 1f, productionInterval = 4f, guardLimit = 16, workerShare = 0.55f, queenHealth = 320f, queenOnTop = true, raidSoldiers = 40, raidWorkers = 0,
            health = 8500f, workerCap = 110, soldierCap = 85, levelUpSupplies = 0f, queenSupplies = 800f, color = new Color(0.5f, 0.1f, 0.55f) },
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

    [Header("Mutants (hopper = ant x grasshopper)")]
    [Tooltip("Share of an anthill's soldiers that are hoppers, per evolution tier 0..3.")]
    public float[] hopperShare = { 0.12f, 0.2f, 0.3f, 0.4f };

    [Header("Light soldier (Docs/Design/LIGHT_SOLDIER.md)")]
    [Tooltip("Share of the plain soldiers (after the mutants, shields, hunters, giants took theirs) that are light soldiers.")]
    [Range(0f, 1f)] public float lightSoldierShare = 0.8f;
    [Tooltip("Soldier counts (caps, guard, raids, start garrisons, escorts, surround size) are multiplied by this: the light soldier is weaker, so there are more of them.")]
    public float lightSoldierCountMult = 2f;
    [Tooltip("What a group's soldier is worth in fighting strength: 1 / lightSoldierCountMult keeps every strength threshold as it was.")]
    public float SoldierStrength => 1f / Mathf.Max(0.1f, lightSoldierCountMult);
    public int ScaleSoldiers(int n) => n <= 0 ? n : Mathf.Max(1, Mathf.RoundToInt(n * lightSoldierCountMult));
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
    [Tooltip("Build progress per second per living worker (6 workers × 1/360 = a minute).")]
    public float buildRatePerWorker = 1f / 600f;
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
    [Tooltip("No new random elites while this many are on the map (hunters and giants ignore it).")]
    public int maxElites = 14;
    public float eliteHealthMult = 1.5f;
    public float eliteSizeMult = 1.2f;
    [Tooltip("XP and biomass x (1 + this per affix).")]
    public float eliteRewardPerAffix = 0.75f;
    [Header("Affixes")]
    [Tooltip("Armored: damage taken x this (bullets) / x this (explosions).")]
    public float armoredFactor = 0.4f;
    public float armoredExplosiveFactor = 0.75f;
    [Tooltip("Regenerating: share of max health per second, after regenDelay seconds without being hit.")]
    public float regenPerSecond = 0.03f;
    public float regenDelay = 3f;
    [Tooltip("Berserker: up to +this speed / damage at 0 health.")]
    public float berserkSpeed = 0.8f;
    public float berserkDamage = 0.8f;
    [Tooltip("Splitter: small ants it bursts into.")]
    public Vector2Int splitCount = new Vector2Int(3, 4);
    [Tooltip("Acid blood: pool radius, lifetime, damage per second to a truck inside and its speed factor.")]
    public float acidRadius = 7f;
    public float acidSeconds = 8f;
    public float acidDps = 8f;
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
    [Tooltip("Venom: damage per second to the truck, and how long it lasts after a bite.")]
    public float venomDps = 4f;
    public float venomSeconds = 8f;
    [Tooltip("Thief (affix) and the leafcutter: share of the cargo they take (at most thiefMax). The thief runs to the nearest anthill (supplies x thiefSupplyPerUnit for it) or, with none, away until this far from every truck.")]
    public float thiefShare = 0.4f;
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
    public float burrowCooldown = 8f;
    [Tooltip("Speed underground (m/s), how long the ground heaves before it comes up, and where it comes up (m from the truck, followed while it digs).")]
    public float burrowSpeed = 40f;
    public float burrowTelegraph = 0.5f;
    public float burrowOffset = 9f;

    [Header("Queen defence")]
    [Tooltip("An aggressive queen lays soldiers out of her rear while the truck is within this range (m), every queenSpitInterval s, queenSpit soldiers at a time.")]
    public float queenSpitRange = 60f;
    public float queenSpitIntervalMin = 6f, queenSpitIntervalMax = 14f;
    public int queenSpitMin = 2, queenSpitMax = 4;
    [Tooltip("The heave itself: damage to a truck within this radius when it comes up.")]
    public float burrowPopDamage = 20f;
    public float burrowPopRadius = 5f;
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
    [Tooltip("Starting ant towns per band (index 0 unused: the red ring uses startRedHills). Bands past the end start empty.")]
    public int[] startBandTowns = { 0, 2, 3, 3, 3 };
    [Tooltip("Hills each starting town has (min, max).")]
    public Vector2Int startTownHills = new Vector2Int(1, 2);
    [Tooltip("Hills each band grows to by full anger (the map fills in over time: target = this x anger). Index = band.")]
    public int[] bandHillsEnd = { 8, 26, 40, 40, 40 };
    [Tooltip("Seconds between the timeline's new settlements (one per band that is below its target), they appear out of the player's sight next to existing ones.")]
    public float bandSpawnInterval = 40f;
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
    public int hiveCoverHills = 3;
    public float hiveCoverArc = 40f;

    [Header("Abomination (monster hive in the rear)")]
    [Tooltip("Towns shielded by this many towns in front of them build an abomination hive behind them.")]
    public int abominationShields = 2;
    [Tooltip("...if they have at least this many living anthills.")]
    public int abominationMinHills = 3;
    public int maxAbominations = 4;
    [Tooltip("The hive is built this many times slower than an anthill.")]
    public float abominationBuildFactor = 0.3f;
    [Tooltip("The hive's balance values (model and size come from hiveModels). Its soldiers are giants.")]
    public AnthillLevel abomination = new AnthillLevel
    {
        diameter = 59f, height = 21f, modelScale = 1.6f, productionInterval = 50f, guardLimit = 2, workerShare = 0.6f, queenHealth = 900f,
        queenOnTop = true, raidSoldiers = 3, raidWorkers = 0, health = 40000f, workerCap = 14, soldierCap = 7, levelUpSupplies = 0f,
        queenSupplies = 0f, color = new Color(0.25f, 0.9f, 0.35f),
    };

    [Header("Shield ants (door-head wall, Docs/Design/SHIELD_ANT.md)")]
    [Tooltip("Shield ants an anthill of level 1..4 keeps (rounded down to a pyramid size 1, 3, 6, 10, 15, 21, 28...). They all stack into ONE pyramid, as high as they are many.")]
    public int[] shieldQuota = { 0, 6, 15, 28 };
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
    [Tooltip("Share of the damage that shield ants (and their wall's pool) actually take.")]
    [Range(0f, 1f)] public float shieldDamageTaken = 0.05f;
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
    public int[] moundSlots = { 5, 8, 11, 14 };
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

    public int MoundSlots(int level) => moundSlots == null || moundSlots.Length == 0 ? 0 : Mathf.Clamp(moundSlots[Mathf.Clamp(level, 1, moundSlots.Length) - 1], 0, 16);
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
        l.soldierCap = ScaleSoldiers(l.soldierCap);
        l.guardLimit = ScaleSoldiers(l.guardLimit);
        l.raidSoldiers = ScaleSoldiers(l.raidSoldiers);
        return l;
    }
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
    public float MaxDiameter => levels[levels.Length - 1].Diameter;
}
