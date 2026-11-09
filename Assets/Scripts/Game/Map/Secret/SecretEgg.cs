using UnityEngine;

// An ant egg in a secret site (SecretSites). Pops when a truck touches it or when it is shot / blasted to zero HP,
// then hatches a brood (AnthillSystem.SpawnEggBrood): small = a few elites, big = elite squad, giga = a giant,
// mega = a horror giant with an elite escort.
public class SecretEgg : MonoBehaviour
{
    public enum Kind { Small = 0, Big = 1, Giga = 2, Mega = 3 }

    public Kind kind;
    public int Id { get; private set; }
    public SecretSites.Site Site { get; private set; }
    public bool Popped { get; private set; }
    // Wild larva of an empty POI (TownSystem.Larvae): no secret site, a small mixed brood, not elite.
    public bool wild;
    public AnthillSystem.WildBroodPlan plan;   // wild larva: what it will hatch; its size follows the brood
    float planCheck;
    public System.Action<SecretEgg> onPopped;
    public static readonly System.Collections.Generic.List<SecretEgg> Wild = new System.Collections.Generic.List<SecretEgg>();
    public float Radius => RadiusOf(kind);
    float hp, maxHp, punch, phase;
    Collider body;

    static Mesh eggMesh;

    public static float RadiusOf(Kind k) => k == Kind.Small ? 0.5f : k == Kind.Big ? 1.2f : k == Kind.Giga ? 2.8f : 5.2f;
    static float HpOf(Kind k) => k == Kind.Small ? 25f : k == Kind.Big ? 160f : k == Kind.Giga ? 900f : 3200f;
    static Color ColorOf(Kind k) => k == Kind.Small ? new Color(0.92f, 0.88f, 0.70f) : k == Kind.Big ? new Color(0.90f, 0.72f, 0.66f)
        : k == Kind.Giga ? new Color(0.62f, 0.86f, 0.52f) : new Color(0.72f, 0.46f, 0.80f);

    public static SecretEgg Of(Collider c) => c == null ? null : c.GetComponentInParent<SecretEgg>();

    static float LarvaScale(Kind k) => k == Kind.Small ? 1.5f : k == Kind.Big ? 2.6f : k == Kind.Giga ? 4.6f : 8.2f;
    static MaterialPropertyBlock tintBlock;
    Transform larva;
    Vector3 larvaScale;

