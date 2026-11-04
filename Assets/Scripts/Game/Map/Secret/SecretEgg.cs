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
    public float Radius => RadiusOf(kind);
    float hp, maxHp, punch, phase, baseScale;
    Collider body;

    static Mesh eggMesh;

    public static float RadiusOf(Kind k) => k == Kind.Small ? 0.5f : k == Kind.Big ? 1.2f : k == Kind.Giga ? 2.8f : 5.2f;
    static float HpOf(Kind k) => k == Kind.Small ? 25f : k == Kind.Big ? 160f : k == Kind.Giga ? 900f : 3200f;
    static Color ColorOf(Kind k) => k == Kind.Small ? new Color(0.92f, 0.88f, 0.70f) : k == Kind.Big ? new Color(0.90f, 0.72f, 0.66f)
        : k == Kind.Giga ? new Color(0.62f, 0.86f, 0.52f) : new Color(0.72f, 0.46f, 0.80f);

    public static SecretEgg Of(Collider c) => c == null ? null : c.GetComponentInParent<SecretEgg>();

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
        e.baseScale = r * 2f;
        go.transform.localScale = Vector3.one * e.baseScale;
        go.AddComponent<MeshFilter>().sharedMesh = EggMesh();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = PoiMaterials.Get("Mat_Egg_" + kind, ColorOf(kind), 0.7f);
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var sc = go.AddComponent<SphereCollider>();
        sc.center = new Vector3(0f, 0.45f, 0f);
        sc.radius = 0.5f;
        e.body = sc;
        return e;
    }

    // Unit egg (height 1.0, widest 0.8 at 40%), standing on its base.
    static Mesh EggMesh()
    {
        if (eggMesh != null) return eggMesh;
        const int segs = 10;
        float[] ys = { 0f, 0.08f, 0.22f, 0.4f, 0.58f, 0.75f, 0.9f, 1f };
        float[] rs = { 0.05f, 0.28f, 0.42f, 0.5f, 0.46f, 0.34f, 0.17f, 0f };
        var v = new System.Collections.Generic.List<Vector3>(); var t = new System.Collections.Generic.List<int>();
        for (int i = 0; i < ys.Length - 1; i++)
            for (int s = 0; s < segs; s++)
            {
                float a0 = s * Mathf.PI * 2f / segs, a1 = (s + 1) * Mathf.PI * 2f / segs;
                int n = v.Count;
                v.Add(new Vector3(Mathf.Sin(a0) * rs[i], ys[i], Mathf.Cos(a0) * rs[i]));
                v.Add(new Vector3(Mathf.Sin(a1) * rs[i], ys[i], Mathf.Cos(a1) * rs[i]));
                v.Add(new Vector3(Mathf.Sin(a1) * rs[i + 1], ys[i + 1], Mathf.Cos(a1) * rs[i + 1]));
                v.Add(new Vector3(Mathf.Sin(a0) * rs[i + 1], ys[i + 1], Mathf.Cos(a0) * rs[i + 1]));
                t.Add(n); t.Add(n + 3); t.Add(n + 2); t.Add(n); t.Add(n + 2); t.Add(n + 1);
            }
        eggMesh = new Mesh { name = "SecretEgg" };
        eggMesh.SetVertices(v); eggMesh.SetTriangles(t, 0);
        eggMesh.RecalculateNormals(); eggMesh.RecalculateBounds();
        return eggMesh;
    }

    void Update()
    {
        if (Popped) return;
        punch = Mathf.MoveTowards(punch, 0f, Time.deltaTime * 3f);
        float pulse = 1f + 0.025f * Mathf.Sin(Time.time * 2.2f + phase) + punch * 0.12f;
        transform.localScale = new Vector3(baseScale * pulse, baseScale * (1f + (pulse - 1f) * 0.6f), baseScale * pulse);
    }

    public void Hurt(float damage)
    {
        if (Popped || damage <= 0f) return;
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
        if (hills != null) hills.SpawnEggBrood(transform.position, (int)kind);
        SecretSites.OnEggPopped(this);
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
