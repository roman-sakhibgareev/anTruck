using System.Collections.Generic;
using UnityEngine;

// The minefield around the base (BASE_REWORK.md): a fixed set of mines in a band outside the outermost wall ring.
// An ant stepping near one sets it off (splash damage); the player's truck never does. Bought once, then the
// mines that went off are re-armed for a small price each. Drawn as two merged meshes (bodies, red caps).
public class BaseMines : MonoBehaviour
{
    const float Tick = 0.2f;

    BaseDefense defense;
    readonly List<Vector3> spots = new List<Vector3>();
    bool[] alive = new bool[BaseUpgrades.MineCount];
    bool laid;
    Mesh bodyMesh, capMesh;
    MeshFilter bodyFilter, capFilter;
    float nextTick;
    readonly List<AntManager.Ant> hits = new List<AntManager.Ant>();
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    static readonly int WorldMapId = Shader.PropertyToID("_WorldMap");

    public bool Laid => laid;
    public int Alive { get { int n = 0; if (laid) foreach (bool b in alive) if (b) n++; return n; } }
    public int Missing => laid ? BaseUpgrades.MineCount - Alive : BaseUpgrades.MineCount;
    public int RearmCost => Missing * BaseUpgrades.MineRearmPrice;

    public void Init(BaseDefense owner)
    {
        defense = owner;
        bodyFilter = MakeLayer("MineBodies", new Color(0.22f, 0.25f, 0.18f));
        capFilter = MakeLayer("MineCaps", new Color(0.8f, 0.12f, 0.08f));
    }

    MeshFilter MakeLayer(string name, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var f = go.AddComponent<MeshFilter>();
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = defense.wallMaterial;
        // Runtime mine meshes need the same matte material conversion as walls and thorns.
        Ps1Style.ConvertHierarchy(go);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var b = new MaterialPropertyBlock();
        b.SetColor(BaseColorId, color);
        b.SetTexture(BaseMapId, Texture2D.whiteTexture);
        b.SetFloat(WorldMapId, 0f);
        r.SetPropertyBlock(b);
        return f;
    }

    // Mines on a ring of rectangles around the base: evenly along the perimeter, depth in the band jittered deterministically.
    void ComputeSpots()
    {
        float t = defense.settings.wallThickness;
        float gx = defense.InnerHalfX + t + defense.RingOffset(BaseUpgrades.MaxLayers);
        float gz = defense.InnerHalfZ + t + defense.RingOffset(BaseUpgrades.MaxLayers);
        float perimeter = 4f * (gx + gz);
        var rng = new System.Random(4177);
        for (int i = 0; i < BaseUpgrades.MineCount; i++)
        {
            float s = (i + 0.5f) / BaseUpgrades.MineCount * perimeter;
            float depth = Mathf.Lerp(BaseUpgrades.MineBandNear, BaseUpgrades.MineBandFar, (float)rng.NextDouble());
            float along = (float)(rng.NextDouble() - 0.5) * BaseUpgrades.MineSpacing * 0.6f;
            Vector3 local = Perimeter(s + along, gx + depth, gz + depth);
            Vector3 world = defense.transform.TransformPoint(local);
            world.y = Ground(world);
            spots.Add(world);
        }
    }

    // Point on the rectangle (half sizes hx, hz) after walking s metres from the middle of the north side, clockwise.
    static Vector3 Perimeter(float s, float hx, float hz)
    {
        float p = 4f * (hx + hz);
        s = ((s % p) + p) % p;
        float north = hx, east = hz * 2f, south = hx * 2f, west = hz * 2f;
        if (s < north) return new Vector3(s, 0f, hz);
        s -= north;
        if (s < east) return new Vector3(hx, 0f, hz - s);
        s -= east;
        if (s < south) return new Vector3(hx - s, 0f, -hz);
        s -= south;
        if (s < west) return new Vector3(-hx, 0f, -hz + s);
        s -= west;
        return new Vector3(-hx + s, 0f, hz);
    }

    static float Ground(Vector3 p)
    {
        if (Physics.Raycast(new Vector3(p.x, p.y + 80f, p.z), Vector3.down, out var hit, 200f, ~0, QueryTriggerInteraction.Ignore)) return hit.point.y;
        return p.y;
    }

    // ---------- Frame ----------

    void Update()
    {
        if (!laid || Time.time < nextTick) return;
        nextTick = Time.time + Tick;
        var ants = AntManager.Instance;
        if (ants == null) return;
        float trig = BaseUpgrades.MineTrigger, trigSq = trig * trig;
        bool changed = false;
        for (int a = ants.Alive.Count - 1; a >= 0; a--)
        {
            var ant = ants.Alive[a];
            if (!ant.alive || ant.Hidden || !defense.NearBase(ant.position, BaseUpgrades.MineBandFar + 6f)) continue;
            for (int i = 0; i < spots.Count; i++)
            {
                if (!alive[i]) continue;
                Vector3 d = spots[i] - ant.position;
                d.y = 0f;
                float r = trig + ant.Radius;
                if (d.sqrMagnitude > r * r) continue;
                alive[i] = false;
                Detonate(ants, spots[i]);
                changed = true;
            }
        }
        if (changed) Rebuild();
    }

