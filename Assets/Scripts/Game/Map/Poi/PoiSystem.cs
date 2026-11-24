using System.Collections.Generic;
using UnityEngine;

// Builds and runs the buildings of the points of interest (Docs/Design/MAP_POI.md): sites come from
// AnthillSettings.pois (written by the scene builder), layouts from PoiPlanner. Streams the detailed meshes by
// distance to the camera, routes blasts, saves damaged buildings.
public class PoiSystem : MonoBehaviour
{
    public static PoiSystem Instance { get; private set; }
    public static readonly List<PoiBuilding> Buildings = new List<PoiBuilding>();
    public static PoiSite[] Sites { get; private set; } = new PoiSite[0];

    public static float DetailRange = 380f, FreeRange = 520f, DamagedRange = 1600f;
    const int ChecksPerFrame = 24;
    int cursor;

    // Called from GameManager.Awake, before the ants pick their hill sites (the colliders keep hills out of buildings).
    public static void Build(AnthillSettings settings)
    {
        Clear();
        if (settings == null || settings.pois == null || settings.pois.Length == 0) return;
        Sites = settings.pois;
        var root = new GameObject("PointsOfInterest");
        Instance = root.AddComponent<PoiSystem>();
        for (int si = 0; si < Sites.Length; si++)
        {
            var site = Sites[si];
            var plan = PoiPlanner.Plan(site);
            var siteRoot = new GameObject(string.IsNullOrEmpty(site.name) ? site.kind.ToString() : site.name).transform;
            siteRoot.SetParent(root.transform, false);
            for (int bi = 0; bi < plan.buildings.Count; bi++)
            {
                if (bi < 64 && ((site.skip >> bi) & 1L) != 0) continue;
                var spec = plan.buildings[bi];
                float hi = float.MinValue, lo = float.MaxValue;
                foreach (var c in plan.Corners(spec, 0.6f))
                {
                    float h = Height(c);
                    hi = Mathf.Max(hi, h); lo = Mathf.Min(lo, h);
                }
                Vector2 p = plan.World(spec.pos);
                float centre = Height(p);
                hi = Mathf.Max(hi, centre); lo = Mathf.Min(lo, centre);
                float floor = hi + 0.05f;
                Vector3 pos = new Vector3(p.x, floor, p.y);
                int seed = site.seed * 131 + bi * 7919;
                var b = PoiBuilding.Create(siteRoot, si, bi, spec, seed, pos, plan.WorldYaw(spec.yaw), floor - lo + 0.6f);
                Buildings.Add(b);
            }
            if (site.kind != PoiKind.Village) PoiGroundDetail.Build(siteRoot, plan, site);   // pavements, markings, street furniture (MAP_POI_DETAILS.md)
        }
        Physics.SyncTransforms();
    }

    public static void Clear()
    {
        if (Instance != null) Destroy(Instance.gameObject);
        Instance = null;
        Buildings.Clear();
        Sites = new PoiSite[0];
    }

    public static float Height(Vector2 xz)
    {
        Vector3 w = new Vector3(xz.x, 0f, xz.y);
        foreach (var t in Terrain.activeTerrains)
        {
            if (t == null || t.terrainData == null) continue;
            Vector3 o = t.transform.position, s = t.terrainData.size;
            if (w.x >= o.x && w.x <= o.x + s.x && w.z >= o.z && w.z <= o.z + s.z) return t.SampleHeight(w) + o.y;
        }
        var a = Terrain.activeTerrain;
        return a != null ? a.SampleHeight(w) + a.transform.position.y : 0f;
    }

    void Update()
    {
        var cam = Camera.main;
        if (cam == null || Buildings.Count == 0) return;
        Vector3 eye = cam.transform.position;
        bool built = false;
        int n = Mathf.Min(ChecksPerFrame, Buildings.Count);
        for (int k = 0; k < n; k++)
        {
            cursor = (cursor + 1) % Buildings.Count;
            var b = Buildings[cursor];
            if (b == null || b.Ruined) continue;
            Vector3 d = b.transform.position - eye; d.y = 0f;
            float dist = d.magnitude - Mathf.Max(b.Spec.width, b.Spec.depth) * 0.5f;
            bool damaged = b.Stage > 0, keep = b.NeedsDetail;   // the shell shows no damage: damaged buildings keep the full mesh much further out
            if (!b.DetailBuilt && dist < (damaged ? DamagedRange : DetailRange) && !built) { b.SetDetail(true); built = true; }   // one build per frame
            else if (b.DetailBuilt && !keep && dist > (damaged ? DamagedRange + 140f : FreeRange)) b.SetDetail(false);
        }
    }

