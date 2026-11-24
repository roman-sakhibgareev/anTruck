using System.Collections.Generic;
using UnityEngine;

// Seeded blueprint caches use named PoI landmarks and remain recoverable in ruins.
public partial class TownSystem
{
    // Cheapest first (HEAVY_ROCKET_WEAPONS.md prices).
    // Part ids (catalog), not WeaponDefinition names. Twins point at these through upgradeOf.
    public static readonly string[] LockedWeapons = { "weapon_rocket_block_16", "weapon_atgm_topattack", "weapon_rail_missiles", "weapon_rocket_pod_24", "weapon_rocket_block_12" };
    const float CacheReach = 12f;   // the wooden crate is 4x bigger now (TownCrate.Scale)
    const float CacheHintReach = 40f;

    readonly HashSet<string> unlockedWeapons = new HashSet<string>();

    const string Mk2Blueprint = "hq_warheads_mk2";
    readonly Dictionary<string, Site> blueprintSites = new Dictionary<string, Site>();
    readonly Dictionary<string, BlueprintCache> blueprintCaches = new Dictionary<string, BlueprintCache>();

    internal sealed class BlueprintCache
    {
        public string id;
        public string clue;
        public Vector3 point;
        public bool truckUpgrade;
        public CardTier tier;
        public TownCrate crate;
        public GameObject pickup;
    }

    void BeginCaches()
    {
        blueprintSites.Clear();
        blueprintCaches.Clear();
        Vector3 basePos = game.anthills != null ? game.anthills.BaseCenter : Vector3.zero;
        var parts = game.garage?.catalog?.parts;
        var ids = new List<string>(LockedWeapons);
        if (parts != null)
        {
            var advanced = new List<TruckPart>();
            foreach (var part in parts)
            {
                if (part == null || part.slot != PartSlot.Weapon || part.isDefault || part.secretOnly || part.weapon == null) continue;
                if (part.upgradeOf == null && part.basePrice < 2500 && !ids.Contains(part.id)) continue;
                advanced.Add(part);
                if ((Truck != null && Truck.Loadout != null && Truck.Loadout.WeaponOwned(part) > 0) || TowerHasBlueprint(part))
                    unlockedWeapons.Add(part.id);
            }
            foreach (var part in advanced)
                if (!ids.Contains(part.id)) ids.Add(part.id);

            var starterSlots = new HashSet<PartSlot>();
            foreach (var part in parts)
            {
                if (part == null || part.slot == PartSlot.Weapon || part.isDefault || part.secretOnly || part.basePrice <= 0) continue;
                if (starterSlots.Add(part.slot)) continue;
                if (TruckHasPart(part)) unlockedWeapons.Add(part.id);
                ids.Add(part.id);
            }
        }

        var blueprints = ids.ConvertAll(id =>
        {
            var part = game.garage?.catalog?.Find(id);
            bool truckUpgrade = part != null && part.slot != PartSlot.Weapon;
            return (id, truckUpgrade, tier: BlueprintTier(part, truckUpgrade), price: BlueprintBasePrice(part));
        });
        blueprints.Sort((a, b) =>
        {
            int cmp = a.tier.CompareTo(b.tier);
            if (cmp == 0) cmp = a.price.CompareTo(b.price);
            return cmp != 0 ? cmp : string.CompareOrdinal(a.id, b.id);
        });
        blueprints.Add((Mk2Blueprint, false, CardTier.Legendary, int.MaxValue));

        var villages = sites.FindAll(st => st.poi.kind == PoiKind.Village);
        villages.Sort(ByDistance);
        int placed = PlaceBlueprints(blueprints, villages, 0);
        if (placed < blueprints.Count)
        {
            var otherSites = sites.FindAll(st => st.poi.kind != PoiKind.Village);
            otherSites.Sort(ByDistance);
            PlaceBlueprints(blueprints, otherSites, placed);
        }

        int ByDistance(Site a, Site b)
        {
            int cmp = Flat(a.center - basePos).CompareTo(Flat(b.center - basePos));
            return cmp != 0 ? cmp : a.index.CompareTo(b.index);
        }
    }

