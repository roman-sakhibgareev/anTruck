using System.Collections.Generic;
using UnityEngine;

// Limb loss of one ant visual (pooled with it). The adult models are imported with Optimize
// Game Objects, only the limb bones (and Carry_Socket) stay exposed (AntModelPostprocessor).
// Sever("Leg_L2") hides the bone (scale ~0, re-applied in LateUpdate because the Animator
// rewrites it) and throws a physical copy of that limb (mesh from the model's *_Limbs.fbx)
// that tumbles over the ground and shrinks away. Limbs: Leg_L1..3, Leg_R1..3, Antenna_L/R,
// Mandible_L/R, Gaster. Legs lost drive the hurt / dying animation sets (AntManager).
[DisallowMultipleComponent]
public class AntLimbRig : MonoBehaviour
{
    public GameObject limbsPrefab;
    // The limb drops off with a little push, it does not fly away.
    public float impulse = 0.5f, torque = 0.8f, upward = 0.25f;

    static readonly string[] LimbNames =
    {
        "Leg_L1", "Leg_L2", "Leg_L3", "Leg_R1", "Leg_R2", "Leg_R3",
        "Antenna_L", "Antenna_R", "Mandible_L", "Mandible_R", "Gaster",
    };
    static readonly string[] BoneNames =
    {
        "Leg_L1_Femur", "Leg_L2_Femur", "Leg_L3_Femur", "Leg_R1_Femur", "Leg_R2_Femur", "Leg_R3_Femur",
        "Antenna_L_1", "Antenna_R_1", "Mandible_L", "Mandible_R", "Gaster",
    };

    class Limb
    {
        public string name;
        public Transform bone, gib;
        public Matrix4x4 restInv;      // model space rest pose of the bone, inverted
        public bool severed;
    }

    readonly Limb[] limbs = new Limb[LimbNames.Length];
    readonly List<int> remaining = new List<int>(LimbNames.Length);
    bool built;
    int severedCount;

    // Giants only (created on first use): body chunks that fall off with HP, GiantBodyParts.cs.
    GiantBodyParts bodyParts;
    public GiantBodyParts BodyParts => bodyParts != null ? bodyParts : (bodyParts = gameObject.AddComponent<GiantBodyParts>());

    public int LegsLost { get; private set; }
    public int SeveredCount => severedCount;
    public static int LimbTotal => LimbNames.Length;
    public Transform CarrySocket { get; private set; }

    void Awake() => Build();

    void Build()
    {
        if (built) return;
        built = true;
        var byName = new Dictionary<string, Transform>();
        foreach (var t in GetComponentsInChildren<Transform>(true)) byName[t.name] = t;
        byName.TryGetValue("Carry_Socket", out var socket);
        CarrySocket = socket;

        var gibs = new Dictionary<string, Transform>();
        if (limbsPrefab != null)
            foreach (var t in limbsPrefab.GetComponentsInChildren<Transform>(true))
            {
                int k = t.name.IndexOf("_Limb_");
                if (k > 0) gibs[t.name.Substring(k + 6)] = t;
            }
        Matrix4x4 toRoot = transform.worldToLocalMatrix;
        Anchor(byName, "Head", toRoot, out headBone, out headRestInv);
        if (headBone == null) Anchor(byName, "Carry_Socket", toRoot, out headBone, out headRestInv);
        Anchor(byName, "Gaster", toRoot, out gasterBone, out gasterRestInv);
        for (int i = 0; i < limbs.Length; i++)
        {
            var l = new Limb { name = LimbNames[i] };
            if (byName.TryGetValue(BoneNames[i], out l.bone)) l.restInv = (toRoot * l.bone.localToWorldMatrix).inverse;
            gibs.TryGetValue(LimbNames[i], out l.gib);
            limbs[i] = l;
        }
        ResetLimbs();
    }

    // Bones that extras can ride (boss guard parts): the head (Carry_Socket on the optimized model) and the gaster, with the
    // inverse of their rest pose in the visual root's space (Build runs before the Animator first poses the model).
    Transform headBone, gasterBone;
    Matrix4x4 headRestInv, gasterRestInv;

    static void Anchor(Dictionary<string, Transform> byName, string name, Matrix4x4 toRoot, out Transform bone, out Matrix4x4 restInv)
    {
        restInv = Matrix4x4.identity;
        if (byName.TryGetValue(name, out bone)) restInv = (toRoot * bone.localToWorldMatrix).inverse;
    }

    public bool TryAnchor(bool head, out Transform bone, out Matrix4x4 restInv)
    {
        if (!built) Build();
        bone = head ? headBone : gasterBone;
        restInv = head ? headRestInv : gasterRestInv;
        return bone != null;
    }

