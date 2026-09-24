using System;
using UnityEngine;

public enum SpawnMode
{
    [Tooltip("Old prototype spawner: bugs appear on a ring around the truck.")]
    AroundPlayer,
    [Tooltip("Bugs live in hives, breed and expand over the map.")]
    Hives,
}

[CreateAssetMenu(menuName = "Truck Prototype/Hive Settings", fileName = "HiveSettings")]
public class HiveSettings : ScriptableObject
{
    [Serializable]
    public struct HiveLevel
    {
        public int populationCap;
        [Tooltip("Seconds to produce one bug.")]
        public float productionInterval;
        public float health;
        [Tooltip("Dome diameter, m.")]
        public float diameter;
        public Color color;
    }

    [Header("Mode")]
    public SpawnMode spawnMode = SpawnMode.Hives;
    [Tooltip("Use 'seed' for every new game instead of a random one (to reproduce a layout).")]
    public bool useFixedSeed;
    [Tooltip("Seed for the initial hive layout when useFixedSeed is on.")]
    public int seed = 12345;

    [Header("Simulation")]
    [Tooltip("How often (game seconds) hive timers, expansion and packs are simulated.")]
    public float simTickInterval = 0.5f;

    [Header("Materialization")]
    [Tooltip("Groups closer than this to the truck appear as real bugs.")]
    public float materializeRadius = 150f;
    [Tooltip("Extra distance before a materialized group is turned back into numbers.")]
    public float dematerializeHysteresis = 25f;
    public int maxMaterializedBugs = 300;
    public int maxSpawnsPerFrame = 20;
    public int maxDespawnsPerFrame = 40;

    [Header("Bug behaviour")]
    [Tooltip("Guards wander this far from their hive.")]
    public float guardRadius = 25f;
    [Tooltip("Truck this close to a bug or its hive makes the whole group attack.")]
    public float aggroRadius = 40f;
    [Tooltip("Group stops chasing and goes home when the truck is this far from the hive/squad.")]
    public float leashRadius = 80f;
    [Tooltip("Spread of bugs walking together in a squad or pack.")]
    public float formationRadius = 5f;

    [Header("Hives")]
    public HiveLevel[] levels =
    {
        new HiveLevel { populationCap = 20, productionInterval = 6f, health = 500f, diameter = 12f, color = new Color(0.55f, 0.3f, 0.65f) },
        new HiveLevel { populationCap = 35, productionInterval = 4f, health = 1000f, diameter = 15f, color = new Color(0.6f, 0.15f, 0.35f) },
        new HiveLevel { populationCap = 50, productionInterval = 3f, health = 2000f, diameter = 18f, color = new Color(0.3f, 0.05f, 0.12f) },
    };
    [Tooltip("Game seconds between hive level-ups.")]
    public float levelUpInterval = 180f;
    public int hiveKillXp = 20;
    public int maxHives = 40;

    [Header("Player base")]
    public Vector3 baseCenter = Vector3.zero;
    [Tooltip("No hive or expansion target ever gets closer than this to the base.")]
    public float baseExclusionRadius = 300f;

    [Header("Start of map")]
    public int initialHives = 6;
    public int initialHivePopulation = 10;
    [Tooltip("Initial hives try to be at least this far apart.")]
    public float initialHiveSpacing = 250f;

    [Header("Expansion")]
    public int expansionMinPopulation = 15;
    public float expansionCooldown = 90f;
    public int squadSize = 8;
    public float squadSpeed = 3f;
    public float expansionMinDistance = 80f;
    public float expansionMaxDistance = 200f;
    [Tooltip("Min distance from a new hive to other hives and other expansion targets.")]
    public float hiveMinSpacing = 60f;
    [Tooltip("Max terrain slope (degrees) for a hive spot.")]
    public float maxHiveSlope = 20f;
    public int siteSearchAttempts = 15;
    public float buildTime = 20f;
    public float siteHealth = 150f;
    public float siteDiameter = 12f;
    public int siteKillXp = 5;

    [Header("Roaming packs")]
    [Tooltip("Hives of this level or higher occasionally send out packs.")]
    public int packMinHiveLevel = 2;
    public Vector2 packCooldown = new Vector2(60f, 150f);
    public int packSizeMin = 5;
    public int packSizeMax = 10;
    [Tooltip("A hive keeps at least this many bugs when sending a pack.")]
    public int packHiveReserve = 10;
    public float packSpeed = 3.5f;
    [Tooltip("Packs only travel to hives closer than this (keeps them away from the base).")]
    public float packMaxTravel = 400f;

    public HiveLevel GetLevel(int level) => levels[Mathf.Clamp(level, 1, levels.Length) - 1];
    public int MaxLevel => levels.Length;
}
