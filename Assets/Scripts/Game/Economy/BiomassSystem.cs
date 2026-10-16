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

    public int ActiveCount => active.Count;

    void Awake()
    {
        root = new GameObject("BiomassPickups").transform;
        bioBurst = CreateBurst("BioBurst", new Color(1f, 0.35f, 0.25f));
        xpBurst = CreateBurst("XpBurst", new Color(0.35f, 0.65f, 1f));
    }

    public void SetSeed(int seed) => rng = new System.Random(seed ^ 0x1B10);

    static bool CanCollect(TruckEntity t, bool xp) =>
        t.IsAlive && (xp ? t.Experience != null && t.PlayerId != 0 : t.Cargo != null && !t.Cargo.IsFull);

    // Nearest truck that can take this pickup and has it inside its (card-boosted) radius.
    TruckEntity FindCollector(Vector3 pos, bool xp)
    {
        TruckEntity best = null;
        float bestSq = float.MaxValue;
        var all = TruckEntity.All;
        for (int i = 0; i < all.Count; i++)
        {
            var t = all[i];
            if (!CanCollect(t, xp)) continue;
            float radius = economy.pickupRadius * (t.Stats != null ? t.Stats.PickupRadiusMultiplier(xp) : 1f);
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

    public void DropXp(Vector3 position, int amount) => Drop(position, amount, true);

    public void Drop(Vector3 position, int amount, bool xp = false)
    {
        if (amount <= 0) return;
        int pieces = Mathf.Clamp(amount, 1, economy.maxPickupsPerDrop);
        int each = amount / pieces;
        int remainder = amount % pieces;
        float scatter = pieces > 1 ? 4f : 0.5f;
        for (int i = 0; i < pieces; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = Mathf.Sqrt((float)rng.NextDouble()) * scatter;
            Vector2 r = new Vector2(Mathf.Cos(a) * d, Mathf.Sin(a) * d);
            Spawn(position + new Vector3(r.x, 0f, r.y), each + (i < remainder ? 1 : 0), xp);
        }
    }

    public void ClearAll()
    {
        for (int i = active.Count - 1; i >= 0; i--) Release(i);
    }

    void Spawn(Vector3 position, int amount, bool xp)
    {
        float size = 0.45f + 0.08f * Mathf.Min(amount, 5);
        bool big = amount >= BigAmount && GetModel(xp, BigVariant) != null;
        int variant = big ? BigVariant : rng.Next(Variants);
        int key = (xp ? 100 : 0) + variant;
        Transform t = Acquire(key, xp, variant);
        var ants = AntManager.Instance;
        position.y = ants != null ? ants.GroundHeight(position) : position.y;
        t.position = position;
        t.localScale = Vector3.one * (size / (big ? 0.7f : 0.5f)); // models and fallback are ~0.5 m (Big ~0.7 m)
        t.gameObject.SetActive(true);
        var trail = t.GetComponent<TrailRenderer>();
        if (trail != null) { trail.Clear(); trail.emitting = false; }
        active.Add(new Pickup { transform = t, ground = position, amount = amount, xp = xp, key = key, phase = (float)rng.NextDouble() * 6.28f });
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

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
                p.collector = FindCollector(pos, p.xp);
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
                float step = economy.attractSpeed * (1f + p.attractTime * 3f) * dt;
                if (toTruck.magnitude <= step + 1f)
                {
                    Sfx.Play(Sfx.Id.Pickup, pos);
                    Burst(p.xp ? xpBurst : bioBurst, pos);
                    if (p.xp)
                    {
                        p.collector.Experience.Add(p.amount);
                        Track(p.collector, true, p.amount);
                        p.amount = 0;
                    }
                    else
                    {
                        int taken = p.collector.Cargo.Add(p.amount);
                        Track(p.collector, false, taken);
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
            bool blinkOff = p.age > economy.pickupLifetime - 5f && Mathf.Repeat(time * 6f, 1f) < 0.3f;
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
        var go = new GameObject(xp ? "XpOrb" : "Biomass");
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
        var g = GameObject.CreatePrimitive(type);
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
        var go = new GameObject(name);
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
