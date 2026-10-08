using System;
using UnityEngine;

// Walls, gate and headquarters of the player's base (sizes and health). The base itself is
// built at runtime by BaseDefense from these values around BaseController.innerHalfSize.
[CreateAssetMenu(menuName = "Truck Prototype/Base Defense Settings", fileName = "BaseDefenseSettings")]
public class BaseDefenseSettings : ScriptableObject
{
    [Serializable]
    public struct TowerLevel
    {
        [Tooltip("Biomass to reach this level (level 1 is free).")]
        public int price;
        [Tooltip("Stat modifiers over the tower weapon's base values at this level.")]
        public StatModifier[] modifiers;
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
    [Tooltip("Opening in the north wall: fits the biggest truck with room to spare.")]
    public float gateWidth = 10f;
    [HideInInspector] public bool layoutV2Migrated;   // 80 m base, 10 m gate
    [Tooltip("The gate is made of this many segments.")]
    public int gateSegments = 2;
    public float gateSegmentHealth = 4000f;
    [Tooltip("An open gate this far down (0..1) lets ants through.")]
    public float gatePassableOpen = 0.7f;

    [Header("Headquarters")]
    public Vector3 hqSize = new Vector3(10f, 7f, 10f);
    public float hqHealth = 8000f;

    [Header("Towers")]
    [Tooltip("Weapon of the towers (the 12.7 mm machine gun with a deeper barrel depression).")]
    public WeaponDefinition towerWeapon;
    public float towerHealth = 2500f;
    public float towerHeight = 7f;
    public float towerSize = 4f;
    [Tooltip("Workers closer than this to the walls are the towers' second priority after queens.")]
    public float wallThreatDistance = 12f;
    [Tooltip("Abstract assault: share of the tower shots that hit.")]
    [Range(0f, 1f)] public float abstractHitChance = 0.6f;
    [Tooltip("Levels 1..5, shared by all towers.")]
    public TowerLevel[] towerLevels = new TowerLevel[0];

    [Header("Repair (garage, tab \"База\")")]
    [Tooltip("Biomass per point of health restored.")]
    public float repairCostPerHp = 0.02f;
    [Tooltip("Restoring a destroyed segment / tower costs its full health × this × repairCostPerHp.")]
    public float rebuildCostFactor = 2.5f;

    [Header("Ants")]
    [Tooltip("An ant fits through a breach if it is wider than the ant's body (hit radius) plus this on each side.")]
    public float breachMargin = 0.5f;
}