    void Detonate(AntManager ants, Vector3 point)
    {
        hits.Clear();
        ants.QueryRadius(point, BaseUpgrades.MineRadius, hits);
        AntManager.ExplosiveDamage = true;
        AntManager.BlastOrigin = point;
        AntManager.BlastPower = AntManager.BlastPowerFromRadius(BaseUpgrades.MineRadius);
        DamageNumbersFx.Context = DamageNumbersFx.Kind.Explosion;
        foreach (var b in hits)
        {
            float falloff = Mathf.Lerp(1f, 0.4f, Vector3.Distance(b.position, point) / BaseUpgrades.MineRadius);
            float damage = BaseUpgrades.MineDamage * falloff;
            WorldActions.ApplyDamage(b.id, damage, 0);
            Vector3 away = b.AimPoint - point;
            away.y = Mathf.Max(away.y, 0.5f);
            Blood.Hit(b.AimPoint, away, damage, !b.alive, b.Role == AntRoleType.Queen);
        }
        AntManager.ExplosiveDamage = false;
        DamageNumbersFx.Context = DamageNumbersFx.Kind.Normal;
        Sfx.Play(Sfx.Id.Explosion, point, 0.9f);
        StructureViews.Burst(point + Vector3.up * 0.4f, BaseUpgrades.MineRadius * 0.5f, defense.rubbleMaterial, 14);
    }

    // ---------- Buying ----------

    public void LayOrRearm()
    {
        laid = true;
        for (int i = 0; i < alive.Length; i++) alive[i] = true;
        Rebuild();
    }

    // ---------- Visuals ----------

    // Shows the full field before it is bought (BasePreview); only the drawing changes, not what ants trigger.
    bool preview;

    public void Preview(bool on)
    {
        if (preview == on) return;
        preview = on;
        Rebuild();
    }

    void Rebuild()
    {
        bool shown = laid || preview;
        if (shown && spots.Count == 0) ComputeSpots();      // lazily: the ground is raycast once the world exists
        var v = new List<Vector3>();
        var t = new List<int>();
        var cv = new List<Vector3>();
        var ct = new List<int>();
        if (shown)
            for (int i = 0; i < spots.Count; i++)
            {
                if (!alive[i] && !preview) continue;
                Vector3 local = transform.InverseTransformPoint(spots[i]);
                Disc(v, t, local, 0.34f, 0.0f, 0.14f, 6);
                Disc(cv, ct, local, 0.11f, 0.14f, 0.2f, 4);
            }
        bodyFilter.sharedMesh = Fill(ref bodyMesh, "MineBodies", v, t);
        capFilter.sharedMesh = Fill(ref capMesh, "MineCaps", cv, ct);
    }

    static Mesh Fill(ref Mesh mesh, string name, List<Vector3> v, List<int> t)
    {
        if (mesh == null) mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.Clear();
        mesh.SetVertices(v);
        mesh.SetTriangles(t, 0);
        mesh.uv = new Vector2[v.Count];
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // Closed prism with n sides between two heights (positions are relative to the mines' parent).
    static void Disc(List<Vector3> v, List<int> t, Vector3 c, float r, float y0, float y1, int n)
    {
        int o = v.Count;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            v.Add(c + new Vector3(x, y0, z));
            v.Add(c + new Vector3(x, y1, z));
        }
        int topC = v.Count;
        v.Add(c + new Vector3(0f, y1, 0f));
        for (int i = 0; i < n; i++)
        {
            int a0 = o + i * 2, a1 = o + (i + 1) % n * 2;
            // side quad (both windings) and the top fan
            t.Add(a0); t.Add(a0 + 1); t.Add(a1 + 1); t.Add(a0); t.Add(a1 + 1); t.Add(a1);
            t.Add(a0); t.Add(a1 + 1); t.Add(a0 + 1); t.Add(a0); t.Add(a1); t.Add(a1 + 1);
            t.Add(a0 + 1); t.Add(topC); t.Add(a1 + 1); t.Add(a0 + 1); t.Add(a1 + 1); t.Add(topC);
        }
    }

    // ---------- Save ----------

    public void ResetAll()
    {
        laid = false;
        for (int i = 0; i < alive.Length; i++) alive[i] = false;
        Rebuild();
    }

    public void Capture(BaseState state)
    {
        state.minesLaid = laid;
        state.mineAlive = (bool[])alive.Clone();
    }

    public void Restore(BaseState state)
    {
        laid = state.minesLaid;
        for (int i = 0; i < alive.Length; i++)
            alive[i] = laid && state.mineAlive != null && i < state.mineAlive.Length && state.mineAlive[i];
        Rebuild();
    }
}
