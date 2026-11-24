using System.Collections.Generic;
using UnityEngine;

// Glowing biomass / XP pickups on the ground (pooled). Near a truck with room in its bed they fly
// into it (the nearest such truck); untouched pickups vanish after pickupLifetime.
// Visuals: Resources/Orbs/ORB_Bio_A..C, ORB_Xp_A..C (+ ORB_Bio_Big / ORB_Xp_Big for big amounts) from
// Blender; any missing one falls back to a procedural look (see Docs/Design/ORBS.md).
public class BiomassSystem : MonoBehaviour
{
    public EconomySettings economy;
    public Material material;
    public Color xpColor = new Color(0.25f, 0.55f, 1f);
    public Color bioColor = new Color(1f, 0.2f, 0.15f); // biomass is red, XP blue
    Material xpMaterial, bioMaterial;
    readonly Dictionary<(Material, Color), Material> tinted = new Dictionary<(Material, Color), Material>();

    class Pickup
    {
        public Transform transform;
        public Vector3 ground;      // resting spot
        public int amount;
        public bool xp;             // XP orb instead of biomass
        public float age;
        public float attractTime;
        public float phase;
        public TruckEntity collector;
        public int key;             // pool key (kind + variant)
        public bool manual;         // dropped by a rocket blast: no magnet pull, the truck must drive over it
        public string src;          // SessionLog: where the loot came from
    }

    const int Variants = 3;
    const int BigVariant = Variants;               // variant slot of the "Big" model
    const int BigAmount = 4;                       // amount at which the Big model is used

    readonly List<Pickup> active = new List<Pickup>();
    readonly Dictionary<int, Stack<Transform>> pools = new Dictionary<int, Stack<Transform>>();
    readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();
    Transform root;
    ParticleSystem bioBurst, xpBurst;
    Material trailMat;
    System.Random rng = new System.Random(3);

    // Set while a rocket blast kills ants: those orbs lie where they fell and are only taken by touching them.
    public static bool ManualDrops;
    const float ManualPickupRadius = 4f;

    public int ActiveCount => active.Count;
    public int MergedCount { get; private set; }   // orbs absorbed into others since start (stats/debug)

    // Merging: resting orbs of the same kind within MergeRadius fuse into one (summed amount) on a cheap
    // periodic grid pass; see Docs/Design/ORBS.md.
    const float MergeInterval = 0.5f;
    const float MergeRadius = 3f;
    const int MergeCap = 50;                       // max amount in one merged orb
    float mergeTimer;
    readonly Dictionary<long, List<int>> mergeGrid = new Dictionary<long, List<int>>();
    readonly Stack<List<int>> mergeListPool = new Stack<List<int>>();
    readonly List<int> mergeDead = new List<int>();
    public static bool MergeEnabled = true;

    void Awake()
    {
        // Runtime-only: orbs must never be serialized into the scene (editor tests used to leave them behind).
        // DontSave objects survive Play Mode exit (domain reload is off): remove leftovers from an earlier session, their
        // materials are destroyed and the orbs would draw magenta.
        for (var stale = GameObject.Find("BiomassPickups"); stale != null; stale = GameObject.Find("BiomassPickups")) DestroyImmediate(stale);
        root = new GameObject("BiomassPickups") { hideFlags = HideFlags.DontSave }.transform;
        bioBurst = CreateBurst("BioBurst", new Color(1f, 0.35f, 0.25f));
        xpBurst = CreateBurst("XpBurst", new Color(0.35f, 0.65f, 1f));
    }

    void OnDestroy()
    {
        if (root != null) Destroy(root.gameObject);   // DontSave: would otherwise outlive Play Mode with dead materials
        foreach (var m in tinted.Values) if (m != null) Destroy(m);
        if (xpMaterial != null) Destroy(xpMaterial);
        if (bioMaterial != null) Destroy(bioMaterial);
        if (trailMat != null) Destroy(trailMat);
    }

    public void SetSeed(int seed) => rng = new System.Random(seed ^ 0x1B10);

    static bool CanCollect(TruckEntity t, bool xp) =>
        t.IsAlive && !t.State.convoyEscaping && (xp ? t.Experience != null && t.PlayerId != 0 : t.Cargo != null && !t.Cargo.IsFull);

