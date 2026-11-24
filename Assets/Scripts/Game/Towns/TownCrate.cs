using System.Collections.Generic;
using UnityEngine;

// A Soviet wooden crate standing in a POI that hides a blueprint cache (TOWNS.md, "Caches"). It wears down in
// four visible stages (whole, cracked, lid off, nearly gone) and falls apart at 0 HP; then the cache shows and E takes it.
// Light enough for machine guns (7.62 mm needs ~25 hits). Shots, blasts and rams call Hurt.
public class TownCrate : MonoBehaviour
{
    public const float MaxHp = 150f;
    public const float Scale = 4f;   // the whole crate is drawn and collides x4 so it can be seen from afar (was 1.2 x 0.8 x 0.8 m)

    public enum Model { ShippingCase, PalletBin, PackingBox, ToolTrunk, ProduceCrate, TransitCase }

    public static readonly List<TownCrate> All = new List<TownCrate>();

    float hp = MaxHp;
    int stage = -1;
    readonly GameObject[] stages = new GameObject[4];
    Collider body;
    ParticleSystem smoke;
    Material wood;
    static Mesh cubeMesh;

    public bool Broken => hp <= 0f;
    public static TownCrate Of(Collider c) => c == null ? null : c.GetComponentInParent<TownCrate>();
    public void Shot(float caliberMm) => Hurt(MapDestructibles.PropDamage(caliberMm));

