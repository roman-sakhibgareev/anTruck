using UnityEngine;

// Light = the light soldier (A10_SoldierLight, Docs/Design/LIGHT_SOLDIER.md); a soldier for its group.
// Giant / GiantTitan / GiantHorror: the abomination hives' monsters (Brute, Titan, Horror).
public enum AntRoleType { Worker = 0, Soldier = 1, Queen = 2, Hopper = 3, Giant = 4, GiantTitan = 5, GiantHorror = 6, Exploder = 7, Leafcutter = 8, Burrower = 9, Spitter = 10, Shield = 11, Light = 12 }

// Which special soldier an ant of a group becomes when it materializes (AnthillSystem.RollVariant).
public enum AntVariant { None, Hopper, Exploder, Leafcutter, Burrower, Spitter, Shield, Light }

// One kind of ant: model, size, movement and combat values. Sizes and native animation
// speeds are given for the model as built (scale 1, see blenderAgentDirectory/Ants/ANTS_README.md);
// everything physical is multiplied by 'scale' at runtime, so changing the scale keeps the
// feet planted (native speeds and the body grow together).
[CreateAssetMenu(menuName = "Truck Prototype/Ant Role", fileName = "AntRole")]
public class AntRole : ScriptableObject
{
    public const int Count = 13;
    public const int GiantKinds = 3;
    // Roles counted in group populations (queens are tracked separately by their groups).
    public const int RegularCount = 2;

    public AntRoleType type;
    public string displayName;

    [Header("Model")]
    public GameObject prefab;
    [Tooltip("The model's *_Limbs.fbx: one mesh per limb, thrown when a limb is cut off.")]
    public GameObject limbsPrefab;
    [Tooltip("The same model with the full skeleton: an ant switches to it when it loses its first limb.")]
    public GameObject rigPrefab;
    [Tooltip("Model scale. Queen: ~0.48 makes her ~11 m long.")]
    public float scale = 1f;
    [Tooltip("Model size at scale 1: x = width (with legs), y = height, z = length.")]
    public Vector3 modelSize = new Vector3(6f, 2.6f, 6.7f);
    [Tooltip("Height of the body centre above the ground at scale 1 (weapons aim here).")]
    public float bodyCenterHeight = 1.3f;
    [Tooltip("Body hit capsule at scale 1: radius and half length along the body axis.")]
    public float hitRadius = 0.8f;
    public float hitHalfLength = 2.4f;
    [Tooltip("Radius used to keep ants apart and out of trucks, at scale 1.")]
    public float collisionRadius = 2.3f;
    [Tooltip("Colour of the debug cube (\"ants as cubes\").")]
    public Color cubeColor = new Color(0.55f, 0.25f, 0.15f);

    [Header("Native animation speeds at scale 1 (README): feet don't slide at these")]
    public float nativeWalkSpeed = 3f;
    public float nativeRunSpeed = 6.1f;
    [Tooltip("Sprint (and the worker's Carry_Sprint) clip, m/s at scale 1; 0 = no Sprint clip.")]
    public float nativeSprintSpeed;
    [Tooltip("Degrees per second of Turn_L / Turn_R (angular speed does not depend on scale).")]
    public float nativeTurnSpeed = 60f;
    [Tooltip("The Death clip ends with the body this high above the ground (scale 1): the corpse is lowered by it.")]
    public float deathRestHeight = 0f;
    [Tooltip("Cripple walks (Crawl_NoLeg_L/R, Crawl_NoFront, Crawl_NoHind), m/s at scale 1; 0 = no such clips.")]
    public float nativeCrippleSpeed;
    [Tooltip("Length of the Alert clip, s (0 = no Alert clip).")]
    public float alertLength;

    [Header("Movement (m/s at the current scale; 0 = native × scale)")]
    public float walkSpeed;
    public float runSpeed;
    [Tooltip("Max turn rate, °/s (0 = native).")]
    public float turnSpeed;

    [Header("Combat")]
    public float health = 20f;
    [Tooltip("Bite damage to trucks.")]
    public float damageToUnits = 5f;
    [Tooltip("Bite damage to walls, gates, towers, the garage.")]
    public float damageToStructures = 5f;
    [Tooltip("Seconds between bites.")]
    public float biteInterval = 1f;
    [Tooltip("How far past its own collision radius it reaches with the mandibles (scale 1).")]
    public float attackReach = 1f;

    [Header("Leap (hopper)")]
    public float jumpMinRange = 8f;
    public float jumpMaxRange = 24f;
    public float jumpCooldown = 4f;
    [Tooltip("Damage of the landing (to the truck it lands on).")]
    public float jumpDamage = 6f;
    [Tooltip("Flight speed along the ground, m/s.")]
    public float jumpSpeed = 16f;
    [HideInInspector] public bool modelV2;
    [HideInInspector] public bool giantModel;      // giants: moved to their own models (A06..A08, scale 1)
    [System.NonSerialized] public bool isBoss;     // runtime role of a boss puppet (BOSSES.md)

    [Header("Rewards")]
    public int xp = 1;
    public int biomass = 1;

    // ---------- Values at the current scale ----------

    // What the anthill books this ant as (hoppers and giants are mutant soldiers).
    public AntRoleType GroupRole => type == AntRoleType.Hopper || type == AntRoleType.Exploder || type == AntRoleType.Leafcutter || type == AntRoleType.Burrower || type == AntRoleType.Spitter || type == AntRoleType.Shield || type == AntRoleType.Light || IsGiant ? AntRoleType.Soldier : type;
    public bool IsGiant => IsGiantType(type);
    public static bool IsGiantType(AntRoleType t) => t >= AntRoleType.Giant && t <= AntRoleType.GiantHorror;
    // Giant kind 0 Brute, 1 Titan, 2 Horror (hive variants A, B, C).
    public static AntRoleType GiantType(int kind) => AntRoleType.Giant + Mathf.Clamp(kind, 0, GiantKinds - 1);

    public float NativeWalk => nativeWalkSpeed * scale;
    public float NativeRun => nativeRunSpeed * scale;
    public float NativeSprint => nativeSprintSpeed * scale;
    public float NativeCripple => nativeCrippleSpeed * scale;
    public float WalkSpeed => walkSpeed > 0f ? walkSpeed : NativeWalk;
    public float RunSpeed => runSpeed > 0f ? runSpeed : NativeRun;
    // All ants turn twice as fast as their base rate (Docs/Design/ANT_MOVEMENT.md); shield ants keep the old one.
    public const float TurnRateMultiplier = 2f;
    public float TurnSpeed => (turnSpeed > 0f ? turnSpeed : nativeTurnSpeed) * (type == AntRoleType.Shield ? 1f : TurnRateMultiplier);
    public float Radius => collisionRadius * scale;
    public float Height => modelSize.y * scale;
    public float Length => modelSize.z * scale;
    public float CenterHeight => bodyCenterHeight * scale;
    public float HitRadius => hitRadius * scale;
    public float HitHalfLength => hitHalfLength * scale;
    public float AttackRange => (collisionRadius + attackReach) * scale;
    public float DeathRestHeight => deathRestHeight * scale;
}
