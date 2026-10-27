using UnityEngine;

// A turret weapon: model + mounting data (from blenderAgentDirectory/weapons_mounts_spec.json) +
// base combat values. Truck stats and upgrade cards modify these per truck (TruckStats).
[CreateAssetMenu(menuName = "Truck Prototype/Weapon", fileName = "Weapon")]
public class WeaponDefinition : ScriptableObject
{
    [Tooltip("Stable id.")]
    public string id;
    public string displayName;

    [Header("Model (blenderAgentDirectory)")]
    [Tooltip("FBX with <prefix>_Yaw / <prefix>_Pitch / <prefix>_Muzzle_N objects.")]
    public GameObject model;
    [Tooltip("spec: spacer_class")]
    public string spacerClass = "S";
    [Tooltip("spec: barrel_axis_height — barrel axis above the weapon base.")]
    public float barrelAxisHeight = 1.65f;
    [Tooltip("spec: barrel_reach_forward — muzzle distance in front of the yaw axis.")]
    public float barrelReach = 1f;

    [Header("Combat (base values)")]
    public float damage = 10f;
    [Tooltip("Projectiles per shot (shotgun pellets). Damage is per projectile.")]
    public int pellets = 1;
    public float fireRate = 3f;
    [Tooltip("Only used when 'fixedRange' is on; otherwise every weapon uses CommonRange.")]
    public float range = 30f;
    [Tooltip("Keep this definition's own 'range' (tower gun). Truck weapons leave it off and share CommonRange.")]
    public bool fixedRange = false;
    [Tooltip("Full angle of the spread cone, degrees.")]
    public float spread = 3f;
    [Tooltip("Turret turn speed = baseTurnSpeed × this.")]
    public float turnSpeedMultiplier = 1f;
    [Tooltip("Degrees per second at multiplier 1.")]
    public float baseTurnSpeed = 120f;
    [Tooltip("Pitch speed as a fraction of the yaw speed.")]
    public float pitchSpeedFactor = 0.75f;

    [Header("Damage falloff (1 = none)")]
    [Tooltip("Full damage up to this distance…")]
    public float falloffStart = 0f;
    [Tooltip("…decreasing linearly to falloffMinFactor at this distance.")]
    public float falloffEnd = 0f;
    public float falloffMinFactor = 1f;

    [Header("Map props (Docs/Design/DESTRUCTIBLE_PROPS.md)")]
    [Tooltip("Bore of one projectile in mm; decides how well it breaks scenery (damage ~ caliber squared). 0 = known per weapon id, else guessed from damage. Set it for new guns (RPG, rockets).")]
    public float caliberMm = 0f;

    [Header("Explosive shells")]
    [Tooltip("Damage radius around the impact point, 0 = none.")]
    public float splashRadius = 0f;

    [Header("Piercing shots")]
    [Tooltip("Chance per projectile (0-1) to be a free piercing round that flies through one ant, whatever pack is selected. Set by the scene builder (20 mm cannons: 0.2).")]
    [Range(0f, 1f)] public float piercingChance = 0f;

    [Header("Fit and ammo rules (Docs/Design/NEW_GUNS.md)")]
    [Tooltip("The chassis must weigh at least this much (TruckSpec.massKg) to carry the gun; 0 = any truck.")]
    public float minChassisMassKg = 0f;
    [Tooltip("Bit per AmmoType (1 << (int)type) of ammo packs this gun cannot use: heavy shells already burst, so explosive / piercing packs are refused.")]
    public int ammoBlockMask = 0;

    [Header("Projectile / effects")]
    public float projectileSpeed = 100f;
    [Tooltip("Projectile model (Assets/Models/Projectiles, flight along local +Y). Empty = stretched tracer box.")]
    public GameObject projectileModel;
    public float tracerLength = 1f;
    public float tracerWidth = 0.12f;
    public float muzzleFlashSize = 0.5f;
    public float recoil = 0.1f;

    [Header("Elevation limits, degrees (spec has none)")]
    public float minElevation = -40f;
    public float maxElevation = 40f;

    [Header("Clearance (filled by the scene builder)")]
    [Tooltip("Swept profile of the rotating base (<prefix>_Yaw): per height band x = bottom, y = top, z = max radius from the yaw axis.")]
    public Vector3[] baseProfile = new Vector3[0];

    // Targeting / fire radius shared by all truck weapons (the weapon type does not define it).
    public const float CommonRange = 40f;

    public bool Accepts(AmmoType t) => (ammoBlockMask & (1 << (int)t)) == 0;
    public bool FitsChassis(TruckSpec s) => s == null || s.massKg >= minChassisMassKg;
    public static int Mask(params AmmoType[] types) { int m = 0; foreach (var t in types) m |= 1 << (int)t; return m; }

    public float TurnSpeed => baseTurnSpeed * turnSpeedMultiplier;

    public float BaseStat(StatType stat)
    {
        switch (stat)
        {
            case StatType.Damage: return damage;
            case StatType.FireRate: return fireRate;
            case StatType.Range: return fixedRange ? range : CommonRange;
            case StatType.Spread: return spread;
            case StatType.TurnSpeed: return TurnSpeed;
            default: return 0f;
        }
    }

    // Damage factor of a projectile that flew 'distance' metres.
    // Bore in mm for breaking scenery.
    public float CaliberMm
    {
        get
        {
            if (caliberMm > 0f) return caliberMm;
            switch (id)
            {
                case "minigun": return 7.62f;
                case "spas12": return 8f;
                case "hmg127": return 12.7f;
                case "canister": return 12f;
                case "cannon20": return 20f;
                case "cannon30": return 30f;
                case "gun50": return 50f;
                case "gun80": return 80f;
                case "howitzer122": return 122f;
                case "howitzer152": return 152f;
            }
            return Mathf.Clamp(5f + 1.6f * Mathf.Sqrt(Mathf.Max(0f, damage)), 5f, 160f);
        }
    }

    public float Falloff(float distance)
    {
        if (falloffMinFactor >= 1f || falloffEnd <= falloffStart) return 1f;
        float t = Mathf.InverseLerp(falloffStart, falloffEnd, distance);
        return Mathf.Lerp(1f, falloffMinFactor, t);
    }

    // Name prefix of the model's objects: "W03_HMG_12_7".
    public string ModelPrefix => model != null ? model.name : "";
}