    public static SecretEgg Create(Transform parent, Kind kind, Vector3 pos, int id, SecretSites.Site site, float yaw)
    {
        var go = new GameObject($"Egg_{kind}_{id}") { layer = MapLayers.Scenery };
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        var e = go.AddComponent<SecretEgg>();
        e.kind = kind; e.Id = id; e.Site = site;
        e.maxHp = e.hp = HpOf(kind);
        e.phase = id * 0.9f;
        float r = RadiusOf(kind);

        // a lumpy slime pad ...
        var pad = new GameObject("Pad") { layer = MapLayers.Scenery };
        pad.transform.SetParent(go.transform, false);
        float padY = Mathf.Max(0.12f, r * 0.14f);
        pad.transform.localScale = new Vector3(r * 1.25f, padY * 2f, r * 1.25f);
        pad.transform.localPosition = new Vector3(0f, -padY * 0.9f, 0f);
        pad.AddComponent<MeshFilter>().sharedMesh = PadMesh();
        var pr = pad.AddComponent<MeshRenderer>();
        Color slime = ColorOf(kind);
        pr.sharedMaterial = PoiMaterials.Get("Mat_EggPad_" + kind, Color.Lerp(slime, new Color(0.30f, 0.26f, 0.18f), 0.5f), 0.8f);
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // ... with a fat larva on it. The FBX skin has no bones in the prefab (it would not draw), so the bind-pose mesh is
        // shown as a plain mesh, wriggled by scale / rotation in Update.
        var src = SecretKit.Get("A04_Larva");
        SkinnedMeshRenderer lod0 = null;
        if (src != null) foreach (var sm in src.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (sm.name.EndsWith("LOD0")) lod0 = sm;
        if (lod0 != null)
        {
            var holder = new GameObject("LarvaHolder");
            holder.transform.SetParent(go.transform, false);
            holder.transform.localPosition = new Vector3(0f, padY * 1.4f - r * 0.4f, 0f);   // sunk into the ground
            e.larva = holder.transform;
            var lg = new GameObject("Larva") { layer = MapLayers.Scenery };
            lg.transform.SetParent(holder.transform, false);
            float sc0 = LarvaScale(kind);
            var bc = lod0.sharedMesh.bounds;
            lg.transform.localScale = Vector3.one * sc0;
            lg.transform.localPosition = new Vector3(-bc.center.x * sc0, -bc.min.y * sc0, -bc.center.z * sc0);
            lg.AddComponent<MeshFilter>().sharedMesh = lod0.sharedMesh;
            var lr = lg.AddComponent<MeshRenderer>();
            lr.sharedMaterials = lod0.sharedMaterials;
            if (tintBlock == null) tintBlock = new MaterialPropertyBlock();
            tintBlock.Clear();
            tintBlock.SetColor("_BaseColor", Color.Lerp(Color.white, slime, 0.6f));
            lr.SetPropertyBlock(tintBlock);
            e.larvaScale = Vector3.one;
        }
        var sc = go.AddComponent<SphereCollider>();
        sc.center = new Vector3(0f, r * 0.8f, 0f);
        sc.radius = r;
        e.body = sc;
        return e;
    }

    // Unit lumpy disc (radius 1, 0.5 high at the middle, dips to the edge), 14 segments.
    static Mesh PadMesh()
    {
        if (eggMesh != null) return eggMesh;
        const int segs = 14;
        var v = new System.Collections.Generic.List<Vector3>(); var t = new System.Collections.Generic.List<int>();
        v.Add(new Vector3(0f, 0.5f, 0f));
        float[] ring = { 0.55f, 0.9f, 1f };
        float[] hy = { 0.42f, 0.2f, 0f };
        for (int k = 0; k < ring.Length; k++)
            for (int s = 0; s < segs; s++)
            {
                float a = s * Mathf.PI * 2f / segs;
                float lump = 1f + 0.18f * Mathf.Sin(s * 2.3f + k) + 0.1f * Mathf.Sin(s * 5.1f);
                float rr = ring[k] * lump;
                v.Add(new Vector3(Mathf.Sin(a) * rr, hy[k] + 0.05f * Mathf.Sin(s * 3.7f + k * 2f), Mathf.Cos(a) * rr));
            }
        for (int s = 0; s < segs; s++)
        {
            int n = (s + 1) % segs;
            t.Add(0); t.Add(1 + s); t.Add(1 + n);
            for (int k = 0; k < ring.Length - 1; k++)
            {
                int a0 = 1 + k * segs + s, a1 = 1 + k * segs + n, b0 = 1 + (k + 1) * segs + s, b1 = 1 + (k + 1) * segs + n;
                t.Add(a0); t.Add(b0); t.Add(b1); t.Add(a0); t.Add(b1); t.Add(a1);
            }
        }
        eggMesh = new Mesh { name = "SecretEggPad" };
        eggMesh.SetVertices(v); eggMesh.SetTriangles(t, 0);
        eggMesh.RecalculateNormals(); eggMesh.RecalculateBounds();
        return eggMesh;
    }

    // Wild larva: size from the brood inside (count and size of the ants). 0.9 = a lone worker, about 3 = a giant.
    public void RefreshWild()
    {
        if (!wild) return;
        if (!plan.Valid || plan.tier != Evolution.Tier) plan = AnthillSystem.RollWildBrood();
        transform.localScale = Vector3.one * Mathf.Clamp(Mathf.Pow(plan.Weight, 0.45f), 0.9f, 3.2f);
    }

    void Update()
    {
        if (wild && !Popped && Time.time >= planCheck) { planCheck = Time.time + 2f; RefreshWild(); }
        if (Popped || larva == null) return;
        punch = Mathf.MoveTowards(punch, 0f, Time.deltaTime * 3f);
        float s = Time.time * 1.7f + phase;
        float breathe = 1f + 0.05f * Mathf.Sin(s) + punch * 0.15f;
        larva.localScale = new Vector3(1f + (breathe - 1f) * 0.4f, breathe, 1f + 0.03f * Mathf.Sin(s * 1.3f));
        larva.localRotation = Quaternion.Euler(Mathf.Sin(s * 0.7f) * 2f, Mathf.Sin(s * 0.45f) * 6f, Mathf.Sin(s * 0.9f + 1f) * 2.5f);
    }

    public void Hurt(float damage)
    {
        if (Popped || damage <= 0f) return;
        if (wild) { Pop(); return; }   // a wild larva bursts on any damage
        hp -= damage;
        punch = 1f;
        Sfx.Play(Sfx.Id.Squash, transform.position, 0.6f, 1f + (int)kind * -0.15f);
        if (hp <= 0f) Pop();
    }

    public void Pop()
    {
        if (Popped) return;
        Popped = true;
        Vector3 c = transform.position + Vector3.up * Radius;
        Color slime = ColorOf(kind);
        NukeFx.SpawnPuff(c, Vector3.up * 2f, Radius * 1.4f, Radius * 4.5f, 1.4f, new Color(slime.r, slime.g, slime.b, 0.85f), new Color(slime.r * 0.5f, slime.g * 0.5f, slime.b * 0.5f, 0f), 1f, 0.4f);
        Blood.Hit(c, Vector3.up, 300f + (int)kind * 200f, true);
        Sfx.Play(kind >= Kind.Giga ? Sfx.Id.SplashBig : Sfx.Id.SplashSmall, c);
        gameObject.SetActive(false);
        var hills = AnthillSystem.Instance;
        if (wild)
        {
            if (hills != null) hills.SpawnWildBrood(transform.position, plan);
            Wild.Remove(this);
            onPopped?.Invoke(this);
            return;
        }
        if (hills != null) hills.SpawnEggBrood(transform.position, (int)kind);
        SecretSites.OnEggPopped(this);
    }

    void OnDestroy() => Wild.Remove(this);

    // Explosion burst on the wild larvae (SecretSites.Blast).
    public static void BlastWild(Vector3 center, float radius, float damage)
    {
        for (int i = Wild.Count - 1; i >= 0; i--)
        {
            var e = Wild[i];
            if (e == null || e.Popped) { Wild.RemoveAt(i); continue; }
            float d = Vector3.Distance(e.transform.position, center) - e.Radius;
            if (d < radius) e.Hurt(damage * (1f - Mathf.Clamp01(d / radius) * 0.5f));
        }
    }

    // Save / new game: the egg is back (or stays gone).
    public void Restore(bool gone)
    {
        Popped = gone;
        hp = maxHp;
        punch = 0f;
        gameObject.SetActive(!gone);
    }
}