    // A pooled ant starts whole again.
    public void ResetLimbs()
    {
        if (!built) { Build(); return; }
        remaining.Clear();
        for (int i = 0; i < limbs.Length; i++)
        {
            var l = limbs[i];
            if (l.severed && l.bone != null) l.bone.localScale = Vector3.one;
            l.severed = false;
            if (l.bone != null) remaining.Add(i);
        }
        LegsLost = 0;
        severedCount = 0;
        if (bodyParts != null) bodyParts.Restore();
    }

    public bool HasLimbs => remaining.Count > 0;

    public bool IsSevered(string limb)
    {
        for (int i = 0; i < limbs.Length; i++)
            if (limbs[i].name == limb) return limbs[i].severed;
        return false;
    }

    public bool Sever(string limb, Vector3 hitDir)
    {
        for (int i = 0; i < limbs.Length; i++)
            if (limbs[i].name == limb) return Sever(i, hitDir);
        return false;
    }

    bool Sever(int index, Vector3 hitDir, float power = 1f, float up = -1f, bool trail = false)
    {
        var l = limbs[index];
        if (l.severed || l.bone == null) return false;
        l.severed = true;
        remaining.Remove(index);
        severedCount++;
        if (l.name.StartsWith("Leg")) LegsLost++;
        if (l.gib != null) GibPool.Throw(this, l.gib, l.bone, l.restInv, hitDir, impulse * power, torque * power, up >= 0f ? up : upward, trail);
        return true;
    }

    // Blast: up to 'max' remaining limbs fly off, each in its own direction. 'power' 0..1 (AntManager.BlastPower):
    // a weak blast pops them out in every direction with a small push, a strong one hurls them away from the centre.
    public void Explode(Vector3 away, int max, float power = 1f)
    {
        float awayBias = Mathf.Lerp(0.15f, 1f, power);
        float push = Mathf.Lerp(0.35f, 1f, power);
        for (int n = 0; n < max && remaining.Count > 0; n++)
        {
            int index = remaining[Random.Range(0, remaining.Count)];
            Vector3 dir = (away * awayBias + Random.onUnitSphere * 0.9f).normalized;
            Sever(index, dir, Random.Range(2.2f, 4.5f) * push, Random.Range(0.6f, 1.4f) * Mathf.Lerp(0.7f, 1f, power), true);
        }
    }

    // The cripple walk that fits the legs lost: 1 Crawl_NoLeg_L, 2 Crawl_NoLeg_R, 3 Crawl_NoFront,
    // 4 Crawl_NoHind, 0 none (no leg lost). Both front / both hind legs gone win; else the side
    // with more legs lost; a tie: front / hind by which pair is hit.
    public int CrippleWalk()
    {
        if (LegsLost == 0) return 0;
        bool l1 = limbs[0].severed, l2 = limbs[1].severed, l3 = limbs[2].severed;
        bool r1 = limbs[3].severed, r2 = limbs[4].severed, r3 = limbs[5].severed;
        if (l1 && r1) return 3;
        if (l3 && r3) return 4;
        int left = (l1 ? 1 : 0) + (l2 ? 1 : 0) + (l3 ? 1 : 0), right = (r1 ? 1 : 0) + (r2 ? 1 : 0) + (r3 ? 1 : 0);
        if (left != right) return left > right ? 1 : 2;
        return l1 || r1 ? 3 : l3 || r3 ? 4 : 1;
    }

    // Cuts a random remaining limb: legs most likely, then the mandibles / antennae, the
    // gaster rarely. Returns the cut limb or null. 'keepLastLeg': the last leg stays (an ant only loses every leg,
    // and with them the ability to move, once it is nearly dead; AntManager.LoseLimbs).
    public string SeverRandom(Vector3 hitDir, bool keepLastLeg = false)
    {
        if (remaining.Count == 0) return null;
        bool spareLeg = keepLastLeg && LegsLost >= 5;
        float total = 0f;
        foreach (int i in remaining) if (!(spareLeg && i < 6)) total += Weight(i);
        if (total <= 0f) return null;
        float pick = Random.value * total;
        int chosen = -1;
        foreach (int i in remaining)
        {
            if (spareLeg && i < 6) continue;
            chosen = i;
            pick -= Weight(i);
            if (pick <= 0f) break;
        }
        Sever(chosen, hitDir);
        return limbs[chosen].name;
    }

    static float Weight(int i) => i < 6 ? 3f : i == 10 ? 0.4f : 1f;