    // Nearest truck that can take this pickup and has it inside its (card-boosted) radius.
    TruckEntity FindCollector(Vector3 pos, bool xp, bool manual, bool magnet = false)
    {
        TruckEntity best = null;
        float bestSq = float.MaxValue;
        var all = TruckEntity.All;
        for (int i = 0; i < all.Count; i++)
        {
            var t = all[i];
            if (t.State.convoyEscaping) continue;
            if (!CanCollect(t, xp)) continue;
            float radius = magnet && t.PlayerId != 0 ? 100000f : manual ? ManualPickupRadius : economy.pickupRadius * (t.Stats != null ? t.Stats.OrbPickupRadiusMultiplier : 1f);
            if (t.Skills != null && t.Skills.MagnetActive) radius = Mathf.Max(radius, t.Skills.MagnetRadius);   // magnet pull skill
            Vector3 d = t.transform.position - pos;
            float sq = d.x * d.x + d.z * d.z;
            if (sq < radius * radius && sq < bestSq)
            {
                bestSq = sq;
                best = t;
            }
        }
        return best;
    }

    // Lifetime totals of the local player's truck (Stats screen).
    static void Track(TruckEntity truck, bool xp, int amount)
    {
        var game = GameManager.Instance;
        if (game == null || truck != game.LocalTruck || amount <= 0) return;
        if (xp) game.Stats.xpCollected += amount; else game.Stats.bioCollected += amount;
    }

    static void LogPickup(Pickup p, bool xp, int amount)
    {
        if (p.collector == null || GameManager.Instance == null || p.collector != GameManager.Instance.LocalTruck || amount <= 0) return;
        SessionLog.Event("pickup", SessionLog.At(p.ground, "kind", xp ? "xp" : "bio", "amount", amount, "src", p.src ?? "other"));
    }

    public void DropXp(Vector3 position, int amount, bool keepHeight = false) => Drop(position, amount, true, keepHeight);

