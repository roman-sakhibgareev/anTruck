using System.Collections.Generic;
using UnityEngine;

// Glowing biomass pickups on the ground (pooled). Near a truck with room in its bed they fly
// into it (the nearest such truck); untouched pickups vanish after pickupLifetime.
public class BiomassSystem : MonoBehaviour
{
    public EconomySettings economy;
    public Material material;
    public Color xpColor = new Color(0.3f, 0.75f, 1f);
    Material xpMaterial;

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
    }

    readonly List<Pickup> active = new List<Pickup>();
    readonly Stack<Transform> pool = new Stack<Transform>();
    Transform root;
    System.Random rng = new System.Random(3);

    public int ActiveCount => active.Count;

    void Awake()
    {
        root = new GameObject("BiomassPickups").transform;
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
        Transform t = pool.Count > 0 ? pool.Pop() : CreateVisual();
        t.GetComponent<Renderer>().sharedMaterial = xp ? XpMaterial() : material;
        var ants = AntManager.Instance;
        position.y = ants != null ? ants.GroundHeight(position) : position.y;
        t.position = position;
        t.localScale = Vector3.one * (0.45f + 0.08f * Mathf.Min(amount, 5));
        t.gameObject.SetActive(true);
        active.Add(new Pickup { transform = t, ground = position, amount = amount, xp = xp, phase = (float)rng.NextDouble() * 6.28f });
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
                p.attractTime += dt;
                float step = economy.attractSpeed * (1f + p.attractTime * 3f) * dt;
                if (toTruck.magnitude <= step + 1f)
                {
                    Sfx.Play(Sfx.Id.Pickup, pos);
                    if (p.xp)
                    {
                        p.collector.Experience.Add(p.amount);
                        p.amount = 0;
                    }
                    else
                    {
                        p.amount -= p.collector.Cargo.Add(p.amount);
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
                    var ants = AntManager.Instance;
                    p.ground = new Vector3(pos.x, ants != null ? ants.GroundHeight(pos) : pos.y, pos.z);
                }
                p.transform.position = p.ground + Vector3.up * (0.6f + Mathf.Sin(time * 3f + p.phase) * 0.15f);
            }

            // Blink during the last seconds of life.
            bool blinkOff = p.age > economy.pickupLifetime - 5f && Mathf.Repeat(time * 6f, 1f) < 0.3f;
            p.transform.rotation = Quaternion.Euler(45f, time * 90f + p.phase * 57f, 45f);
            if (p.transform.gameObject.activeSelf == blinkOff) p.transform.gameObject.SetActive(!blinkOff);
        }
    }

    void Release(int index)
    {
        Transform t = active[index].transform;
        t.gameObject.SetActive(false);
        pool.Push(t);
        active[index] = active[active.Count - 1];
        active.RemoveAt(active.Count - 1);
    }

    Material XpMaterial()
    {
        if (xpMaterial != null) return xpMaterial;
        xpMaterial = new Material(material) { name = "XpOrb" };
        if (xpMaterial.HasProperty("_BaseColor")) xpMaterial.SetColor("_BaseColor", xpColor);
        if (xpMaterial.HasProperty("_Color")) xpMaterial.SetColor("_Color", xpColor);
        if (xpMaterial.HasProperty("_EmissionColor"))
        {
            xpMaterial.EnableKeyword("_EMISSION");
            xpMaterial.SetColor("_EmissionColor", xpColor * 1.5f);
        }
        return xpMaterial;
    }

    Transform CreateVisual()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Biomass";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root, false);
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }
}