    // Model space → world for a bone of this ant, from the rest pose to the current one.
    internal Matrix4x4 SkinMatrix(Transform bone, Matrix4x4 restInv)
        => transform.localToWorldMatrix * ((transform.worldToLocalMatrix * bone.localToWorldMatrix) * restInv);

    void LateUpdate()
    {
        // The Animator rewrites the scale of the exposed bones every frame.
        if (severedCount == 0) return;
        for (int i = 0; i < limbs.Length; i++)
            if (limbs[i].severed) limbs[i].bone.localScale = Vector3.one * 0.001f;
    }
}

// Flying limbs: pooled rigidbodies on their own layer, collide with ground and scenery only.
// At most 'Max' at once (the oldest is recycled), each shrinks away after its lifetime.
public class GibPool : MonoBehaviour
{
    public const int Layer = 29;
    public static int Max = 160;
    public static float Lifetime = 14f, ShrinkTime = 1.5f;

    static GibPool instance;
    static PhysicsMaterial material;
    // True when most of the pool is in use: callers throw fewer pieces.
    public static bool Crowded => instance != null && instance.active.Count > Max * 3 / 4;
    readonly Queue<Gib> active = new Queue<Gib>();
    readonly Stack<Gib> free = new Stack<Gib>();

    class Gib
    {
        public GameObject go;
        public Transform tf;
        public Rigidbody body;
        public BoxCollider box;
        public MeshFilter filter;
        public MeshRenderer renderer;
        public float age;
        public Vector3 scale;
        public float trail;   // seconds of blood trail left (blast-thrown limbs), 0 = none
        public float nextDrop;
    }

    // Blood trail behind a blast-thrown limb: one drop every TrailStep s while it flies faster than TrailMinSpeed.
    public static float TrailTime = 1.4f;
    const float TrailStep = 0.045f, TrailMinSpeed = 2.5f;

    static GibPool Instance
    {
        get
        {
            if (instance == null)
            {
                instance = new GameObject("Gibs").AddComponent<GibPool>();
                Physics.IgnoreLayerCollision(Layer, Layer, true);
                material = new PhysicsMaterial("Gib") { bounciness = 0.25f, dynamicFriction = 0.7f, staticFriction = 0.8f };
            }
            return instance;
        }
    }

    public static void Clear()
    {
        if (instance == null) return;
        while (instance.active.Count > 0) instance.Recycle(instance.active.Dequeue());
    }

    static readonly Unity.Profiling.ProfilerMarker MkThrow = new Unity.Profiling.ProfilerMarker("Fx.GibThrow");
    public static int ActiveCount => instance != null ? instance.active.Count : 0;
    internal static void Throw(AntLimbRig rig, Transform gibSource, Transform bone, Matrix4x4 restInv, Vector3 dir, float impulse, float torque, float upward, bool trail = false)
    {
        using (MkThrow.Auto()) Instance.Spawn(rig, gibSource, bone, restInv, dir, impulse, torque, upward, trail);
    }

    void Spawn(AntLimbRig rig, Transform src, Transform bone, Matrix4x4 restInv, Vector3 dir, float impulse, float torque, float upward, bool trail)
    {
        var srcFilter = src.GetComponentInChildren<MeshFilter>();
        var srcRenderer = src.GetComponentInChildren<MeshRenderer>();
        if (srcFilter == null || srcRenderer == null) return;

        Gib g;
        if (active.Count >= Max) g = active.Dequeue();
        else if (free.Count > 0) g = free.Pop();
        else g = Create();

        Matrix4x4 w = rig.SkinMatrix(bone, restInv);
        g.tf.SetPositionAndRotation(w.MultiplyPoint3x4(src.localPosition), w.rotation * src.localRotation);
        g.scale = rig.transform.lossyScale;
        g.tf.localScale = g.scale;
        g.filter.sharedMesh = srcFilter.sharedMesh;
        g.renderer.sharedMaterials = srcRenderer.sharedMaterials;
        var b = srcFilter.sharedMesh.bounds;
        g.box.center = b.center;
        g.box.size = Vector3.Max(b.size, Vector3.one * 0.04f);
        g.body.mass = 0.05f;
        g.go.SetActive(true);
        IgnoreTrucks(g.box);
        g.age = 0f;
        g.body.linearVelocity = Vector3.zero;
        g.body.angularVelocity = Vector3.zero;
        if (dir.sqrMagnitude < 1e-4f) dir = Random.onUnitSphere;
        Vector3 d = (dir.normalized + Vector3.up * upward).normalized;
        g.body.AddForce(d * impulse * Random.Range(0.7f, 1.4f), ForceMode.Impulse);
        g.body.AddTorque(Random.onUnitSphere * torque, ForceMode.Impulse);
        g.trail = trail ? TrailTime : 0f;
        g.nextDrop = 0f;
        active.Enqueue(g);
    }

