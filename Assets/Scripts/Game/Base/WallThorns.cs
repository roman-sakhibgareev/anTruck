using System.Collections.Generic;
using UnityEngine;

// Spikes (level 1) and barbed wire on the wall tops (level 2) on every standing wall segment (BASE_REWORK.md).
// Visuals: two small shared meshes per segment, built when the upgrade is first needed. Effect: an ant pressed
// against the outer face of a standing wall takes damage every half second, the wire also slows it.
public class WallThorns : MonoBehaviour
{
    class Holder
    {
        public GameObject root, spikes, wire;
    }

    const float Tick = 0.5f;
    const float SegmentLength = 5f;

    BaseDefense defense;
    Transform parent;
    readonly Dictionary<BaseStructure, Holder> holders = new Dictionary<BaseStructure, Holder>();
    readonly List<BaseStructure> reach = new List<BaseStructure>();
    Mesh spikeMesh, wireMesh;
    MaterialPropertyBlock steelBlock, wireBlock;
    bool dirty = true;
    float nextTick;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    static readonly int WorldMapId = Shader.PropertyToID("_WorldMap");

    public void Init(BaseDefense owner)
    {
        defense = owner;
        parent = new GameObject("Thorns").transform;
        parent.SetParent(transform, false);
        defense.LayoutChanged += () => dirty = true;
        defense.Destroyed += _ => dirty = true;
    }

    bool Thorned(BaseStructure s) => s.kind == StructureKind.Wall && !s.destroyed && !s.inactive;

    void Update()
    {
        int tier = defense.ThornTier;
        bool due = Time.time >= nextTick;
        if (dirty || due) { dirty = false; Rebuild(tier); }   // the tick also catches repaired walls
        if (!due) return;
        nextTick = Time.time + Tick;
        if (tier > 0) Hurt(tier);
    }

    // Creates the holders of walls that got an upgrade or became active, and shows the ones that stand.
    void Rebuild(int tier)
    {
        if (tier > 0 && spikeMesh == null) BuildMeshes();
        foreach (var s in defense.Walls)
        {
            if (s.kind != StructureKind.Wall) continue;
            holders.TryGetValue(s, out var h);
            bool show = tier > 0 && Thorned(s);
            if (h == null)
            {
                if (!show) continue;
                h = MakeHolder(s);
                holders[s] = h;
            }
            h.root.SetActive(show);
            h.spikes.SetActive(tier >= 1);
            h.wire.SetActive(tier >= 2);
        }
    }

    Holder MakeHolder(BaseStructure s)
    {
        var h = new Holder { root = new GameObject("Thorns_" + s.index) };
        h.root.transform.SetParent(parent, false);
        h.root.transform.position = s.center;
        h.root.transform.rotation = Quaternion.LookRotation(s.outward);
        h.root.transform.localScale = new Vector3(s.half.x * 2f / SegmentLength, 1f, 1f);
        h.spikes = Piece("Spikes", h.root.transform, spikeMesh, steelBlock);
        h.wire = Piece("Wire", h.root.transform, wireMesh, wireBlock);
        return h;
    }

    GameObject Piece(string name, Transform root, Mesh mesh, MaterialPropertyBlock block)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = defense.wallMaterial;
        // These runtime meshes bypass BaseDefense.Model, so apply the same matte wall shader here.
        Ps1Style.ConvertHierarchy(go);
        r.SetPropertyBlock(block);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    void Hurt(int tier)
    {
        var ants = AntManager.Instance;
        if (ants == null) return;
        float spike = BaseUpgrades.SpikeDps * Tick, wire = tier >= 2 ? BaseUpgrades.WireDps * Tick : 0f;
        reach.Clear();
        foreach (var s in defense.Walls) if (Thorned(s)) reach.Add(s);
        for (int i = ants.Alive.Count - 1; i >= 0; i--)
        {
            var a = ants.Alive[i];
            if (!a.alive || a.Hidden || !defense.NearBase(a.position, BaseUpgrades.ThornReach + 2f)) continue;
            bool touching = false;
            for (int k = 0; k < reach.Count && !touching; k++)
            {
                var s = reach[k];
                if (s.FlatDistance(a.position) > BaseUpgrades.ThornReach + a.Radius) continue;
                touching = Vector3.Dot(a.position - s.center, s.outward) > 0f;
            }
            if (!touching) continue;
            if (tier >= 2) a.slowUntil = Mathf.Max(a.slowUntil, Time.time + BaseUpgrades.WireSlowSeconds);
            ants.Damage(a, spike + wire, 0);
        }
    }

