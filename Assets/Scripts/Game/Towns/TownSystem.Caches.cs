using System.Collections.Generic;
using UnityEngine;

// Phase 6: rocket weapon caches. The five advanced rocket weapons cannot be bought until their cache is found
// in a POI (institutes and factories first, nearest POI = cheapest weapon). The cache sits behind the walls of
// a wooden crate standing in the POI (TownCrate, four demolition stages): smash it, then E at the cache. Finding it unlocks buying.
// A razed POI keeps its cache in the rubble, so no weapon can be lost for good.
public partial class TownSystem
{
    // Cheapest first (HEAVY_ROCKET_WEAPONS.md prices).
    // Part ids (catalog), not WeaponDefinition names. Twins point at these through upgradeOf.
    public static readonly string[] LockedWeapons = { "weapon_rocket_block_16", "weapon_atgm_topattack", "weapon_rail_missiles", "weapon_rocket_pod_24", "weapon_rocket_block_12" };
    const float CacheReach = 12f;   // the wooden crate is 4x bigger now (TownCrate.Scale)
    const float CacheHintReach = 40f;

    readonly HashSet<string> unlockedWeapons = new HashSet<string>();

    void BeginCaches()
    {
        var order = new List<Site>();
        foreach (var st in sites) if (st.poi.kind == PoiKind.Institute || st.poi.kind == PoiKind.Factory) order.Add(st);
        Vector3 basePos = game.anthills != null ? game.anthills.BaseCenter : Vector3.zero;
        order.Sort((a, b) => Flat(a.center - basePos).CompareTo(Flat(b.center - basePos)));
        if (order.Count < LockedWeapons.Length)
        {
            var more = new List<Site>();
            foreach (var st in sites) if (st.poi.kind == PoiKind.Sanatorium || st.poi.kind == PoiKind.Town || st.poi.kind == PoiKind.City) more.Add(st);
            more.Sort((a, b) => Flat(a.center - basePos).CompareTo(Flat(b.center - basePos)));
            foreach (var st in more) { if (order.Count >= LockedWeapons.Length) break; order.Add(st); }
        }
        for (int i = 0; i < order.Count && i < LockedWeapons.Length; i++)
        {
            var st = order[i];
            st.cacheWeapon = LockedWeapons[i];
            if (unlockedWeapons.Contains(st.cacheWeapon)) st.s.cacheTaken = true;
            else
            {
                var rng = new System.Random(st.index * 7919 + 13);
                Vector3 spot = CrateSpot(st, rng);
                st.crate = TownCrate.Create(transform, spot, (float)rng.NextDouble() * 360f);
            }
        }
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    // A free spot inside the POI: clear of every building and of the pump.
    Vector3 CrateSpot(Site st, System.Random rng)
    {
        for (int i = 0; i < 80; i++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = st.radius * (0.15f + 0.7f * (float)rng.NextDouble());
            var p = st.center + new Vector3(Mathf.Sin(a) * d, 0f, Mathf.Cos(a) * d);
            bool ok = true;
            foreach (var b in st.buildings)
            {
                if (b == null) continue;
                float half = 0.5f * Mathf.Sqrt(b.Spec.width * b.Spec.width + b.Spec.depth * b.Spec.depth) + 3f;
                if (Flat(b.transform.position - p) < half) { ok = false; break; }
            }
            if (ok && st.pump != null && Flat(st.pump.transform.position - p) < 8f) ok = false;
            if (!ok) continue;
            p.y = PoiSystem.Height(new Vector2(p.x, p.z));
            return p;
        }
        var q = st.center + new Vector3(st.radius * 0.5f, 0f, 0f);
        q.y = PoiSystem.Height(new Vector2(q.x, q.z));
        return q;
    }

    bool CacheOpen(Site st) => st.crate == null || st.crate.Broken;

    Vector3 CacheSpot(Site st)
    {
        if (st.crate == null) return st.center;
        return st.crate.transform.position;
    }

    // The crate shows once the building is broken open (checked by the hint pass, cheap).
    void SyncCrate(Site st)
    {
        bool want = st.cacheWeapon != null && !st.s.cacheTaken && CacheOpen(st);
        if (want == (st.cacheCrate != null)) return;
        if (!want) { Destroy(st.cacheCrate); st.cacheCrate = null; return; }
        st.cacheCrate = TownProps.Crate(transform, CacheSpot(st), st.crate != null ? st.crate.transform.eulerAngles.y : 0f);
    }

    Site CacheSiteNear(Vector3 p, float reach)
    {
        foreach (var st in sites)
        {
            if (st.cacheWeapon == null || st.s.cacheTaken) continue;
            SyncCrate(st);
            if ((CacheSpot(st) - p).sqrMagnitude < reach * reach) return st;
        }
        return null;
    }

    string CacheHint(Vector3 p)
    {
        var st = CacheSiteNear(p, CacheHintReach);
        if (st == null) return null;
        if (!CacheOpen(st)) return SovietUI.Rich.Mute("В заброшенном объекте стоит деревянный ящик с оружием — разбейте его");
        if ((CacheSpot(st) - p).sqrMagnitude > CacheReach * CacheReach) return SovietUI.Rich.Hi("Тайник с оружием открыт") + " — подъедьте к ящику";
        return SovietUI.Rich.Hi("E") + $" — забрать из тайника: {WeaponName(st.cacheWeapon)}";
    }

    bool TryCache(Vector3 p)
    {
        var st = CacheSiteNear(p, CacheReach);
        if (st == null || !CacheOpen(st)) return false;
        st.s.cacheTaken = true;
        unlockedWeapons.Add(st.cacheWeapon);
        SyncCrate(st);
        Sfx.Play2D(Sfx.Id.Pickup, 1f);
        Toast($"Найден тайник: {WeaponName(st.cacheWeapon)}. Теперь его можно купить в гараже");
        OnCacheTaken(st);
        game.Save();
        return true;
    }

    string WeaponName(string id)
    {
        var part = game.garage != null && game.garage.catalog != null ? game.garage.catalog.Find(id) : null;
        return part != null ? part.displayName : id;
    }

    // Garage / purchase gate: null = may be bought; else a short reason for the deal button.
    public static string LockReason(TruckPart part)
    {
        var t = Instance;
        if (t == null || !t.begun || part == null || part.slot != PartSlot.Weapon) return null;
        string id = part.Root.id;
        if (System.Array.IndexOf(LockedWeapons, id) < 0 || t.unlockedWeapons.Contains(id)) return null;
        foreach (var st in t.sites)
            if (st.cacheWeapon == id) return st.Revealed ? $"Найдите тайник: {st.Name}" : "Найдите тайник в заброшенных объектах карты";
        return null;   // no POI holds it (small test maps): free to buy
    }

    public void DebugUnlockAllWeapons()
    {
        foreach (var w in LockedWeapons) unlockedWeapons.Add(w);
        foreach (var st in sites) if (st.cacheWeapon != null) { st.s.cacheTaken = true; SyncCrate(st); }
    }
}