    // A free-standing piece of debris (truck scrap panels, TRUCK_DAMAGE.md): any mesh, pooled and faded like the limbs.
    public static void ThrowPiece(Mesh mesh, Material[] mats, Vector3 pos, Quaternion rot, Vector3 scale, Vector3 dir, float impulse, float torque, float mass, bool trail = false)
        => Instance.SpawnPiece(mesh, mats, pos, rot, scale, dir, impulse, torque, mass, trail);

    void SpawnPiece(Mesh mesh, Material[] mats, Vector3 pos, Quaternion rot, Vector3 scale, Vector3 dir, float impulse, float torque, float mass, bool trail)
    {
        if (mesh == null) return;
        Gib g;
        if (active.Count >= Max) g = active.Dequeue();
        else if (free.Count > 0) g = free.Pop();
        else g = Create();

        g.tf.SetPositionAndRotation(pos, rot);
        g.scale = scale;
        g.tf.localScale = scale;
        g.filter.sharedMesh = mesh;
        g.renderer.sharedMaterials = mats;
        var b = mesh.bounds;
        g.box.center = b.center;
        g.box.size = Vector3.Max(b.size, Vector3.one * 0.04f);
        g.body.mass = mass;
        g.go.SetActive(true);
        IgnoreTrucks(g.box);
        g.age = 0f;
        g.body.linearVelocity = Vector3.zero;
        g.body.angularVelocity = Vector3.zero;
        g.body.AddForce(dir.normalized * impulse * Random.Range(0.8f, 1.3f), ForceMode.Impulse);
        g.body.AddTorque(Random.onUnitSphere * torque, ForceMode.Impulse);
        g.trail = trail ? TrailTime : 0f;
        g.nextDrop = 0f;
        active.Enqueue(g);
    }

    // Trucks share the default layer with the terrain, so layers can't separate them: the
    // gib's collider ignores each truck collider instead (list refreshed once a second).
    readonly List<Collider> truckColliders = new List<Collider>();
    readonly List<Collider> scratch = new List<Collider>();
    float truckRefresh = -10f;

    void IgnoreTrucks(Collider c)
    {
        if (Time.time - truckRefresh > 1f)
        {
            truckRefresh = Time.time;
            truckColliders.Clear();
            foreach (var t in TruckEntity.All)
            {
                if (t == null) continue;
                t.GetComponentsInChildren(true, scratch);
                truckColliders.AddRange(scratch);
            }
        }
        foreach (var tc in truckColliders)
            if (tc != null) Physics.IgnoreCollision(c, tc, true);
    }

    Gib Create()
    {
        var go = new GameObject("Gib") { layer = Layer };
        go.transform.SetParent(transform, false);
        var g = new Gib { go = go, tf = go.transform };
        g.filter = go.AddComponent<MeshFilter>();
        g.renderer = go.AddComponent<MeshRenderer>();
        // Up to 160 tumbling limbs: no shadow casting and no light-probe sampling (both are per-object, per-frame work).
        g.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        g.renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        g.renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        g.body = go.AddComponent<Rigidbody>();
        g.body.mass = 0.05f;
        g.body.linearDamping = 0.1f;
        g.body.angularDamping = 0.2f;
        g.body.collisionDetectionMode = CollisionDetectionMode.Continuous;
        g.box = go.AddComponent<BoxCollider>();
        g.box.sharedMaterial = material;
        return g;
    }

    void Recycle(Gib g)
    {
        g.go.SetActive(false);
        free.Push(g);
    }

    void Update()
    {
        int n = active.Count;
        float dt = Time.deltaTime;
        for (int i = 0; i < n; i++)
        {
            var g = active.Dequeue();
            g.age += dt;
            if (g.trail > 0f)
            {
                g.trail -= dt;
                if (g.age >= g.nextDrop)
                {
                    g.nextDrop = g.age + TrailStep;
                    Vector3 v = g.body.linearVelocity;
                    if (v.sqrMagnitude > TrailMinSpeed * TrailMinSpeed) Blood.Trail(g.tf.position, v);
                    else if (g.age > 0.3f) g.trail = 0f;   // landed: the trail ends
                }
            }
            if (g.age > Lifetime)
            {
                float k = 1f - (g.age - Lifetime) / ShrinkTime;
                if (k <= 0f) { Recycle(g); continue; }
                g.tf.localScale = g.scale * k;
            }
            active.Enqueue(g);
        }
    }
}
