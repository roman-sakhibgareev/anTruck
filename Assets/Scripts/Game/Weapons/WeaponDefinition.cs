using UnityEngine;

// Weapon size group (Docs/Design/WEAPON_SIZES.md): garage list sections and mount rules.
public enum WeaponSize { Small, Medium, Big }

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
    [Tooltip("Barrel axis above the foot of the rotating cradle (filled by the scene builder from the model).")]
    public float barrelAxisHeight = 1.65f;
    [Tooltip("spec: barrel_reach_forward — muzzle distance in front of the yaw axis.")]
    public float barrelReach = 1f;

    [Header("Combat (base values)")]
    public float damage = 10f;
    [Tooltip("Projectiles per shot (shotgun pellets). Damage is per projectile.")]
    public int pellets = 1;
    public float fireRate = 3f;
    [Tooltip("Base targeting / fire radius in metres. Range cards are gone; only the per-weapon Optics Mk1-3 (garage Ammo page) raise it.")]
    public float range = 30f;
    [Tooltip("Optics Mk1/Mk2/Mk3 range bonus (0.15 = +15%). All zero = derived from the base range (WeaponOptics.AutoBonus).")]
    public Vector3 opticsBonus;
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

    [Tooltip("Shove speed (m/s) each projectile that hits gives a live ant along the shot; pellets add up (capped). 0 = none.")]
    public float knockback = 0f;
    [Tooltip("Ants a projectile of this weapon plows through at full damage before it stops (cannonballs). 0 = stops at the first hit. Knockback is then not capped at the usual shot shove.")]
    public int pierceTargets = 0;

    [Header("Map props (Docs/Design/DESTRUCTIBLE_PROPS.md)")]
    [Tooltip("Bore of one projectile in mm; decides how well it breaks scenery (damage ~ caliber squared). 0 = known per weapon id, else guessed from damage. Set it for new guns (RPG, rockets).")]
    public float caliberMm = 0f;

    [Header("Explosive shells")]
    [Tooltip("Damage radius around the impact point, 0 = none.")]
    public float splashRadius = 0f;

    [Header("Piercing shots")]
    [Tooltip("Chance per projectile (0-1) to be a free piercing round that flies through one ant, whatever pack is selected. Set by the scene builder (20 mm cannons: 0.2).")]
    [Range(0f, 1f)] public float piercingChance = 0f;

    public enum Guidance { None, Homing, TopAttack }

    [Header("Rockets (Docs/Design/HEAVY_ROCKET_WEAPONS.md)")]
    [Tooltip("Projectile is a rocket: accelerates from a slow launch and leaves an exhaust trail.")]
    public bool rocket = false;
    [Tooltip("Homing: steers at the target ant (the weapon's own target, else the nearest ant in the cone). TopAttack: climbs over the target and dives on it.")]
    public Guidance guidance = Guidance.None;
    [Tooltip("Guided rockets: steering rate, degrees per second.")]
    public float guideTurnRate = 90f;
    [Tooltip("Guided rockets without a target pick one inside this half-angle ahead of them, degrees.")]
    public float guideCone = 35f;
    [Tooltip("Rounds (tubes) before a reload pause; 0 = continuous fire. Muzzle sockets are cycled, rocket stubs hide as they fly.")]
    public int magazine = 0;
    [Tooltip("Reload pause after the magazine is empty, seconds.")]
    public float reloadTime = 6f;
    [Tooltip("Barrel spin visual (<prefix>_Spin node), degrees per second while firing; 0 = none.")]
    public float spinSpeed = 0f;

    [Header("Coaxial machine guns (ZU-23, GUN_FAMILIES.md)")]
    [Tooltip("Coaxial 7.62 mm PKTs: one per barrel; muzzle nodes <prefix>_Coax_N. Own belt and rate, fire together with the main gun. 0 = none.")]
    public int coaxCount = 0;
    [Tooltip("Multi-barrel gun fires every barrel together per shot (rate = rate of one barrel, rounds used = barrel count). False = barrels alternate (old twins).")]
    public bool salvo = false;
    public float coaxDamage = 2.4f;
    [Tooltip("Shots per second per coaxial gun.")]
    public float coaxRate = 11.7f;
    public int coaxMagazine = 250;
    public float coaxReload = 6f;

    [Header("Fit and ammo rules (Docs/Design/NEW_GUNS.md)")]
    [Tooltip("Old curb-weight gate, display only now: the payload (weightKg vs TruckSpec.PayloadKg) decides the fit.")]
    public float minChassisMassKg = 0f;
    [Tooltip("Gun + mount + ready ammo, kg; counts against the truck / trailer payload and is added to the rigidbody. 0 = known per weapon id (Docs/Design/WEAPON_PLATFORMS.md).")]
    public float weightKg = 0f;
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
    [Tooltip("Radius of the bearing ring on top of the fixed pedestal (WeaponStand): the cradle's footprint.")]
    public float standRadius;

    // Fallback radius for base towers that have no weapon stats.
    public const float CommonRange = 40f;

    // ---- Rocket flight model (ProjectileSystem.FlyRocket): ejected slowly, motor burns and accelerates, then coasts with drag and gravity.
    public const float RocketLaunchFraction = 0.25f;     // tube-exit speed as a share of the peak speed
    public const float RocketCoastGravity = 2.5f;        // m/s^2 pulling an unpowered rocket down (a gentle fraction of g)
    public float RocketBurnTime => 0.45f + CaliberMm * 0.003f;                      // s of thrust; bigger rockets burn longer
    public float RocketPeakSpeed => projectileSpeed * (guidance == Guidance.TopAttack ? 0.7f : 1f);   // top-attack missiles cruise slower so they can dive
    public float RocketDragCoef => Mathf.Lerp(0.0030f, 0.0012f, Mathf.Clamp01(CaliberMm / 240f));      // v' = -coef * v^2 while coasting
    // Speed the turret should assume when leading a target (the average over the flight, below the peak).
    public float LeadSpeed => rocket ? RocketPeakSpeed * 0.8f : projectileSpeed;
    // How far an unguided rocket has sunk below its line after 'flightTime' seconds.
    public float RocketDrop(float flightTime)
    {
        float coast = Mathf.Max(0f, flightTime - RocketBurnTime);
        return 0.5f * RocketCoastGravity * coast * coast;
    }

    public bool Accepts(AmmoType t) => (ammoBlockMask & (1 << (int)t)) == 0;
    // Alone on a truck: does the gun fit the payload at all? (The garage checks the sum, WeaponPayload.)
    public bool FitsChassis(TruckSpec s) => s == null || WeightKg <= s.PayloadKg;

    // Mount weight classes (WEAPON_PLATFORMS.md): cab ring and tail pintles take light guns only.
    public const float LightMountKg = 600f;

    // Size group: small < 20 mm (MGs, SPAS, minigun), medium 20-37 mm, big above that plus every rocket and the rotary gun.
    public WeaponSize Size
    {
        get
        {
            if (rocket && id != null && id.StartsWith("rpg_single")) return WeaponSize.Medium;   // the RPG-7 is a shoulder launcher
            if (rocket || (id != null && id.StartsWith("rotary_"))) return WeaponSize.Big;
            float c = CaliberMm;
            return c < 20f ? WeaponSize.Small : c <= 37f ? WeaponSize.Medium : WeaponSize.Big;
        }
    }

    public static string SizeName(WeaponSize s) => s == WeaponSize.Small ? "Малые орудия" : s == WeaponSize.Medium ? "Средние орудия" : "Крупные орудия";
    public static string SizeAdjective(WeaponSize s) => s == WeaponSize.Small ? "малое" : s == WeaponSize.Medium ? "среднее" : "крупное";

    public float WeightKg
    {
        get
        {
            if (weightKg > 0f) return weightKg;
            bool twin = id != null && id.EndsWith("_twin");
            bool quad = id != null && id.EndsWith("_quad");
            string b = twin ? id.Substring(0, id.Length - 5) : quad ? id.Substring(0, id.Length - 5) : id;
            float w;
            switch (b)
            {
                case "spas12": case "pump12": w = 100f; break;
                case "maxim": return quad ? 420f : 240f;   // the base tier is already doubled
                case "dshk": case "tower_dshk": case "rpg_single": case "atgm_fagot": w = 200f; break;
                case "kpvt": w = 280f; break;
                case "gun72k": w = 450f; break;
                case "zu23": w = 700f; break;
                case "azp23": w = 650f; break;
                case "zk453": w = 800f; break;
                case "gun61k": case "gun2a11": w = 900f; break;
                case "s68": w = 1500f; break;
                case "minigun": case "rocket_pod_5": case "rocket_pod_32": w = 300f; break;
                case "rocket_pod_8": w = 500f; break;
                case "cannon20": w = 600f; break;
                case "rocket_pod_13": w = 800f; break;
                case "cannon30": case "rocket_block_16": w = 1000f; break;
                case "rail_missiles": w = 1200f; break;
                case "mlrs_bm13": w = 2000f; break;
                case "shipcannon": w = 1800f; break;
                case "gun80": w = 2200f; break;
                case "rotary_burya": case "rocket_pod_24": case "atgm_topattack": w = 2500f; break;
                case "mlrs_bm21": case "howitzer122": w = 3000f; break;
                case "howitzer152": w = 4500f; break;
                case "mlrs_tos1a": w = 6000f; break;
                case "mlrs_uragan": w = 7000f; break;
                case "rocket_block_12": w = 8500f; break;
                default: w = Mathf.Max(100f, minChassisMassKg * 0.4f); break;
            }
            return twin ? w * 1.6f : quad ? w * 2.8f : w;
        }
    }
    public static int Mask(params AmmoType[] types) { int m = 0; foreach (var t in types) m |= 1 << (int)t; return m; }

    // Multi-barrel mounts (x2 / x4 variants: "_twin", "_quad", and the Maxim whose base part is already the x2 model)
    // slew 1.5x faster, yaw and pitch alike (pitch is a fraction of the yaw speed).
    public bool MultiBarrel => id != null && (id.EndsWith("_twin") || id.EndsWith("_quad") || id.EndsWith("maxim"));
    public const float MultiBarrelTurnBonus = 1.5f;
    // Rocket x2 / x4: independent pods / launchers, each with its own magazine and reload, firing one after another.
    public int RocketUnits => !rocket || id == null ? 1 : id.EndsWith("_twin") ? 2 : id.EndsWith("_quad") ? 4 : 1;
    public float TurnSpeed => baseTurnSpeed * turnSpeedMultiplier * (MultiBarrel ? MultiBarrelTurnBonus : 1f);

    // Every weapon but the shotgun (spas12) has its spread cone cut by 25% (the shotgun's wide cone is the point).
    public const float SpreadScale = 0.75f;
    public float EffectiveSpread => id != null && (id.Contains("spas12") || id.Contains("pump12")) ? spread : spread * SpreadScale;

    public float BaseStat(StatType stat)
    {
        switch (stat)
        {
            case StatType.Damage: return damage;
            case StatType.FireRate: return fireRate;
            case StatType.Range: return range;
            case StatType.Spread: return EffectiveSpread;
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
                case "cannon20": return 20f;
                case "cannon30": return 30f;
                case "gun80": return 80f;
                case "howitzer122": return 122f;
                case "howitzer152": return 152f;
            }
            return Mathf.Clamp(5f + 1.6f * Mathf.Sqrt(Mathf.Max(0f, damage)), 5f, 160f);
        }
    }

    // Bullets lose punch with distance, small bores most (7.62 mm keeps 50% at the end of its range, 57 mm 95%).
    // An explicit falloff (shotgun) wins; rockets and guns with no known bore have none. Full damage up to 30% of the range.
    public const float CaliberFalloffStart = 0.3f;
    public float FalloffMin
    {
        get
        {
            if (falloffEnd > falloffStart && falloffMinFactor < 1f) return falloffMinFactor;
            if (rocket) return 1f;
            return Mathf.Lerp(0.5f, 0.95f, Mathf.Clamp01((CaliberMm - 7f) / 50f));
        }
    }
    public bool HasFalloff => FalloffMin < 1f;

    public float Falloff(float distance)
    {
        float min = FalloffMin;
        if (min >= 1f) return 1f;
        bool explicitCurve = falloffEnd > falloffStart && falloffMinFactor < 1f;
        float start = explicitCurve ? falloffStart : range * CaliberFalloffStart;
        float end = explicitCurve ? falloffEnd : range;
        if (end <= start) return 1f;
        if (distance <= end) return Mathf.Lerp(1f, min, Mathf.InverseLerp(start, end, distance));
        // Beyond the range (manual shots fly up to 700 m) the bullet keeps losing punch: floor -> 10% at 3x range -> 0 at 5x range.
        if (distance <= end * 3f) return Mathf.Lerp(min, 0.1f, Mathf.InverseLerp(end, end * 3f, distance));
        return Mathf.Lerp(0.1f, 0f, Mathf.InverseLerp(end * 3f, end * 5f, distance));
    }

    // Name prefix of the model's objects: "W03_HMG_12_7".
    public string ModelPrefix => model != null ? model.name : "";
}