    public void Drop(Vector3 position, int amount, bool xp = false, bool keepHeight = false)
    {
        if (amount <= 0) return;
        // One orb per drop, carrying the whole amount (fewer objects; size/model tier scale with the value).
        float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = Mathf.Sqrt((float)rng.NextDouble()) * 0.5f;
        Spawn(position + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d), amount, xp, keepHeight);
    }

    // Debug: scatter count single-unit orbs (half bio, half XP) 15-45 m around the truck to test merging/perf.
    public void DebugStress(TruckEntity truck, int count)
    {
        if (truck == null) return;
        for (int i = 0; i < count; i++)
        {
            float a = (float)rng.NextDouble() * 6.28f, d = 15f + (float)rng.NextDouble() * 30f;
            Spawn(truck.transform.position + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d), 1, (i & 1) == 0);
        }
    }

    public void ClearAll()
    {
        for (int i = active.Count - 1; i >= 0; i--) Release(i);
    }

    void Spawn(Vector3 position, int amount, bool xp, bool keepHeight = false)
    {
        bool big = amount >= BigAmount && GetModel(xp, BigVariant) != null;
        int variant = big ? BigVariant : rng.Next(Variants);
        int key = (xp ? 100 : 0) + variant;
        Transform t = Acquire(key, xp, variant);
        var ants = AntManager.Instance;
        if (!keepHeight) position.y = ants != null ? ants.GroundHeight(position) : position.y;
        t.position = position;
        ApplyScale(t, amount, big);
        t.gameObject.SetActive(true);
        var trail = t.GetComponent<TrailRenderer>();
        if (trail != null) { trail.Clear(); trail.emitting = false; }
        active.Add(new Pickup { transform = t, ground = position, amount = amount, xp = xp, key = key, manual = ManualDrops, src = SessionLog.TakeSource(), phase = (float)rng.NextDouble() * 6.28f });
    }

    // Visual size: old formula up to 5 units (0.53-0.85 m), then grows with log2 of the amount, capped at ~1.6 m.
    static void ApplyScale(Transform t, int amount, bool big)
    {
        float size = 0.45f + 0.08f * Mathf.Min(amount, 5);
        if (amount > 5) size += 0.2f * Mathf.Log(amount / 5f, 2f);
        size = Mathf.Min(size, 1.6f);
        t.localScale = Vector3.one * (size / (big ? 0.7f : 0.5f)); // models and fallback are ~0.5 m (Big ~0.7 m)
    }

    static long CellKey(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

    List<int> GridList()
    {
        var l = mergeListPool.Count > 0 ? mergeListPool.Pop() : new List<int>(8);
        l.Clear();
        return l;
    }

    // Fuse resting same-kind orbs that lie within MergeRadius. O(n): bucket into a grid of MergeRadius cells,
    // then each unmerged orb absorbs neighbours in the 3x3 cells (amount capped). Flying/blinking orbs are skipped.
    void MergePass()
    {
        foreach (var kv in mergeGrid) mergeListPool.Push(kv.Value);
        mergeGrid.Clear();
        float inv = 1f / MergeRadius;
        float blinkAge = economy.pickupLifetime - 11f;
        int n = active.Count;
        for (int i = 0; i < n; i++)
        {
            var p = active[i];
            if (p.collector != null || p.attractTime > 0f || p.age > blinkAge || p.amount >= MergeCap) continue;
            long k = CellKey(Mathf.FloorToInt(p.ground.x * inv), Mathf.FloorToInt(p.ground.z * inv));
            if (!mergeGrid.TryGetValue(k, out var l)) mergeGrid[k] = l = GridList();
            l.Add(i);
        }
        if (mergeGrid.Count == 0) return;

        mergeDead.Clear();
        float rsq = MergeRadius * MergeRadius;
        for (int i = 0; i < n; i++)
        {
            var a = active[i];
            if (a.amount <= 0 || a.amount >= MergeCap || a.collector != null || a.attractTime > 0f || a.age > blinkAge) continue;
            int cx = Mathf.FloorToInt(a.ground.x * inv), cz = Mathf.FloorToInt(a.ground.z * inv);
            bool absorbed = false;
            Vector3 sum = a.ground * a.amount;
            float ageSum = a.age * a.amount;
            int total = a.amount;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (!mergeGrid.TryGetValue(CellKey(cx + dx, cz + dz), out var l)) continue;
                    for (int m = 0; m < l.Count; m++)
                    {
                        int j = l[m];
                        if (j <= i) continue;
                        var b = active[j];
                        if (b.amount <= 0 || b.xp != a.xp || b.manual != a.manual || total + b.amount > MergeCap) continue;
                        Vector3 d = b.ground - a.ground;
                        if (d.x * d.x + d.z * d.z > rsq) continue;
                        total += b.amount;
                        sum += b.ground * b.amount;
                        ageSum += b.age * b.amount;
                        b.amount = 0;
                        mergeDead.Add(j);
                        absorbed = true;
                    }
                }
            if (!absorbed) continue;
            a.amount = total;
            a.ground = sum / total;
            a.age = ageSum / total;
            Retier(a);
        }
        if (mergeDead.Count == 0) return;
        MergedCount += mergeDead.Count;
        mergeDead.Sort();
        for (int m = mergeDead.Count - 1; m >= 0; m--) Release(mergeDead[m]); // descending: swap-remove stays valid
    }

    // After a merge: new rest position, size, and the Big model once the amount is large enough.
    void Retier(Pickup p)
    {
        var ants = AntManager.Instance;
        if (ants != null) p.ground.y = ants.GroundHeight(p.ground);
        bool big = p.amount >= BigAmount && GetModel(p.xp, BigVariant) != null;
        int wantKey = (p.xp ? 100 : 0) + (big ? BigVariant : p.key % 100);
        if (wantKey != p.key)
        {
            p.transform.gameObject.SetActive(false);
            pools[p.key].Push(p.transform);
            p.key = wantKey;
            p.transform = Acquire(wantKey, p.xp, wantKey % 100);
            var trail = p.transform.GetComponent<TrailRenderer>();
            if (trail != null) { trail.Clear(); trail.emitting = false; }
            p.transform.gameObject.SetActive(true);
        }
        p.transform.position = p.ground + Vector3.up * 0.6f;
        ApplyScale(p.transform, p.amount, p.key % 100 == BigVariant);
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        GigaMagnet.Tick(dt);
        bool pulling = GigaMagnet.Pulling;
        int fxBudget = 20;   // sounds + bursts per frame while the magnet empties the field

        mergeTimer += dt;
        if (mergeTimer >= MergeInterval)
        {
            mergeTimer = 0f;
            if (MergeEnabled && economy != null) MergePass();
        }

        float time = Time.time;

        for (int i = active.Count - 1; i >= 0; i--)
        {
            Pickup p = active[i];
            p.age += dt;
            if (p.age > economy.pickupLifetime)
            {
                Release(i);
                continue;
            }

            Vector3 pos = p.transform.position;
            // A pickup already flying keeps its truck while that one can still take it.
            if (p.collector != null && !CanCollect(p.collector, p.xp)) p.collector = null;
            if (p.collector == null)
            {
                p.collector = FindCollector(pos, p.xp, p.manual, pulling);
            }
            if (p.collector != null)
            {
                Vector3 toTruck = p.collector.transform.position + Vector3.up * 1.5f - pos;
                if (p.attractTime == 0f)
                {
                    var trail = p.transform.GetComponent<TrailRenderer>();
                    if (trail != null) { trail.Clear(); trail.emitting = true; }
                }
                p.attractTime += dt;
                float step = economy.attractSpeed * (1f + p.attractTime * 3f) * (pulling ? 4f : 1f) * (p.collector.Skills != null && p.collector.Skills.MagnetActive ? SkillInfo.MagnetPullSpeed : 1f) * dt;
                if (toTruck.magnitude <= step + 1f)
                {
                    if (!pulling || fxBudget-- > 0)
                    {
                        Sfx.Play(Sfx.Id.Pickup, pos);
                        Burst(p.xp ? xpBurst : bioBurst, pos);
                    }
                    if (p.xp)
                    {
                        p.collector.Experience.Add(p.amount);
                        Track(p.collector, true, p.amount);
                        LogPickup(p, true, p.amount);
                        p.amount = 0;
                    }
                    else
                    {
                        int taken = p.collector.Cargo.Add(p.amount);
                        Track(p.collector, false, taken);
                        LogPickup(p, false, taken);
                        p.amount -= taken;
                    }
                    if (p.amount <= 0)
                    {
                        Release(i);
                        continue;
                    }
                    p.attractTime = 0f; // bed filled up mid-flight: drop the rest here
                    p.collector = null;
                    p.ground = pos;
                }
                else
                {
                    p.transform.position = pos + toTruck.normalized * step;
                }
            }
            else
            {
                if (p.attractTime > 0f)
                {
                    p.attractTime = 0f;
                    var trail = p.transform.GetComponent<TrailRenderer>();
                    if (trail != null) trail.emitting = false;
                    var ants = AntManager.Instance;
                    p.ground = new Vector3(pos.x, ants != null ? ants.GroundHeight(pos) : pos.y, pos.z);
                }
                p.transform.position = p.ground + Vector3.up * (0.6f + Mathf.Sin(time * 3f + p.phase) * 0.15f);
            }

            // Blink during the last seconds of life.
            bool blinkOff = p.age > economy.pickupLifetime - 10f && Mathf.Repeat(time * 6f, 1f) < 0.3f;
            p.transform.rotation = Quaternion.Euler(0f, time * 90f + p.phase * 57f, 0f);
            if (p.transform.gameObject.activeSelf == blinkOff) p.transform.gameObject.SetActive(!blinkOff);
        }
    }

    void Release(int index)
    {
        Transform t = active[index].transform;
        t.gameObject.SetActive(false);
        pools[active[index].key].Push(t);
        active[index] = active[active.Count - 1];
        active.RemoveAt(active.Count - 1);
    }

    Material XpMaterial() => xpMaterial != null ? xpMaterial : xpMaterial = MakeTinted(material, xpColor, "XpOrb");
    Material BioMaterial() => bioMaterial != null ? bioMaterial : bioMaterial = MakeTinted(material, bioColor, "BioOrb");

    static Material MakeTinted(Material src, Color color, string name)
    {
        var m = new Material(src) { name = name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", color * 1.5f);
        }
        return m;
    }

    // Blender orbs come in green/blue: recolour the *Glow materials to the kind's colour (cached copies).
    void Tint(GameObject go, Color color)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null || !mats[i].name.Contains("Glow")) continue; // only the glowing parts change colour
                var key = (mats[i], color);
                if (!tinted.TryGetValue(key, out var copy)) tinted[key] = copy = MakeTinted(mats[i], color, mats[i].name + "_tint");
                mats[i] = copy;
            }
            r.sharedMaterials = mats;
        }
    }

    Transform Acquire(int key, bool xp, int variant)
    {
        if (!pools.TryGetValue(key, out var stack)) pools[key] = stack = new Stack<Transform>();
        return stack.Count > 0 ? stack.Pop() : CreateVisual(xp, variant);
    }

    // Blender model Resources/Orbs/ORB_{Bio|Xp}_{A|B|C|Big}; null while it has not been delivered.
    GameObject GetModel(bool xp, int variant)
    {
        string name = "ORB_" + (xp ? "Xp" : "Bio") + "_" + (variant == BigVariant ? "Big" : ((char)('A' + variant)).ToString());
        if (!models.TryGetValue(name, out var go)) models[name] = go = Resources.Load<GameObject>("Orbs/" + name);
        return go;
    }

    Transform CreateVisual(bool xp, int variant)
    {
        var go = new GameObject(xp ? "XpOrb" : "Biomass") { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(root, false);
        var model = GetModel(xp, variant);
        if (model != null)
        {
            var m = Instantiate(model, go.transform, false);
            foreach (var c in m.GetComponentsInChildren<Collider>()) Destroy(c);
            Tint(m, xp ? xpColor : bioColor);
        }
        else BuildFallback(go.transform, xp, variant);
        foreach (var r in go.GetComponentsInChildren<Renderer>())
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        AddTrail(go, xp);
        return go.transform;
    }

    // Placeholder (~0.5 m): biomass = glowing blob cluster, XP = faceted gem with a ring.
    void BuildFallback(Transform parent, bool xp, int variant)
    {
        Material mat = xp ? XpMaterial() : BioMaterial();
        if (!xp)
        {
            Part(PrimitiveType.Sphere, parent, mat, Vector3.zero, Vector3.zero, Vector3.one * 0.38f);
            var r = new System.Random(variant * 7 + 1);
            for (int i = 0; i < 3; i++)
            {
                float a = (float)r.NextDouble() * 6.28f, h = (float)r.NextDouble() * 0.2f - 0.1f;
                Part(PrimitiveType.Sphere, parent, mat, new Vector3(Mathf.Cos(a) * 0.2f, h, Mathf.Sin(a) * 0.2f), Vector3.zero, Vector3.one * (0.18f + (float)r.NextDouble() * 0.1f));
            }
        }
        else
        {
            Part(PrimitiveType.Cube, parent, mat, Vector3.zero, new Vector3(45f, 0f, 45f), Vector3.one * 0.3f);
            Part(PrimitiveType.Cube, parent, mat, Vector3.zero, new Vector3(0f, 45f, 0f), Vector3.one * 0.3f);
            Part(PrimitiveType.Cylinder, parent, mat, Vector3.zero, Vector3.zero, new Vector3(0.5f, 0.01f, 0.5f));
        }
    }

    static void Part(PrimitiveType type, Transform parent, Material mat, Vector3 pos, Vector3 euler, Vector3 scale)
    {
        var g = Ps1Style.Primitive(type);
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localEulerAngles = euler;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = mat;
    }

    void AddTrail(GameObject go, bool xp)
    {
        if (trailMat == null)
        {
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh == null) return;
            trailMat = new Material(sh) { name = "OrbTrail" };
        }
        var tr = go.AddComponent<TrailRenderer>();
        tr.sharedMaterial = trailMat;
        tr.time = 0.25f;
        tr.startWidth = 0.25f;
        tr.endWidth = 0f;
        tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Color c = xp ? new Color(0.35f, 0.65f, 1f) : new Color(1f, 0.35f, 0.25f);
        tr.startColor = c;
        tr.endColor = new Color(c.r, c.g, c.b, 0f);
        tr.emitting = false;
    }

    ParticleSystem CreateBurst(string name, Color color)
    {
        var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(root, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 0.5f;
        main.startLifetime = 0.45f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.25f);
        main.startColor = color;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;
        var em = ps.emission; em.enabled = false;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.2f;
        var sz = ps.sizeOverLifetime; sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
        var rend = go.GetComponent<ParticleSystemRenderer>();
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader != null) rend.sharedMaterial = new Material(shader) { name = name };
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    static void Burst(ParticleSystem ps, Vector3 pos)
    {
        if (ps == null) return;
        ps.transform.position = pos;
        ps.Emit(8);
    }
}
