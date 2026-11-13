using System;
using System.Collections.Generic;
using UnityEngine;

// Owns every materialized ant: pooling, movement, animation, contact damage and death. Ants
// are pooled model instances (AntRole.prefab, or a plain cube in the debug "ants as cubes"
// mode) without colliders, rigidbodies or their own Update — one loop here moves them all,
// snaps them onto the terrain and drives their Animators.
//
// Movement: behaviour asks for a velocity; the ant turns its body towards it at the role's
// turn rate (in place, with Turn_L / Turn_R, when the direction is far off) and walks or runs
// only along its heading, so the Locomotion clips (no root motion) are played at a speed
// matching the real one (Gait / MoveSpeed parameters). Ants push each other apart by their
// size and are softly pushed out of truck hulls.
//
// Ants attack trucks, not "the player": each ant goes for the nearest truck that isn't dead or
// safe in the base (TruckEntity.All). All damage goes through WorldActions; randomness comes
// from this manager's seeded System.Random. Where ants come from: AnthillSystem simulates
// anthills and their groups as numbers and asks this manager to materialize some of their
// ants near the players' trucks (Ant.group points at the owner).
public partial class AntManager : MonoBehaviour
{
    public class Ant : IDamageable
    {
        public AntManager owner;
        public int id;                  // stable entity id, new for every spawn of a pooled ant
        public AntRole role;
        public Transform transform;
        public GameObject visual;
        public Animator animator;
        public Renderer[] renderers;
        public bool cube;               // visual is the debug cube
        public Vector3 position;        // on the ground, under the body centre
        public Vector3 velocity;        // last frame's movement, m/s (turrets lead with it)
        public Vector3 heading = Vector3.forward;
        public Vector3 up = Vector3.up; // smoothed terrain normal
        public bool lifted;             // standing on / climbing over a fence, wall, building or hill (body pitches along the climb)
        public float speed;             // forward speed for the animation (real, smoothed), m/s
        public float moveSpeed;         // forward speed the ant walks at (steering), m/s
        public float angularSpeed;      // °/s, > 0 turning right
        public Vector3 wanderTarget;
        public Vector3 offset;          // formation slot / home spot relative to the group anchor
        public float wanderTimer;
        public float health;
        public float maxHealth;
        public float biteTimer;
        public float queenSpawnTimer;   // queen: until she next lays defenders
        public float actionTimer;       // attack animation playing: the ant stands still
        public float flashTimer;
        public float pendingDt;         // time of the think frames this ant skipped (far-ant think throttle)
        public float rammedTimer;
        public Vector3 shove;           // thrown aside by a dozer blade (DOZER.md), m/s, decays
        public float emergeTimer;      // coming out of an anthill entrance
        public float turnInPlace;      // seconds spent turning on the spot towards the wanted direction
        public float emergeFromY;
        public bool feral;              // lost its group (anthill destroyed): attacks until despawned
        public bool queenGuard;         // laid by the queen on the field: guards her to the death (QueenGuardIntent)
        public bool alive;
        public bool dummy;   // test dummy: stands still, takes hits (numbers, status effects) but never loses health
        public BossActor boss;   // set on a boss puppet (BOSSES.md): driven by BossActor, not by the ant AI
        public bool escort;      // boss escort: keeps fighting while the rest of the world is frozen
        public BossGuardDef guard;       // boss guard kind (themed look + name), null for normal ants
        public GameObject guardParts;    // its attached boss parts (BossGuardLook), child of the visual
        public bool frozen;      // frozen by a boss fight (skips its update)
        public int index;
        public AntGroup group;
        // Animation
        public int animState = -1;
        public float corpseAge;
        public LODGroup lodGroup;
        public float lastGait = -1f, lastMoveSpeed = -1f;   // last values pushed to the animator
        public bool animFar;            // far (LOD2 range): animator updated by hand every few frames
        public float animPending;       // time not yet fed to a far animator
        public float yOffset;           // corpse lowering / sinking
        public int tier;                // evolution tier (health, damage, colour)
        // Limbs / condition: 0 whole, 1 hurt (1-3 legs lost), 2 dying (HP < 20% or 4+ legs lost)
        public AntLimbRig limbs;
        public bool rigged;             // visual is the full-skeleton variant (limbs can come off)
        public int condition;
        public int cripple;             // hurt: which cripple walk fits the lost legs (AntLimbRig.CrippleWalk, 0 = Crawl_Hurt)
        public float severCooldown;
        // Loot in the jaws (workers of a returning forager column)
        public bool carrying;           // grabbing / carrying / dropping
        public bool carryReady;         // the loot hangs in the jaws: Carry animations
        public int lootKind = -1;
        public GameObject loot;
        public float carryTimer;        // attach / release moment of Grab / Drop
        public int carryStep;           // 0 none, 1 grabbing, 2 carrying, 3 dropping
        public float carryLock;         // no loot for a while after a fight
        // Hopper leap: 0 none, 1 wind-up, 2 in the air, 3 landing
        public int jumpPhase;
        public float jumpTimer, jumpTime, jumpHeight, jumpCooldown;
        public bool jumpTravel;         // the hop is plain locomotion, not an attack leap
        public Vector3 jumpFrom, jumpTo;
        public TruckEntity jumpTruck;   // the truck an attack leap is aimed at (tracked during the wind-up)
        // Emerging along the entrance path (anthill models: HoleIn > Hole > Spawn > Ground)
        public Vector3[] emergePath;
        public float emergeDistance, emergeSpeed;
        // Elite (Ants/Elites.cs)
        public EliteAffix affixes;
        public string eliteName;
        public MaterialPropertyBlock eliteBlock;
        public float eliteScale = 1f;
        public float lastDamaged = -100f;
        public float lastQueenSpill = -100f;
        public float queenSpillGap = 0.5f;   // random next interval between hit spills
        public float blockBest, blockBestTime, blockBanUntil;   // blocker progress to its slot / no blocking until
        public float giveUpUntil;          // futile chase: no chasing until this time
        public float chaseSampleDist, chaseSampleTime, futileTime;
        public int blockSlot = -1;         // truck blocking: slot in the arc ahead of blockTruck (-1 none)
        public TruckEntity blockTruck, chaseTruck;
        public float blockUntil, lastChase;
        public float workerCommitUntil;   // a worker that decided to fight keeps fighting until then (Fights)
        public float chaseDist = 999f;   // hull distance at the last Chase call (fades the group spacing push near the truck)
        public float nextDodgeCheck;
        public float dodgeUntil;           // dodging a round until this time, towards…
        public Vector3 dodgeDir;           // …this flat direction
        public float regenTick;
        public float regenPool, regenCooldownUntil;   // Regenerating: heal left (absolute HP; <0 = not set), pool refills after the cooldown
        // Poison / fire ammo: stacks (max AmmoInfo.MaxStacks), when they wear off, who gets the kill
        public int poisonStacks, fireStacks;
        public float poisonUntil, fireUntil, dotTick;
        public int dotSource;
        public float stunUntil, slowUntil;      // electric stun / frozen slow end times
        public int chatterSound = -1;           // Sfx.PlayStoppable handle; cut off when the ant dies
        public float bleedUntil, dazeUntil, bleedTick;   // truck skills (SKILLS.md): bleeding DoT, dazed (slowed)
        public int bleedSource;
        public float fireStackDps = AmmoInfo.FireDps;      // damage per second of ONE fire stack: base + a share of the hit (fire nova: base x cards)
        public float poisonStackDps = AmmoInfo.PoisonDps;  // damage per second of ONE poison stack: base + a share of the hit
        public float buff = 1f;                  // Commander aura: speed / damage factor
        public float shellHp, shellMax;          // Shielded
        public int neoBlinks;                    // Neo: blinks left
        public float neoReadyAt;                 // Neo: next blink allowed (also the end of the recharge after the last one)
        public float fuseTimer;                  // Exploder: lit fuse
        public bool fuseLit, fuseFlash;
        // Burrower: 0 on the surface, 1 sinking, 2 tunnelling (hidden), 3 the ground heaves (hidden), 4 rising
        public int burrow;
        public bool inside;                      // healing inside its hill: hidden like a tunnelling burrower
        public float healTick;
        public float burrowTimer, burrowCooldown, puffTimer;
        public float spitCooldown, spitWindup;   // Spitter
        public Vector3 burrowOffset;             // where it comes up, relative to the truck
        public int stolen;                       // Thief: biomass taken from a truck, being carried off
        public GameObject thiefLoot;             // …shown in the jaws
        public bool suicide;                     // burst on a truck: no kill credit, no reward
        public bool manualLoot;                  // hit by a rocket blast / its burning ground: its orbs lie where it fell (touch to take)
        // Shield ant (AntManager.Shield / AnthillSystem.Shield): its place in the wall and what it is doing there
        public ShieldSlot shieldSlot;
        public int shieldPhase;                  // ShieldPhase: 0 free
        public float shieldTimer, shieldDuration;
        public Vector3 shieldFrom, shieldTo;     // climb path (pivot positions)
        public bool discCracked, discBroken;
        public int discHits;   // hits taken on the disc (it shatters at settings.shieldHitsToShatter)
        public float hiddenTime;                 // audit: seconds spent hidden underground / inside a hill

        public int Id => id;
        // Underground: not in the grid, not a target, takes no damage.
        public bool Hidden => burrow == 2 || burrow == 3 || inside;
        public bool IsAlive => alive;
        public AntRoleType Role => role.GroupRole;
        public float Radius => role.Radius;
        // Weapons aim at the body centre, not at the feet.
        public Vector3 AimPoint => position + up * role.CenterHeight + Vector3.up * Mathf.Max(0f, yOffset);
        public void TakeDamage(float amount, int sourceId) => owner.Damage(this, amount, sourceId);
        public void Kill(int sourceId) => owner.Kill(this, true, sourceId);

        // Body hit capsule (world): segment ends and radius.
        public void HitCapsule(out Vector3 a, out Vector3 b, out float r)
        {
            Vector3 c = AimPoint;
            Vector3 axis = heading * role.HitHalfLength;
            a = c - axis;
            b = c + axis;
            r = role.HitRadius;
        }
    }

    public static AntManager Instance { get; private set; }

    [Header("References")]
    public AnthillSettings settings;
    public Terrain terrain;
    [Tooltip("Indexed by AntRoleType: worker, soldier, queen.")]
    public AntRole[] roles = new AntRole[AntRole.Count];
    public Material cubeMaterial;
    public Material cubeHitMaterial;
    [Tooltip("Loot models (Loot/L01..L18) the foragers carry; the last three are the fun items.")]
    public GameObject[] lootPrefabs = new GameObject[0];

    [Header("Limbs")]
    [Tooltip("Unused since limbs are cut by HP thresholds (ShedDue); kept so serialized scenes still load.")]
    public float limbBaseChance = 0.12f;
    public float limbDamageFactor = 1.5f;
    [Tooltip("Multiplies the limb-loss chance of a hit (0.5 = limbs come off half as often). A separate field so the scene-serialized base values keep working.")]
    public float limbChanceScale = 0.5f;
    [Tooltip("Seconds between two cut limbs of one ant.")]
    public float limbCooldown = 0.25f;

    [Header("Movement")]
    [Tooltip("Direction further off than this (degrees) makes the ant stop and turn on the spot.")]
    public float turnInPlaceAngle = 50f;
    [Tooltip("Turn rate while walking / running, as a multiple of the role's turn speed.")]
    public float movingTurnFactor = 2f;
    public float acceleration = 12f;
    [Tooltip("How hard overlapping ants push each other apart (1/s).")]
    public float separationStrength = 4f;
    [Tooltip("Ants of one marching / fighting group keep this many times their body size apart (1 = only no overlap).")]
    public float groupSpacing = 3f;
    [Tooltip("How fast an ant is pushed out of a truck hull (1/s).")]
    public float truckPushStrength = 10f;
    public float wanderSpeedFactor = 0.8f;
    [Tooltip("Truck faster than this (m/s) rams the ants it touches…")]
    public float roadkillSpeed = 10f;
    [Tooltip("…for this much damage at roadkillSpeed (grows with speed); queens are too big to ram.")]
    public float roadkillDamage = 40f;
    public float roadkillCooldown = 0.5f;
    [Header("Ramming (Docs/Design/TRUCK_RAMMING.md)")]
    [Tooltip("Stun of a rammed ant at roadkillSpeed and at ramFullSpeed (s), linear in between.")]
    public float ramStunMin = 0.5f;
    public float ramStunMax = 1.5f;
    [Tooltip("Impact speed (m/s) that gives the longest stun and the full truck damage ramp.")]
    public float ramFullSpeed = 25f;
    [Tooltip("Damage the truck takes ramming a size-1 ant at roadkillSpeed (grows linearly with speed; x ram weight of the role).")]
    public float ramTruckDamage = 3f;
    [Tooltip("Cap on ant-ram damage to the truck: share of max HP per second (a crowd cannot one-shot it). 0 = no cap.")]
    public float ramCapShare = 0.2f;
    float ramBucket = float.MaxValue, ramBucketTime;
    [Tooltip("Ram damage to a giant, as a share of the normal ram damage (queens are never rammed).")]
    public float ramGiantDamageFactor = 0.25f;

    [Header("Roles")]
    [Tooltip("Workers of an attacking group only bite a truck this close to them; the rest keep working.")]
    public float workerDefendRadius = 15f;
    [Tooltip("Workers of an attacking group join the fight once a soldier has reached the truck, or after this many seconds anyway.")]
    public float workerJoinDelay = 8f;
    [Tooltip("A soldier this close (in attack ranges) to the truck counts as engaged: the workers follow.")]
    public float soldierEngageRanges = 4f;
    [Tooltip("Storming soldiers leave the assault only for a truck this close to them.")]
    public float siegeTruckRadius = 20f;
    [Tooltip("A truck outside the walls this close to a storming ant pulls the whole assault (workers too) off the base.")]
    public float siegeFocusRadius = 60f;
    [Tooltip("Same for a storming giant (Brute/Titan/Horror): measured from its centre and its body is huge, so it needs a much wider pull.")]
    public float siegeGiantFocusRadius = 170f;

    [Header("Tactics (see AnthillSystem.Tactics)")]
    [Tooltip("Retreating soldiers turn on a truck this close to them (the rear guard); workers only bite what is in reach.")]
    public float rearguardRadius = 10f;
    [Tooltip("Chasing ants run to where the truck will be in at most this many seconds.")]
    public float maxLeadTime = 2.5f;
    [Tooltip("Ants of a surrounding pack fan out up to this many degrees off the straight line, others up to flankSpread.")]
    public float surroundSpread = 40f;
    public float flankSpread = 20f;
    [Header("Wavy march / strafing")]
    [Tooltip("Travelling groups snake sideways by up to this many metres (whole group, sine); charges stay straight.")]
    public float waveAmp = 3.5f;
    [Tooltip("Snake speed, rad/s (group phases differ).")]
    public float waveFreq = 0.8f;
    [Tooltip("How much each ant's formation slot breathes in and out / wobbles (0 = fixed formation).")]
    public float slotDrift = 0.3f;
    [Tooltip("A charging ant dodges when a round in flight passes within this many metres of it.")]
    public float dodgeRadius = 2.5f;
    [Tooltip("Ants only dodge for this long (s) after their group / they were hit by a truck: no hit, no dodging.")]
    public float dodgeAlertTime = 3f;
    [Tooltip("Share of ants with the reflex (soldiers +0.15).")]
    [Range(0f, 1f)] public float dodgeChance = 0.5f;
    [Tooltip("Reaction time: an ant looks at the aim lines this often (s).")]
    public float dodgeCheckInterval = 0.15f;
    [Tooltip("Degrees off the straight run while dodging (the run is sped up to keep the progress).")]
    public float dodgeAngle = 35f;
    [Tooltip("An ant keeps its dodge side this long (s).")]
    public float dodgeHold = 0.5f;

    [Header("Animation")]
    public float crossFade = 0.15f;

    [Header("LOD / animation cost")]
    [Tooltip("Screen height fraction where LOD0→LOD1, LOD1→LOD2 and LOD2→culled switch (LODGroup transitions, before QualitySettings.lodBias).")]
    public float[] lodTransitions = { 0.18f, 0.07f, 0.004f };
    [Tooltip("Ants smaller on screen than this (the LOD2 range) animate only every farAnimationInterval frames.")]
    public float farAnimationScreenHeight = 0.07f;
    public int farAnimationInterval = 3;
    [Tooltip("Extra frames between animation steps per metre of camera distance (far ants).")]
    public float farAnimationDistanceStep = 0.03f;
    public int farAnimationMaxInterval = 12;

    [Header("Corpses")]
    [Tooltip("Seconds a corpse lies before sinking into the ground.")]
    public float corpseLifetime = 5f;
    public float corpseSinkTime = 2f;
    [Tooltip("At most this many corpses at once; the oldest one sinks right away.")]
    public int maxCorpses = 40;

    [Header("Base")]
    [Tooltip("Walls, gate, towers, HQ: intact ones stop the ants, storming ants bite them.")]
    public BaseDefense defense;
    [Tooltip("Against walls an ant counts with its body (hit radius) plus this, not with its legs.")]
    public float wallBodyMargin = 0.5f;
    public BaseDefense Defense => defense;
    public float mapMargin = 15f;

    const float CellSize = 8f;
    static readonly int LocomotionHash = Animator.StringToHash("Locomotion");
    static readonly int TurnLHash = Animator.StringToHash("Turn_L");
    static readonly int TurnRHash = Animator.StringToHash("Turn_R");
    static readonly int AttackHash = Animator.StringToHash("Attack");
    static readonly int AlertHash = Animator.StringToHash("Alert");
    static readonly int DeathHash = Animator.StringToHash("Death");
    static readonly int HurtHash = Animator.StringToHash("Locomotion_Hurt");
    static readonly int DyingHash = Animator.StringToHash("Locomotion_Dying");
    static readonly int CarryHash = Animator.StringToHash("Carry");
    // Cripple walks by AntLimbRig.CrippleWalk (1 NoLeg_L, 2 NoLeg_R, 3 NoFront, 4 NoHind).
    static readonly int[] CrippleHashes =
    {
        Animator.StringToHash("Cripple_NoLeg_L"), Animator.StringToHash("Cripple_NoLeg_R"),
        Animator.StringToHash("Cripple_NoFront"), Animator.StringToHash("Cripple_NoHind"),
    };
    static readonly int AttackHurtHash = Animator.StringToHash("Attack_Hurt");
    static readonly int AttackDyingHash = Animator.StringToHash("Attack_Dying");
    static readonly int GrabHash = Animator.StringToHash("Grab");
    static readonly int DropHash = Animator.StringToHash("Drop");
    static readonly int JumpWindupHash = Animator.StringToHash("Jump_Windup");
    static readonly int JumpAirHash = Animator.StringToHash("Jump_Air");
    static readonly int JumpLandHash = Animator.StringToHash("Jump_Land");
    static readonly int ShieldRaiseHash = Animator.StringToHash("Shield_Raise");
    static readonly int HoldLowHash = Animator.StringToHash("Shield_Hold_Low");
    static readonly int HoldHighHash = Animator.StringToHash("Shield_Hold_High");
    static readonly int ShieldLowerHash = Animator.StringToHash("Shield_Lower");
    static readonly int ClimbUpHash = Animator.StringToHash("Climb_Up");
    static readonly int ClimbDownHash = Animator.StringToHash("Climb_Down");
    static readonly int ShieldBreakHash = Animator.StringToHash("Shield_Break");
    static readonly int GaitParam = Animator.StringToHash("Gait");
    static readonly int MoveSpeedParam = Animator.StringToHash("MoveSpeed");
    static readonly int TurnSpeedParam = Animator.StringToHash("TurnSpeed");
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    const int StateLoco = 0, StateTurnL = 1, StateTurnR = 2, StateAttack = 3, StateDeath = 4,
        StateGrab = 5, StateDrop = 6, StateJumpWindup = 7, StateJumpAir = 8, StateJumpLand = 9, StateAlert = 10,
        StateShieldRaise = 11, StateHoldLow = 12, StateHoldHigh = 13, StateShieldLower = 14, StateClimbUp = 15, StateClimbDown = 16, StateShieldBreak = 17;
    const float AttackClipLength = 1f;
    const float HurtAttackClipLength = 1.67f;
    const float GrabLength = 1.2f, GrabAttachAt = 0.6f, DropLength = 1f, DropReleaseAt = 0.27f;
    const float JumpWindupLength = 0.3f, JumpLandLength = 0.35f, JumpMinAirTime = 0.45f;
    const float HopperAimError = 0.1f;   // leap scatter radius, share of the range
    const float HopperMissChance = 0.5f; // share of attack leaps that land clearly off the truck
    const float HopperMissMin = 7f, HopperMissRange = 0.3f;   // miss offset: at least 7 m or 30% of the range
    // Crawl clips are built for Walk x factor (README).
    const float HurtSpeedFactor = 0.7f, DyingSpeedFactor = 0.4f;

    readonly List<Ant> alive = new List<Ant>();
    readonly List<Ant> corpses = new List<Ant>();
    readonly Stack<Ant> pool = new Stack<Ant>();
    readonly Dictionary<int, Stack<GameObject>> visualPool = new Dictionary<int, Stack<GameObject>>();
    readonly Dictionary<long, List<Ant>> grid = new Dictionary<long, List<Ant>>();
    readonly List<long> usedCells = new List<long>();

    readonly List<TruckEntity> targets = new List<TruckEntity>();   // trucks ants may chase and bite
    readonly List<TruckEntity> contacts = new List<TruckEntity>();  // live trucks (pushing, roadkill)
    System.Random rng = new System.Random(1);
    Vector2 mapMin, mapMax;
    Transform antRoot;
    Material[] cubeMaterials;
    MaterialPropertyBlock flashBlock;
    MaterialPropertyBlock[] tierBlocks;
    // Per tier, a few stripe-phase variants so evolved ants do not all look alike (picked by ant hash).
    const int StripeVariants = 4;
    MaterialPropertyBlock[][] tierStripeBlocks;
    static readonly int StripeColorId = Shader.PropertyToID("_StripeColor");
    static readonly int StripeParamId = Shader.PropertyToID("_StripeParam");

    // Evolution stripes (the model keeps its natural colour; Ps1/Lit paints the bands).
    static void SetStripes(MaterialPropertyBlock b, int tier, int variant, float coverageMul = 1f)
    {
        Color sc = Evolution.StripeColor(tier);
        b.SetVector(StripeColorId, new Vector4(sc.r, sc.g, sc.b, Evolution.StripeCoverage(tier) * coverageMul));
        b.SetVector(StripeParamId, new Vector4(0.85f + 0.12f * (variant % 3), (variant * 0.37f) % 1f, 0f, 0f));
    }

    // Giants (A/B/C) are huge, so full-share stripes cover them completely: a third of the normal coverage.
    const float GiantStripeShare = 1f / 3f;
    readonly Dictionary<int, MaterialPropertyBlock> giantStripeBlocks = new Dictionary<int, MaterialPropertyBlock>();

    MaterialPropertyBlock TierBlock(Ant a)
    {
        if (a.role.IsGiant)
        {
            int variant = (a.GetHashCode() & 0x7fffffff) % StripeVariants;
            int key = Mathf.Clamp(a.tier, 0, Evolution.MaxTier) * 16 + variant;
            if (!giantStripeBlocks.TryGetValue(key, out var gb))
            {
                gb = new MaterialPropertyBlock();
                SetStripes(gb, Mathf.Clamp(a.tier, 0, Evolution.MaxTier), variant, GiantStripeShare);
                giantStripeBlocks[key] = gb;
            }
            return gb;
        }
        var arr = tierStripeBlocks[Mathf.Clamp(a.tier, 0, Evolution.MaxTier)];
        return arr[(a.GetHashCode() & 0x7fffffff) % StripeVariants];
    }
    float maxHitReach;
    bool cubesMode;
    int frame;
    Camera viewCamera;
    float screenHeightFactor;           // 1 / (2 tan(fov/2)) / lodBias-free

    // (ant, id of the entity that killed it — a truck, 0 = world)
    public event Action<Ant, int> AntKilled;
    // The last ant of a raid or forager squad died (the squad, the killer's id): the opening quest counts it.
    public event Action<AntGroup, int> GroupWiped;

    public int AliveCount => alive.Count;
    public int CorpseCount => corpses.Count;
    public int FeralCount { get; private set; }
    public IReadOnlyList<Ant> Alive => alive;
    public AntRole Role(AntRoleType type) => (int)type < roles.Length ? roles[(int)type] : null;
    // Giant of kind 0 Brute / 1 Titan / 2 Horror (null: not built).
    public AntRole GiantRole(int kind)
    {
        int i = (int)AntRole.GiantType(kind);
        return i < roles.Length ? roles[i] : null;
    }

