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
        [Tooltip("Dome diameter, m (from the model).")]
        public float diameter;
        [Tooltip("Dome height, m (from the model).")]
        public float height;
        [Tooltip("Seconds to produce one ant.")]
        public float productionInterval;
        [Tooltip("Guard soldiers: filled first, they stay at home.")]
        public int guardLimit;
        [Tooltip("Share of workers among the raiders produced after the guard is full.")]
        [Range(0f, 1f)] public float workerShare;
        [Tooltip("Raiders stored at most (production pauses when full).")]
        public int raiderCap;
        public float queenHealth;
        [Tooltip("The queen sits on top of the dome (else next to it — she is bigger than the small hill).")]
        public bool queenOnTop;
        [Tooltip("A raid leaves when this many raiders have gathered (soldiers / workers).")]
        public int raidSoldiers;
        public int raidWorkers;
        [Tooltip("Colour on the maps.")]
        public Color color;
    }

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
    public float materializeRadius = 150f;
    [Tooltip("Extra distance before a materialized group is turned back into numbers.")]
    public float dematerializeHysteresis = 25f;
    public int maxMaterializedAnts = 300;
    public int maxSpawnsPerFrame = 20;
    public int maxDespawnsPerFrame = 40;
    [Tooltip("New ants of a materialized anthill come out of each entrance at most this often, s.")]
    public float entranceSpawnInterval = 0.35f;

    [Header("Ant behaviour")]
    [Tooltip("Guards wander this far from the edge of their anthill.")]
    public float guardRadius = 25f;
    [Tooltip("Truck this close to an ant or its anthill makes the whole group attack.")]
    public float aggroRadius = 40f;
    [Tooltip("Group stops chasing and goes home when the truck is this far from the anthill / group.")]
    public float leashRadius = 80f;
    [Tooltip("Spread of ants walking together in a group.")]
    public float formationRadius = 8f;

    [Header("Anthills")]
    public AnthillLevel[] levels =
    {
        new AnthillLevel { diameter = 7.5f, height = 3f, productionInterval = 20f, guardLimit = 6, workerShare = 0.3f, raiderCap = 30, queenHealth = 1500f, queenOnTop = false, raidSoldiers = 10, raidWorkers = 4, color = new Color(0.8f, 0.55f, 0.3f) },
        new AnthillLevel { diameter = 15f, height = 5.6f, productionInterval = 14f, guardLimit = 10, workerShare = 0.3f, raiderCap = 45, queenHealth = 2500f, queenOnTop = true, raidSoldiers = 14, raidWorkers = 6, color = new Color(0.85f, 0.35f, 0.2f) },
        new AnthillLevel { diameter = 22.5f, height = 8.2f, productionInterval = 10f, guardLimit = 14, workerShare = 0.3f, raiderCap = 60, queenHealth = 4000f, queenOnTop = true, raidSoldiers = 18, raidWorkers = 8, color = new Color(0.75f, 0.12f, 0.1f) },
    };
    [Tooltip("Game seconds between anthill level-ups.")]
    public float levelUpInterval = 180f;
    [Tooltip("Queen below this share of health: the hill shows its Damaged model.")]
    public float damagedThreshold = 0.5f;
    [Tooltip("Seconds the ruins of a destroyed anthill stay on the map.")]
    public float ruinsLifetime = 90f;
    public int maxAnthills = 40;

    [Header("Raids")]
    [Tooltip("Walking speed of raids, m/s.")]
    public float raidSpeed = 3f;
    [Tooltip("Speed of a raid's anchor while it chases a truck (not materialized), m/s.")]
    public float raidChaseSpeed = 6f;
    [Tooltip("Length of one roaming leg, m.")]
    public Vector2 raidStep = new Vector2(40f, 90f);
    [Tooltip("0 = roam at random, 1 = walk straight to the base.")]
    [Range(0f, 1f)] public float raidBaseBias = 0.45f;
    [Tooltip("A raid gives up a truck that got this far from it.")]
    public float raidLeashRadius = 140f;
    [Tooltip("Roaming raids closer than this merge.")]
    public float raidMergeRadius = 35f;
    [Tooltip("A raid this close to the base storms it (if big enough and after the grace period).")]
    public float siegeRadius = 250f;
    public int siegeMinSize = 10;
    [Tooltip("During the grace period raids keep at least this far from the base.")]
    public float graceKeepOut = 320f;

    [Header("Expeditions (young queens)")]
    [Tooltip("Anthills of this level or higher raise young queens.")]
    public int expeditionMinLevel = 2;
    [Tooltip("Game seconds between young queens of one anthill.")]
    public float expeditionCooldown = 150f;
    public int escortSoldiers = 6;
    public int escortWorkers = 6;
    [Tooltip("The new anthill is this much closer to the base than its parent, m.")]
    public Vector2 expeditionAdvance = new Vector2(90f, 170f);
    [Tooltip("Random deviation of the direction, degrees.")]
    public float expeditionDeviation = 35f;
    [Tooltip("No new anthill closer than this to the base.")]
    public float expeditionMinBaseDistance = 200f;
    [Tooltip("Build progress per second per living worker (6 workers × 1/360 = a minute).")]
    public float buildRatePerWorker = 1f / 360f;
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
    public int initialAnthills = 6;
    [Tooltip("Initial anthills try to be at least this far apart.")]
    public float initialAnthillSpacing = 250f;
    [Tooltip("Min distance between anthills (and expedition targets), on top of their radii.")]
    public float anthillMinSpacing = 40f;
    [Tooltip("Max terrain slope (degrees) for an anthill spot.")]
    public float maxAnthillSlope = 20f;

    public AnthillLevel GetLevel(int level) => levels[Mathf.Clamp(level, 1, levels.Length) - 1];
    public int MaxLevel => levels.Length;
    public float MaxDiameter => levels[levels.Length - 1].diameter;
}
