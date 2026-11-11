using System;
using UnityEngine;

// Walls, gates and the garage objective of the player's base (sizes and health). The base itself is
// built at runtime by BaseDefense from these values around BaseController.innerHalfSize.
[CreateAssetMenu(menuName = "Truck Prototype/Base Defense Settings", fileName = "BaseDefenseSettings")]
public class BaseDefenseSettings : ScriptableObject
{
    [Serializable]
    public struct TowerTier
    {
        [Tooltip("Biomass to reach this tier (tier 1 is free).")]
        [UnityEngine.Serialization.FormerlySerializedAs("price")] public int basePrice;
        public int price { get => Balance.Price(basePrice); set => basePrice = value; }
        [Tooltip("Weapon of all towers at this tier (single / twin 12.7 mm).")]
        public WeaponDefinition weapon;
        [Tooltip("Stat modifiers over this weapon's base values (the towers' own handicap).")]
        public StatModifier[] modifiers;
    }

    [Serializable]
    public struct WallTier
    {
        [Tooltip("Biomass to reach this tier (tier 1 is free).")]
        [UnityEngine.Serialization.FormerlySerializedAs("price")] public int basePrice;
        public int price { get => Balance.Price(basePrice); set => basePrice = value; }
        [Tooltip("Segment and gate health × this.")]
        public float healthMultiplier;
        [Tooltip("Placeholder look until a Blender model exists: tints the wall / gate models.")]
        public Color tint;
    }

    [Header("Walls")]
    [Tooltip("Taller than a soldier ant (4.2 m).")]
    public float wallHeight = 6f;
    public float wallThickness = 1.2f;
    [Tooltip("Walls are split into segments of about this length, each with its own health.")]
    public float segmentLength = 5f;
    public float segmentHealth = 3000f;
    [Tooltip("A destroyed segment leaves rubble this high (no collision).")]
    public float rubbleHeight = 0.8f;
    [Tooltip("A damaged segment sinks down to this share of its height before it breaks.")]
    [Range(0.3f, 1f)] public float damagedMinHeight = 0.75f;

    [Header("Gate")]
    [Tooltip("Opening in each short end wall (north and south): fits the biggest truck with room to spare.")]
    public float gateWidth = 10f;
    [HideInInspector] public bool layoutV2Migrated;   // 80 m base, 10 m gate
    [HideInInspector] public bool layoutV3Migrated;   // 64 x 128 m rectangle, two gates, garage as target
    [Tooltip("The gate is made of this many segments.")]
    public int gateSegments = 2;
    public float gateSegmentHealth = 4000f;
    [Tooltip("An open gate this far down (0..1) lets ants through.")]
    public float gatePassableOpen = 0.7f;

    [Header("Garage (the ants' main objective; footprint = the Hangar)")]
    [Tooltip("Destroyed = the base is lost. Formerly the HQ building's health (8000; field hqHealth is gone).")]
    public float garageHealth = 8000f;

    [Header("Garage tiers (BASE_UPGRADES.md)")]
    [Tooltip("Biomass for the Mk2 garage (new wall texture, health x garageMk2HealthMultiplier).")]
    public int garageMk2BasePrice = 4500;
    public int garageMk2Price => Balance.Price(garageMk2BasePrice);
    public float garageMk2HealthMultiplier = 2f;

    [Header("Health scaling with the player's level")]
    [Tooltip("Every building's max health also grows by this per player level above 1, on top of the truck's level bonus (+0.7 % per level).")]
    public float levelHpPerLevel = 0.02f;

    [Header("Towers")]
    public float towerHealth = 2500f;
    public float towerHeight = 7f;
    public float towerSize = 4f;
    [Tooltip("Workers closer than this to the walls are the towers' second priority after queens.")]
    public float wallThreatDistance = 12f;
    [Tooltip("Abstract assault: share of the tower shots that hit.")]
    [Range(0f, 1f)] public float abstractHitChance = 0.6f;
    [Tooltip("Gun tiers 1..2, shared by all towers (BASE_UPGRADES.md).")]
    public TowerTier[] towerTiers = new TowerTier[0];

    [Header("Wall tiers")]
    [Tooltip("Tiers 1..2 of the perimeter walls and gate.")]
    public WallTier[] wallTiers = new WallTier[0];

    [Header("Repair (garage, tab \"База\")")]
    [Tooltip("Biomass per point of health restored.")]
    public float repairCostPerHp = 0.015f;
    [Tooltip("Restoring a destroyed segment / tower costs its full health × this × repairCostPerHp.")]
    public float rebuildCostFactor = 2.5f;

    [Header("Ants")]
    [Tooltip("An ant fits through a breach if it is wider than the ant's body (hit radius) plus this on each side.")]
    public float breachMargin = 0.5f;
}