    public static TownCrate Create(Transform parent, Vector3 world, float yaw, Model model)
    {
        var go = new GameObject(model.ToString()) { layer = MapLayers.Scenery };
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));
        var (shape, finish) = model switch
        {
            Model.ShippingCase => (new Vector3(1.32f, 0.60f, 0.90f), new Color(0.43f, 0.34f, 0.22f)),
            Model.PalletBin => (new Vector3(1.05f, 0.84f, 1.24f), new Color(0.51f, 0.42f, 0.28f)),
            Model.PackingBox => (new Vector3(0.81f, 1.20f, 1.16f), new Color(0.37f, 0.30f, 0.22f)),
            Model.ToolTrunk => (new Vector3(1.02f, 0.79f, 0.95f), new Color(0.30f, 0.37f, 0.34f)),
            Model.ProduceCrate => (new Vector3(0.77f, 0.62f, 1.32f), new Color(0.52f, 0.43f, 0.32f)),
            _ => (new Vector3(0.88f, 1.02f, 0.92f), new Color(0.43f, 0.42f, 0.34f)),
        };
        go.transform.localScale = shape * Scale;
        var c = go.AddComponent<TownCrate>();
        var box = go.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.4f, 0f);
        box.size = new Vector3(1.3f, 0.8f, 0.9f);
        c.body = box;
        c.wood = PoiMaterials.Get($"Mat_Crate_{model}", finish, 0.1f);
        var dark = PoiMaterials.Get($"Mat_Crate_{model}_Trim", finish * new Color(0.59f, 0.59f, 0.59f), 0.1f);
        for (int s = 0; s < 4; s++)
        {
            var g = new GameObject("Stage" + s) { layer = MapLayers.Scenery };
            g.transform.SetParent(go.transform, false);
            c.stages[s] = g;
            Build(g.transform, s, c.wood, dark, model);
            if (s <= 1) AddFittings(g.transform, model, c.wood, dark);
        }
        c.SetStage(0);
        c.smoke = CacheSmoke.Attach(go.transform, new Vector3(0f, 0.85f, 0f), Scale);   // local top of the crate; the parent scale lifts it to the real top
        All.Add(c);
        return c;
    }

    static void Part(Transform parent, Material mat, Vector3 pos, Vector3 scale, Vector3 euler)
    {
        var p = Ps1Style.Primitive(PrimitiveType.Cube);
        Destroy(p.GetComponent<Collider>());
        p.layer = MapLayers.Scenery;
        p.transform.SetParent(parent, false);
        p.transform.localPosition = pos;
        p.transform.localRotation = Quaternion.Euler(euler);
        p.transform.localScale = scale;
        var r = p.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    static void AddFittings(Transform t, Model model, Material wood, Material dark)
    {
        switch (model)
        {
            case Model.ShippingCase:
                foreach (float x in new[] { -0.36f, 0.36f })
                {
                    Part(t, dark, new Vector3(x, 0.41f, 0.41f), new Vector3(0.08f, 0.74f, 0.07f), Vector3.zero);
                    Part(t, dark, new Vector3(x, 0.84f, 0f), new Vector3(0.08f, 0.07f, 0.83f), Vector3.zero);
                }
                break;
            case Model.PalletBin:
                foreach (float z in new[] { -0.26f, 0.26f })
                    Part(t, dark, new Vector3(0f, 0.06f, z), new Vector3(1.32f, 0.12f, 0.13f), Vector3.zero);
                foreach (float y in new[] { 0.21f, 0.44f, 0.67f })
                    Part(t, wood, new Vector3(0f, y, 0.42f), new Vector3(1.24f, 0.11f, 0.08f), Vector3.zero);
                break;
            case Model.PackingBox:
                foreach (float angle in new[] { -49f, 49f })
                    Part(t, dark, new Vector3(0f, 0.43f, 0.42f), new Vector3(0.11f, 0.90f, 0.07f), new Vector3(0f, 0f, angle));
                break;
            case Model.ToolTrunk:
                Part(t, dark, new Vector3(0f, 0.68f, 0.42f), new Vector3(1.19f, 0.06f, 0.08f), Vector3.zero);
                foreach (float x in new[] { -0.26f, 0.26f })
                    Part(t, dark, new Vector3(x, 0.62f, 0.45f), new Vector3(0.10f, 0.17f, 0.08f), Vector3.zero);
                Part(t, dark, new Vector3(0f, 0.88f, 0f), new Vector3(0.36f, 0.10f, 0.08f), Vector3.zero);
                break;
            case Model.ProduceCrate:
                foreach (float y in new[] { 0.24f, 0.48f, 0.72f })
                    Part(t, dark, new Vector3(0f, y, 0.405f), new Vector3(1.13f, 0.035f, 0.03f), Vector3.zero);
                Part(t, dark, new Vector3(0f, 0.64f, 0.43f), new Vector3(0.28f, 0.10f, 0.06f), Vector3.zero);
                break;
            case Model.TransitCase:
                foreach (float z in new[] { -0.40f, 0.40f })
                {
                    Part(t, dark, new Vector3(0f, 0.18f, z), new Vector3(1.20f, 0.19f, 0.08f), Vector3.zero);
                    Part(t, dark, new Vector3(0f, 0.74f, z), new Vector3(1.20f, 0.15f, 0.08f), Vector3.zero);
                }
                break;
        }
    }

    // Crate 1.2 x 0.8 x 0.8 m on its floor. Stage 0 whole, 1 cracked (a slat sprung, lid shifted), 2 lid off and side
    // slats missing, 3 only the frame and a heap of planks.
    static void Build(Transform t, int stage, Material wood, Material dark, Model model)
    {
        // frame: four corner posts + base
        foreach (float sx in new[] { -1f, 1f })
            foreach (float sz in new[] { -1f, 1f })
                Part(t, dark, new Vector3(sx * 0.56f, 0.4f, sz * 0.36f), new Vector3(0.09f, stage == 3 ? 0.55f : 0.8f, 0.09f), new Vector3(0f, 0f, stage == 3 ? sx * 6f : 0f));
        Part(t, dark, new Vector3(0f, 0.04f, 0f), new Vector3(1.2f, 0.08f, 0.8f), Vector3.zero);
        switch (stage)
        {
            case 0:
                Part(t, wood, new Vector3(0f, 0.42f, 0.38f), new Vector3(1.12f, 0.7f, 0.04f), Vector3.zero);
                Part(t, wood, new Vector3(0f, 0.42f, -0.38f), new Vector3(1.12f, 0.7f, 0.04f), Vector3.zero);
                Part(t, wood, new Vector3(0.58f, 0.42f, 0f), new Vector3(0.04f, 0.7f, 0.72f), Vector3.zero);
                Part(t, wood, new Vector3(-0.58f, 0.42f, 0f), new Vector3(0.04f, 0.7f, 0.72f), Vector3.zero);
                Part(t, wood, new Vector3(0f, 0.8f, 0f), new Vector3(1.2f, 0.05f, 0.8f), Vector3.zero);
                if (model == Model.TransitCase)
                    Part(t, dark, new Vector3(0f, 0.835f, 0f), new Vector3(1.22f, 0.03f, 0.18f), Vector3.zero);
                break;
            case 1:
                Part(t, wood, new Vector3(0f, 0.42f, 0.38f), new Vector3(1.12f, 0.7f, 0.04f), Vector3.zero);
                Part(t, wood, new Vector3(0f, 0.30f, -0.38f), new Vector3(1.12f, 0.45f, 0.04f), Vector3.zero);
                Part(t, wood, new Vector3(0.18f, 0.66f, -0.45f), new Vector3(0.7f, 0.2f, 0.04f), new Vector3(-24f, 0f, 0f));   // sprung slat
                Part(t, wood, new Vector3(0.58f, 0.42f, 0f), new Vector3(0.04f, 0.7f, 0.72f), Vector3.zero);
                Part(t, wood, new Vector3(-0.58f, 0.34f, 0.05f), new Vector3(0.04f, 0.55f, 0.6f), new Vector3(0f, 0f, 8f));
                Part(t, wood, new Vector3(0.1f, 0.83f, 0.1f), new Vector3(1.2f, 0.05f, 0.7f), new Vector3(4f, 8f, 6f));       // lid shifted
                break;
            case 2:
                Part(t, wood, new Vector3(0f, 0.3f, 0.38f), new Vector3(1.12f, 0.45f, 0.04f), new Vector3(0f, 0f, 2f));
                Part(t, wood, new Vector3(0.58f, 0.25f, 0f), new Vector3(0.04f, 0.4f, 0.72f), Vector3.zero);
                Part(t, wood, new Vector3(0.1f, 0.35f, -0.72f), new Vector3(1.0f, 0.04f, 0.4f), new Vector3(0f, 14f, 3f));   // lid on the ground
                Part(t, wood, new Vector3(-0.5f, 0.05f, 0.7f), new Vector3(0.7f, 0.04f, 0.14f), new Vector3(0f, -25f, 0f));
                break;
            default:
                Part(t, wood, new Vector3(0.2f, 0.1f, 0.12f), new Vector3(0.9f, 0.04f, 0.14f), new Vector3(0f, 20f, 8f));
                Part(t, wood, new Vector3(-0.3f, 0.13f, -0.1f), new Vector3(0.8f, 0.04f, 0.14f), new Vector3(0f, -35f, -10f));
                Part(t, wood, new Vector3(0.5f, 0.05f, 0.6f), new Vector3(0.7f, 0.04f, 0.14f), new Vector3(0f, 70f, 0f));
                Part(t, wood, new Vector3(-0.5f, 0.05f, 0.65f), new Vector3(0.6f, 0.04f, 0.14f), new Vector3(0f, -10f, 0f));
                break;
        }
    }

    void SetStage(int s)
    {
        if (s == stage) return;
        stage = s;
        for (int i = 0; i < stages.Length; i++) if (stages[i] != null) stages[i].SetActive(i == s);
    }

    public void Hurt(float damage)
    {
        if (hp <= 0f || damage <= 0f) return;
        hp -= damage;
        Sfx.Play(Sfx.Id.Hit, transform.position + Vector3.up * 0.4f, 0.6f, 0.7f);
        if (hp <= 0f) { Smash(); return; }
        float f = hp / MaxHp;
        int s = f > 0.75f ? 0 : f > 0.45f ? 1 : f > 0.15f ? 2 : 3;
        if (s != stage) { Splinters(3); SetStage(s); }
    }

    void Smash()
    {
        Splinters(10);
        Sfx.Play(Sfx.Id.TruckHit, transform.position, 0.8f, 1.2f);
        if (body != null) body.enabled = false;
        if (smoke != null) smoke.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        for (int i = 0; i < stages.Length; i++) if (stages[i] != null) stages[i].SetActive(false);
        All.Remove(this);
    }

    void Splinters(int count)
    {
        if (cubeMesh == null)
        {
            var tmp = Ps1Style.Primitive(PrimitiveType.Cube);
            cubeMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
        }
        var mat = new[] { wood };
        for (int i = 0; i < count; i++)
        {
            Vector3 vel = Random.insideUnitSphere * 2.5f + Vector3.up * Random.Range(1.5f, 3.5f);
            Vector3 size = new Vector3(Random.Range(0.25f, 0.6f), 0.04f, Random.Range(0.06f, 0.14f));
            GibPool.ThrowPiece(cubeMesh, mat, transform.position + Vector3.up * Random.Range(0.2f, 0.7f) * Scale, Random.rotation, size * Scale, vel, vel.magnitude * 0.3f, 0.3f, 0.5f);
        }
    }

    void OnDestroy() => All.Remove(this);

    // Explosion: every crate within reach takes the burst (PoiSystem.Blast).
    public static void Blast(Vector3 center, float radius, float damage)
    {
        for (int i = All.Count - 1; i >= 0; i--)
        {
            var c = All[i];
            if (c == null) { All.RemoveAt(i); continue; }
            float d = Vector3.Distance(c.transform.position, center);
            if (d <= radius + 1.5f + Scale) c.Hurt(damage * (1f - Mathf.Clamp01(d / (radius + 1.5f)) * 0.5f));
        }
    }
}