    // ---------- Meshes (local frame: x along the wall, y up, z out of the outer face) ----------

    void BuildMeshes()
    {
        steelBlock = new MaterialPropertyBlock();
        steelBlock.SetColor(BaseColorId, new Color(0.34f, 0.35f, 0.38f));
        steelBlock.SetTexture(BaseMapId, Texture2D.whiteTexture);
        steelBlock.SetFloat(WorldMapId, 0f);
        wireBlock = new MaterialPropertyBlock();
        wireBlock.SetColor(BaseColorId, new Color(0.5f, 0.42f, 0.34f));
        wireBlock.SetTexture(BaseMapId, Texture2D.whiteTexture);
        wireBlock.SetFloat(WorldMapId, 0f);

        float face = defense.settings.wallThickness * 0.5f, top = defense.settings.wallHeight;

        // Pyramids pointing out and slightly up, two rows.
        var v = new List<Vector3>();
        var t = new List<int>();
        foreach (float y in new[] { top * 0.3f, top * 0.65f })
            for (float x = -SegmentLength * 0.5f + 0.6f; x < SegmentLength * 0.5f; x += 1.25f)
                Pyramid(v, t, new Vector3(x, y, face), 0.16f, new Vector3(0f, 0.25f, 1.0f));
        spikeMesh = Make("WallSpikes", v, t);

        // A coil of wire along the top: two zigzag ribbons, double-sided.
        v = new List<Vector3>();
        t = new List<int>();
        foreach (float z in new[] { -0.2f, 0.25f })
            for (float x = -SegmentLength * 0.5f; x < SegmentLength * 0.5f - 0.01f; x += 0.5f)
            {
                bool up = Mathf.RoundToInt((x + SegmentLength) / 0.5f) % 2 == 0;
                float y0 = top + (up ? 0.1f : 0.85f), y1 = top + (up ? 0.85f : 0.1f);
                Ribbon(v, t, new Vector3(x, y0, z), new Vector3(x + 0.5f, y1, z), 0.07f);
            }
        Ribbon(v, t, new Vector3(-SegmentLength * 0.5f, top + 0.5f, 0f), new Vector3(SegmentLength * 0.5f, top + 0.5f, 0f), 0.09f);
        wireMesh = Make("WallWire", v, t);
    }

    static void Pyramid(List<Vector3> v, List<int> t, Vector3 baseCenter, float half, Vector3 tipOffset)
    {
        int o = v.Count;
        v.Add(baseCenter + new Vector3(-half, -half, 0f));
        v.Add(baseCenter + new Vector3(half, -half, 0f));
        v.Add(baseCenter + new Vector3(half, half, 0f));
        v.Add(baseCenter + new Vector3(-half, half, 0f));
        v.Add(baseCenter + tipOffset);
        // Four side faces (counter-clockwise seen from outside), no base: it sits on the wall.
        // Both windings, so no face is culled whatever the handedness.
        int[] tris = { 0, 4, 1, 1, 4, 2, 2, 4, 3, 3, 4, 0, 1, 4, 0, 2, 4, 1, 3, 4, 2, 0, 4, 3 };
        foreach (int i in tris) t.Add(o + i);
    }

    // Flat strip of the given width between two points in the XY plane, visible from both sides.
    static void Ribbon(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, float width)
    {
        Vector3 dir = (b - a).normalized;
        Vector3 side = Vector3.Cross(dir, Vector3.forward) * width * 0.5f;
        int o = v.Count;
        v.Add(a - side); v.Add(a + side); v.Add(b + side); v.Add(b - side);
        int[] tris = { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
        foreach (int i in tris) t.Add(o + i);
    }

    static Mesh Make(string name, List<Vector3> v, List<int> t)
    {
        var m = new Mesh { name = name };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        var uv = new Vector2[v.Count];
        m.uv = uv;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