    // ---- damage ----

    // Explosion: every building whose collider surface is within 'radius'. A burst ignores most of the armour.
    public static int Blast(Vector3 center, float radius, float caliberMm, float power)
    {
        int broke = 0;
        float baseDamage = MapDestructibles.PropDamage(caliberMm) * power;
        float f = Mathf.Max(0.5f, PoiBuilding.ArmorFactor(caliberMm));
        TownCrate.Blast(center, radius, baseDamage);   // wooden cache crates
        TownPump.Blast(center, radius, baseDamage);   // fuel pumps of the POIs (TOWNS.md)
        foreach (var b in Buildings)
        {
            if (b == null || b.Ruined) continue;
            Vector3 d = b.transform.position - center; d.y = 0f;
            if (d.magnitude > radius + Mathf.Max(b.Spec.width, b.Spec.depth) * 0.75f + 4f) continue;
            float gap = float.MaxValue;
            foreach (var c in b.GetComponents<Collider>())
                if (c.enabled) gap = Mathf.Min(gap, Vector3.Distance(c.ClosestPoint(center), center));
            if (gap > radius) continue;
            float k = 1f - Mathf.Clamp01(gap / radius) * 0.5f;
            if (b.Hurt(baseDamage * k * f, center, b.transform.position - center)) broke++;
        }
        return broke;
    }

    // A blast owns the hit set: changing colliders after damage cannot make the next wave slice hit twice.
    public static void Shockwave(Vector3 center, float radius, HashSet<PoiBuilding> hit)
    {
        foreach (var b in Buildings)
        {
            if (b == null || b.Ruined || hit.Contains(b)) continue;
            Vector3 local = b.transform.InverseTransformPoint(center);
            local.x = Mathf.Clamp(local.x, -b.Spec.width * 0.5f, b.Spec.width * 0.5f);
            local.z = Mathf.Clamp(local.z, -b.Spec.depth * 0.5f, b.Spec.depth * 0.5f);
            Vector3 nearest = b.transform.TransformPoint(local);
            Vector3 gap = nearest - center; gap.y = 0f;
            if (gap.sqrMagnitude > radius * radius) continue;
            hit.Add(b);
            b.ShockwaveHit(center);
        }
    }

    public static PoiBuilding Nearest(Vector3 pos, bool aliveOnly = true)
    {
        PoiBuilding best = null;
        float bd = float.MaxValue;
        foreach (var b in Buildings)
        {
            if (b == null || (aliveOnly && b.Ruined)) continue;
            float d = (b.transform.position - pos).sqrMagnitude;
            if (d < bd) { bd = d; best = b; }
        }
        return best;
    }

    // Site whose rectangle contains a world point (-1 = none).
    public static int SiteAt(Vector3 pos, float margin = 0f)
    {
        for (int i = 0; i < Sites.Length; i++)
        {
            var plan = new PoiPlan { site = Sites[i], half = PoiPlanner.HalfExtents(Sites[i]) };
            plan.SetFrame();
            if (plan.Contains(new Vector2(pos.x, pos.z), margin)) return i;
        }
        return -1;
    }

    // ---- save ----

    public static PoiBuildingSave[] Capture()
    {
        var list = new List<PoiBuildingSave>();
        foreach (var b in Buildings)
            if (b != null && (b.Hp < b.MaxHp - 0.01f || b.AnyInfested))
                list.Add(new PoiBuildingSave { site = b.SiteIndex, index = b.Index, hp = b.Hp, sec = b.SectionHp(), inf = b.InfestMask() });
        return list.ToArray();
    }

    // Repairs every building, then applies the saved damage (null = all intact).
    public static void ResetWorld(PoiBuildingSave[] saved)
    {
        Dictionary<long, PoiBuildingSave> hp = null;
        if (saved != null)
        {
            hp = new Dictionary<long, PoiBuildingSave>();
            foreach (var s in saved) if (s != null) hp[((long)s.site << 32) | (uint)s.index] = s;
        }
        foreach (var b in Buildings)
        {
            if (b == null) continue;
            b.ClearInfestation();
            float h = b.MaxHp;
            if (hp != null && hp.TryGetValue(((long)b.SiteIndex << 32) | (uint)b.Index, out var v))
            {
                b.SetInfestMask(v.inf);
                h = b.MaxHp;
                if (v.sec != null && v.sec.Length > 1 && b.ResetSections(v.sec)) continue;
                h = v.hp;
            }
            b.ResetTo(h);
        }
    }
}