    int PlaceBlueprints(List<(string id, bool truckUpgrade, CardTier tier, int price)> blueprints, List<Site> order, int first)
    {
        if (order.Count == 0) return first;
        int remaining = blueprints.Count - first;
        var anchors = order.ConvertAll(st => BuildCacheAnchors(st));
        var counts = new int[order.Count];
        // Give each site one slot per round, skipping sites that run out of viable anchors.
        for (int round = 0; remaining > 0; round++)
        {
            bool added = false;
            for (int i = 0; i < order.Count && remaining > 0; i++)
            {
                if (anchors[i].Count <= round) continue;
                counts[i]++;
                remaining--;
                added = true;
            }
            if (!added) break;
        }

        var models = (TownCrate.Model[])System.Enum.GetValues(typeof(TownCrate.Model));
        var rng = new System.Random(game.Seed ^ (order[0].index * 7919 + 53));
        for (int i = models.Length - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (models[i], models[j]) = (models[j], models[i]);
        }

        // Fill the balanced slots in distance order so rarity increases away from the base.
        int next = first;
        for (int i = 0; i < order.Count; i++)
        {
            var st = order[i];
            for (int j = 0; j < counts[i]; j++)
            {
                var blueprint = blueprints[next];
                var model = models[next % models.Length];
                next++;
                var cache = anchors[i][j];
                cache.id = blueprint.id;
                cache.truckUpgrade = blueprint.truckUpgrade;
                cache.tier = blueprint.tier;
                if (!unlockedWeapons.Contains(cache.id))
                {
                    cache.crate = TownCrate.Create(transform, cache.point, (st.index * 137) % 360, model);
                    st.caches.Add(cache);
                }
                blueprintCaches[cache.id] = cache;
                blueprintSites[cache.id] = st;
            }
        }
        return next;
    }

    static int BlueprintBasePrice(TruckPart part)
    {
        if (part == null) return 0;
        int price = part.basePrice;
        var ancestor = part.upgradeOf;
        for (int i = 0; i < 4 && ancestor != null; i++, ancestor = ancestor.upgradeOf)
            price += ancestor.basePrice;
        return price;
    }

    static CardTier BlueprintTier(TruckPart part, bool truckUpgrade)
    {
        if (part == null) return CardTier.Common;
        int price = BlueprintBasePrice(part);
        if (truckUpgrade)
        {
            if (price >= 2000) return CardTier.Legendary;
            if (price >= 750) return CardTier.Epic;
            if (price >= 300) return CardTier.Rare;
            return price >= 150 ? CardTier.Uncommon : CardTier.Common;
        }

        if (price >= 10000) return CardTier.Legendary;
        if (price >= 6000) return CardTier.Epic;
        if (price >= 3000) return CardTier.Rare;
        return price >= 1500 ? CardTier.Uncommon : CardTier.Common;
    }

    bool TruckHasPart(TruckPart part)
    {
        if (Truck == null) return false;
        if (Truck.Loadout?.CommittedPart(part.slot) == part) return true;
        var parked = Truck.State.parkedTrucks;
        if (parked == null) return false;
        foreach (var truck in parked)
            if (truck?.parts != null && System.Array.IndexOf(truck.parts, part.id) >= 0) return true;
        return false;
    }

    bool TowerHasBlueprint(TruckPart part)
    {
        var towers = game.baseController.defense?.Towers;
        if (towers == null) return false;
        foreach (var tower in towers.Towers)
            if (tower.part == part) return true;
        return false;
    }

    static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    List<BlueprintCache> BuildCacheAnchors(Site st)
    {
        var plan = PoiPlanner.Plan(st.poi);
        var authored = new List<BlueprintCache>();
        var other = new List<BlueprintCache>();
        var rng = new System.Random(game.Seed ^ (st.index * 7919 + 13));
        foreach (var prop in plan.props)
        {
            string clue;
            switch (prop.name)
            {
                case "Trailer_Tank_Rusty": clue = "у заводского прицепа"; break;
                case "Pipe_Stack": clue = "у штабеля труб"; break;
                case "Cable_Drum": clue = "у кабельной катушки"; break;
                case "Transformer_Substation": clue = "у трансформаторной будки"; break;
                case "Van_UAZ452_Bukhanka": clue = "у старого фургона"; break;
                default: continue;
            }
            foreach (var dir in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
                AddAnchor(authored, prop.pos + dir * 9f, clue);
        }
        foreach (var b in plan.buildings)
        {
            if (string.IsNullOrEmpty(b.name)) continue;
            Quaternion rot = Quaternion.Euler(0f, b.yaw, 0f);
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 offset = rot * new Vector3(side * (b.width * 0.5f + 8f), 0f, 0f);
                AddAnchor(other, b.pos + new Vector2(offset.x, offset.z), $"у здания «{b.name}»");
            }
        }
        Shuffle(authored);
        Shuffle(other);
        authored.AddRange(other);
        var result = new List<BlueprintCache>();
        foreach (var anchor in authored)
            if (!result.Exists(x => Flat(x.point - anchor.point) < 16f)) result.Add(anchor);
        if (st.poi.kind == PoiKind.Village && result.Count < 6)
        {
            var yards = new List<BlueprintCache>();
            for (float x = -plan.half.x + 10f; x <= plan.half.x - 10f; x += 8f)
                for (float z = -plan.half.y + 10f; z <= plan.half.y - 10f; z += 8f)
                    AddAnchor(yards, new Vector2(x, z), "во дворах деревни");
            Shuffle(yards);
            foreach (var anchor in yards)
            {
                if (result.Exists(x => Flat(x.point - anchor.point) < 16f)) continue;
                result.Add(anchor);
                if (result.Count >= 6) break;
            }
        }
        return result;

        void AddAnchor(List<BlueprintCache> list, Vector2 local, string clue)
        {
            if (Mathf.Abs(local.x) > plan.half.x - 10f || Mathf.Abs(local.y) > plan.half.y - 10f) return;
            Vector2 world = plan.World(local);
            if (!TryDriveablePoint(st, world, out var point)) return;
            if (plan.props.Exists(prop => Vector2.Distance(prop.pos, local) < 5f)) return;
            if (plan.roads.Exists(road => PointToSegment(local, road.a, road.b) < road.halfWidth + 3f)) return;
            list.Add(new BlueprintCache { point = point, clue = clue });
        }

        void Shuffle(List<BlueprintCache> values)
        {
            for (int i = values.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (values[i], values[j]) = (values[j], values[i]);
            }
        }
    }