    void Awake()
    {
        // A scene saved before a role was added has a shorter list (the new role stays null until the scene is rebuilt).
        if (roles != null && roles.Length < AntRole.Count) System.Array.Resize(ref roles, AntRole.Count);
        Instance = this;
        antRoot = new GameObject("Ants").transform;
        RemoveStrayAntModels();
        flashBlock = new MaterialPropertyBlock();
        flashBlock.SetColor(BaseColorId, new Color(1f, 0.55f, 0.5f));
        exploderBlock = new MaterialPropertyBlock();
        exploderBlock.SetColor(BaseColorId, new Color(1f, 0.6f, 0.2f));
        leafBlock = new MaterialPropertyBlock();
        leafBlock.SetColor(BaseColorId, new Color(0.6f, 0.95f, 0.45f));
        burrowerBlock = new MaterialPropertyBlock();
        burrowerBlock.SetColor(BaseColorId, new Color(0.8f, 0.6f, 0.4f));
        spitterBlock = new MaterialPropertyBlock();
        spitterBlock.SetColor(BaseColorId, new Color(0.75f, 1f, 0.3f));
        tierBlocks = new MaterialPropertyBlock[Evolution.MaxTier + 1];
        for (int i = 1; i <= Evolution.MaxTier; i++)
        {
            tierBlocks[i] = new MaterialPropertyBlock();
            // no _BaseColor here: the material keeps the ant's own skin colour under the stripes
            SetStripes(tierBlocks[i], i, 0);
        }
        tierStripeBlocks = new MaterialPropertyBlock[Evolution.MaxTier + 1][];
        for (int i = 1; i <= Evolution.MaxTier; i++)
        {
            tierStripeBlocks[i] = new MaterialPropertyBlock[StripeVariants];
            for (int v = 0; v < StripeVariants; v++)
            {
                var b = new MaterialPropertyBlock();
                SetStripes(b, i, v);
                tierStripeBlocks[i][v] = b;
            }
        }

        if (terrain != null)
        {
            Vector3 p = terrain.transform.position;
            Vector3 s = terrain.terrainData.size;
            mapMin = new Vector2(p.x + mapMargin, p.z + mapMargin);
            mapMax = new Vector2(p.x + s.x - mapMargin, p.z + s.z - mapMargin);
        }
        else
        {
            mapMin = new Vector2(-250f, -250f);
            mapMax = new Vector2(250f, 250f);
        }

        cubeMaterials = new Material[AntRole.Count];
        foreach (var role in roles)
        {
            if (role == null) continue;
            maxHitReach = Mathf.Max(maxHitReach, role.HitHalfLength + role.HitRadius);
            var m = new Material(cubeMaterial) { name = "AntCube_" + role.type };
            m.SetColor(BaseColorId, role.cubeColor);
            cubeMaterials[(int)role.type] = m;
        }
    }

    // Called by GameManager when a game starts.
    public void SetSeed(int seed) => rng = new System.Random(seed ^ 0x2F6B3A1);

    float Range(float min, float max) => min + (float)rng.NextDouble() * (max - min);

    Vector2 InsideUnitCircle()
    {
        float a = (float)rng.NextDouble() * Mathf.PI * 2f;
        float r = Mathf.Sqrt((float)rng.NextDouble());
        return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
    }

    void Update()
    {
        AuditTick();
        UpdateCore();
    }

    void UpdateCore()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (cubesMode != DebugOptions.AntsAsCubes) SwapVisuals(DebugOptions.AntsAsCubes);
        frame++;
        RefreshViewDistance();
        viewCamera = Camera.main;
        if (viewCamera != null) screenHeightFactor = QualitySettings.lodBias / (2f * Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad));
        using (MkGrid.Auto()) RebuildGrid();

        targets.Clear();
        contacts.Clear();
        foreach (var truck in TruckEntity.All)
        {
            if (!truck.IsAlive) continue;
            contacts.Add(truck);
            if (!truck.IgnoredByAnts) targets.Add(truck);
        }

        using (MkBlocking.Auto()) UpdateBlocking();

        commanders.Clear();
        for (int i = 0; i < alive.Count; i++)
            if ((alive[i].affixes & EliteAffix.Commander) != 0) commanders.Add(alive[i]);
        // Iterate backwards: an ant removed here is swap-removed with the last (already updated) one.
        PrepareThinkThrottle();
        using (MkAnts.Auto())
            for (int i = alive.Count - 1; i >= 0; i--)
            {
                var ant = alive[i];
                if (ant.boss != null)
                {
                    // The puppet is never thought for, but fire/poison/bleed must still tick on it.
                    if (ant.poisonStacks > 0 || ant.fireStacks > 0 || ant.bleedUntil > 0f) UpdateStatus(ant, dt);
                    continue;
                }
                if (ant.frozen && BossFreeze) continue;
                if (SkipThink(ant)) { ant.pendingDt += dt; Coast(ant, dt); continue; }
                float step = dt + ant.pendingDt;
                ant.pendingDt = 0f;
                UpdateAnt(ant, step);
            }
        using (MkRest.Auto())
        {
            ProcessSplits();
            ProcessBlasts();
            UpdateChatter();
            UpdateCorpses(dt);
            UpdateLootPiles();
        }
    }

    // ---------- Far-ant think throttle ----------
    // Calm ants far from every truck and from the base think every second frame (alternating by id) with the time of both frames;
    // on the skipped frame they just keep drifting along their last velocity. Anything busy (fighting, hurt, jumping, elite,
    // giant, queen, status effects) always thinks every frame.
    public static bool ThinkThrottle = true;
    const float ThrottleTruckDist = 60f, ThrottleBaseDist = 100f;
    readonly List<Vector3> throttleTrucks = new List<Vector3>();

    void PrepareThinkThrottle()
    {
        throttleTrucks.Clear();
        if (!ThinkThrottle) return;
        for (int i = 0; i < contacts.Count; i++) if (contacts[i] != null) throttleTrucks.Add(contacts[i].transform.position);
        for (int i = 0; i < targets.Count; i++) if (targets[i] != null) throttleTrucks.Add(targets[i].transform.position);
    }

    bool SkipThink(Ant a)
    {
        if (throttleTrucks.Count == 0 || ((frame + a.id) & 1) == 0) return false;
        if (a.affixes != EliteAffix.None || a.condition != 0 || a.emergeTimer > 0f || a.jumpPhase != 0 || a.shieldPhase != 0 || a.inside
            || a.stolen != 0 || a.burrow != 0 || a.actionTimer > 0f || a.rammedTimer > 0f || a.poisonStacks > 0 || a.fireStacks > 0 || a.bleedUntil > 0f
            || a.role.IsGiant || a.Radius > CellSize || a.Role == AntRoleType.Queen || a.role.type == AntRoleType.Exploder || a.role.type == AntRoleType.Spitter) return false;
        float limit = ThrottleTruckDist * ThrottleTruckDist;
        for (int i = 0; i < throttleTrucks.Count; i++) if (FlatDistanceSq(a.position, throttleTrucks[i]) < limit) return false;
        if (defense != null && FlatDistanceSq(a.position, defense.Center) < ThrottleBaseDist * ThrottleBaseDist) return false;
        return true;
    }

    // A skipped think frame: slide the visual on along the last velocity so far ants do not stutter.
    void Coast(Ant a, float dt)
    {
        Vector3 step = new Vector3(a.velocity.x * dt, 0f, a.velocity.z * dt);
        a.position += step;
        if (a.transform != null) a.transform.position += step;
    }

    static readonly Unity.Profiling.ProfilerMarker MkIntent = new Unity.Profiling.ProfilerMarker("Ant.U.Intent"), MkNearest = new Unity.Profiling.ProfilerMarker("Ant.U.Nearest"),
        MkCarry = new Unity.Profiling.ProfilerMarker("Ant.U.Carry"), MkSteer = new Unity.Profiling.ProfilerMarker("Ant.U.Steer"), MkSep = new Unity.Profiling.ProfilerMarker("Ant.U.Separation"),
        MkGround = new Unity.Profiling.ProfilerMarker("Ant.U.Ground"), MkPlace = new Unity.Profiling.ProfilerMarker("Ant.U.Place"), MkAnim = new Unity.Profiling.ProfilerMarker("Ant.U.Animate");
    static readonly Unity.Profiling.ProfilerMarker MkGrid = new Unity.Profiling.ProfilerMarker("Ant.Mgr.Grid"),
        MkBlocking = new Unity.Profiling.ProfilerMarker("Ant.Mgr.Blocking"), MkAnts = new Unity.Profiling.ProfilerMarker("Ant.Mgr.UpdateAnts"),
        MkRest = new Unity.Profiling.ProfilerMarker("Ant.Mgr.Rest"),
        MkWander = new Unity.Profiling.ProfilerMarker("Ant.U.Wander"), MkAvoid = new Unity.Profiling.ProfilerMarker("Ant.U.Avoid"), MkContact = new Unity.Profiling.ProfilerMarker("Ant.U.Contact"),
        MkBlock = new Unity.Profiling.ProfilerMarker("Ant.U.BaseBlock"), MkPush = new Unity.Profiling.ProfilerMarker("Ant.U.PushOut"), MkFlash = new Unity.Profiling.ProfilerMarker("Ant.U.Flash"),
        MkHead = new Unity.Profiling.ProfilerMarker("Ant.U.Head"), MkElite = new Unity.Profiling.ProfilerMarker("Ant.U.Elite");

    // Nearest truck in 'list' (flat), or null.
    static TruckEntity Nearest(List<TruckEntity> list, Vector3 from, out float distSq)
    {
        TruckEntity best = null;
        distSq = float.MaxValue;
        for (int i = 0; i < list.Count; i++)
        {
            Vector3 d = list[i].transform.position - from;
            float sq = d.x * d.x + d.z * d.z;
            if (sq < distSq)
            {
                distSq = sq;
                best = list[i];
            }
        }
        return best;
    }

    // Distance from 'from' to the nearest truck of a player (materialization anchors).
    public static float DistanceToPlayers(Vector3 from)
    {
        TruckEntity.Nearest(from, t => t.PlayerId != 0, out float d);
        // A strike target counts as a viewpoint: the ants around it are loaded so the missile camera sees them (COMMAND_CENTER_NUKE.md).
        if (RevealActive)
        {
            float dx = from.x - RevealPoint.x, dz = from.z - RevealPoint.z;
            d = Mathf.Min(d, Mathf.Sqrt(dx * dx + dz * dz));
        }
        return d;
    }

    public static bool RevealActive;
    public static Vector3 RevealPoint;

    static float Sq(float v) => v * v;

    static float FlatDistanceSq(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return dx * dx + dz * dz;
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v;
    }

    // What the behaviour wants this frame.
    struct Intent
    {
        public Vector3 move;            // desired velocity (flat)
        public TruckEntity attack;      // bite this truck when in reach
        public BaseStructure structure; // bite this part of the base (in reach)
    }

    // A new anthill ant walks out of the entrance and down onto the ground.
    public void Emerge(Ant a, Vector3 entrance, Vector3 heading, Vector3[] path = null)
    {
        a.emergeTimer = EmergeTime;
        a.emergeFromY = entrance.y;
        a.heading = heading.sqrMagnitude > 0.01f ? heading.normalized : a.heading;
        a.emergePath = path != null && path.Length >= 2 ? path : null;
        a.emergeDistance = 0f;
        Vector3 start = a.emergePath != null ? a.emergePath[0] : entrance;
        if (a.emergePath != null)
        {
            Vector3 d = Flat(a.emergePath[a.emergePath.Length - 1] - a.emergePath[0]);
            if (d.sqrMagnitude > 0.01f) a.heading = d.normalized;
            a.emergeTimer = 60f;   // ends at the end of the path
            float length = 0f;
            for (int i = 0; i + 1 < a.emergePath.Length; i++) length += Vector3.Distance(a.emergePath[i], a.emergePath[i + 1]);
            // A run out of the tunnel; the long paths of the big hills take 4 s at most.
            a.emergeSpeed = Mathf.Max(a.role.RunSpeed, length / 4f);
        }
        a.position = new Vector3(start.x, GroundHeight(start), start.z);
        a.yOffset = start.y - a.position.y;
        PlaceVisual(a, 1f);
    }

    const float EmergeTime = 1.5f;
    const float GiantTurnInPlaceMax = 1.5f;

    void UpdateAnt(Ant a, float dt)
    {
        if (a.Role == AntRoleType.Queen && a.group != null && a.group.QueenPose(out Vector3 seat, out Vector3 seatHeading))
        {
            UpdateSittingQueen(a, seat, seatHeading, dt);
            return;
        }
        a.buff = commanders.Count == 0 ? 1f : CommanderBuff(a);
        if (a.affixes != EliteAffix.None) { using (MkElite.Auto()) UpdateElite(a, dt); }
        if (a.poisonStacks > 0 || a.fireStacks > 0 || a.bleedUntil > 0f)
        {
            UpdateStatus(a, dt);
            if (!a.alive) return;
        }
        if (a.emergeTimer > 0f)
        {
            UpdateEmerging(a, dt);
            return;
        }
        a.jumpCooldown -= dt;
        a.severCooldown -= dt;
        a.carryLock -= dt;
        if (a.jumpPhase != 0)
        {
            UpdateJump(a, dt);
            return;
        }
        if (a.shieldPhase != 0 && UpdateShieldPose(a, dt)) return;
        if (a.inside)
        {
            UpdateInside(a, dt);
            return;
        }
        // The anthill queen reached her hill: inside again (health is kept in the group).
        if (a.Role == AntRoleType.Queen && a.group is Anthill home && home.queenReturning
            && FlatDistanceSq(a.position, home.position) < Sq(home.radius + a.Radius * 1.5f + 2.5f))
        {
            home.queenReturning = false;
            Kill(a, false, 0);
            return;
        }

        TruckEntity target;
        float targetDistSq;
        using (MkNearest.Auto()) target = Nearest(targets, a.position, out targetDistSq);
        if (IsBurrower(a) && !Legless(a) && UpdateBurrow(a, target, targetDistSq, dt)) return;
        if ((a.affixes & EliteAffix.Neo) != 0) UpdateNeo(a);

        Intent intent;
        if (a.group != null)
        {
            using (MkIntent.Auto()) intent = GroupIntent(a, dt, target, targetDistSq);
        }
        else if (a.feral)
        {
            float despawn = settings.materializeRadius + settings.dematerializeHysteresis;
            if (DistanceToPlayers(a.position) > despawn)
            {
                Kill(a, false, 0);
                return;
            }
            using (MkWander.Auto()) intent = target == null || Time.time < a.giveUpUntil ? new Intent { move = Wander(a, dt, a.position, 15f) } : Chase(a, target);
        }
        else
        {
            using (MkWander.Auto()) intent = a.dummy ? default : new Intent { move = Wander(a, dt, a.position, 15f) };
        }

        if ((a.affixes != EliteAffix.None || a.role.type == AntRoleType.Exploder || a.role.type == AntRoleType.Spitter || a.stolen > 0) && EliteBehaviour(a, ref intent, target, targetDistSq, dt)) return;
        if (a.role.type == AntRoleType.Hopper)
        {
            // Hoppers never walk: a leap at the truck, else hops along the wanted way.
            if ((intent.attack != null && TryStartJump(a, intent.attack)) || TryStartHop(a, intent))
            {
                PlaceVisual(a, dt);
                Animate(a, dt);
                return;
            }
            intent.move = Vector3.zero;
        }
        using (MkCarry.Auto()) UpdateCarry(a, dt);

        // Walk around the round obstacles instead of pushing into them (not an ant storming the
        // base or already inside it).
        bool storming = a.group is Raid sr && sr.Storming;
        using (MkAvoid.Auto())
        {
        if (defense != null && !storming && !defense.IsInside(a.position) && !TestPolygon.Contains(a.position))
            AvoidCircle(a, ref intent.move, defense.Center, defense.FarHalf * 1.42f + a.Radius);
        if (a.group != null && a.group.HillRadius > 0f) AvoidCircle(a, ref intent.move, a.group.position, a.group.HillRadius + a.Radius * 0.5f);
        }

        Vector3 previous = a.position;
        using (MkSteer.Auto()) Steer(a, intent, dt);

        float contactDistSq;
        using (MkContact.Auto()) Nearest(contacts, a.position, out contactDistSq);
        // Giants always keep apart (also far from any truck, e.g. under the strike camera) and faster: they are huge and slow to turn.
        bool bigAnt = a.Radius > CellSize;
        if ((contactDistSq < 100f * 100f || bigAnt) && !Legless(a))
            using (MkSep.Auto()) a.position += Separation(a) * (separationStrength * (bigAnt ? GiantSeparationBoost : 1f) * dt);
        if (contactDistSq < 20f * 20f)
        {
            for (int i = 0; i < contacts.Count; i++)
            {
                Vector3 d = contacts[i].transform.position - a.position;
                if (d.x * d.x + d.z * d.z < 20f * 20f && HandleTruckContact(a, contacts[i], intent.attack != null ? intent.attack : OpportunistBiteTarget(a, contacts[i]), dt)) return;
            }
        }

        if (defense != null) { using (MkBlock.Auto()) BlockAgainstBase(a, previous); }
        if (intent.structure != null) BiteStructure(a, intent.structure, dt);
        // The hill dome is solid: ants (but not its queen) never stand inside it. Fences, walls and buildings are walked over, hills are not.
        if (a.group != null && a.group.HillRadius > 0f && a.Role != AntRoleType.Queen) KeepOutOfCircle(a, a.group.position, a.group.HillRadius + a.Radius * 0.5f);
        // Ants walk over fences, walls and buildings (climbing to their top); only trees, hill domes and the base stop them.
        float surfaceTop = float.NegativeInfinity;
        if (!a.inside) { using (MkPush.Auto()) surfaceTop = PushOutOfBuildings(a, previous, dt); }
        a.position.x = Mathf.Clamp(a.position.x, mapMin.x, mapMax.x);
        a.position.z = Mathf.Clamp(a.position.z, mapMin.y, mapMax.y);
        using (MkGround.Auto())
        {
            float gy = GroundHeight(a.position);
            a.lifted = surfaceTop > gy + 0.05f || previous.y > gy + 0.05f;
            float climb = Mathf.Max(0.5f, a.role.RunSpeed * ClimbSpeedShare);   // vertical speed follows the ant's own run speed
            if (surfaceTop > gy) a.position.y = Mathf.MoveTowards(Mathf.Max(previous.y, gy), surfaceTop, climb * dt);   // up onto it
            else a.position.y = previous.y > gy + 0.05f ? Mathf.MoveTowards(previous.y, gy, climb * dt) : gy;      // down again
        }

        a.velocity = (a.position - previous) / dt;
        // Animation speed from the real displacement (pushes along the body count, sideways
        // don't), clamped so a hard push-out doesn't spin the legs.
        float forward = Mathf.Clamp(Vector3.Dot(Flat(a.velocity), a.heading), 0f, a.role.RunSpeed * 1.3f);
        a.speed = Mathf.Lerp(a.speed, forward, Mathf.Min(1f, 15f * dt));
        using (MkPlace.Auto()) PlaceVisual(a, dt);
        using (MkAnim.Auto()) Animate(a, dt);
        a.rammedTimer -= dt;
        using (MkFlash.Auto()) UpdateFlash(a, dt);
    }

    // Only trees stop an ant; fences, walls, houses, rocks, cars and POI buildings are walked over. Returns the height of the
    // surface under the ant (-infinity when it stands on plain ground). Trees are pushed out of in sub-steps of under one body
    // radius so a long step (fast queen, game speed x20) cannot jump through a trunk, and the ant slips round it.
    const float ClimbSpeedShare = 0.75f;   // climbing / descending speed as a share of the ant's run speed (was a flat 9 m/s up, 12.6 down)
    float PushOutOfBuildings(Ant a, Vector3 from, float dt)
    {
        Vector3 d = a.position - from;
        d.y = 0f;
        float r = Mathf.Min(a.Radius, 1.5f), side = a.role.RunSpeed * dt * 0.8f, top = float.NegativeInfinity;
        float step = Mathf.Max(0.3f, a.Radius * 0.8f);
        int n = Mathf.Clamp(Mathf.CeilToInt(d.magnitude / step), 1, 12);
        Vector3 cur = from;
        for (int i = 1; i <= n; i++)
        {
            Vector3 p = new Vector3(from.x + d.x * i / n, a.position.y, from.z + d.z * i / n);
            p.x += cur.x - (from.x + d.x * (i - 1) / n);   // keep earlier push-outs
            p.z += cur.z - (from.z + d.z * (i - 1) / n);
            top = float.NegativeInfinity;
            MapDestructibles.PushOut(ref p, r, ref top, d, side);
            cur = p;
        }
        a.position.x = cur.x; a.position.z = cur.z;
        return Mathf.Max(top, PoiBuilding.TopAt(a.position));
    }

    // ---------- Healing at the hill (AnthillSettings "Healing at the hill") ----------

    bool CanHeal(Ant a)
    {
        if (a.poisonStacks > 0) return false;   // poison stops healing
        switch (a.role.type)
        {
            case AntRoleType.Worker:
            case AntRoleType.Soldier:
            case AntRoleType.Light:
            case AntRoleType.Hopper:
            case AntRoleType.Leafcutter:
                break;
            default:
                return false;   // queen, shield wall, exploder, spitter, burrower, giants
        }
        return a.stolen == 0 && a.burrow == 0 && a.jumpPhase == 0 && a.emergeTimer <= 0f && !a.feral
            && (a.affixes & EliteAffix.Commander) == 0 && !IsExploder(a);
    }

    // A wounded ant of a hill runs for the hill and goes in, unless a truck is on top of it (it
    // fights on) or the hill is in its last stand (everybody fights). True = this frame's intent.
    bool WantsHeal(Ant a, Anthill hill, TruckEntity nearest, float nearestDistSq, out Intent intent)
    {
        intent = default;
        if (!settings.healEnabled || hill.IsRuins || hill.abomination || hill.lastStand || hill.Enraged) return false;
        if (a.health >= a.maxHealth * settings.healBelow || !CanHeal(a)) return false;
        float distSq = FlatDistanceSq(a.position, hill.position);
        if (distSq > settings.healSeekRadius * settings.healSeekRadius) return false;
        // A truck right here: fight on, don't turn your back on it.
        if (nearest != null && nearestDistSq < settings.healSafeRadius * settings.healSafeRadius) return false;
        float door = hill.radius + a.Radius * 1.5f + 2.5f;
        if (distSq < door * door)
        {
            a.inside = true;
            a.healTick = 0f;
            a.velocity = Vector3.zero;
            a.speed = 0f;
            if (a.visual != null) a.visual.SetActive(false);
            return true;
        }
        Vector3 to = Flat(hill.position - a.position);
        intent = new Intent { move = to.normalized * a.role.RunSpeed };
        return true;
    }

    // Inside the hill: heal; come out healed, or at once in the last stand / when the hill is gone.
    void UpdateInside(Ant a, float dt)
    {
        var hill = a.group as Anthill;
        a.velocity = Vector3.zero;
        if (hill == null || hill.IsRuins || hill.lastStand || !settings.healEnabled)
        {
            ReleaseInside(a, hill);
            return;
        }
        a.health = Mathf.Min(a.maxHealth, a.health + a.maxHealth * settings.healPerSecond * dt);
        a.healTick -= dt;
        if (a.healTick <= 0f)
        {
            a.healTick = 0.5f;
            UpdateCondition(a);
        }
        if (a.health >= a.maxHealth * settings.healDoneFrac) ReleaseInside(a, hill);
    }

    void ReleaseInside(Ant a, Anthill hill)
    {
        a.inside = false;
        if (a.visual != null) a.visual.SetActive(true);
        if (hill != null && hill.SpawnSpot(a.Role, out Vector3 pos, out Vector3 heading))
        {
            Emerge(a, pos, heading, hill.spawnPath);
            return;
        }
        // No free entrance: it simply carries on from where it stood at the door.
        a.position = new Vector3(a.position.x, GroundHeight(a.position), a.position.z);
        PlaceVisual(a, 1f);
    }

    // The anthill queen stays on her spot (on top of or next to the hill), idle.
    void UpdateSittingQueen(Ant a, Vector3 seat, Vector3 heading, float dt)
    {
        a.velocity = Vector3.zero;
        a.speed = a.moveSpeed = a.angularSpeed = 0f;
        a.heading = Flat(heading).normalized;
        float ground = GroundHeight(seat);
        a.position = new Vector3(seat.x, ground, seat.z);
        a.yOffset = Mathf.Max(0f, seat.y - ground);
        a.up = Vector3.up;
        a.transform.SetPositionAndRotation(a.position + Vector3.up * a.yOffset, Quaternion.LookRotation(a.heading));
        Animate(a, dt);
        UpdateFlash(a, dt);
    }

    // Out of the entrance: walk straight on, sliding down from the entrance height.
    void UpdateEmerging(Ant a, float dt)
    {
        if (a.emergePath != null)
        {
            UpdateEmergingPath(a, dt);
            return;
        }
        a.emergeTimer -= dt;
        Vector3 previous = a.position;
        a.moveSpeed = a.role.WalkSpeed;
        a.position += a.heading * (a.moveSpeed * dt);
        a.position.y = GroundHeight(a.position);
        float t = Mathf.Clamp01(a.emergeTimer / EmergeTime);
        a.yOffset = Mathf.Max(0f, (a.emergeFromY - a.position.y) * t);
        a.velocity = (a.position - previous) / dt;
        a.speed = a.moveSpeed;
        a.angularSpeed = 0f;
        PlaceVisual(a, dt);
        Animate(a, dt);
        if (a.emergeTimer <= 0f) a.yOffset = 0f;
    }

    // Along the entrance markers of the hill model (HoleIn > Hole > Spawn > Ground): out of the
    // tunnel, down the slope, onto the ground. The body follows the path height until the ground.
    void UpdateEmergingPath(Ant a, float dt)
    {
        var path = a.emergePath;
        Vector3 previous = a.position;
        a.moveSpeed = a.emergeSpeed;
        a.emergeDistance += a.moveSpeed * dt;
        float left = a.emergeDistance;
        Vector3 pos = path[path.Length - 1];
        bool done = true;
        for (int i = 0; i + 1 < path.Length; i++)
        {
            float seg = Vector3.Distance(path[i], path[i + 1]);
            if (left <= seg)
            {
                pos = Vector3.Lerp(path[i], path[i + 1], seg > 0.001f ? left / seg : 1f);
                Vector3 d = Flat(path[i + 1] - path[i]);
                if (d.sqrMagnitude > 0.01f) a.heading = Vector3.Slerp(a.heading, d.normalized, Mathf.Min(1f, 8f * dt));
                done = false;
                break;
            }
            left -= seg;
        }
        a.position = new Vector3(pos.x, GroundHeight(pos), pos.z);
        // The path height above the terrain, fading out towards the last point.
        a.yOffset = Mathf.Max(0f, pos.y - a.position.y);
        a.velocity = (a.position - previous) / dt;
        a.speed = a.moveSpeed;
        a.angularSpeed = 0f;
        PlaceVisual(a, dt);
        Animate(a, dt);
        if (done)
        {
            a.emergeTimer = 0f;
            a.emergePath = null;
            a.yOffset = 0f;
        }
    }

    void UpdateFlash(Ant a, float dt)
    {
        if (a.flashTimer > 0f)
        {
            a.flashTimer -= dt;
            if (a.flashTimer <= 0f) SetFlash(a, false);
        }
    }

    // Turns the body towards the wanted direction and moves along the heading.
    void Steer(Ant a, Intent intent, float dt)
    {
        var role = a.role;
        float prevYaw = Mathf.Atan2(a.heading.x, a.heading.z) * Mathf.Rad2Deg;
        Vector3 want = Flat(intent.move);
        float wantSpeed = want.magnitude;
        float targetSpeed = 0f;

        if (a.actionTimer > 0f)
        {
            // Biting: stands still, keeps facing the victim.
            a.actionTimer -= dt;
            if (intent.attack != null) TurnTowards(a, Flat(intent.attack.transform.position - a.position), role.TurnSpeed * dt);
        }
        else if (wantSpeed > 0.05f)
        {
            Vector3 dir = want / wantSpeed;
            float angle = Vector3.SignedAngle(a.heading, dir, Vector3.up);
            if (Mathf.Abs(angle) > turnInPlaceAngle)
            {
                TurnTowards(a, dir, role.TurnSpeed * dt);
                // A slow-turning giant that keeps its target behind or beside it would spin on the spot for ever: after a short
                // time it walks while it turns (wide arc) instead.
                a.turnInPlace += dt;
                if (a.turnInPlace > (role.IsGiant ? GiantTurnInPlaceMax : 6f)) targetSpeed = wantSpeed * 0.5f;
            }
            else
            {
                a.turnInPlace = 0f;
                TurnTowards(a, dir, role.TurnSpeed * movingTurnFactor * dt);
                targetSpeed = wantSpeed * Mathf.Cos(angle * Mathf.Deg2Rad);
            }
        }
        else if (intent.attack != null)
        {
            TurnTowards(a, Flat(intent.attack.transform.position - a.position), role.TurnSpeed * dt);
        }
        else if (intent.structure != null)
        {
            TurnTowards(a, Flat(intent.structure.ClosestPoint(a.position) - a.position), role.TurnSpeed * dt);
        }

        // Hurt ants crawl (limp on the legs they have left), dying ones drag themselves.
        // Lost legs only slow the ant once it is badly hurt (HP under 25%); the limp animation shows them before that.
        if (a.condition > 0 && a.health < a.maxHealth * CrippleSpeedHealth) targetSpeed = Mathf.Min(targetSpeed, CrawlSpeed(a));
        if (Legless(a)) targetSpeed = 0f;       // no leg left: cannot move at all (turns and bites in place)
        if (a.affixes != EliteAffix.None || a.buff != 1f) targetSpeed *= EliteSpeedMult(a);
        if (a.tier > 0) targetSpeed *= Evolution.SpeedMult(a.tier);
        if (a.group is Raid) targetSpeed *= NightMods.Speed(settings);
        if (Time.time < a.stunUntil) targetSpeed = 0f;
        else
        {
            if (Time.time < a.slowUntil) targetSpeed *= AmmoInfo.FrozenSlow;
            if (Time.time < a.dazeUntil) targetSpeed *= SkillInfo.DazeSpeed;
        }
        // Ants stop almost at once (turning in place needs zero speed), accelerate gently.
        float accel = targetSpeed < a.moveSpeed ? acceleration * 3f : acceleration;
        a.moveSpeed = Mathf.MoveTowards(a.moveSpeed, targetSpeed, accel * dt);
        if (Legless(a)) a.moveSpeed = 0f;
        a.position += a.heading * (a.moveSpeed * dt);
        if (a.shove.sqrMagnitude > 0.01f)
        {
            a.position += a.shove * dt;
            a.shove = Vector3.MoveTowards(a.shove, Vector3.zero, 18f * dt);
        }

        float yaw = Mathf.Atan2(a.heading.x, a.heading.z) * Mathf.Rad2Deg;
        a.angularSpeed = Mathf.DeltaAngle(prevYaw, yaw) / dt;
    }

    // All six legs torn off: the ant cannot walk, charge, jump or burrow any more (it still turns and bites).
    const float CrippleSpeedHealth = 0.25f;
    const float LeglessHealth = 0.1f;   // HP share under which a hit may take the last leg (LoseLimbs)
    static bool Legless(Ant a) => a.limbs != null && a.limbs.LegsLost >= 6;

    static void TurnTowards(Ant a, Vector3 dir, float maxDegrees)
    {
        if (dir.sqrMagnitude < 1e-4f) return;
        dir.Normalize();
        float angle = Vector3.SignedAngle(a.heading, dir, Vector3.up);
        float step = Mathf.Clamp(angle, -maxDegrees, maxDegrees);
        a.heading = Quaternion.Euler(0f, step, 0f) * a.heading;
    }

    // Group ant: attack the group's target truck when the group is aggroed (who joins in is up
    // to the group's tactic), otherwise keep formation (traveling groups) or guard the anchor,
    // running back home when too far from it. A truck that one of the group's ants sees (and
    // that is inside the group's leash) aggroes the whole group; a fleeing group sees nothing.
    // Sight is not all-round: a truck far behind the observer goes unnoticed unless it is close, loud (fast) or has just
    // shot at the group. Cone = everything but a ~110 deg wedge straight behind.
    public static bool InFieldOfView(Vector3 fwd, Vector3 from, Vector3 to, float distSq, float sight, float truckSpeed)
    {
        if (truckSpeed > 6f || distSq < sight * sight * 0.2f) return true;
        fwd.y = 0f;
        Vector3 d = Flat(to - from);
        if (fwd.sqrMagnitude < 1e-4f || d.sqrMagnitude < 1e-4f) return true;
        return Vector3.Dot(fwd.normalized, d.normalized) > -0.35f;
    }

    Intent GroupIntent(Ant a, float dt, TruckEntity nearest, float nearestDistSq)
    {
        AntGroup g = a.group;
        float aggro = NightMods.Sight(settings, false);
        if (!g.aggro && g.tactic != AntTactic.Retreat && nearest != null && nearestDistSq < aggro * aggro
            && g.system.InLeash(g, nearest.transform.position)
            && (Time.time - g.lastHurt < 4f || InFieldOfView(a.heading, a.position, nearest.transform.position, nearestDistSq, aggro, nearest.Speed))
            && TownSystem.Sees(g, a.position, nearest))   // POI buildings block sight (TOWNS.md)
        {
            g.aggro = true;
            g.targetTruckId = nearest.Id;
        }
        if (!g.aggro) g.aggroSince = -1f;
        else if (g.aggroSince < 0f) g.aggroSince = Time.time;
        if (a.Role == AntRoleType.Queen && g is Anthill hill) return QueenIntent(a, hill, dt, nearest);
        if (a.queenGuard && QueenGuardIntent(a, g, nearest, out Intent guardQueen)) return guardQueen;
        if (a.role.type == AntRoleType.Shield && g is Anthill shieldHill && ShieldIntent(a, shieldHill, dt, nearest, out Intent shield)) return shield;
        if (g is Anthill healHill && WantsHeal(a, healHill, nearest, nearestDistSq, out Intent heal)) return heal;
        // Storming: the assault comes first. Workers keep gnawing walls / the HQ; a soldier only
        // turns on a truck that comes close to it (then back to towers / HQ).
        if (g is Raid raid && raid.Storming && defense != null && !defense.HeadquartersLost)
        {
            // A truck outside the walls and close: the whole assault (workers too) turns on it.
            float focusR = a.role.IsGiant ? siegeGiantFocusRadius : siegeFocusRadius;
            if (nearest != null && a.Role != AntRoleType.Queen && nearestDistSq < focusR * focusR
                && !defense.IsInside(nearest.transform.position) && TryChase(a, nearest, out Intent focus))
                return focus;
            if (a.Role == AntRoleType.Soldier && nearest != null && nearestDistSq < siegeTruckRadius * siegeTruckRadius
                && TryChase(a, nearest, out Intent defend))
                return defend;
            return SiegeIntent(a, raid);
        }
        if (g.tactic == AntTactic.Retreat && a.Role != AntRoleType.Queen)
        {
            // Fleeing: only what is on top of them (the soldiers cover the rear a bit further).
            float rear = a.Role == AntRoleType.Soldier ? rearguardRadius : a.role.AttackRange * 1.2f;
            if (nearest != null && FlatDistanceSq(a.position, nearest.ClosestHullPoint(a.position)) < rear * rear
                && TryChase(a, nearest, out Intent bite))
                return bite;
        }
        else if (g.aggro && a.Role != AntRoleType.Queen)
        {
            TruckEntity target = TruckEntity.Find(g.targetTruckId);
            if (target == null || target.IgnoredByAnts) target = nearest;
            // A truck behind intact walls can't be reached.
            if (target != null && Fights(a, g, target) && TryChase(a, target, out Intent chase))
                return chase;
        }

        // The truck slipped out of the leash: the fighters go and look where it was, then spread out and sniff around.
        if (!g.aggro && g.tactic != AntTactic.Retreat && Time.time < g.searchUntil
            && (a.Role == AntRoleType.Soldier || a.Role == AntRoleType.Light) && !(g is Raid sr && sr.Storming))
        {
            // Not blind: the guess is where the truck was heading (its last velocity x ~4 s, up to 40 m), and the sniffing
            // around happens there, not at the spot it was lost.
            Vector3 guess = g.lastSeenPos + g.lastSeenVel * 4f;
            Vector3 spot = guess + Vector3.ClampMagnitude(a.offset, 8f);
            Vector3 toSpot = Flat(spot - a.position);
            if (toSpot.sqrMagnitude > 9f)
                return new Intent { move = toSpot.normalized * Mathf.Min(a.role.RunSpeed, a.role.WalkSpeed * 1.8f) };
            return new Intent { move = Wander(a, dt, guess, 12f) };
        }

        var role = a.role;
        if (g is Expedition site && site.Building && a.Role == AntRoleType.Worker) return BuildIntent(a, site);
        Vector3 toAnchor = Flat(g.position - a.position);

        if (g.IsTraveling)
        {
            // Forager columns walk in a line behind the anchor (workers in the middle, soldiers
            // on the flanks); other groups in a loose crowd.
            Vector3 toSlot = g is Forager column ? Flat(ColumnSlot(a, column) - a.position) : toAnchor + FormationSlot(a, g);
            if (!g.aggro && g.tactic != AntTactic.Retreat) toSlot += WaveOffset(a, g, g is Forager);
            float dist = toSlot.magnitude;
            if (dist < 1f) return default;
            float travelSpeed = g.TravelSpeed;
            // Walk with the group, run to catch up when left behind.
            float speed = Mathf.Min(role.RunSpeed, Mathf.Max(travelSpeed, role.WalkSpeed * Mathf.Clamp01(dist / 4f)) + Mathf.Max(0f, dist - 6f) * 0.5f);
            return new Intent { move = toSlot / dist * speed };
        }

        // Anthill: guardRadius counts from the dome's edge (as its tooltip says). Counted from the centre it was smaller than a big
        // hill, so the guards kept running into the solid dome and slid left and right at its edge.
        float guard = g.Kind == GroupKind.Anthill ? g.HillRadius + settings.guardRadius : g.radius + 8f;
        if (toAnchor.sqrMagnitude > guard * guard * 1.3f)
        {
            a.wanderTimer = 0f;
            return new Intent { move = toAnchor.normalized * role.RunSpeed };
        }
        return new Intent { move = Wander(a, dt, g.position, guard) };
    }

    // Does this ant of a fighting group go for the truck? Soldiers (and everybody of ruins /
    // leftovers) always. Workers by the group's tactic: all hands - yes; escort - only a truck in
    // their way, else they carry on; defend - only a truck at the hill's door or right next to
    // them; attack - after the soldiers (WorkersJoin), or a truck right next to them.
    bool Fights(Ant a, AntGroup g, TruckEntity target)
    {
        if (a.Role == AntRoleType.Soldier || g.Enraged) return true;
        // Committed: a worker that went for the truck keeps going for a few seconds even if the reason lapses (soldier contact
        // timed out, truck left the hill's door), so it no longer turns round half-way and walks off.
        if (Time.time < a.workerCommitUntil) return true;
        bool fight = FightsDecision(a, g, target);
        if (fight) a.workerCommitUntil = Time.time + WorkerCommitTime;
        return fight;
    }

    const float WorkerCommitTime = 6f;

    bool FightsDecision(Ant a, AntGroup g, TruckEntity target)
    {
        float distSq = FlatDistanceSq(a.position, target.transform.position);
        switch (g.tactic)
        {
            case AntTactic.AllHands:
                return true;
            case AntTactic.Escort:
                return distSq < Sq(a.role.AttackRange * 1.5f + 3f);
            case AntTactic.Defend:
                float door = g.HillRadius + settings.guardRadius;
                return FlatDistanceSq(g.position, target.transform.position) < door * door || distSq < Sq(workerDefendRadius);
            default:
                return WorkersJoin(g) || distSq < Sq(workerDefendRadius);
        }
    }

    // The workers of an attacking group let the soldiers go first.
    bool WorkersJoin(AntGroup g)
    {
        return g.Soldiers == 0 || Time.time - g.soldierContact < 2f || Time.time - g.aggroSince > workerJoinDelay;
    }

    // The queen of an anthill: hidden unless she is out; out, she goes for the truck (the hill's
    // target, else the nearest one) and bites it; after the fight she walks home.
    Intent QueenIntent(Ant a, Anthill hill, float dt, TruckEntity nearest)
    {
        if (hill.queenReturning)
        {
            Vector3 home = Flat(hill.position - a.position);
            return home.sqrMagnitude < 0.01f ? default : new Intent { move = home.normalized * a.role.WalkSpeed };
        }
        // Running for her life (AnthillSystem.QueenEscape): to an ally or away, squirting soldiers behind her.
        if (hill.queenFleeing)
        {
            if (nearest != null) QueenLayDefenders(a, hill, nearest, dt);
            Vector3 run = Flat(hill.queenFleeTarget - a.position);
            return run.sqrMagnitude < 1f ? default : new Intent { move = run.normalized * a.role.WalkSpeed * settings.queenFleeSpeedMult };
        }
        if (hill.aggro)
        {
            TruckEntity target = TruckEntity.Find(hill.targetTruckId);
            if (target == null || target.IgnoredByAnts) target = nearest;
            if (target != null)
            {
                QueenLayDefenders(a, hill, target, dt);
                if (TryChase(a, target, out Intent chase)) return chase;
            }
        }
        return new Intent { move = Wander(a, dt, hill.position, hill.radius + settings.guardRadius * 0.5f) };
    }

    // Defending herself, the queen now and then squirts a few soldiers out of her rear.
    void QueenLayDefenders(Ant a, Anthill hill, TruckEntity target, float dt)
    {
        a.queenSpawnTimer -= dt;
        if (a.queenSpawnTimer > 0f) return;
        if (Flat(target.transform.position - a.position).sqrMagnitude > Sq(settings.queenSpitRange)) return;
        a.queenSpawnTimer = Range(settings.queenSpitIntervalMin, settings.queenSpitIntervalMax);
        int n = Mathf.Min(settings.queenSpitMax, settings.queenSpitMin + (int)(Range(0f, 1f) * (settings.queenSpitMax - settings.queenSpitMin + 1)));
        // From her own brood (apart from the hill's food): spent, she squirts nothing until it grows back.
        if (AnthillSystem.Instance != null) n = AnthillSystem.Instance.PayQueenSoldiers(hill, n);
        if (n <= 0) return;
        Vector3 back = -Flat(a.heading).normalized;
        if (back.sqrMagnitude < 0.01f) back = Vector3.back;
        Vector3 rear = a.position + back * (a.role.Length * 0.5f);
        for (int i = 0; i < n; i++)
        {
            Vector3 pos = rear + new Vector3(Range(-1.5f, 1.5f), 0f, Range(-1.5f, 1.5f));
            pos.y = GroundHeight(pos);
            hill.counts[(int)AntRoleType.Soldier]++;
            var ant = SpawnForGroup(pos, hill, RandomOffsetAround(), AntRoleType.Soldier);
            ant.heading = back;
            ant.queenGuard = true;
        }
        BlastFx.Spawn(rear, 2.5f, DirtColor);
        Sfx.Play(Sfx.Id.Squash, rear, 0.8f, 0.8f);
    }

    // A soldier the queen laid: while she is out (fleeing or fighting) it ignores the hill's leash,
    // retreat and healing - it bites any truck near her until it dies, else runs at her side. With
    // the queen gone (home, dead, escaped without it) it is an ordinary ant of its group again.
    bool QueenGuardIntent(Ant a, AntGroup g, TruckEntity nearest, out Intent intent)
    {
        intent = default;
        Ant queen = g.queenAnt;
        bool queenOut = g is Anthill h ? h.queenOut && !h.queenReturning : g is Expedition;
        if (queen == null || !queen.alive || !queenOut)
        {
            a.queenGuard = false;
            return false;
        }
        if (nearest != null && FlatDistanceSq(queen.position, nearest.transform.position) < Sq(settings.queenGuardRadius)
            && TryChase(a, nearest, out intent))
            return true;
        Vector3 to = Flat(queen.position + a.offset - a.position);
        float dist = to.magnitude;
        if (dist < 2f) return true;
        float speed = Mathf.Min(a.role.RunSpeed, a.role.WalkSpeed + dist * 0.3f);
        intent = new Intent { move = to / dist * speed };
        return true;
    }

    Vector3 RandomOffsetAround() =>new Vector3(Range(-4f, 4f), 0f, Range(-4f, 4f));

    static Vector3 ColumnSlot(Ant a, Forager f)
    {
        Vector3 forward = Flat(f.heading);
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        forward.Normalize();
        Vector3 right = new Vector3(forward.z, 0f, -forward.x);
        float back = Mathf.Abs(a.offset.z) * 1.6f;
        float side = a.Role == AntRoleType.Soldier ? Mathf.Sign(a.offset.x == 0f ? 1f : a.offset.x) * (2.5f + Mathf.Abs(a.offset.x) * 0.25f) : a.offset.x * 0.45f;
        return f.position - forward * back + right * side;
    }

    // Builders at a construction site: each at its own spot on the edge, digging (Attack clip).
    Intent BuildIntent(Ant a, Expedition site)
    {
        Vector3 dir = Flat(a.offset);
        dir = dir.sqrMagnitude > 0.01f ? dir.normalized : Vector3.forward;
        Vector3 spot = site.position + dir * (site.radius + a.Radius * 0.6f);
        Vector3 to = Flat(spot - a.position);
        if (to.magnitude > 1.5f) return new Intent { move = to.normalized * a.role.WalkSpeed };
        TurnTowards(a, Flat(site.position - a.position), a.role.TurnSpeed * Time.deltaTime);
        a.biteTimer -= Time.deltaTime;
        if (a.biteTimer <= 0f && a.actionTimer <= 0f)
        {
            a.biteTimer = Range(1.5f, 3f);
            PlayAttack(a);
        }
        return default;
    }

    float WallRadius(Ant a) => a.role.HitRadius + wallBodyMargin;

    // Keeps the ant out of walls / towers / HQ / hangar. A long step (lag spike, fast ant, push) is
    // checked in sub-steps so thin walls cannot be tunnelled.
    void BlockAgainstBase(Ant a, Vector3 previous)
    {
        float radius = WallRadius(a), halfLength = a.role.HitHalfLength;
        Vector3 step = a.position - previous;
        step.y = 0f;
        float len = step.magnitude;
        if (len > radius * 0.8f && defense.NearBase(a.position, radius + len + 6f))
        {
            int n = Mathf.Min(16, Mathf.CeilToInt(len / (radius * 0.8f)));
            Vector3 delta = (a.position - previous) / n, cur = previous;
            for (int i = 1; i < n; i++)
            {
                cur += delta;
                defense.Block(ref cur, radius, a.heading, halfLength);
            }
            a.position = cur + delta;
        }
        defense.Block(ref a.position, radius, a.heading, halfLength);
    }

    // Chase through a breach if the truck is on the other side of the walls; false = no way.
    bool TryChase(Ant a, TruckEntity truck, out Intent intent)
    {
        intent = default;
        if (Time.time < a.giveUpUntil) return false;
        if (defense != null)
        {
            Vector3 hull = truck.ClosestHullPoint(a.position);
            if (!defense.Route(a.position, hull, WallRadius(a), out Vector3 next)) return false;
            if (defense.IsInside(a.position) != defense.IsInside(hull))
            {
                intent.move = Flat(next - a.position).normalized * a.role.RunSpeed;
                return true;
            }
        }
        intent = Chase(a, truck);
        return true;
    }

    // Storming ants. Workers gnaw the nearest wall / gate segment, half of them go in through
    // a breach wide enough and bite the HQ (×3 damage by their role values). Soldiers go for
    // the towers (reachable from outside at the corners), through a breach for the HQ, or bite
    // walls when there is nothing else. Inside: soldiers → towers → HQ, workers → HQ.
    Intent SiegeIntent(Ant a, Raid raid)
    {
        var bd = defense;
        float body = WallRadius(a);
        bool inside = bd.IsInside(a.position);
        bool soldier = a.Role == AntRoleType.Soldier;
        BaseStructure target;
        if (inside)
        {
            // The garage is the objective: a soldier only turns on a tower that is close (BASE_LAYOUT.md).
            target = soldier ? bd.Nearest(a.position, false, true, false) : null;
            if (target != null && target.FlatDistance(a.position) > 30f) target = null;
            if (target == null) target = bd.Headquarters;
        }
        else
        {
            BaseStructure tower = soldier ? bd.Nearest(a.position, false, true, false) : null;
            if (tower != null && tower.FlatDistance(a.position) > 45f) tower = null;
            bool canEnter = bd.BestBreach(a.position, body) != null;
            bool goIn = canEnter && (soldier ? tower == null : (a.id & 1) == 0);
            target = goIn ? bd.Headquarters : tower ?? bd.Nearest(a.position, true, false, false);
        }
        if (target == null || target.destroyed) target = bd.Headquarters;
        if (target == null || target.destroyed) return new Intent { move = Wander(a, Time.deltaTime, raid.position, 15f) };

        Vector3 cp = target.ClosestPoint(a.position);
        float dist = Flat(cp - a.position).magnitude;
        float reach = bd.Standoff(target, a.position, a.heading, body, a.role.HitHalfLength) + a.role.attackReach * a.role.scale;
        if (dist <= reach) return new Intent { structure = target };
        if (!bd.Route(a.position, cp, body, out Vector3 next)) next = cp;
        float speed = dist > 20f ? a.role.RunSpeed : a.role.WalkSpeed;
        return new Intent { move = Flat(next - a.position).normalized * speed };
    }

    void BiteStructure(Ant a, BaseStructure s, float dt)
    {
        if (s.destroyed) return;
        float reach = defense.Standoff(s, a.position, a.heading, WallRadius(a), a.role.HitHalfLength) + a.role.attackReach * a.role.scale + 0.3f;
        if (s.FlatDistance(a.position) > reach) return;
        a.biteTimer -= dt;
        if (a.biteTimer <= 0f && a.actionTimer <= 0f)
        {
            a.biteTimer = BiteInterval(a);
            PlayAttack(a);
            WorldActions.ApplyDamage(s.id, a.role.damageToStructures * Evolution.DamageMult(a.tier) * EliteDamageMult(a), a.id);
            Sfx.Play(Sfx.Id.Bite, a.position, 0.6f);
            BiteFx(a, s.ClosestPoint(a.position), ImpactFx.Surface.Wall);
        }
    }

    // Oriented march formation for raids / expeditions / walking foragers. The ant's stored random
    // disc offset (radius formationRadius) only picks its place: soldiers fan out as a V-shaped
    // vanguard (centre ant leads, outer ants trail), workers fill a block behind them, packed
    // tighter towards the middle. Turns with the travel direction and grows with the head count.
    Vector3 FormationSlot(Ant a, AntGroup g)
    {
        g.UpdateTravelDir();
        Vector3 fwd = g.travelDir;
        Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
        float r0 = Mathf.Max(0.5f, settings.formationRadius);
        float u = Mathf.Clamp(a.offset.x / r0, -1f, 1f);   // sideways -1..1
        float v = Mathf.Clamp(a.offset.z / r0, -1f, 1f);   // depth -1..1
        float size = r0 * Mathf.Clamp(Mathf.Sqrt(g.ants.Count / 10f), 0.8f, 2.4f);
        float side, ahead;
        if (a.Role == AntRoleType.Soldier)
        {
            side = u * size * 1.5f;
            ahead = size * (0.9f - Mathf.Abs(u) * 1.3f) + v * size * 0.15f;
        }
        else
        {
            side = u * Mathf.Abs(u) * size * 1.1f;
            ahead = -size * (0.5f + (v * 0.5f + 0.5f) * 1.3f);
        }
        return fwd * ahead + right * side;
    }

    // Wavy march: the whole group snakes across its travel line, and each ant's slot breathes and
    // wobbles so the formation never stays fixed. Added to the slot, so pathing is untouched.
    Vector3 WaveOffset(Ant a, AntGroup g, bool column)
    {
        g.UpdateTravelDir();
        Vector3 dir = g.travelDir;
        Vector3 perp = new Vector3(-dir.z, 0f, dir.x);
        float t = Time.time;
        float amp = waveAmp * (column ? 0.5f : 1f);
        Vector3 wave = perp * (Mathf.Sin(t * waveFreq + g.wavePhase) * amp);
        float ph = AntPhase(a);
        float breathe = 1f + Mathf.Sin(t * 0.4f + ph) * slotDrift;
        Vector3 slot = a.offset * (breathe - 1f);
        Vector3 wobble = perp * (Mathf.Sin(t * 1.3f + ph * 1.7f) * slotDrift * 3f)
                       + dir * (Mathf.Sin(t * 0.9f + ph * 2.3f) * slotDrift * 3f);
        return wave + slot + wobble;
    }

    // 0..2pi, fixed for the ant.
    static float AntPhase(Ant a)
    {
        uint h = (uint)a.id * 2246822519u;
        h ^= h >> 15;
        return (h % 6283u) * 0.001f;
    }

    // Run at the truck; stop and bite when it is within reach.
    Intent Chase(Ant a, TruckEntity truck)
    {
        Vector3 closest = truck.ClosestHullPoint(a.position);
        Vector3 to = Flat(closest - a.position);
        float dist = to.magnitude;
        var intent = new Intent { attack = truck };
        float reach = a.role.AttackRange;
        NoteChase(a, truck);
        a.chaseDist = dist;
        if (a.blockSlot < 0) CheckChaseProgress(a, dist, reach);
        if (a.blockSlot >= 0 && BlockIntent(a, truck, closest, out Vector3 blockMove))
        {
            intent.move = blockMove;
            return intent;
        }
        if (dist > reach * 0.9f)
        {
            // Slow down for the last metres only at a (nearly) standing truck: a moving one would outrun a walking ant,
            // which then trails behind it and never gets into biting range.
            float speed = dist > reach * 2f || truck.Speed > 1.5f ? a.role.RunSpeed : a.role.WalkSpeed;
            intent.move = (dist > reach * 3f ? Approach(a, truck, closest, dist) : to / Mathf.Max(dist, 0.01f)) * speed;
        }
        // The workers of the group follow a soldier (or the queen) that has reached the truck.
        if (a.group != null && a.Role != AntRoleType.Worker && dist < reach * soldierEngageRanges) a.group.soldierContact = Time.time;
        return intent;
    }

    // Direction of an ant running at a truck from afar: to where the truck will be (it leads a
    // moving truck), turned off the straight line to its own flank - a surrounding pack fans
    // out wide and closes in from all sides, others spread a little - straightening out over the
    // last metres.
    Vector3 Approach(Ant a, TruckEntity truck, Vector3 closest, float dist)
    {
        float lead = Mathf.Min(dist / Mathf.Max(a.role.RunSpeed, 0.1f), maxLeadTime);
        Vector3 dir = Flat(closest + truck.Velocity * lead - a.position);
        if (dir.sqrMagnitude < 0.01f) dir = Flat(closest - a.position);
        dir.Normalize();
        float spread = a.group != null && a.group.tactic == AntTactic.Surround ? surroundSpread : flankSpread;
        // Fan out only at long range (full spread from 60 m, straight under 25 m): a wide angle close in looked like running sideways.
        float k = Mathf.Clamp01((dist - 25f) / 35f);
        // A truck as fast as the ant cannot be fanned out on: straight pursuit, no parallel run.
        k *= Mathf.Clamp01((a.role.RunSpeed - truck.Speed) / Mathf.Max(a.role.RunSpeed, 0.1f) * 2f);
        float flank = FlankSide(a) * spread * k;
        dir = Quaternion.Euler(0f, flank, 0f) * dir;
        dir *= Mathf.Min(1.3f, 1f / Mathf.Max(0.01f, Mathf.Cos(flank * Mathf.Deg2Rad)));   // the diagonal costs no progress
        // Dodge: only an ant that a real round is flying at sidesteps off its line (and keeps that
        // side for a moment, no flip-flopping). The run is sped up so the diagonal costs no progress.
        // Only ants of a group that was just hit, and only the ones with the reflex (a fixed share
        // by id); checked every dodgeCheckInterval s, staggered per ant.
        if (Time.time >= a.dodgeUntil && Time.time >= a.nextDodgeCheck)
        {
            a.nextDodgeCheck = Time.time + dodgeCheckInterval * (0.8f + 0.4f * ((uint)a.id % 7u) / 6f);
            AntGroup g = a.group;
            bool alerted = Time.time - a.lastDamaged < dodgeAlertTime || (g != null && Time.time - g.lastHurt < dodgeAlertTime);
            float skill = (AntPhase(a) / 6.283f) < dodgeChance + (a.Role == AntRoleType.Soldier ? 0.15f : 0f) ? 1f : 0f;
            if (alerted && skill > 0f && ProjectileSystem.Incoming(a.position, dodgeRadius, 0.4f, out Vector3 escape))
            {
                a.dodgeDir = escape;
                a.dodgeUntil = Time.time + dodgeHold;
            }
        }
        if (Time.time < a.dodgeUntil)
        {
            Vector3 mixed = dir + a.dodgeDir * Mathf.Tan(dodgeAngle * Mathf.Deg2Rad);
            float boost = Mathf.Sqrt(1f + Mathf.Tan(dodgeAngle * Mathf.Deg2Rad) * Mathf.Tan(dodgeAngle * Mathf.Deg2Rad));
            dir = mixed.normalized * boost;       // longer than 1: Chase scales speed by it
        }
        return dir;
    }

    // -1..1, fixed for the ant: which flank it takes.
    static float FlankSide(Ant a)
    {
        uint h = (uint)a.id * 2654435761u;
        h ^= h >> 13;
        float r = (h % 1001u) / 500f - 1f;
        // Roles of a pack: about a third hold the front (hardly turned off the line), the rest circle to the flanks.
        float ar = Mathf.Abs(r);
        return ar < 0.33f ? r * 0.3f : Mathf.Sign(r) * (0.55f + 0.45f * ar);
    }

    // Slow walk to random points within 'radius' of 'center' with pauses.
    Vector3 Wander(Ant a, float dt, Vector3 center, float radius)
    {
        a.wanderTimer -= dt;
        if (a.wanderTimer <= 0f)
        {
            Vector2 r = InsideUnitCircle() * radius;
            a.wanderTarget = center + new Vector3(r.x, 0f, r.y);
            // The hill dome is solid: a wander point inside it can't be reached (the ant stands at the edge and slides left and right).
            if (a.group != null && a.Role != AntRoleType.Queen && a.group.HillRadius > 0f)
            {
                Vector3 fromHill = Flat(a.wanderTarget - a.group.position);
                float minR = a.group.HillRadius + a.Radius * 2f + 2f;
                if (fromHill.sqrMagnitude < minR * minR)
                {
                    if (fromHill.sqrMagnitude < 0.01f) fromHill = new Vector3(r.x, 0f, r.y + 0.01f);
                    a.wanderTarget = a.group.position + fromHill.normalized * minR;
                }
            }
            a.wanderTimer = Range(4f, 9f);
        }
        Vector3 toTarget = Flat(a.wanderTarget - a.position);
        return toTarget.sqrMagnitude > a.Radius * a.Radius ? toTarget.normalized * (a.role.WalkSpeed * wanderSpeedFactor) : Vector3.zero;
    }

    // An ant whose intent has no attack (futile-chase wander, a leash/sight check that failed, a wander step, a detour)
    // but that stands within reach of a truck it is hostile to still bites it. Not for fleeing / healing / hidden ants.
    TruckEntity OpportunistBiteTarget(Ant a, TruckEntity truck)
    {
        if (a.inside || a.burrow != 0 || a.stolen > 0 || a.dummy) return null;
        AntGroup g = a.group;
        if (g == null) return a.feral ? truck : null;
        if (!g.aggro || g.tactic == AntTactic.Retreat || a.Role == AntRoleType.Queen) return null;
        return Fights(a, g, truck) ? truck : null;
    }

    // Soft push out of the truck hull, roadkill, bites. Returns true if the ant died (run over).
    bool HandleTruckContact(Ant a, TruckEntity truck, TruckEntity attackTarget, float dt)
    {
        Transform t = truck.transform;
        Vector3 closest = truck.ClosestHullPoint(a.position);
        Vector3 delta = Flat(a.position - closest);
        float dist = delta.magnitude;
        // A trailer nearer than the truck (TRAILERS.md): the ant is held off it and bites it instead.
        var trailers = truck.Trailers;
        if (trailers != null && trailers.Count > 0 && trailers.ClosestHull(a.position, out int ti, out Vector3 tc, out float td) && td < dist)
            return TrailerContact(a, truck, attackTarget, ti, tc, td, dt);
        float r = a.Radius;
        if (DozerContact(a, truck, dist)) return true;
        float reach = a.role.AttackRange;
        if (dist > Mathf.Max(r, reach) + 0.3f) return false;

        if (dist < r)
        {
            Vector3 normal = dist > 0.001f ? delta / dist : Flat(a.position - t.position);
            if (normal.sqrMagnitude < 1e-6f) normal = t.right;
            normal = Flat(normal).normalized;
            // Ram only by the truck's speed INTO the ant: an ant catching the rear bumper of a fleeing truck
            // (or brushed along the side) is not run over.
            float impactSpeed = Vector3.Dot(Flat(truck.Velocity), normal);
            // A heavy chassis (Killdozer) rams from a walking pace: below roadkillSpeed it counts as roadkillSpeed * 0.6.
            float ramMin = truck.Chassis != null ? TruckSpecs.Get(truck.Chassis.Current).ramSpeed : 0f;
            bool lowRam = ramMin > 0f && impactSpeed < roadkillSpeed;
            if (impactSpeed >= (ramMin > 0f ? ramMin : roadkillSpeed) && a.Role != AntRoleType.Queen && a.rammedTimer <= 0f)
            {
                if (lowRam) impactSpeed = roadkillSpeed * 0.6f;
                a.rammedTimer = roadkillCooldown;
                // A fitted dozer reinforces the frame: hull rams also take the tier's share (DOZER.md).
                float self = truck.Dozer != null ? TruckDozer.SelfMul[truck.Dozer.Tier] : 1f;
                RamImpact(a, truck, closest, 1f, self, impactSpeed);
                if ((a.affixes & EliteAffix.Spiked) != 0)
                {
                    WorldActions.ApplyDamage(truck.Id, settings.spikeDamage, a.id, "spike");
                    BiteFx(a, closest, ImpactFx.Surface.Metal);
                }
                Blood.Hit(a.AimPoint, truck.transform.forward + Vector3.up * 0.3f, roadkillDamage, false);
                Sfx.Play(Sfx.Id.Squash, a.position);
                ramKill = true;
                WorldActions.ApplyDamage(a.id, roadkillDamage * impactSpeed / roadkillSpeed * (truck.Stats != null ? truck.Stats.RamMultiplier : 1f) * (a.role.IsGiant ? ramGiantDamageFactor : 1f), truck.Id);
                ramKill = false;
                if (!a.alive) return true;
            }
            // Soft: move out a part of the overlap per frame; never deeper than half the radius.
            float depth = r - dist;
            float push = Mathf.Max(depth * Mathf.Min(1f, truckPushStrength * dt), depth - r * 0.5f);
            a.position += normal * push;
        }

        if (truck != attackTarget || truck.IgnoredByAnts || dist > reach) return false;
        if (Time.time < a.stunUntil) return false;      // stunned (ram, shock): no bite until it comes round
        a.biteTimer -= dt;
        if (a.biteTimer <= 0f && a.actionTimer <= 0f)
        {
            if (IsThief(a) && a.stolen == 0 && TrySteal(a, truck))
            {
                a.biteTimer = BiteInterval(a);
                PlayAttack(a);
                return false;
            }
            a.biteTimer = BiteInterval(a);
            PlayAttack(a);
            float biteDmg = a.role.damageToUnits * Evolution.DamageMult(a.tier) * EliteDamageMult(a);
            if (truck.Damage != null) truck.Damage.RegisterHit(closest, biteDmg);
            WorldActions.ApplyDamage(truck.Id, biteDmg, a.id, "bite");
            if ((a.affixes & EliteAffix.Venom) != 0) truck.ApplyVenom(settings.venomDps, settings.venomSeconds);
            Sfx.Play(Sfx.Id.Bite, a.position);
            BiteFx(a, closest, ImpactFx.Surface.Metal);
        }
        return false;
    }

    // Ant at a gun trailer: soft push out of its deck box, bites go to the trailer's own health (armor applies there).
    // No roadkill: the trailer only rolls behind. Returns false (the ant never dies here).
    bool TrailerContact(Ant a, TruckEntity truck, TruckEntity attackTarget, int index, Vector3 closest, float dist, float dt)
    {
        float r = a.Radius;
        float reach = a.role.AttackRange;
        if (dist > Mathf.Max(r, reach) + 0.3f) return false;
        if (dist < r)
        {
            Vector3 delta = Flat(a.position - closest);
            Vector3 normal = dist > 0.001f ? delta / dist : Flat(a.position - truck.Trailers.PositionOf(index)).normalized;
            float depth = r - dist;
            a.position += normal * Mathf.Max(depth * Mathf.Min(1f, truckPushStrength * dt), depth - r * 0.5f);
        }
        if (truck != attackTarget || truck.IgnoredByAnts || dist > reach) return false;
        if (Time.time < a.stunUntil) return false;
        a.biteTimer -= dt;
        if (a.biteTimer <= 0f && a.actionTimer <= 0f)
        {
            a.biteTimer = BiteInterval(a);
            PlayAttack(a);
            float biteDmg = a.role.damageToUnits * Evolution.DamageMult(a.tier) * EliteDamageMult(a);
            truck.Trailers.Damage(index, biteDmg, a.id);
            Sfx.Play(Sfx.Id.Bite, a.position);
            BiteFx(a, closest, ImpactFx.Surface.Metal);
        }
        return false;
    }

    // Dozer blade / ram bars in front of the hull (DOZER.md): their own contact box. A hit from the blade's minimum speed
    // Shot knockback (shotgun pellets): adds a horizontal shove along the shot; pellets of one blast stack up to a cap.
    // Giants barely move, shield ants half, the queen not at all. Reuses the dozer's decaying shove.
    public const float MaxShotKnock = 5f;
    public void Knock(Ant a, Vector3 shotVelocity, float speed, float maxSpeed = MaxShotKnock)
    {
        if (a == null || !a.alive || a.Role == AntRoleType.Queen) return;
        Vector3 dir = Flat(shotVelocity);
        if (dir.sqrMagnitude < 1e-4f) return;
        float scale = a.role.IsGiant ? 0.15f : a.role.type == AntRoleType.Shield ? 0.5f : 1f;
        a.shove = Vector3.ClampMagnitude(a.shove + dir.normalized * (speed * scale), Mathf.Max(a.shove.magnitude, maxSpeed * scale));
    }

    // rams harder (damage, stun, less damage to the truck, spikes ignored from tier 2) and shoves the ant aside; slower,
    // the blade still plows ants out of the way. Returns true if the ant died.
    bool DozerContact(Ant a, TruckEntity truck, float hullDist)
    {
        var dozer = truck.Dozer;
        if (dozer == null || !dozer.ClosestPoint(a.position, out Vector3 bp)) return false;
        Vector3 delta = Flat(a.position - bp);
        float dist = delta.magnitude, r = a.Radius;
        if (dist >= r || dist > hullDist) return false;
        int tier = dozer.Tier;
        Transform t = truck.transform;
        float speed = truck.Speed;
        bool forward = Vector3.Dot(truck.Velocity, t.forward) > 0f;
        float side = Vector3.Dot(a.position - t.position, t.right) >= 0f ? 1f : -1f;
        Vector3 aside = Flat(t.right * side * 0.8f + t.forward * 0.6f).normalized;
        float shoveScale = a.role.IsGiant ? 0.15f : a.role.type == AntRoleType.Shield ? 0.5f : 1f;
        if (forward && speed >= TruckDozer.MinSpeed[tier] && a.Role != AntRoleType.Queen && a.rammedTimer <= 0f)
        {
            a.rammedTimer = roadkillCooldown;
            RamImpact(a, truck, bp, TruckDozer.StunMul[tier], TruckDozer.SelfMul[tier]);
            if ((a.affixes & EliteAffix.Spiked) != 0 && tier < 2)
            {
                WorldActions.ApplyDamage(truck.Id, settings.spikeDamage, a.id, "spike");
                BiteFx(a, bp, ImpactFx.Surface.Metal);
            }
            a.shove = aside * Mathf.Min(TruckDozer.MaxShove, speed * TruckDozer.ShoveMul[tier] * shoveScale);
            Blood.Hit(a.AimPoint, t.forward + Vector3.up * 0.3f, roadkillDamage, false);
            Sfx.Play(Sfx.Id.Squash, a.position);
            ImpactFx.Hit(bp, t.forward, t.forward, ImpactFx.Surface.Metal, 0.6f);
            ramKill = true;
            float giant = a.role.IsGiant ? Mathf.Max(ramGiantDamageFactor, TruckDozer.GiantFactor[tier]) : 1f;
            WorldActions.ApplyDamage(a.id, roadkillDamage * Mathf.Max(speed, roadkillSpeed * 0.6f) / roadkillSpeed
                * (truck.Stats != null ? truck.Stats.RamMultiplier : 1f) * TruckDozer.DamageMul[tier] * giant, truck.Id);
            ramKill = false;
            if (!a.alive) return true;
        }
        else if (forward && speed > 2f && a.shove.sqrMagnitude < 1f)
            a.shove = aside * Mathf.Min(6f, speed * 0.8f) * shoveScale;   // plowed aside
        Vector3 normal = dist > 0.001f ? delta / dist : t.forward;
        float depth = r - dist;
        a.position += Flat(normal).normalized * Mathf.Max(depth * Mathf.Min(1f, truckPushStrength * Time.deltaTime), depth - r * 0.5f);
        return false;
    }

    // Weight of an ant in a collision with the truck (size 1 = a soldier).
    static float RamWeight(AntRole r)
    {
        switch (r.type)
        {
            case AntRoleType.Worker: return 0.5f;
            case AntRoleType.Shield: return 0.5f;
            case AntRoleType.Giant: return 5f;
            case AntRoleType.GiantTitan: return 8f;
            case AntRoleType.GiantHorror: return 10f;
            default: return 1f;
        }
    }

    // The truck hits an ant at speed: the ant is stunned (longer the faster), the truck takes damage
    // by speed and ant weight. Shield ants stay in the wall (no stun, light impact); giants stun briefly.
    void RamImpact(Ant a, TruckEntity truck, Vector3 point, float stunMul = 1f, float selfMul = 1f, float impactSpeed = -1f)
    {
        float speed = impactSpeed >= 0f ? impactSpeed : truck.Speed;
        float k = Mathf.InverseLerp(roadkillSpeed, Mathf.Max(roadkillSpeed + 1f, ramFullSpeed), speed);
        if (a.role.type != AntRoleType.Shield)
        {
            float stun = Mathf.Lerp(ramStunMin, ramStunMax, k) * (a.role.IsGiant ? 0.5f : 1f) * stunMul;
            a.stunUntil = Mathf.Max(a.stunUntil, Time.time + stun);
            a.moveSpeed = 0f;
            if (a.actionTimer > 0f) a.actionTimer = 0f;     // a bite in progress is knocked off
        }
        float dmg = ramTruckDamage * speed / roadkillSpeed * RamWeight(a.role) * selfMul;
        if (dmg <= 0f || truck.IgnoredByAnts) return;
        // Pack cap: ramming a crowd cannot take more than ramCapShare of max HP per second (leaky bucket).
        if (ramCapShare > 0f && truck.Health != null && truck.Health.Max > 0f)
        {
            float cap = ramCapShare * truck.Health.Max;
            ramBucket = Mathf.Min(cap, ramBucket + (Time.time - ramBucketTime) * cap);
            ramBucketTime = Time.time;
            dmg = Mathf.Min(dmg, ramBucket);
            ramBucket -= dmg;
            if (dmg <= 0.01f) return;
        }
        DamageNumbersFx.Show(truck.Id, truck.transform.position + Vector3.up * 2.5f, dmg, DamageNumbersFx.Kind.Explosion, false);
        if (truck.Damage != null) truck.Damage.RegisterHit(a.position, dmg);
        WorldActions.ApplyDamage(truck.Id, dmg, a.id, "ram");
    }

    // Small impact puff where a biting ant meets a wall or the truck; skipped when far from the camera.
    void BiteFx(Ant a, Vector3 point, ImpactFx.Surface surface)
    {
        var cam = Camera.main;
        if (cam == null || (cam.transform.position - point).sqrMagnitude > 120f * 120f) return;
        Vector3 normal = Flat(a.position - point);
        normal = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
        point.y = a.position.y + 0.4f * a.role.scale;
        float strength = Mathf.Clamp01(a.role.scale * 0.25f);
        ImpactFx.Hit(point, normal, -normal, surface, strength);
    }

    // Near a circular obstacle, the part of the wanted move that points into it is turned
    // along its edge (towards the side the ant was already heading).
    static void AvoidCircle(Ant a, ref Vector3 move, Vector3 center, float radius)
    {
        Vector3 d = Flat(a.position - center);
        float dist = d.magnitude;
        float margin = a.Radius + 2f;
        if (dist > radius + margin || dist < 0.01f || move.sqrMagnitude < 1e-4f) return;
        Vector3 outward = d / dist;
        float inward = -Vector3.Dot(move, outward);
        if (inward <= 0f) return;
        Vector3 tangent = Vector3.Cross(Vector3.up, outward);
        if (Vector3.Dot(tangent, move) < 0f) tangent = -tangent;
        float speed = move.magnitude;
        // Closer to the edge → more of the move goes around.
        float k = Mathf.Clamp01((radius + margin - dist) / margin);
        move = Vector3.Lerp(move, tangent * speed, k).normalized * speed;
    }

    void KeepOutOfCircle(Ant a, Vector3 center, float radius)
    {
        Vector3 fromCenter = Flat(a.position - center);
        float sq = fromCenter.sqrMagnitude;
        if (sq >= radius * radius) return;
        Vector3 dir = sq > 0.001f ? fromCenter / Mathf.Sqrt(sq) : Vector3.forward;
        a.position = center + dir * radius;
        a.wanderTimer = 0f;
    }

    // Overlap with neighbours (their radii summed), each pushes half.
    // Giants (radius > one grid cell) are too big for the 3x3 cell lookup (two giants 20 m apart never saw each other and clipped):
    // they live in 'bigAnts' and every ant checks that short list as well. A giant ignores small ants (it plows through them,
    // the small ones give way fully); two giants share the push.
    const float GiantSeparationBoost = 3f;
    readonly List<Ant> bigAnts = new List<Ant>();

    Vector3 Separation(Ant a)
    {
        int cx = Cell(a.position.x), cz = Cell(a.position.z);
        Vector3 push = Vector3.zero;
        bool aBig = a.Radius > CellSize;
        if (!aBig)
        {
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (!grid.TryGetValue(Key(cx + dx, cz + dz), out var list)) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    Ant o = list[i];
                    if (o == a || !o.alive || o.Radius > CellSize) continue;   // big ones come from bigAnts
                    push += OverlapPush(a, o, 0.5f);
                }
            }
        }
        for (int i = 0; i < bigAnts.Count; i++)
        {
            Ant o = bigAnts[i];
            if (o == a || !o.alive || o.Hidden) continue;
            push += OverlapPush(a, o, aBig ? 0.5f : 1f);
        }
        return push;
    }

    Vector3 OverlapPush(Ant a, Ant o, float share)
    {
        float minDist = a.Radius + o.Radius;
        // Ants of one marching / fighting group keep their distance so one rocket does not take the whole pack.
        AntGroup ag = a.group;
        if (ag != null && ag == o.group && (ag.aggro || ag.IsTraveling) && a.Radius <= CellSize && o.Radius <= CellSize)
        {
            // Wide spacing only while the ant is still on its way. Near the truck it fades to normal body spacing: the wide push
            // shoved the ants out of bite range, they walked back in, got pushed out again (stumbling, turning on the spot).
            float k = 1f;
            if (Time.time - a.lastChase < 0.5f) k = Mathf.Clamp01((a.chaseDist - 8f) / 14f);
            minDist *= Mathf.Lerp(1f, groupSpacing, k);
        }
        Vector3 d = Flat(a.position - o.position);
        float sq = d.sqrMagnitude;
        if (sq >= minDist * minDist) return Vector3.zero;
        if (sq < 0.0001f)
        {
            d = new Vector3(Range(-1f, 1f), 0f, Range(-1f, 1f));
            sq = Mathf.Max(d.sqrMagnitude, 0.0001f);
        }
        float dist = Mathf.Sqrt(sq);
        return d / dist * ((minDist - dist) * share);
    }

    // ---------- Visuals and animation ----------

    void PlaceVisual(Ant a, float dt)
    {
        Vector3 n = GroundNormal(a.position);
        Vector3 flatHead = Vector3.ProjectOnPlane(a.heading, Vector3.up);
        if (a.lifted && flatHead.sqrMagnitude > 1e-4f)
        {
            // Climbing over an obstacle: pitch the body along the real path (nose up going up, nose down coming off), up to a
            // near-vertical wall climb; the slerp below blends it in and out so level -> vertical is never a snap.
            flatHead.Normalize();
            float vy = a.velocity.y, h = Mathf.Max(Mathf.Sqrt(a.velocity.x * a.velocity.x + a.velocity.z * a.velocity.z), 1.5f);
            float pitch = Mathf.Clamp(Mathf.Atan2(vy, h) * Mathf.Rad2Deg, -75f, 75f);
            n = Quaternion.AngleAxis(-pitch, Vector3.Cross(Vector3.up, flatHead)) * Vector3.up;
        }
        a.up = Vector3.Slerp(a.up, n, Mathf.Min(1f, 10f * dt));
        Vector3 fwd = Vector3.ProjectOnPlane(a.heading, a.up);
        if (fwd.sqrMagnitude < 1e-4f) fwd = a.heading;
        a.transform.SetPositionAndRotation(a.position + Vector3.up * a.yOffset, Quaternion.LookRotation(fwd, a.up));
    }

    // Locomotion blend by the real speed so the feet don't slide: Gait 0 idle, 1 walk, 2 run,
    // 3 sprint (if the model has one); MoveSpeed plays the clip faster / slower between and
    // beyond the native speeds. Turning
    // on the spot plays Turn_L / Turn_R at the real angular speed. Hurt / dying ants crawl
    // (Gait 0 idle, 1 crawl, clips built for Walk x 0.7 / x 0.4); a worker with loot uses the
    // Carry set.
    void Animate(Ant a, float dt)
    {
        if (a.animator == null) return;
        UpdateAnimatorRate(a, dt);
        if (a.actionTimer > 0f) return;
        var role = a.role;
        float v = a.speed;
        float w = a.angularSpeed;
        bool turning = v < 0.1f && Mathf.Abs(w) > 4f;
        bool carry = a.carryReady && a.condition == 0;
        if (turning && a.condition == 0 && !carry)
        {
            SetState(a, w > 0f ? StateTurnR : StateTurnL);
            a.animator.SetFloat(TurnSpeedParam, Mathf.Abs(w) / role.nativeTurnSpeed);
            return;
        }
        SetState(a, StateLoco);
        float walk = role.NativeWalk, run = role.NativeRun;
        float sprint = a.condition == 0 ? role.NativeSprint : 0f;
        if (a.condition > 0) walk = run = NativeCrawl(a);
        float gait, mul;
        if (turning) { gait = 1f; mul = 0.5f; }              // hurt / carrying: shuffle on the spot
        else if (v < 0.05f) { gait = 0f; mul = 1f; }
        else if (v < walk * 0.3f) { gait = v / (walk * 0.3f); mul = 0.3f; }
        else if (v <= walk) { gait = 1f; mul = v / walk; }
        else if (v < run) { gait = 1f + (v - walk) / (run - walk); mul = 1f; }
        else if (sprint <= run) { gait = a.condition > 0 ? 1f : 2f; mul = v / run; }
        else if (v < sprint) { gait = 2f + (v - run) / (sprint - run); mul = 1f; }
        else { gait = 3f; mul = v / sprint; }
        // The animator parameters are only pushed when they really changed (each call crosses into native code).
        if (Mathf.Abs(gait - a.lastGait) > 0.01f) { a.lastGait = gait; a.animator.SetFloat(GaitParam, gait); }
        if (Mathf.Abs(mul - a.lastMoveSpeed) > 0.02f) { a.lastMoveSpeed = mul; a.animator.SetFloat(MoveSpeedParam, mul); }
    }

    // Near ants: the Animator updates itself (and skips itself off screen, CullCompletely).
    // Far ants (LOD2 range): the Animator is disabled and advanced by hand every few frames
    // with the accumulated time, staggered by id; not at all while off screen.
    int animCamFrame = -1;
    Vector3 animCamPos;

    void UpdateAnimatorRate(Ant a, float dt)
    {
        bool far = false;
        Vector3 camPos = default;
        float dist = 0f;
        if (viewCamera != null && farAnimationInterval > 1)
        {
            if (animCamFrame != Time.frameCount) { animCamFrame = Time.frameCount; animCamPos = viewCamera.transform.position; }   // one native read per frame, not per ant
            camPos = animCamPos;
            dist = Vector3.Distance(camPos, a.position);
            far = a.role.Length * screenHeightFactor / Mathf.Max(dist, 0.1f) < farAnimationScreenHeight;
        }
        if (far != a.animFar)
        {
            a.animFar = far;
            // CullCompletely also vetoes the manual Update(dt) of a disabled Animator (renderers
            // of a LOD-swapped ant count as hidden): far ants froze in their first pose and slid.
            // Far ants are gated by the isVisible check below instead.
            a.animator.cullingMode = far ? AnimatorCullingMode.AlwaysAnimate : AnimatorCullingMode.CullCompletely;
            a.animator.enabled = !far;
            a.animPending = 0f;
        }
        if (!far) return;
        a.animPending += dt;
        // The farther the ant, the rarer its manual animation step (a few pixels tall at 150 m+).
        int interval = Mathf.Min(farAnimationMaxInterval, farAnimationInterval + (int)(dist * farAnimationDistanceStep));
        if ((frame + a.id) % interval != 0) return;
        bool visible = false;
        for (int i = 0; i < a.renderers.Length && !visible; i++) visible = a.renderers[i].isVisible;
        if (visible) a.animator.Update(a.animPending);
        a.animPending = 0f;
    }

    // Speed of the hurt / dying clips (no sliding feet at it): a cripple walk, or Walk x factor.
    static float NativeCrawl(Ant a)
    {
        if (a.condition == 1 && a.cripple > 0) return a.role.NativeCripple;
        return a.role.NativeWalk * (a.condition == 1 ? HurtSpeedFactor : DyingSpeedFactor);
    }

    // How fast a hurt / dying ant may move: its walk slowed as much as the crawl clip is.
    static float CrawlSpeed(Ant a) => a.role.WalkSpeed * NativeCrawl(a) / Mathf.Max(0.01f, a.role.NativeWalk);

    // Locomotion / attack come in sets: 0 whole, 1 hurt, 2 dying, 3 carrying (locomotion only),
    // 4.. hurt with a cripple walk (the attack is Attack_Hurt).
    int LocoKind(Ant a) => a.condition == 1 && a.cripple > 0 ? 3 + a.cripple : a.condition > 0 ? a.condition : a.carryReady ? 3 : 0;

    int StateKey(Ant a, int state) => state == StateLoco || state == StateAttack ? state | (LocoKind(a) << 8) : state;

    void SetState(Ant a, int state)
    {
        int key = StateKey(a, state);
        if (a.animState == key) return;
        a.animState = key;
        if (a.animator == null) return;
        int kind = LocoKind(a);
        int hash;
        switch (state)
        {
            case StateTurnL: hash = TurnLHash; break;
            case StateTurnR: hash = TurnRHash; break;
            case StateAttack: hash = a.condition == 0 ? AttackHash : a.condition == 1 ? AttackHurtHash : AttackDyingHash; break;
            case StateDeath: hash = DeathHash; break;
            case StateGrab: hash = GrabHash; break;
            case StateDrop: hash = DropHash; break;
            case StateJumpWindup: hash = JumpWindupHash; break;
            case StateJumpAir: hash = JumpAirHash; break;
            case StateJumpLand: hash = JumpLandHash; break;
            case StateAlert: hash = AlertHash; break;
            case StateShieldRaise: hash = ShieldRaiseHash; break;
            case StateHoldLow: hash = HoldLowHash; break;
            case StateHoldHigh: hash = HoldHighHash; break;
            case StateShieldLower: hash = ShieldLowerHash; break;
            case StateClimbUp: hash = ClimbUpHash; break;
            case StateClimbDown: hash = ClimbDownHash; break;
            case StateShieldBreak: hash = ShieldBreakHash; break;
            default: hash = kind == 0 ? LocomotionHash : kind == 1 ? HurtHash : kind == 2 ? DyingHash : kind == 3 ? CarryHash : CrippleHashes[kind - 4]; break;
        }
        a.animator.speed = state == StateAttack ? 1f / GiantAttackAnimSlow(a.role) : 1f;   // giants swing slower the bigger they are
        a.animator.CrossFadeInFixedTime(hash, crossFade, 0);
    }

    // Giants: Brute / Titan / Horror wait longer between bites and play the attack clip slower (bigger = slower).
    static float GiantAttackAnimSlow(AntRole r) => r.type == AntRoleType.Giant ? 1.4f : r.type == AntRoleType.GiantTitan ? 1.9f : r.type == AntRoleType.GiantHorror ? 2.5f : 1f;
    static float GiantBiteSlow(AntRole r) => r.type == AntRoleType.Giant ? 1.6f : r.type == AntRoleType.GiantTitan ? 2.3f : r.type == AntRoleType.GiantHorror ? 3.2f : 1f;
    static float BiteInterval(Ant a) => a.role.biteInterval * GiantBiteSlow(a.role);

    void PlayAttack(Ant a)
    {
        // Fighting drops the loot.
        if (a.carrying)
        {
            DropLootNow(a);
            a.carryLock = 6f;
        }
        a.actionTimer = (a.condition == 0 ? AttackClipLength : HurtAttackClipLength) * GiantAttackAnimSlow(a.role);
        a.moveSpeed = 0f;
        a.animState = -1;
        SetState(a, StateAttack);
        // Attack returns to Locomotion by itself: remember that (Attack_Hurt goes back to
        // Locomotion_Hurt: a cripple crossfades to its own walk afterwards).
        a.animState = a.condition == 1 && a.cripple > 0 ? -1 : StateKey(a, StateLoco);
        if (a.animator != null) { a.animator.SetFloat(GaitParam, 0f); a.lastGait = -1f; }
    }

    // A group noticed a truck (or was called in to help): the ant nearest to it and a couple of
    // others rear up and sound the alarm (Alert clip, on the spot, facing the truck) before
    // they run in.
    public void AlertGroup(AntGroup g, Vector3 towards)
    {
        Ant first = null;
        float best = float.MaxValue;
        for (int i = 0; i < g.ants.Count; i++)
        {
            Ant a = g.ants[i];
            if (!CanAlert(a)) continue;
            float d = FlatDistanceSq(a.position, towards);
            if (d < best)
            {
                best = d;
                first = a;
            }
        }
        if (first == null) return;
        PlayAlert(first);
        int extra = Mathf.Min(2, g.ants.Count / 6);
        for (int k = 0; k < extra; k++)
        {
            Ant o = g.ants[rng.Next(g.ants.Count)];
            if (CanAlert(o)) PlayAlert(o);
        }
    }

    static bool CanAlert(Ant a) => a.alive && a.animator != null && a.role.alertLength > 0f && a.condition == 0
        && a.emergeTimer <= 0f && a.jumpPhase == 0 && a.actionTimer <= 0f && !a.carrying;

    void PlayAlert(Ant a)
    {
        a.actionTimer = a.role.alertLength;
        a.moveSpeed = 0f;
        a.animState = -1;
        SetState(a, StateAlert);
        // Alert returns to Locomotion by itself: remember that.
        a.animState = StateKey(a, StateLoco);
        a.animator.SetFloat(GaitParam, 0f); a.lastGait = -1f;
    }

    // Hit flash (white/red tint for 0.08 s when an ant is shot) is off: it read as blinking. The exploder's
    // fuse blink uses SetFlash directly and is unaffected.
    public static bool HitFlashEnabled = false;

    void SetFlash(Ant a, bool on)
    {
        if (a.cube)
        {
            a.renderers[0].sharedMaterial = on ? cubeHitMaterial : cubeMaterials[(int)a.Role];
            if (!on) ApplyTint(a);
            return;
        }
        ApplyTint(a, on);
    }

    // Evolution colour (or the white hit flash) on the model.
    void ApplyTint(Ant a, bool flash = false)
    {
        if (a.renderers == null) return;
        if (a.cube)
        {
            if (a.tier > 0 && !flash) a.renderers[0].SetPropertyBlock(TierBlock(a));
            else a.renderers[0].SetPropertyBlock(null);
            return;
        }
        // Stripes are baked into per-tier textures (AntStripes): a material swap, the block only carries colour tints.
        if (!flash) AntStripes.Apply(a.renderers, a.tier, (a.GetHashCode() & 0x7fffffff) % StripeVariants);
        if (a.guard != null) { BossGuardLook.ApplyBody(a, a.eliteBlock, flash ? flashBlock : null); return; }
        var block = flash ? flashBlock : a.eliteBlock;
        foreach (var r in a.renderers) r.SetPropertyBlock(block);
    }

    // Exploder / leafcutter / burrower / spitter paint the whole model with a role colour (shared block); an evolved one
    // needs its tier stripes on top of that, so a (role block, tier, variant) copy is cached.
    readonly Dictionary<long, MaterialPropertyBlock> roleStripeBlocks = new Dictionary<long, MaterialPropertyBlock>();

    MaterialPropertyBlock RoleStripeBlock(Ant a)
    {
        var src = a.eliteBlock;
        if (a.tier <= 0 || a.cube) return src;
        Color baseCol;
        if (src == exploderBlock) baseCol = new Color(1f, 0.6f, 0.2f);
        else if (src == leafBlock) baseCol = new Color(0.6f, 0.95f, 0.45f);
        else if (src == burrowerBlock) baseCol = new Color(0.8f, 0.6f, 0.4f);
        else if (src == spitterBlock) baseCol = new Color(0.75f, 1f, 0.3f);
        else return src;   // elite blocks already carry their stripes
        int variant = (a.GetHashCode() & 0x7fffffff) % StripeVariants;
        long key = ((long)(int)a.Role * 16 + a.tier) * 16 + variant;
        if (!roleStripeBlocks.TryGetValue(key, out var b))
        {
            b = new MaterialPropertyBlock();
            b.SetColor(BaseColorId, baseCol);
            SetStripes(b, a.tier, variant);
            roleStripeBlocks[key] = b;
        }
        return b;
    }

    // ---------- Elites ----------

    // Set by the shell burst while it damages ants (Armored takes more from explosions).
    public static bool ExplosiveDamage;
    // Shield ant discs (SHIELD_ANT.md): an explosion counts as this many bullets on a disc (a rocket warhead 15, other blasts 5).
    public const int RocketDiscHits = 15, BlastDiscHits = 5;
    public static int ExplosiveDiscHits = BlastDiscHits;
    // True while damage should go straight through a disc: damage over time (fire, poison, bleed) and piercing rounds.
    public static bool BypassDisc;
    public int EliteCount { get; private set; }

    struct Split
    {
        public Vector3 position;
        public int tier;
    }
    readonly List<Split> splits = new List<Split>();

    // A soldier just materialized: a stored elite of its group, or a new roll (a stored plain
    // one is not rolled again).
    void ApplyElite(Ant a, AntGroup g)
    {
        if (settings == null || a.Role != AntRoleType.Soldier || a.role.type == AntRoleType.Exploder || a.role.type == AntRoleType.Leafcutter || a.role.type == AntRoleType.Shield) return;
        int kind = g.TakeStored(out EliteData data);
        if (kind == 2) return;
        if (kind == 1)
        {
            MakeElite(a, data.affixes, data.name);
            return;
        }
        if (!g.AlwaysElite && EliteCount >= settings.maxElites) return;
        int tier = Mathf.Clamp(g.tier, 0, Evolution.MaxTier);
        float chance = g.AlwaysElite ? 1f : NightMods.EliteChance(settings, settings.EliteChance(tier)) * (g is Raid ? settings.raidEliteFactor : 1f);
        if (Range(0f, 1f) >= chance) return;
        int n = rng.Next(settings.EliteMin(tier), settings.EliteMax(tier) + 1);
        if (g.hunter || g.eliteBrood) n = Mathf.Max(n, 2);
        MakeElite(a, Elites.Roll(n, rng), Elites.MakeName(rng));
    }

    public void MakeElite(Ant a, EliteAffix affixes, string name)
    {
        if (affixes == EliteAffix.None || settings == null) return;
        bool first = a.affixes == EliteAffix.None;
        if (first) EliteCount++;
        a.affixes = affixes;
        a.eliteName = string.IsNullOrEmpty(name) ? Elites.MakeName(rng) : name;
        if (first)
        {
            a.maxHealth *= settings.eliteHealthMult;
            if ((affixes & EliteAffix.Bulk) != 0) a.maxHealth *= settings.bulkHealth;
            if ((affixes & EliteAffix.Flash) != 0) a.maxHealth *= settings.flashHealth;
            a.health = a.maxHealth;
            a.neoBlinks = settings.neoBlinks;
            a.neoReadyAt = 0f;
            if ((affixes & EliteAffix.Shielded) != 0)
            {
                a.shellMax = a.maxHealth * settings.shellShare;
                a.shellHp = a.shellMax;
            }
            if (!a.cube && a.visual != null)
            {
                a.eliteScale = settings.eliteSizeMult * ((affixes & EliteAffix.Bulk) != 0 ? settings.bulkSize : 1f);
                a.visual.transform.localScale *= a.eliteScale;
            }
        }
        var block = new MaterialPropertyBlock();
        Color c = Color.Lerp(Color.white, Elites.Tint(affixes), 0.65f);
        block.SetColor(BaseColorId, c);
        if (a.tier > 0) SetStripes(block, a.tier, a.GetHashCode() & 0x7fffffff);
        a.eliteBlock = block;
        ApplyTint(a);
    }

    // Debug: a loose elite that attacks trucks on sight.
    public Ant DebugSpawnElite(AntRoleType role, Vector3 pos, EliteAffix affixes, string name = null)
    {
        var a = Spawn(pos, roles[(int)role]);
        SetTier(a, Evolution.Tier);
        MakeElite(a, affixes, name);
        MakeFeral(a);
        return a;
    }

    static float Missing(Ant a) => 1f - Mathf.Clamp01(a.health / Mathf.Max(1f, a.maxHealth));

    float EliteDamageTaken(Ant a, float amount)
    {
        if ((a.affixes & EliteAffix.Armored) != 0)
            amount *= ExplosiveDamage ? settings.armoredExplosiveFactor : settings.armoredFactor;
        return amount;
    }

    float EliteDamageMult(Ant a)
    {
        float m = a.buff;
        if ((a.affixes & EliteAffix.Berserker) != 0) m *= 1f + settings.berserkDamage * Missing(a);
        return m;
    }

    float EliteSpeedMult(Ant a)
    {
        float m = a.buff;
        if ((a.affixes & EliteAffix.Berserker) != 0) m *= 1f + settings.berserkSpeed * Missing(a);
        if ((a.affixes & EliteAffix.Flash) != 0) m *= settings.flashSpeed;
        return m;
    }

    // Neo: a line of fire passing close makes it blink sideways. neoBlinks per set, neoBlinkCooldown between
    // blinks, neoRecharge after the last one (then the set refills).
    void UpdateNeo(Ant a)
    {
        if (Time.time < a.neoReadyAt) return;
        if (a.neoBlinks <= 0) a.neoBlinks = settings.neoBlinks;   // recharge over
        if (!ProjectileSystem.Incoming(a.position, settings.neoTriggerRadius * a.eliteScale, 0.3f, out Vector3 escape)) return;
        a.position += escape * settings.neoDistance;
        a.neoBlinks--;
        a.neoReadyAt = Time.time + (a.neoBlinks > 0 ? settings.neoBlinkCooldown : settings.neoRecharge);
    }

    readonly List<Ant> commanders = new List<Ant>();
    MaterialPropertyBlock exploderBlock, leafBlock, burrowerBlock, spitterBlock;

    // Faster and harder-hitting inside a Commander's aura (not for the commander itself).
    float CommanderBuff(Ant a)
    {
        float r2 = Sq(settings.commanderRadius);
        for (int i = 0; i < commanders.Count; i++)
        {
            var c = commanders[i];
            if (c != a && FlatDistanceSq(c.position, a.position) < r2) return 1f + settings.commanderBuff;
        }
        return 1f;
    }

    // ---------- Acid spitters ----------

    // Keeps its distance from the truck it is after: closes in beyond spitRange, backs off within
    // spitFlee, and in between stands and spits (wind-up with the Attack clip, then a glob
    // lobbed at where the truck will be). Not hostile (no aggro) it behaves like any ant.
    bool SpitterBehaviour(Ant a, ref Intent intent, TruckEntity target, float targetDistSq, float dt)
    {
        if (a.spitWindup > 0f)
        {
            a.spitWindup -= dt;
            intent = new Intent();
            if (target != null) TurnTowards(a, Flat(target.transform.position - a.position), a.role.TurnSpeed * dt);
            if (a.spitWindup <= 0f && target != null) Spit(a, target);
            return false;
        }
        a.spitCooldown -= dt;
        if (target == null || a.condition == 2) return false;
        bool aggro = a.group != null ? a.group.aggro && a.group.targetTruckId == target.Id : a.feral;
        if (!aggro) return false;
        Vector3 toTruck = Flat(target.transform.position - a.position);
        float dist = Mathf.Sqrt(targetDistSq);
        if (dist < settings.spitFlee)
        {
            intent = new Intent { move = -toTruck.normalized * a.role.RunSpeed };
            return false;
        }
        if (dist > settings.spitRange)
        {
            intent = new Intent { move = toTruck.normalized * a.role.RunSpeed };
            return false;
        }
        // Walls of the base block the spit: no wind-up while the line to the truck is blocked.
        bool blocked = BaseDefense.Instance != null && BaseDefense.Instance.CrossesWall(a.position, target.transform.position);
        if (blocked) { intent = new Intent { move = toTruck.normalized * a.role.RunSpeed * 0.5f }; return false; }
        intent = new Intent();
        TurnTowards(a, toTruck, a.role.TurnSpeed * dt);
        if (a.spitCooldown <= 0f && a.actionTimer <= 0f)
        {
            a.spitCooldown = settings.spitInterval * Range(0.8f, 1.2f);
            a.spitWindup = settings.spitWindup;
            PlayAttack(a);
            Sfx.Play(Sfx.Id.Squash, a.position, 0.6f, 0.7f);   // audible tell before the shot
        }
        return false;
    }

    void Spit(Ant a, TruckEntity target)
    {
        Vector3 mouth = a.position + a.heading * (a.Radius * 1.2f) + Vector3.up * (a.role.Height * 0.7f);
        AcidShots.Launch(mouth, target, settings.spitDamage * Evolution.DamageMult(a.tier) * EliteDamageMult(a), a.id);
        Sfx.Play(Sfx.Id.Hit, a.position, 0.7f, 1.5f);
    }

    // ---------- Burrowers ----------

    const float DiveTime = 0.3f, RiseTime = 0.25f;
    static readonly Color DirtColor = new Color(0.5f, 0.38f, 0.25f);

    static bool IsBurrower(Ant a) => a.role.type == AntRoleType.Burrower || (a.affixes & EliteAffix.Burrower) != 0;

    // An aggressive burrower far enough from its truck (or hurt close to it) sinks into the ground,
    // tunnels to a spot beside the truck (a dust trail marks the way), the ground heaves there for
    // burrowTelegraph seconds, then it comes up (hurting whatever sits on the spot) and fights
    // until it may dive again. Hidden underground: not hit, not targeted. True = the frame is used up.
    bool UpdateBurrow(Ant a, TruckEntity target, float targetDistSq, float dt)
    {
        if (a.burrow != 0) dt *= settings.burrowRate;   // dive, tunnel, heave and rise all run faster
        switch (a.burrow)
        {
            case 0:
            {
                a.burrowCooldown -= dt;
                if (a.burrowCooldown > 0f || target == null || a.condition == 2 || a.stolen > 0) return false;
                bool aggro = a.group != null ? a.group.aggro && a.group.targetTruckId == target.Id : a.feral;
                if (!aggro) return false;
                float dist = Mathf.Sqrt(targetDistSq);
                bool hurt = a.health < a.maxHealth * settings.burrowHurt;
                bool approach = dist >= settings.burrowMinRange && dist <= settings.burrowMaxRange;
                if (!approach && !(hurt && dist < settings.burrowMinRange)) return false;
                a.burrow = 1;
                a.burrowTimer = DiveTime;
                float angle = Range(0f, Mathf.PI * 2f);
                a.burrowOffset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * settings.burrowOffset;
                return true;
            }
            case 1:
            {
                a.burrowTimer -= dt;
                a.moveSpeed = a.speed = 0f;
                a.velocity = Vector3.zero;
                float sunk = 1f - Mathf.Clamp01(a.burrowTimer / DiveTime);
                a.yOffset = -a.role.Height * a.eliteScale * 1.15f * sunk;
                Dust(a, dt, 0.1f, 1.8f);
                PlaceVisual(a, dt);
                if (a.burrowTimer <= 0f)
                {
                    a.burrow = 2;
                    a.yOffset = 0f;
                    if (a.visual != null) a.visual.SetActive(false);
                }
                return true;
            }
            case 2:
            {
                a.velocity = Vector3.zero;
                // No truck any more: comes up where it is.
                Vector3 goal = target != null ? target.transform.position + a.burrowOffset : a.position;
                Vector3 to = Flat(goal - a.position);
                float step = settings.burrowSpeed * dt;
                if (to.magnitude <= step + 0.5f)
                {
                    a.burrow = 3;
                    a.burrowTimer = target != null ? settings.burrowTelegraph : 0.3f;
                    a.puffTimer = 0f;
                    return true;
                }
                a.heading = to.normalized;
                a.position += a.heading * step;
                a.position.x = Mathf.Clamp(a.position.x, mapMin.x, mapMax.x);
                a.position.z = Mathf.Clamp(a.position.z, mapMin.y, mapMax.y);
                a.position.y = GroundHeight(a.position);
                Dust(a, dt, 0.16f, 1.4f);
                return true;
            }
            case 3:
            {
                a.burrowTimer -= dt;
                float k = 1f - Mathf.Clamp01(a.burrowTimer / Mathf.Max(0.1f, settings.burrowTelegraph));
                a.puffTimer -= dt;
                if (a.puffTimer <= 0f)
                {
                    a.puffTimer = Mathf.Lerp(0.3f, 0.1f, k);
                    BlastFx.Spawn(a.position, Mathf.Lerp(2f, 4.5f, k), DirtColor);
                }
                if (a.burrowTimer <= 0f) Surface(a);
                return true;
            }
            default:
            {
                a.burrowTimer -= dt;
                a.moveSpeed = a.speed = 0f;
                float up = 1f - Mathf.Clamp01(a.burrowTimer / RiseTime);
                a.yOffset = -a.role.Height * a.eliteScale * 1.15f * (1f - up);
                PlaceVisual(a, dt);
                if (a.burrowTimer <= 0f)
                {
                    a.burrow = 0;
                    a.yOffset = 0f;
                    a.burrowCooldown = settings.burrowCooldown;
                }
                return true;
            }
        }
    }

    // Dust puffs along the way: every 'interval' seconds one of 'radius'.
    void Dust(Ant a, float dt, float interval, float radius)
    {
        a.puffTimer -= dt;
        if (a.puffTimer > 0f) return;
        a.puffTimer = interval;
        BlastFx.Spawn(a.position, radius, DirtColor);
    }

    // Comes up: dirt and a sound reveal it (no damage - it fights with its normal bite afterwards).
    void Surface(Ant a)
    {
        a.burrow = 4;
        a.burrowTimer = RiseTime;
        a.position.y = GroundHeight(a.position);
        a.yOffset = -a.role.Height * a.eliteScale * 1.15f;
        if (a.visual != null) a.visual.SetActive(true);
        BlastFx.Spawn(a.position, settings.burrowPopRadius, DirtColor);
        Sfx.Play(Sfx.Id.Squash, a.position, 0.8f, 0.6f);
    }

    static bool IsThief(Ant a) => a.role.type == AntRoleType.Leafcutter || (a.affixes & EliteAffix.Thief) != 0;

    // A thief that reaches a truck with cargo takes a share of it (loot shown in the jaws) and
    // runs for home instead of biting. False: nothing to take, it bites as usual.
    bool TrySteal(Ant a, TruckEntity truck)
    {
        var cargo = truck.Cargo;
        if (cargo == null || cargo.Amount <= 0) return false;
        float share = a.role.type == AntRoleType.Leafcutter ? settings.leafcutterCarry : settings.thiefShare;
        int got = cargo.Take(Mathf.Clamp(Mathf.CeilToInt(cargo.Amount * share), 1, settings.thiefMax));
        if (got <= 0) return false;
        a.stolen = got;
        if (!a.cube && a.limbs != null && a.limbs.CarrySocket != null && lootPrefabs.Length > 0)
        {
            a.lootKind = LootKindOf(a.id);
            a.thiefLoot = GetLoot(a.lootKind);
            if (a.thiefLoot != null)
            {
                a.thiefLoot.transform.SetParent(a.limbs.CarrySocket, false);
                a.thiefLoot.transform.localPosition = Vector3.zero;
                a.thiefLoot.transform.localRotation = Quaternion.identity;
            }
        }
        Sfx.Play(Sfx.Id.Pickup, a.position);
        return true;
    }

    // Runs for the nearest anthill (the loot feeds it); with none, away from the trucks until
    // it is far enough to be gone. True = the ant left the map.
    bool ThiefFlee(Ant a, ref Intent intent, float dt)
    {
        var sys = AnthillSystem.Instance;
        float speed = a.role.RunSpeed * 1.15f;
        Anthill home = sys != null ? sys.ThiefHome(a.position) : null;
        if (home != null)
        {
            Vector3 to = Flat(home.position - a.position);
            if (to.magnitude <= home.radius + 6f)
            {
                sys.ThiefDelivered(home, a.stolen);
                a.stolen = 0;
                Kill(a, false, 0);
                return true;
            }
            intent = new Intent { move = to.normalized * speed };
            return false;
        }
        var truck = Nearest(targets, a.position, out float d2);
        if (truck == null || d2 > Sq(settings.thiefEscapeDistance))
        {
            a.stolen = 0;
            Kill(a, false, 0);
            return true;
        }
        Vector3 away = Flat(a.position - truck.transform.position);
        if (away.sqrMagnitude < 0.01f) away = -a.heading;
        intent = new Intent { move = away.normalized * speed };
        return false;
    }

    static bool IsExploder(Ant a) => a.role.type == AntRoleType.Exploder || (a.affixes & EliteAffix.Exploder) != 0;

    // Commander: keeps away from the truck. Exploder: runs at it, the fuse lights within fuseRange
    // (flashing, faster) and it bursts at the truck or when the fuse is out. True = the ant is gone.
    bool EliteBehaviour(Ant a, ref Intent intent, TruckEntity target, float targetDistSq, float dt)
    {
        if (a.stolen > 0) return ThiefFlee(a, ref intent, dt);
        if (a.role.type == AntRoleType.Spitter) return SpitterBehaviour(a, ref intent, target, targetDistSq, dt);
        if ((a.affixes & EliteAffix.Commander) != 0 && target != null && targetDistSq < Sq(settings.commanderFlee))
        {
            Vector3 away = Flat(a.position - target.transform.position);
            if (away.sqrMagnitude < 0.01f) away = -a.heading;
            intent = new Intent { move = away.normalized * a.role.RunSpeed };
            return false;
        }
        if (!IsExploder(a)) return false;
        var victim = intent.attack;
        if (victim == null)
        {
            a.fuseLit = false;
            return false;
        }
        float dist = Flat(victim.ClosestHullPoint(a.position) - a.position).magnitude;
        if (!a.fuseLit && dist <= settings.fuseRange)
        {
            a.fuseLit = true;
            a.fuseTimer = settings.fuseTime;
        }
        if (!a.fuseLit) return false;
        a.fuseTimer -= dt;
        bool on = ((int)(a.fuseTimer * 8f) & 1) == 0;
        if (on != a.fuseFlash)
        {
            a.fuseFlash = on;
            SetFlash(a, on);
        }
        intent.move *= settings.fuseSpeed;
        if (a.fuseTimer <= 0f || dist <= a.Radius + 1f)
        {
            Detonate(a);
            return true;
        }
        return false;
    }

    // Burst: damage to every truck in the radius (less towards the edge); the exploding ant
    // leaves a small acid puddle. No kill credit and no reward.
    void Detonate(Ant a)
    {
        float radius = settings.exploderRadius;
        float damage = settings.exploderDamage * Evolution.DamageMult(a.tier);
        foreach (var t in TruckEntity.All)
        {
            if (!t.IsAlive || t.IgnoredByAnts) continue;
            if (t.Trailers != null && t.Trailers.Count > 0) t.Trailers.Blast(a.position, radius, damage, a.id);
            float d = Flat(t.ClosestHullPoint(a.position) - a.position).magnitude;
            if (d > radius) continue;
            WorldActions.ApplyDamage(t.Id, damage * Mathf.Lerp(1f, 0.4f, d / radius), a.id);
            Vector3 hull = t.ClosestHullPoint(a.position);
            Vector3 n = Flat(a.position - hull);
            n = n.sqrMagnitude > 0.0001f ? n.normalized : Vector3.up;
            ImpactFx.Hit(new Vector3(hull.x, t.transform.position.y + 1f, hull.z), n, -n, ImpactFx.Surface.Metal, 1f);
        }
        ImpactFx.Hit(a.position, Vector3.up, Vector3.down, ImpactFx.Surface.Ground, 1f);
        BlastFx.Spawn(a.position, radius, new Color(1f, 0.5f, 0.1f));
        Sfx.Play(Sfx.Id.Explosion, a.position, 0.8f);
        if (a.role.type == AntRoleType.Exploder) AcidPools.Spawn(a.position, settings.exploderPuddle, 5f);
        // Friendly fire: queued, applied after the update loop (damaging other ants here would swap-remove them mid-iteration).
        if (settings.exploderAntDamageShare > 0f)
            blasts.Add(new Blast { position = a.position, radius = radius, damage = damage * settings.exploderAntDamageShare, sourceId = a.id });
        a.suicide = true;
        Kill(a, true, 0);
    }

    struct Blast
    {
        public Vector3 position;
        public float radius, damage;
        public int sourceId;
    }
    readonly List<Blast> blasts = new List<Blast>();
    readonly List<Ant> blastHits = new List<Ant>();
    // True while an exploding ant's blast hurts other ants: their deaths are nobody's kill (no XP, bio, streak, stats).
    static bool friendlyBlast;

    // Exploding-ant blast on other ants (same radius and falloff as on trucks, share = exploderAntDamageShare).
    // Ants killed by it do NOT detonate (only a lit fuse does), so there are no chain reactions.
    void ProcessBlasts()
    {
        if (blasts.Count == 0) return;
        int n = Mathf.Min(blasts.Count, settings.maxBlastsPerFrame);
        friendlyBlast = true;
        ExplosiveDamage = true;
        for (int k = 0; k < n; k++)
        {
            var b = blasts[k];
            BlastOrigin = b.position;
            BlastPower = BlastPowerFromRadius(b.radius);
            blastHits.Clear();
            QueryRadius(b.position, b.radius, blastHits);
            DamageNumbersFx.Context = DamageNumbersFx.Kind.Explosion;
            for (int i = 0; i < blastHits.Count; i++)
            {
                var v = blastHits[i];
                if (!v.alive) continue;   // the exploding ant is already dead, so it is never hit by its own blast
                float d = Flat(v.position - b.position).magnitude;
                Damage(v, b.damage * Mathf.Lerp(1f, 0.4f, Mathf.Clamp01(d / b.radius)), b.sourceId);
            }
        }
        DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
        ExplosiveDamage = false;
        friendlyBlast = false;
        blasts.RemoveRange(0, n);
    }

    void BreakShell(Ant a)
    {
        BlastFx.Spawn(a.AimPoint, 3f, new Color(0.4f, 0.7f, 1f));
        Sfx.Play(Sfx.Id.Hit, a.position, 1f, 0.6f);
    }

    void UpdateElite(Ant a, float dt)
    {
        if ((a.affixes & EliteAffix.Regenerating) == 0) return;
        if (a.regenCooldownUntil > 0f)
        {
            if (Time.time < a.regenCooldownUntil) return;
            a.regenCooldownUntil = 0f;
            a.regenPool = -1f;
        }
        if (a.health >= a.maxHealth || a.poisonStacks > 0) return;
        // Small ants heal faster and from a bigger pool, giants slower from a smaller one (size = role HP vs a soldier).
        float s = Mathf.Clamp(RoleHealth(a.role) / Mathf.Max(1f, settings.regenRefHealth), 0.25f, 10f);
        if (a.regenPool < 0f) a.regenPool = a.maxHealth * settings.regenPoolFactor * Mathf.Pow(s, -0.3f);
        float heal = Mathf.Min(a.maxHealth * settings.regenPerSecond * Mathf.Pow(s, -0.5f) * dt, a.maxHealth - a.health, a.regenPool);
        a.health += heal;
        a.regenPool -= heal;
        if (a.regenPool <= 0.001f) a.regenCooldownUntil = Time.time + settings.regenCooldown;
        a.regenTick -= dt;
        if (a.regenTick <= 0f)
        {
            a.regenTick = 0.5f;
            UpdateCondition(a);
        }
    }

    void OnEliteKilled(Ant a)
    {
        if ((a.affixes & EliteAffix.Splitter) != 0)
        {
            int n = rng.Next(settings.splitCount.x, settings.splitCount.y + 1);
            for (int i = 0; i < n; i++) splits.Add(new Split { position = a.position, tier = a.tier });
        }
        if ((a.affixes & EliteAffix.AcidBlood) != 0) AcidPools.Spawn(a.position, settings.acidRadius, settings.acidSeconds);
    }

    // The small ants of a Splitter appear after the ant loop (they attack on sight).
    void ProcessSplits()
    {
        if (splits.Count == 0) return;
        var worker = roles[(int)AntRoleType.Worker];
        foreach (var s in splits)
        {
            Vector2 o = InsideUnitCircle() * 3f;
            var w = Spawn(s.position + new Vector3(o.x, 0f, o.y), worker);
            SetTier(w, s.tier);
            MakeFeral(w);
        }
        splits.Clear();
    }

    // ---------- Hopper leap ----------

    // The hopper leaps at a truck 8-60 m away (not through walls): wind-up, flight along a
    // parabola, a landing that hurts whatever it lands on. Without both hind legs it can't
    // leap, with one it jumps half as far.
    bool TryStartJump(Ant a, TruckEntity truck)
    {
        if (a.jumpCooldown > 0f || a.actionTimer > 0f || a.condition == 2 || Legless(a)) return false;
        var role = a.role;
        float maxRange = role.jumpMaxRange;
        if (a.limbs != null)
        {
            int hind = (a.limbs.IsSevered("Leg_L3") ? 1 : 0) + (a.limbs.IsSevered("Leg_R3") ? 1 : 0);
            if (hind == 2) return false;
            if (hind == 1) maxRange *= 0.5f;
        }
        Vector3 hull = truck.ClosestHullPoint(a.position);
        float dist = Flat(hull - a.position).magnitude;
        if (dist < role.jumpMinRange || dist > maxRange) return false;
        if (defense != null && defense.CrossesWall(a.position, hull)) return false;   // never over / through a wall
        // Not on every frame, not every hopper at once.
        if (Range(0f, 1f) > 0.8f) { a.jumpCooldown = 0.08f; return false; }
        a.jumpPhase = 1;
        a.jumpTravel = false;
        a.jumpTimer = JumpWindupLength;
        a.jumpTruck = truck;
        a.jumpTo = LeadHull(a, truck, JumpWindupLength);
        a.moveSpeed = 0f;
        a.speed = 0f;
        a.animState = -1;
        SetState(a, StateJumpWindup);
        return true;
    }

    // Where the truck's hull will be after 'ahead' seconds plus the flight time of a leap there (one refinement pass).
    Vector3 LeadHull(Ant a, TruckEntity truck, float ahead)
    {
        Vector3 v = Flat(truck.Velocity);
        Vector3 hull = truck.ClosestHullPoint(a.position);
        float flight = Mathf.Max(JumpMinAirTime, Flat(hull - a.position).magnitude / a.role.jumpSpeed);
        Vector3 spot = hull + v * (ahead + flight);
        flight = Mathf.Max(JumpMinAirTime, Flat(spot - a.position).magnitude / a.role.jumpSpeed);
        return hull + v * (ahead + flight);
    }

    // Locomotion of a hopper: a short hop along the wanted velocity (a hind leg short, half the length).
    bool TryStartHop(Ant a, Intent intent)
    {
        if (a.jumpCooldown > 0f || a.actionTimer > 0f || a.condition == 2 || Legless(a)) return false;
        Vector3 want = Flat(intent.move);
        float speed = want.magnitude;
        if (speed < 0.3f) return false;
        var role = a.role;
        float maxRange = role.jumpMaxRange;
        if (a.limbs != null)
        {
            int hind = (a.limbs.IsSevered("Leg_L3") ? 1 : 0) + (a.limbs.IsSevered("Leg_R3") ? 1 : 0);
            if (hind == 2) return false;
            if (hind == 1) maxRange *= 0.5f;
        }
        float len = Mathf.Clamp(speed * 1.5f, 4f, maxRange);
        if (intent.attack != null)
            len = Mathf.Min(len, Flat(intent.attack.ClosestHullPoint(a.position) - a.position).magnitude);
        Vector3 dir = want / speed;
        a.jumpTravel = true;
        a.jumpTruck = null;
        a.jumpTo = a.position + dir * len;
        a.jumpTimer = JumpWindupLength;
        a.jumpPhase = 1;
        a.moveSpeed = 0f;
        a.speed = 0f;
        a.animState = -1;
        SetState(a, StateJumpWindup);
        return true;
    }

    void UpdateJump(Ant a, float dt)
    {
        a.actionTimer = 1f;      // Animate leaves the state alone
        a.angularSpeed = 0f;
        Vector3 previous = a.position;
        if (a.jumpPhase == 1)
        {
            a.speed = 0f;
            if (a.jumpTruck != null && !a.jumpTravel && a.jumpTruck.IsAlive) a.jumpTo = LeadHull(a, a.jumpTruck, Mathf.Max(0f, a.jumpTimer));
            TurnTowards(a, Flat(a.jumpTo - a.position), a.role.TurnSpeed * 4f * dt);
            a.jumpTimer -= dt;
            if (a.jumpTimer <= 0f)
            {
                Vector3 to = Flat(a.jumpTo - a.position);
                // Aim error of an attack leap (hoppers are 1.5x less accurate than the perfect lead): a scatter that grows with the range.
                if (a.jumpTruck != null && !a.jumpTravel)
                {
                    Vector2 miss = UnityEngine.Random.insideUnitCircle * (HopperAimError * Mathf.Max(3f, to.magnitude));
                    to += new Vector3(miss.x, 0f, miss.y);
                    // Half of the leaps are badly aimed: they land well off the hull (hoppers were sniping).
                    if (UnityEngine.Random.value < HopperMissChance)
                    {
                        Vector2 off = UnityEngine.Random.insideUnitCircle.normalized * Mathf.Max(HopperMissMin, to.magnitude * HopperMissRange);
                        to += new Vector3(off.x, 0f, off.y);
                    }
                }
                float dist = to.magnitude;
                Vector3 dir = dist > 0.01f ? to / dist : a.heading;
                // Lands with the mandibles at the hull.
                float len = Mathf.Max(2f, dist - a.role.AttackRange * 0.5f);
                // A wall on the way (scatter, lead or a hop along the path): the leap stops short of it.
                if (defense != null && defense.CrossesWall(a.position, a.position + dir * len, out float wt))
                {
                    len = wt * len - WallRadius(a) - a.role.HitHalfLength;
                    if (len < 1f)
                    {
                        a.jumpPhase = 0;
                        a.actionTimer = 0f;
                        a.animState = -1;
                        a.jumpCooldown = a.jumpTravel ? 0.5f : 1f;
                        return;
                    }
                }
                a.jumpFrom = a.position;
                a.jumpTo = a.position + dir * len;
                a.jumpTime = Mathf.Max(JumpMinAirTime, len / a.role.jumpSpeed);
                a.jumpHeight = Mathf.Clamp(len * 0.22f, 2f, 14f);
                a.jumpTimer = 0f;
                a.jumpPhase = 2;
                a.heading = dir;
                SetState(a, StateJumpAir);
                Sfx.Play(Sfx.Id.Hit, a.position, 0.5f);
            }
        }
        else if (a.jumpPhase == 2)
        {
            a.jumpTimer += dt;
            float u = Mathf.Clamp01(a.jumpTimer / a.jumpTime);
            Vector3 flat = Vector3.Lerp(a.jumpFrom, a.jumpTo, u);
            a.position = new Vector3(flat.x, GroundHeight(flat), flat.z);
            a.yOffset = 4f * a.jumpHeight * u * (1f - u);
            a.speed = 0f;
            if (u >= 1f) Land(a);
        }
        else
        {
            a.jumpTimer -= dt;
            a.speed = 0f;
            if (a.jumpTimer <= 0f)
            {
                a.jumpPhase = 0;
                a.actionTimer = 0f;
                a.animState = -1;
            }
        }
        a.velocity = (a.position - previous) / Mathf.Max(dt, 1e-4f);
        a.position.x = Mathf.Clamp(a.position.x, mapMin.x, mapMax.x);
        a.position.z = Mathf.Clamp(a.position.z, mapMin.y, mapMax.y);
        PlaceVisual(a, dt);
        Animate(a, dt);
        UpdateFlash(a, dt);
    }

    void Land(Ant a)
    {
        if (defense != null) defense.Block(ref a.position, WallRadius(a), a.heading, a.role.HitHalfLength);
        a.jumpPhase = 3;
        a.jumpTimer = JumpLandLength;
        a.yOffset = 0f;
        a.jumpCooldown = a.jumpTravel ? Range(0.1f, 0.3f) : a.role.jumpCooldown * Range(0.4f, 0.7f);
        SetState(a, StateJumpLand);
        Sfx.Play(Sfx.Id.Bite, a.position, 0.9f);
        // The landing hurts every truck it touches.
        if (a.jumpTravel) return;
        float reach = a.role.AttackRange * 1.3f;
        for (int i = 0; i < contacts.Count; i++)
        {
            var truck = contacts[i];
            if (truck.IgnoredByAnts) continue;
            Vector3 hull = truck.ClosestHullPoint(a.position);
            if (Flat(hull - a.position).magnitude <= reach)
            {
                WorldActions.ApplyDamage(truck.Id, a.role.jumpDamage * Evolution.DamageMult(a.tier), a.id);
                BiteFx(a, hull, ImpactFx.Surface.Metal);
            }
        }
    }

    // ---------- Loot in the jaws ----------

    readonly Dictionary<int, Stack<GameObject>> lootPool = new Dictionary<int, Stack<GameObject>>();
    readonly Dictionary<int, GameObject[]> lootPiles = new Dictionary<int, GameObject[]>();
    readonly List<int> staleScratch = new List<int>();
    readonly HashSet<int> pilesSeen = new HashSet<int>();
    Transform lootRoot;

    // What a forager column found: a fixed item for the column, the three fun ones rarer.
    public int LootKindOf(int groupId)
    {
        int n = lootPrefabs.Length;
        if (n == 0) return -1;
        uint h = (uint)groupId * 2654435761u;
        h ^= h >> 15;
        int fun = Mathf.Min(3, n);
        if (h % 100 < 14) return n - fun + (int)((h / 100) % fun);
        return (int)((h / 100) % (uint)Mathf.Max(1, n - fun));
    }

    GameObject GetLoot(int kind)
    {
        if (kind < 0 || kind >= lootPrefabs.Length || lootPrefabs[kind] == null) return null;
        GameObject go = null;
        if (lootPool.TryGetValue(kind, out var stack) && stack.Count > 0) go = stack.Pop();
        if (go == null)
        {
            if (lootRoot == null) lootRoot = new GameObject("Loot").transform;
            go = Instantiate(lootPrefabs[kind], lootRoot);
            go.name = lootPrefabs[kind].name;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
        }
        go.SetActive(true);
        go.transform.localScale = lootPrefabs[kind].transform.localScale;
        return go;
    }

    void ReturnLoot(int kind, GameObject go)
    {
        if (go == null) return;
        go.SetActive(false);
        go.transform.SetParent(lootRoot, false);
        if (!lootPool.TryGetValue(kind, out var stack)) lootPool[kind] = stack = new Stack<GameObject>();
        stack.Push(go);
    }

    // A forager worker walking home with the column's find: grab it at the spot (standing
    // Grab clip, attached at the middle of it), carry it, drop it at home (released early in
    // the Drop clip and gone into the hill).
    const float CargoScale = 3f, CargoBob = 0.03f, CargoSway = 0.04f;   // carried find: 3x size, bob / sway (local units)

    void UpdateCarry(Ant a, float dt)
    {
        if (a.animator == null || a.cube) return;
        bool want = a.Role == AntRoleType.Worker && a.condition == 0 && a.carryLock <= 0f && a.group is Forager f
            && f.state == ForagerState.Return && f.carrying && lootPrefabs.Length > 0 && a.limbs != null && a.limbs.CarrySocket != null;
        if (want && a.carryStep == 0)
        {
            a.carrying = true;
            a.carryStep = 1;
            a.lootKind = LootKindOf(a.group.id);
            a.carryTimer = GrabLength;
            a.actionTimer = GrabLength;
            a.moveSpeed = 0f;
            a.animState = -1;
            SetState(a, StateGrab);
        }
        else if (!want && (a.carryStep == 1 || a.carryStep == 2))
        {
            if (a.carryStep == 2 && a.condition == 0)
            {
                a.carryStep = 3;
                a.carryTimer = DropLength;
                a.actionTimer = DropLength;
                a.moveSpeed = 0f;
                a.carryReady = false;
                a.animState = -1;
                SetState(a, StateDrop);
            }
            else DropLootNow(a);
        }

        if (a.carryStep == 1)
        {
            a.carryTimer -= dt;
            if (a.loot == null && a.carryTimer <= GrabLength - GrabAttachAt)
            {
                a.loot = GetLoot(a.lootKind);
                if (a.loot != null)
                {
                    a.loot.transform.SetParent(a.limbs.CarrySocket, false);
                    a.loot.transform.localPosition = Vector3.zero;
                    a.loot.transform.localRotation = Quaternion.identity;
                    a.loot.transform.localScale *= CargoScale;
                }
            }
            if (a.carryTimer <= 0f)
            {
                a.carryStep = 2;
                a.carryReady = a.loot != null;
                a.animState = -1;
            }
        }
        else if (a.carryStep == 2 && a.loot != null)
        {
            // The heavy find bobs with the steps and sways a little.
            float ph = Time.time * 7f + a.id * 1.7f;
            a.loot.transform.localPosition = new Vector3(Mathf.Sin(ph * 0.5f) * CargoSway * 0.5f, Mathf.Abs(Mathf.Sin(ph)) * CargoBob, 0f);
            a.loot.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(ph * 0.5f) * 6f);
        }
        else if (a.carryStep == 3)
        {
            a.carryTimer -= dt;
            if (a.loot != null && a.carryTimer <= DropLength - DropReleaseAt)
            {
                // Falls onto the ground at the mouth and is carried off into the hill (shrinks away).
                var go = a.loot;
                a.loot = null;
                go.transform.SetParent(null, true);
                StartCoroutine(StoreLoot(a.lootKind, go));
            }
            if (a.carryTimer <= 0f)
            {
                a.carryStep = 0;
                a.carrying = false;
                a.animState = -1;
            }
        }
    }

    System.Collections.IEnumerator StoreLoot(int kind, GameObject go)
    {
        Vector3 scale = go.transform.localScale;
        Vector3 start = go.transform.position;
        float ground = GroundHeight(start);
        float t = 0f;
        while (t < 1.2f && go != null)
        {
            t += Time.deltaTime;
            Vector3 p = go.transform.position;
            p.y = Mathf.MoveTowards(p.y, ground + 0.15f, 6f * Time.deltaTime);
            go.transform.position = p;
            if (t > 0.5f) go.transform.localScale = scale * Mathf.Clamp01(1f - (t - 0.5f) / 0.7f);
            yield return null;
        }
        if (go != null)
        {
            go.transform.localScale = scale;
            ReturnLoot(kind, go);
        }
    }

    // The loot disappears at once (a fight, death, the visual went back to the pool).
    void DropLootNow(Ant a)
    {
        if (a.loot != null)
        {
            ReturnLoot(a.lootKind, a.loot);
            a.loot = null;
        }
        a.carrying = false;
        a.carryReady = false;
        a.carryStep = 0;
        a.animState = -1;
    }

    // The find of a column that is gathering shows on the ground at the spot; it is gone when
    // the column picks it up (and when the column is).
    void UpdateLootPiles()
    {
        if (lootPrefabs.Length == 0 || AnthillSystemRef == null) return;
        pilesSeen.Clear();
        foreach (var f in AnthillSystemRef.Foragers)
        {
            if (f.state == ForagerState.Return || f.Workers <= 0) continue;
            if (!lootPiles.ContainsKey(f.id))
            {
                if (AntManager.DistanceToPlayers(f.target) > settings.materializeRadius + 60f) continue;
                int kind = LootKindOf(f.id);
                var items = new GameObject[3];
                for (int i = 0; i < items.Length; i++)
                {
                    items[i] = GetLoot(kind);
                    if (items[i] == null) continue;
                    Vector2 r = i == 0 ? Vector2.zero : InsideUnitCircle() * 1.6f;
                    Vector3 pos = f.target + new Vector3(r.x, 0f, r.y);
                    pos.y = GroundHeight(pos);
                    items[i].transform.SetParent(lootRoot, false);
                    items[i].transform.SetPositionAndRotation(pos + Vector3.up * 0.25f, Quaternion.Euler(0f, Range(0f, 360f), 0f));
                    items[i].transform.localScale = Vector3.one * (i == 0 ? 1f : 0.85f);
                }
                lootPiles[f.id] = items;
            }
            pilesSeen.Add(f.id);
        }
        staleScratch.Clear();
        foreach (var kv in lootPiles) if (!pilesSeen.Contains(kv.Key)) staleScratch.Add(kv.Key);
        foreach (int id in staleScratch)
        {
            var items = lootPiles[id];
            int kind = LootKindOf(id);
            foreach (var go in items) ReturnLoot(kind, go);
            lootPiles.Remove(id);
        }
    }

    void ClearLootPiles()
    {
        foreach (var kv in lootPiles)
        {
            int kind = LootKindOf(kv.Key);
            foreach (var go in kv.Value) ReturnLoot(kind, go);
        }
        lootPiles.Clear();
    }

    AnthillSystem AnthillSystemRef => anthillSystem != null ? anthillSystem : (anthillSystem = FindAnyObjectByType<AnthillSystem>());
    AnthillSystem anthillSystem;

    // ---------- Corpses ----------

    void UpdateCorpses(float dt)
    {
        for (int i = corpses.Count - 1; i >= 0; i--)
        {
            Ant c = corpses[i];
            c.corpseAge += dt;
            float rest = c.role.DeathRestHeight;
            // Lower the body onto the ground while the Death clip ends (README: legs up)…
            c.yOffset = -rest * Mathf.Clamp01(c.corpseAge / 1.5f);
            // …then sink it.
            float sink = (c.corpseAge - corpseLifetime) / corpseSinkTime;
            if (sink > 0f) c.yOffset -= c.role.Height * Mathf.Clamp01(sink);
            c.transform.position = c.position + Vector3.up * c.yOffset;
            if (sink >= 1f) ReleaseCorpse(i);
        }
    }

    void ReleaseCorpse(int i)
    {
        Ant c = corpses[i];
        corpses[i] = corpses[corpses.Count - 1];
        corpses.RemoveAt(corpses.Count - 1);
        ReleaseVisual(c);
        pool.Push(c);
    }

    void AddCorpse(Ant a)
    {
        if (a.carrying) DropLootNow(a);
        if (a.flashTimer > 0f) SetFlash(a, false);
        a.corpseAge = 0f;
        a.yOffset = 0f;
        a.animState = -1;
        if (a.animator != null && a.animFar)
        {
            a.animFar = false;
            a.animator.cullingMode = AnimatorCullingMode.CullCompletely;
            a.animator.enabled = true;
        }
        SetState(a, StateDeath);
        corpses.Add(a);
        // Over the limit: the oldest corpses start sinking now.
        int excess = corpses.Count - maxCorpses;
        for (int i = 0; i < corpses.Count && excess > 0; i++)
        {
            if (corpses[i].corpseAge >= corpseLifetime) continue;
            corpses[i].corpseAge = corpseLifetime;
            excess--;
        }
    }

    // ---------- Queries used by weapons ----------

    public Ant FindNearest(Vector3 from, float range) => FindNearest(from, range, null);

    // Nearest ant within 'range' (flat distance) that passes 'filter'.
    public Ant FindNearest(Vector3 from, float range, Func<Ant, bool> filter)
    {
        Ant best = null;
        float bestEdge = range;
        for (int i = 0; i < alive.Count; i++)
        {
            // Giants count to the body edge (their centre can be far off while the body is already in range).
            float edge = Flat(alive[i].position - from).magnitude - (alive[i].role.IsGiant ? alive[i].Radius : 0f);
            if (edge < bestEdge && !alive[i].Hidden && (filter == null || filter(alive[i])))
            {
                bestEdge = edge;
                best = alive[i];
            }
        }
        return best;
    }

    // Ant with the highest (or lowest) current health within 'range' that passes 'filter'; ties go to the nearer one.
    public Ant FindByHealth(Vector3 from, float range, Func<Ant, bool> filter, bool highest)
    {
        Ant best = null;
        float bestSq = 0f;
        float rangeSq = range * range;
        for (int i = 0; i < alive.Count; i++)
        {
            var a = alive[i];
            float sq = Flat(a.position - from).sqrMagnitude;
            float reachR = range + (a.role.IsGiant ? a.Radius : 0f);
            if (sq >= reachR * reachR || a.Hidden || (filter != null && !filter(a))) continue;
            bool better = best == null
                || (highest ? a.health > best.health : a.health < best.health)
                || (a.health == best.health && sq < bestSq);
            if (better) { best = a; bestSq = sq; }
        }
        return best;
    }

    // Visible live ants within 'range' (flat distance) that pass 'filter', nearest first (target switch).
    public void CollectNearest(Vector3 from, float range, Func<Ant, bool> filter, List<Ant> results)
    {
        results.Clear();
        float rangeSq = range * range;
        for (int i = 0; i < alive.Count; i++)
        {
            var a = alive[i];
            float reachR = range + (a.role.IsGiant ? a.Radius : 0f);
            if (a.Hidden || Flat(a.position - from).sqrMagnitude > reachR * reachR || (filter != null && !filter(a))) continue;
            results.Add(a);
        }
        results.Sort((p, q) => Flat(p.position - from).sqrMagnitude.CompareTo(Flat(q.position - from).sqrMagnitude));
    }

    // Ants whose body capsule is within 'radius' of 'center' (splash damage).
    public void QueryRadius(Vector3 center, float radius, List<Ant> results)
    {
        float reach = radius + maxHitReach;
        int x0 = Cell(center.x - reach), x1 = Cell(center.x + reach);
        int z0 = Cell(center.z - reach), z1 = Cell(center.z + reach);
        for (int x = x0; x <= x1; x++)
        for (int z = z0; z <= z1; z++)
        {
            if (!grid.TryGetValue(Key(x, z), out var list)) continue;
            for (int i = 0; i < list.Count; i++)
            {
                Ant o = list[i];
                if (!o.alive) continue;
                o.HitCapsule(out Vector3 a, out Vector3 b, out float r);
                float d = Vector3.Distance(center, ClosestOnSegment(a, b, center));
                if (d <= radius + r) results.Add(o);
            }
        }
    }

    // First ant whose body is touched by a sphere of the given radius moving from 'from' to 'to'.
    public Ant SweepTest(Vector3 from, Vector3 to, float radius)
    {
        float reach = radius + maxHitReach;
        int x0 = Cell(Mathf.Min(from.x, to.x) - reach), x1 = Cell(Mathf.Max(from.x, to.x) + reach);
        int z0 = Cell(Mathf.Min(from.z, to.z) - reach), z1 = Cell(Mathf.Max(from.z, to.z) + reach);

        Ant best = null;
        float bestT = float.MaxValue;
        for (int x = x0; x <= x1; x++)
        for (int z = z0; z <= z1; z++)
        {
            if (!grid.TryGetValue(Key(x, z), out var list)) continue;
            for (int i = 0; i < list.Count; i++)
            {
                Ant o = list[i];
                if (!o.alive) continue;
                o.HitCapsule(out Vector3 a, out Vector3 b, out float r);
                float dist = SegmentDistance(from, to, a, b, out float t);
                if (dist <= radius + r && t < bestT)
                {
                    best = o;
                    bestT = t;
                }
            }
        }
        return best;
    }

    // Closest distance between segments p0-p1 and q0-q1; t = parameter on the first one.
    static float SegmentDistance(Vector3 p0, Vector3 p1, Vector3 q0, Vector3 q1, out float t)
    {
        Vector3 d1 = p1 - p0, d2 = q1 - q0, r = p0 - q0;
        float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
        float s;
        if (a <= 1e-8f && e <= 1e-8f) { t = 0f; return r.magnitude; }
        if (a <= 1e-8f)
        {
            t = 0f;
            s = Mathf.Clamp01(f / e);
        }
        else
        {
            float c = Vector3.Dot(d1, r);
            if (e <= 1e-8f)
            {
                s = 0f;
                t = Mathf.Clamp01(-c / a);
            }
            else
            {
                float b = Vector3.Dot(d1, d2);
                float denom = a * e - b * b;
                t = denom > 1e-8f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                s = (b * t + f) / e;
                if (s < 0f) { s = 0f; t = Mathf.Clamp01(-c / a); }
                else if (s > 1f) { s = 1f; t = Mathf.Clamp01((b - c) / a); }
            }
        }
        return Vector3.Distance(p0 + d1 * t, q0 + d2 * s);
    }

    static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
    {
        Vector3 ab = b - a;
        float len = ab.sqrMagnitude;
        float t = len > 0f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / len) : 0f;
        return a + ab * t;
    }

    // Poison / fire ammo: +1 stack (max AmmoInfo.MaxStacks), the duration restarts.
    public void ApplyStatus(Ant a, AmmoType type, int sourceId, float hitDamage = 0f)
    {
        if (!a.alive) return;
        a.dotSource = sourceId;
        // Damage per stack = a flat base + a share of the hit that applied it (hitDamage already includes the weapon's
        // damage cards / level bonus); the difficulty bonus is applied per tick inside Damage(). The duration multiplier
        // is the hook for the future "DoT duration" card.
        float seconds = ShooterDotDuration(sourceId);
        if (type == AmmoType.Poison)
        {
            a.poisonStacks = Mathf.Min(AmmoInfo.MaxStacks, a.poisonStacks + 1);
            a.poisonUntil = Time.time + AmmoInfo.PoisonSeconds * seconds;
            a.poisonStackDps = Mathf.Max(a.poisonStackDps, AmmoInfo.PoisonDps + AmmoInfo.PoisonWeaponShare * hitDamage);
        }
        else if (type == AmmoType.Fire)
        {
            a.fireStacks = Mathf.Min(AmmoInfo.MaxStacks, a.fireStacks + 1);
            a.fireUntil = Time.time + AmmoInfo.FireSeconds * seconds;
            a.fireStackDps = Mathf.Max(a.fireStackDps, AmmoInfo.FireDps + AmmoInfo.FireWeaponShare * hitDamage);
            AmmoVfx.Burn(a);
        }
        else if (type == AmmoType.Frozen) { a.slowUntil = Time.time + AmmoInfo.FrozenSeconds; AmmoVfx.Chill(a); return; }
        else return;
        // The first tick lands on the next frame (poison and fire alike), later hits just feed the running tick.
        if (a.dotTick <= 0f) a.dotTick = 0.0001f;
    }

    static float ShooterDotDuration(int sourceId)
    {
        var truck = sourceId != 0 ? TruckEntity.Find(sourceId) : null;
        return truck != null && truck.Ammo != null ? truck.Ammo.DotDurationMultiplier : 1f;
    }

    // Truck skills (SkillSystem): bleeding damage over time, stun, daze and frost slow. Each only ever extends.
    public void ApplyBleed(Ant a, float seconds, int sourceId)
    {
        if (!a.alive) return;
        a.bleedSource = sourceId;
        a.bleedUntil = Mathf.Max(a.bleedUntil, Time.time + seconds);
    }

    // Fire nova: one burning stack (the fire-ammo DoT) for 'seconds', damage times 'scale'.
    public void ApplyBurn(Ant a, float seconds, float scale, int sourceId)
    {
        if (!a.alive) return;
        a.dotSource = sourceId;
        a.fireStacks = Mathf.Max(a.fireStacks, 1);
        a.fireUntil = Mathf.Max(a.fireUntil, Time.time + seconds);
        a.fireStackDps = Mathf.Max(a.fireStackDps, AmmoInfo.FireDps * scale);
        AmmoVfx.Burn(a);
        if (a.dotTick <= 0f) a.dotTick = 0.0001f;
    }

    public void ApplyStun(Ant a, float seconds)
    {
        if (!a.alive || a.role.type == AntRoleType.Shield) return;
        a.stunUntil = Mathf.Max(a.stunUntil, Time.time + seconds);
        a.moveSpeed = 0f;
        if (a.actionTimer > 0f) a.actionTimer = 0f;
    }

    public void ApplyDaze(Ant a, float seconds)
    {
        if (a.alive) a.dazeUntil = Mathf.Max(a.dazeUntil, Time.time + seconds);
    }

    public void ApplySlow(Ant a, float seconds)
    {
        if (a.alive) a.slowUntil = Mathf.Max(a.slowUntil, Time.time + seconds);
    }

    // Electric ammo: the hit ant already took the round as electric damage; from it the charge jumps to the nearest ant
    // not yet hit, up to ElectricArcTargets times, each jump ElectricArcFactor of the previous one (chain lightning).
    public void Shock(Ant a, float damage, int sourceId)
    {
        if (!a.alive) return;
        AmmoVfx.Spark(a.AimPoint, 8);
        // Shared scratch lists (a nested Shock from inside Damage gets its own), no closures: this runs per electric hit.
        bool outer = !shocking;
        var near = outer ? shockScratch : new List<Ant>();
        var visited = outer ? shockVisited : new List<Ant>();
        visited.Clear();
        visited.Add(a);
        Ant from = a;
        float dmg = damage;
        shocking = true;
        try
        {
            for (int jump = 0; jump < AmmoInfo.ElectricArcTargets; jump++)
            {
                near.Clear();
                QueryRadius(from.position, AmmoInfo.ElectricArcRadius, near);
                Ant best = null;
                float bestSqr = float.MaxValue;
                for (int i = 0; i < near.Count; i++)
                {
                    var c = near[i];
                    if (!c.alive || visited.Contains(c)) continue;
                    float d = (c.position - from.position).sqrMagnitude;
                    if (d < bestSqr) { bestSqr = d; best = c; }
                }
                if (best == null) break;
                dmg *= AmmoInfo.ElectricArcFactor;
                AmmoVfx.Arc(from.AimPoint, best.AimPoint);
                DamageNumbersFx.Context = DamageNumbersFx.Kind.Electric;
                Damage(best, dmg, sourceId);
                DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
                visited.Add(best);
                from = best;
            }
        }
        finally { if (outer) { shocking = false; near.Clear(); visited.Clear(); } }
    }

    static readonly List<Ant> shockScratch = new List<Ant>(), shockVisited = new List<Ant>();
    static bool shocking;

    // Damage over time every AmmoInfo.DotTick seconds (not every frame: each hit flashes the ant and can cut limbs).
    void UpdateStatus(Ant a, float dt)
    {
        if (a.poisonStacks > 0 && Time.time >= a.poisonUntil) { a.poisonStacks = 0; a.poisonStackDps = AmmoInfo.PoisonDps; }
        if (a.fireStacks > 0 && Time.time >= a.fireUntil) { a.fireStacks = 0; a.fireStackDps = AmmoInfo.FireDps; }
        if (a.bleedUntil > 0f)
        {
            if (Time.time >= a.bleedUntil) a.bleedUntil = 0f;
            else
            {
                a.bleedTick -= dt;
                if (a.bleedTick <= 0f)
                {
                    a.bleedTick = AmmoInfo.DotTick;
                    DamageNumbersFx.Context = DamageNumbersFx.Kind.Fire;
                    BypassDisc = true;
                    Damage(a, SkillInfo.BleedDps * AmmoInfo.DotTick, a.bleedSource);
                    BypassDisc = false;
                    DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
                    if (!a.alive) return;
                }
            }
        }
        if (a.poisonStacks == 0 && a.fireStacks == 0) { a.dotTick = 0f; return; }
        a.dotTick -= dt;
        if (a.dotTick > 0f) return;
        a.dotTick = AmmoInfo.DotTick;
        float poisonDps = a.poisonStacks * a.poisonStackDps, fireDps = a.fireStacks * a.fireStackDps;
        float dps = poisonDps + fireDps;
        DamageNumbersFx.Context = fireDps >= poisonDps ? DamageNumbersFx.Kind.Fire : DamageNumbersFx.Kind.Poison;
        BypassDisc = true;      // fire and poison burn the body through a shield ant's disc at full strength
        // Poison ignores the Armored reduction: scale its share up so the reduction cancels out.
        float dotDamage = dps * AmmoInfo.DotTick;
        if ((a.affixes & EliteAffix.Armored) != 0 && settings.armoredFactor > 0.01f)
            dotDamage += poisonDps * AmmoInfo.DotTick * (1f / settings.armoredFactor - 1f);
        Damage(a, dotDamage, a.dotSource);
        BypassDisc = false;
        DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
    }

    // Use WorldActions.ApplyDamage(ant.id, ...) from gameplay code.
    public void Damage(Ant a, float amount, int sourceId)
    {
        if (!a.alive) return;
        if ((a.burrow >= 1 && a.burrow <= 3) || a.inside) return;
        amount *= Difficulty.PlayerDamage(sourceId);
        if (a.boss != null) { amount = a.boss.FilterDamage(amount, sourceId); if (amount <= 0f) return; }
        // Driving style input for the Ant Director (DrivingStyle).
        if (sourceId != 0 && amount > 0f && TruckEntity.Find(sourceId) != null) DrivingStyle.Record(ramKill, amount);
        if (a.role.type == AntRoleType.Leafcutter) amount *= settings.leafcutterArmor;
        // The disc soaks most of the hit until it shatters (hit count or one huge hit); then full damage.
        if (a.role.type == AntRoleType.Shield && !a.discBroken && !BypassDisc && !ShieldFlanked(a, sourceId) && !ShieldDiscHit(a, amount, ExplosiveDamage ? ExplosiveDiscHits : 1))
        {
            amount *= settings.shieldBodyDamageTaken;
            if (amount <= 0f) { a.lastDamaged = Time.time; HitFlash(a); return; }
        }
        if (a.affixes != EliteAffix.None) amount = EliteDamageTaken(a, amount);
        a.lastDamaged = Time.time;
        if (amount > 0f)
            DamageNumbersFx.Show(a.id, a.AimPoint + Vector3.up * (a.role.Height * 0.5f), amount, DamageNumbersFx.Context, DamageNumbersFx.CritContext);
        if (a.shellHp > 0f && amount > 0f)
        {
            // The shell takes the hit first; a broken shell lets the rest through.
            float absorbed = Mathf.Min(a.shellHp, amount);
            a.shellHp -= absorbed;
            amount -= absorbed;
            if (a.shellHp <= 0f) BreakShell(a);
            if (amount <= 0f)
            {
                if (HitFlashEnabled) { a.flashTimer = 0.08f; SetFlash(a, true); }
                return;
            }
        }
        if (a.dummy) { if (HitFlashEnabled) HitFlash(a); return; }
        a.health -= amount;
        // A hit queen spills her dark blue blood on the ground (at most twice a second).
        if (amount > 0f && a.role.type == AntRoleType.Queen && Time.time - a.lastQueenSpill > a.queenSpillGap)
        {
            a.lastQueenSpill = Time.time;
            a.queenSpillGap = QueenSpillGaps[UnityEngine.Random.Range(0, QueenSpillGaps.Length)];
            int drops = amount > 40f ? 3 : amount > 10f ? 2 : 1;
            for (int i = 0; i < drops; i++)
            {
                Vector2 o = UnityEngine.Random.insideUnitCircle * 1.6f;
                Vector3 p = a.position + new Vector3(o.x, 0f, o.y);
                Blood.QueenDrop(new Vector3(p.x, GroundHeight(p), p.z), GroundNormal(p), UnityEngine.Random.Range(0.8f, 1.6f));
            }
        }
        if (a.health <= 0f)
        {
            // The killing blow tears limbs off.
            LoseLimbs(a, amount, sourceId, true);
            if (friendlyBlast) a.suicide = true;   // killed by an exploding ant: no reward
            Kill(a, true, sourceId);
            return;
        }
        LoseLimbs(a, amount, sourceId, false);
        if (a.role.IsGiant) UpdateGiantParts(a, sourceId);
        if (a.Role == AntRoleType.Queen && a.group != null) a.group.system.OnQueenDamaged(a.group, a.health);
        // The group turns on whoever shot it (a fleeing one just runs faster).
        var source = TruckEntity.Find(sourceId);
        if (a.group != null && source != null && !source.IgnoredByAnts)
        {
            a.group.lastHurt = Time.time;
            if (a.group.tactic != AntTactic.Retreat)
            {
                a.group.aggro = true;
                a.group.targetTruckId = source.Id;
            }
        }
        if (HitFlashEnabled) { a.flashTimer = 0.08f; SetFlash(a, true); }
        UpdateCondition(a);
    }

    // Hits cut limbs off (they fly away, AntLimbRig); the killing blow tears off one to three.
    void LoseLimbs(Ant a, float amount, int sourceId, bool dead)
    {
        if (a.limbs == null || !a.limbs.HasLimbs || a.cube) return;
        if (dead && ExplosiveDamage && ExplosionGore(a)) return;
        float fraction = amount / Mathf.Max(1f, a.maxHealth) * (a.role.IsGiant ? 10f : 1f);   // giants have x10 HP: same share of a hit as before
        int n;
        if (dead)
            n = UnityEngine.Random.value < 0.85f ? 1 + (fraction > 0.5f ? 1 : 0) + (UnityEngine.Random.value < 0.4f ? 1 : 0) : 0;
        else if (a.severCooldown <= 0f && a.limbs.SeveredCount < ShedDue(a.health / Mathf.Max(1f, a.maxHealth), AntLimbRig.LimbTotal))
            n = 1;   // limbs go one by one as HP falls from 50% (ShedDue), not by chance on any hit
        else
            return;
        Vector3 dir = HitDirection(a, sourceId);
        EnsureRigged(a);
        // Every leg (no moving at all) only under LeglessHealth; until then the last leg stays on.
        bool keepLeg = !dead && a.health >= a.maxHealth * LeglessHealth;
        for (int i = 0; i < n; i++) a.limbs.SeverRandom(dir, keepLeg);
        a.severCooldown = limbCooldown;
        UpdateCondition(a);
    }

    // Debug: cuts these limbs off (Leg_L1..R3, ...), updates the animation set.
    public void MaimLegs(Ant a, string[] names)
    {
        if (a.limbs == null) return;
        EnsureRigged(a);
        foreach (var n in names) a.limbs.Sever(n, Flat(UnityEngine.Random.onUnitSphere));
        UpdateCondition(a);
    }

    // Debug / scripted wounds: cuts 'legs' legs off (and the gaster rig stays), updates the animation set.
    public void MaimLegs(Ant a, int legs)
    {
        if (a.limbs == null) return;
        EnsureRigged(a);
        string[] names = { "Leg_L1", "Leg_R2", "Leg_L3", "Leg_R1", "Leg_L2", "Leg_R3" };
        for (int i = 0; i < legs && i < names.Length; i++) a.limbs.Sever(names[i], Flat(UnityEngine.Random.onUnitSphere));
        UpdateCondition(a);
    }

    // Swaps the ant's visual for the full-skeleton variant (same pose, same animation state).
    void EnsureRigged(Ant a)
    {
        if (a.rigged || a.cube || a.visual == null || a.role.rigPrefab == null) return;
        if (a.carrying) DropLootNow(a);
        var old = a.visual;
        var oldAnimator = a.animator;
        int key = VisualKey(a.role, false, true);
        GameObject go = null;
        if (visualPool.TryGetValue(key, out var stack) && stack.Count > 0) go = stack.Pop();
        if (go == null) go = CreateModel(a.role, true);
        go.transform.SetPositionAndRotation(old.transform.position, old.transform.rotation);
        // Old visual back to the plain pool (boss guard parts move to the new visual below).
        BossGuardLook.Detach(a);
        foreach (var r in a.renderers) r.SetPropertyBlock(null);
        if (a.eliteScale != 1f) old.transform.localScale /= a.eliteScale;
        old.SetActive(false);
        int oldKey = VisualKey(a.role, false, false);
        if (!visualPool.TryGetValue(oldKey, out var oldStack)) visualPool[oldKey] = oldStack = new Stack<GameObject>();
        oldStack.Push(old);

        a.visual = go;
        a.transform = go.transform;
        a.animator = go.GetComponent<Animator>();
        a.limbs = go.GetComponent<AntLimbRig>();
        a.limbs.ResetLimbs();
        a.renderers = go.GetComponentsInChildren<Renderer>(true);
        if (a.eliteScale != 1f) go.transform.localScale *= a.eliteScale;
        BossGuardLook.Attach(a);
        a.rigged = true;
        a.lodGroup = go.GetComponent<LODGroup>();
        go.SetActive(true);
        if (a.animator != null)
        {
            a.animator.enabled = true;
            a.animator.Rebind();
            a.lastGait = a.lastMoveSpeed = -1f;
            var info = oldAnimator.GetCurrentAnimatorStateInfo(0);
            a.animator.Play(info.fullPathHash, 0, info.normalizedTime);
            a.animator.SetFloat(GaitParam, oldAnimator.GetFloat(GaitParam));
            a.animator.SetFloat(MoveSpeedParam, oldAnimator.GetFloat(MoveSpeedParam));
            a.animator.SetFloat(TurnSpeedParam, oldAnimator.GetFloat(TurnSpeedParam));
            a.animator.Update(0f);
            a.animFar = false;
            a.animPending = 0f;
        }
        if (a.thiefLoot != null && a.limbs != null && a.limbs.CarrySocket != null)
        {
            a.thiefLoot.transform.SetParent(a.limbs.CarrySocket, false);
            a.thiefLoot.transform.localPosition = Vector3.zero;
            a.thiefLoot.transform.localRotation = Quaternion.identity;
        }
        if (a.role.type == AntRoleType.Shield) SetDisc(a, a.discCracked);
        ApplyTint(a);
    }

    // Away from whoever hit it (a truck / the world).
    static Vector3 HitDirection(Ant a, int sourceId)
    {
        var source = TruckEntity.Find(sourceId);
        Vector3 d = source != null ? Flat(a.position - source.transform.position) : Flat(UnityEngine.Random.onUnitSphere);
        if (d.sqrMagnitude < 0.01f) d = Flat(UnityEngine.Random.onUnitSphere);
        return d.normalized;
    }

    // Whole / hurt (1-3 legs lost) / dying (HP under 20% or 4+ legs lost): picks the animation set;
    // a hurt ant limps with the cripple walk of the legs it lost (if its model has them).
    void UpdateCondition(Ant a)
    {
        int legs = a.limbs != null ? a.limbs.LegsLost : 0;
        int c = a.health <= a.maxHealth * 0.2f || legs >= 4 ? 2 : legs >= 1 ? 1 : 0;
        int cripple = c == 1 && a.role.nativeCrippleSpeed > 0f ? a.limbs.CrippleWalk() : 0;
        if (c == a.condition && cripple == a.cripple) return;
        a.condition = c;
        a.cripple = cripple;
        a.animState = -1;
        if (c > 0 && a.carrying) DropLootNow(a);
    }

    public float GroundHeight(Vector3 pos)
    {
        if (TestPolygon.Contains(pos)) return TestPolygon.Height;   // ants fight on the slab, not on the terrain 600 m below
        return terrain != null ? terrain.SampleHeight(pos) + terrain.transform.position.y : 0f;
    }

    public Vector3 GroundNormal(Vector3 pos)
    {
        if (terrain == null || TestPolygon.Contains(pos)) return Vector3.up;
        Vector3 local = pos - terrain.transform.position;
        Vector3 size = terrain.terrainData.size;
        return terrain.terrainData.GetInterpolatedNormal(local.x / size.x, local.z / size.z);
    }

    // ---------- Group API used by AnthillSystem ----------

    public Ant SpawnForGroup(Vector3 pos, AntGroup group, Vector3 offset, AntRoleType role, AntVariant variant = AntVariant.None, int giantRoll = -1)
    {
        // Soldiers of an abomination hive are giants; the other special soldiers (hopper, exploding
        // ant, leafcutter, burrower) are counted as soldiers by their group.
        // Hive population: giants are only settings.hiveGiantShare of the whole group (workers + soldiers), the other soldiers are ordinary.
        if (group.giants && role == AntRoleType.Soldier && GiantRole(group.giantKind) != null && (giantRoll >= 0 ? giantRoll == 1 : rng.NextDouble() < HiveGiantChance(group)))
            role = AntRole.GiantType(group.giantKind);
        else if (role == AntRoleType.Soldier && variant != AntVariant.None)
        {
            var special = variant == AntVariant.Hopper ? AntRoleType.Hopper : variant == AntVariant.Exploder ? AntRoleType.Exploder
                : variant == AntVariant.Leafcutter ? AntRoleType.Leafcutter : variant == AntVariant.Burrower ? AntRoleType.Burrower
                : variant == AntVariant.Shield ? AntRoleType.Shield : variant == AntVariant.Light ? AntRoleType.Light : AntRoleType.Spitter;
            if ((int)special < roles.Length && roles[(int)special] != null) role = special;
        }
        Ant a = Spawn(pos, roles[(int)role]);
        if (role != AntRoleType.Queen) SetTier(a, group.tier);
        AssignGroup(a, group, offset);
        ApplyElite(a, group);
        return a;
    }

    // Chance that a soldier of a giant group is a giant, so that giants end up as hiveGiantShare of its population.
    public bool RollHiveGiant(AntGroup g) => rng.NextDouble() < HiveGiantChance(g);

    public float HiveGiantChance(AntGroup g) => g.allGiants ? 1f : g.Soldiers <= 0 ? 0f : Mathf.Clamp01(settings.hiveGiantShare * g.Population / g.Soldiers);

    // Base HP of a role; giants are scaled by settings.giantHealthMult.
    float RoleHealth(AntRole role) => role.IsGiant && settings != null ? role.health * settings.giantHealthMult : role.health;

    // Evolution: health and damage multiplier and the model's colour (queens only get the colour).
    void SetTier(Ant a, int tier)
    {
        a.tier = tier;
        if (a.Role != AntRoleType.Queen)
        {
            a.maxHealth = RoleHealth(a.role) * Evolution.HpMult(tier);
            a.health = a.maxHealth;
        }
        ApplyTint(a);
    }

    // Queens are not listed in group.ants (the group tracks its queenAnt).
    public void AssignGroup(Ant a, AntGroup group, Vector3 offset)
    {
        if (a.group != null) a.group.ants.Remove(a);
        a.group = group;
        a.offset = offset;
        a.wanderTimer = 0f;
        if (a.Role != AntRoleType.Queen) group.ants.Add(a);
    }

    // Returns the ant to the pool without touching its group's population (it goes back to
    // being "just a number" in the anthill/squad).
    public void Despawn(Ant a) => Kill(a, false, 0);

    // Removes the test dummy ants (DebugOptions.SpawnDummyAnt).
    public void RemoveDummyAnts()
    {
        for (int i = alive.Count - 1; i >= 0; i--)
            if (alive[i].dummy) Despawn(alive[i]);
    }

    // The ant's group is gone (e.g. anthill destroyed): it keeps attacking on its own.
    public void MakeFeral(Ant a)
    {
        if (!a.alive || a.feral) return;
        ShieldRelease(a);
        if (a.group != null) a.group.ants.Remove(a);
        a.group = null;
        a.feral = true;
        FeralCount++;
    }

    // Debug: a loose ant (no group, not feral) — it just wanders.
    public Ant DebugSpawn(AntRoleType role, Vector3 pos) => Spawn(pos, roles[(int)role]);

    // ---------- Pool ----------

    Ant Spawn(Vector3 pos, AntRole role)
    {
        Ant a = pool.Count > 0 ? pool.Pop() : new Ant { owner = this };
        a.role = role;
        a.discCracked = false;
        a.discBroken = false;
        a.discHits = 0;
        a.shieldSlot = null;
        a.shieldPhase = 0;
        AttachVisual(a);
        a.lastGait = a.lastMoveSpeed = -1f;
        pos.y = GroundHeight(pos);
        a.id = EntityIds.Next();
        a.position = pos;
        a.velocity = Vector3.zero;
        a.heading = Quaternion.Euler(0f, Range(0f, 360f), 0f) * Vector3.forward;
        a.up = GroundNormal(pos);
        a.speed = 0f;
        a.moveSpeed = 0f;
        a.angularSpeed = 0f;
        a.wanderTarget = pos;
        a.wanderTimer = Range(0f, 3f);
        a.maxHealth = RoleHealth(role);
        a.health = a.maxHealth;
        a.tier = 0;
        a.biteTimer = 0f;
        a.actionTimer = 0f;
        a.flashTimer = 0f;
        a.rammedTimer = 0f;
        a.emergeTimer = 0f;
        a.yOffset = 0f;
        a.feral = false;
        a.queenGuard = false;
        a.dummy = false;
        a.boss = null;
        a.escort = false;
        a.guard = null;
        a.frozen = false;
        a.group = null;
        a.alive = true;
        a.affixes = EliteAffix.None;
        a.eliteName = null;
        a.eliteBlock = null;
        a.eliteScale = 1f;
        a.neoBlinks = 0;
        a.neoReadyAt = 0f;
        a.lastDamaged = -100f;
        a.blockSlot = -1;
        a.blockTruck = a.chaseTruck = null;
        a.blockBanUntil = a.giveUpUntil = 0f;
        a.workerCommitUntil = 0f;
        a.chaseDist = 999f;
        a.chaseSampleTime = a.futileTime = 0f;
        a.regenTick = 0f;
        a.regenPool = -1f;
        a.regenCooldownUntil = 0f;
        a.poisonStacks = a.fireStacks = 0;
        a.poisonUntil = a.fireUntil = a.dotTick = 0f;
        a.dotSource = 0;
        a.stunUntil = a.slowUntil = 0f;
        a.shove = Vector3.zero;
        a.bleedUntil = a.dazeUntil = a.bleedTick = 0f;
        a.bleedSource = 0;
        a.fireStackDps = AmmoInfo.FireDps;
        a.poisonStackDps = AmmoInfo.PoisonDps;
        a.buff = 1f;
        a.shellHp = a.shellMax = 0f;
        a.fuseTimer = 0f;
        a.fuseLit = a.fuseFlash = false;
        a.suicide = false;
        a.manualLoot = false;
        a.stolen = 0;
        a.thiefLoot = null;
        a.burrow = 0;
        a.inside = false;
        a.healTick = 0f;
        a.burrowTimer = a.puffTimer = 0f;
        a.burrowCooldown = Range(1f, 4f);
        if (role.type == AntRoleType.Burrower) a.eliteBlock = burrowerBlock;
        a.spitCooldown = Range(0.5f, 2.5f);
        a.spitWindup = 0f;
        if (role.type == AntRoleType.Spitter) a.eliteBlock = spitterBlock;
        if (role.type == AntRoleType.Exploder) a.eliteBlock = exploderBlock;
        if (role.type == AntRoleType.Leafcutter)
        {
            a.eliteBlock = leafBlock;
            if (!a.cube)
            {
                a.eliteScale = 1.15f;
                a.visual.transform.localScale *= a.eliteScale;
            }
        }
        a.animState = -1;
        a.condition = 0;
        a.cripple = 0;
        a.severCooldown = 0f;
        a.carrying = a.carryReady = false;
        a.carryStep = 0;
        a.carryLock = 0f;
        a.jumpPhase = 0;
        a.jumpCooldown = Range(0f, 2f);
        a.emergePath = null;
        if (a.limbs != null) a.limbs.ResetLimbs();
        PlaceVisual(a, 1f);
        a.visual.SetActive(true);
        ApplyTint(a);
        if (a.animator != null)
        {
            a.animator.Rebind();
            a.lastGait = a.lastMoveSpeed = -1f;
            // Desynchronize the idle / walk cycles of ants spawned together.
            a.animator.Play(LocomotionHash, 0, Range(0f, 1f));
            a.animator.SetFloat(GaitParam, 0f);
            a.animState = StateLoco;
        }
        a.index = alive.Count;
        alive.Add(a);
        WorldActions.Register(a);
        return a;
    }

    // killed: really died (population loss, AntKilled with the killer's id, corpse). Otherwise
    // the ant is only despawned back into its group's numbers.
    static readonly Unity.Profiling.ProfilerMarker MkKill = new Unity.Profiling.ProfilerMarker("Ant.Kill");
    void Kill(Ant a, bool killed, int sourceId)
    {
        if (!a.alive) return;
        using (MkKill.Auto()) KillImpl(a, killed, sourceId);
    }

    void KillImpl(Ant a, bool killed, int sourceId)
    {
        a.alive = false;
        Sfx.Stop(a.chatterSound);
        a.chatterSound = -1;
        a.shieldPhase = 0;
        a.shieldSlot = null;
        WorldActions.Unregister(a.id);

        int last = alive.Count - 1;
        Ant moved = alive[last];
        alive[a.index] = moved;
        moved.index = a.index;
        alive.RemoveAt(last);

        if (a.group != null)
        {
            var g = a.group;
            g.ants.Remove(a);
            a.group = null;
            if (a.Role == AntRoleType.Queen)
            {
                if (g.queenAnt == a) g.queenAnt = null;
                if (killed) g.system.OnQueenKilled(g, sourceId);
                else g.queenHealth = a.health;
            }
            else if (killed)
            {
                g.OnKilled(a.Role);
                if (g.Population <= 0 && (g is Raid || g is Forager)) GroupWiped?.Invoke(g, sourceId);
                if (a.role.type == AntRoleType.Shield && g is Anthill shieldHome) shieldHome.shieldLost++;
                else if (a.role.type == AntRoleType.Shield && g is Raid shieldRaid && shieldRaid.shields > 0) shieldRaid.shields--;
            }
            else
            {
                g.StoreAnt(a);
            }
        }
        if (a.affixes != EliteAffix.None)
        {
            EliteCount--;
            if (killed) OnEliteKilled(a);
        }
        if (a.feral)
        {
            a.feral = false;
            FeralCount--;
        }

        if (killed) Blood.Pool(a.position, a.role.type == AntRoleType.Queen || a.role.IsGiant ? 3f : a.role.type == AntRoleType.Soldier ? 1.3f : 1f);
        if (killed)
        {
            bool big = a.role.IsGiant || a.Role == AntRoleType.Queen;
            Sfx.Id death = a.Role == AntRoleType.Queen ? Sfx.Id.QueenDeath
                : a.role.IsGiant ? Sfx.Id.DeathGiga
                : a.role.type == AntRoleType.Soldier || a.role.type == AntRoleType.Shield ? Sfx.Id.DeathMid
                : Sfx.Id.AntDeath;
            Sfx.Play(death, a.position);
            // Run over or blown up: a wet splash on top of the death cry.
            if (ExplosiveDamage || ramKill) Sfx.Play(big ? Sfx.Id.SplashBig : Sfx.Id.SplashSmall, a.position);
        }
        if (killed && maxCorpses > 0 && !a.role.isBoss)
        {
            AddCorpse(a);
        }
        else
        {
            ReleaseVisual(a);
            pool.Push(a);
        }
        if (killed) AntKilled?.Invoke(a, sourceId);
    }

    int VisualKey(AntRole role, bool cube, bool rigged = false) => (int)role.type * 2 + (cube ? 1 : 0) + (rigged ? 32 : 0);

    void AttachVisual(Ant a)
    {
        if (a.role.isBoss) { AttachBossVisual(a); return; }
        bool cube = cubesMode || a.role.prefab == null;
        int key = VisualKey(a.role, cube);
        GameObject go = null;
        if (visualPool.TryGetValue(key, out var stack) && stack.Count > 0) go = stack.Pop();
        if (go == null) go = cube ? CreateCube(a.role) : CreateModel(a.role);
        a.visual = go;
        a.transform = go.transform;
        a.cube = cube;
        a.animator = cube ? null : go.GetComponent<Animator>();
        a.limbs = cube ? null : go.GetComponent<AntLimbRig>();
        if (a.animator != null) a.animator.enabled = true;
        a.animFar = false;
        a.animPending = 0f;
        a.renderers = cube ? new[] { go.GetComponentInChildren<Renderer>() } : go.GetComponentsInChildren<Renderer>(true);
        if (cube) a.renderers[0].sharedMaterial = cubeMaterials[(int)a.Role];
        else if (a.role.type == AntRoleType.Shield) SetDisc(a, a.discCracked);
    }

    void ReleaseVisual(Ant a)
    {
        if (a.visual == null) return;
        if (a.role.isBoss) { Destroy(a.visual); a.visual = null; a.transform = null; a.renderers = null; return; }
        BossGuardLook.Detach(a);
        if (a.carrying) DropLootNow(a);
        if (a.thiefLoot != null)
        {
            ReturnLoot(a.lootKind, a.thiefLoot);
            a.thiefLoot = null;
        }
        foreach (var r in a.renderers) if (!a.cube) r.SetPropertyBlock(null);
        if (a.eliteScale != 1f) a.visual.transform.localScale /= a.eliteScale;
        a.visual.SetActive(false);
        int key = VisualKey(a.role, a.cube, a.rigged);
        if (!visualPool.TryGetValue(key, out var stack)) visualPool[key] = stack = new Stack<GameObject>();
        stack.Push(a.visual);
        a.visual = null;
        a.transform = null;
        a.animator = null;
        a.limbs = null;
        a.rigged = false;
    }

    // Debug switch "ants as cubes": replace the visuals of everything on the map.
    void SwapVisuals(bool cubes)
    {
        cubesMode = cubes;
        for (int i = corpses.Count - 1; i >= 0; i--) ReleaseCorpse(i);
        foreach (var a in alive)
        {
            ReleaseVisual(a);
            AttachVisual(a);
            a.animState = -1;
            PlaceVisual(a, 1f);
            a.visual.SetActive(!a.inside);
            ApplyTint(a);
            if (a.animator != null)
            {
                a.animator.Rebind();
                a.lastGait = a.lastMoveSpeed = -1f;
                a.animator.Play(LocomotionHash, 0, Range(0f, 1f));
                a.animState = StateLoco;
            }
        }
    }

    // Size on top of the role scale (elites, the queen growing with her hill). Kept through visual swaps and pooling via eliteScale.
    public void SetSizeScale(Ant a, float s)
    {
        if (Mathf.Approximately(a.eliteScale, s)) return;
        if (a.visual != null) a.visual.transform.localScale *= s / a.eliteScale;
        a.eliteScale = s;
    }

    GameObject CreateModel(AntRole role, bool rigged = false)
    {
        var go = Instantiate(rigged ? role.rigPrefab : role.prefab, antRoot);        go.name = "Ant_" + role.type;
        go.transform.localScale = Vector3.one * role.scale;
        var animator = go.GetComponent<Animator>();
        if (animator != null) animator.keepAnimatorStateOnDisable = true;
        var rig = go.GetComponent<AntLimbRig>();
        if (rig != null && role.limbsPrefab != null) rig.limbsPrefab = role.limbsPrefab;
        ApplyLodTransitions(go.GetComponent<LODGroup>());
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            // The scene has no light probe groups, so per-object probes are just the ambient probe; the GPU resident drawer still
            // spends a job per instance interpolating them (~4 ms with 600 ants and the firing effects).
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }
        return go;
    }

    // LOD0/1/2 of the model (LODGroup made by the importer from the *_LOD<n> meshes) with the
    // transitions from lodTransitions.
    void ApplyLodTransitions(LODGroup group)
    {
        if (group == null) return;
        var lods = group.GetLODs();
        for (int i = 0; i < lods.Length && i < lodTransitions.Length; i++) lods[i].screenRelativeTransitionHeight = lodTransitions[i];
        // Transitions must decrease.
        // The last transition is where the ant stops being drawn: scaled by the view distance setting.
        if (lods.Length > 0) lods[lods.Length - 1].screenRelativeTransitionHeight /= lodViewScale;
        for (int i = 1; i < lods.Length; i++)
            lods[i].screenRelativeTransitionHeight = Mathf.Min(lods[i].screenRelativeTransitionHeight, lods[i - 1].screenRelativeTransitionHeight * 0.99f);
        group.SetLODs(lods);
    }

    float lodViewScale = 1f;
    static readonly float[] QueenSpillGaps = { 0.4f, 0.5f, 0.65f, 0.8f };

    // Re-applies the cull distance to every ant model (pooled ones included) when the setting changes.
    void RefreshViewDistance()
    {
        float s = GameSettings.AntViewScale;
        if (Mathf.Approximately(s, lodViewScale)) return;
        lodViewScale = s;
        if (antRoot == null) return;
        foreach (var g in antRoot.GetComponentsInChildren<LODGroup>(true)) ApplyLodTransitions(g);
    }

    GameObject CreateCube(AntRole role)
    {
        var root = new GameObject("AntCube_" + role.type).transform;
        root.SetParent(antRoot, false);
        var go = Ps1Style.Primitive(PrimitiveType.Cube);
        go.name = "Body";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root, false);
        // Roughly the body (without the legs).
        Vector3 size = new Vector3(role.modelSize.x * 0.35f, role.modelSize.y * 0.55f, role.modelSize.z * 0.75f) * role.scale;
        go.transform.localScale = size;
        go.transform.localPosition = Vector3.up * role.CenterHeight;
        var r = go.GetComponent<Renderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        return root.gameObject;
    }

    // Removes every ant and corpse (new world in the same scene).
    public void ClearAll()
    {
        for (int i = alive.Count - 1; i >= 0; i--) Kill(alive[i], false, 0);
        for (int i = corpses.Count - 1; i >= 0; i--) ReleaseCorpse(i);
        GibPool.Clear();
        ClearLootPiles();
    }

    // ---------- Spatial grid ----------

    void RebuildGrid()
    {
        for (int i = 0; i < usedCells.Count; i++) grid[usedCells[i]].Clear();
        usedCells.Clear();
        bigAnts.Clear();

        for (int i = 0; i < alive.Count; i++)
        {
            Ant a = alive[i];
            if (a.Hidden) continue;
            if (a.Radius > CellSize) bigAnts.Add(a);
            long key = Key(Cell(a.position.x), Cell(a.position.z));
            if (!grid.TryGetValue(key, out var list))
            {
                list = new List<Ant>(4);
                grid.Add(key, list);
            }
            if (list.Count == 0) usedCells.Add(key);
            list.Add(a);
        }
    }

    static int Cell(float v) => Mathf.FloorToInt(v / CellSize);
    static long Key(int x, int z) => ((long)x << 32) | (uint)z;
}