    static float PointToSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 delta = b - a;
        float t = delta.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(point - a, delta) / delta.sqrMagnitude) : 0f;
        return Vector2.Distance(point, a + t * delta);
    }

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

    static string FirstBlueprint(Site st) => st.caches.Count > 0 ? st.caches[0].id : null;

    void DestroyCaches(Site st)
    {
        foreach (var cache in st.caches) DestroyCache(cache);
        st.caches.Clear();
    }

    void DestroyCache(BlueprintCache cache)
    {
        if (cache.crate != null) Destroy(cache.crate.gameObject);
        if (cache.pickup != null) Destroy(cache.pickup);
        cache.crate = null;
        cache.pickup = null;
    }

    BlueprintCache CacheNear(Vector3 p, float reach, bool openedOnly, out Site site)
    {
        site = null;
        BlueprintCache nearest = null;
        foreach (var st in sites)
            foreach (var cache in st.caches)
            {
                float distance = Flat(cache.point - p);
                if (distance >= reach) continue;
                bool open = cache.crate != null && cache.crate.Broken;
                if (openedOnly && !open) continue;
                if (open && cache.pickup == null)
                    cache.pickup = TownProps.Crate(transform, cache.point, cache.crate.transform.eulerAngles.y, cache.truckUpgrade, cache.tier);
                nearest = cache;
                site = st;
                reach = distance;
            }
        return nearest;
    }

    string CacheHint(Vector3 p)
    {
        var cache = CacheNear(p, CacheHintReach, false, out _);
        if (cache == null) return null;
        if (!cache.crate.Broken) return SovietUI.Rich.Mute($"Деревянный ящик {cache.clue} — разбейте его");
        if (Flat(cache.point - p) > CacheReach) return SovietUI.Rich.Hi("Тайник открыт") + " — подъедьте к ящику";
        return SovietUI.Rich.Hi("E") + $" — забрать чертежи: {WeaponName(cache.id)}";
    }

    bool TryCache(Vector3 p)
    {
        var cache = CacheNear(p, CacheReach, true, out var st);
        if (cache == null) return false;
        unlockedWeapons.Add(cache.id);
        st.caches.Remove(cache);
        DestroyCache(cache);
        Sfx.Play2D(Sfx.Id.Pickup, 1f);
        Toast($"Найден тайник: {WeaponName(cache.id)}. Открыта возможность покупки или исследования");
        OnCacheTaken(cache.id);
        game.Save();
        return true;
    }

    string WeaponName(string id)
    {
        if (id == Mk2Blueprint) return "Чертежи ракет Mk2";
        var part = game.garage != null && game.garage.catalog != null ? game.garage.catalog.Find(id) : null;
        return part != null ? part.displayName : id;
    }

    // Garage / purchase gate: null = may be bought; else a short reason for the deal button.
    public static string LockReason(TruckPart part)
    {
        var t = Instance;
        if (t == null || !t.begun || part == null) return null;
        return t.BlueprintLock(part.id);
    }

    string BlueprintLock(string id)
    {
        if (!blueprintSites.TryGetValue(id, out var st) || unlockedWeapons.Contains(id)) return null;
        return st.Revealed ? $"Чертежи: {st.Name}, {blueprintCaches[id].clue}" : "Найдите чертежи в заброшенных объектах карты";
    }

    public static string Mk2ResearchLock => Instance != null && Instance.begun ? Instance.BlueprintLock(Mk2Blueprint) : null;

    public void DebugUnlockAllWeapons()
    {
        unlockedWeapons.UnionWith(blueprintSites.Keys);
        foreach (var st in sites) DestroyCaches(st);
    }
}
