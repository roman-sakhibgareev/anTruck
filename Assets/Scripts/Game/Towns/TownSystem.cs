using System.Collections.Generic;
using UnityEngine;

// What the map's points of interest mean for the game (Docs/Design/TOWNS.md): who holds each POI (ants take
// them, the player clears them, outposts, razed ruins), street fighting (buildings block ant sight, ambushes),
// fuel pumps, survivors, outposts, rocket weapon caches and the HQ missions board. One partial per phase.
// Lives on the GameManager object; PoiSystem builds the buildings first.
public partial class TownSystem : MonoBehaviour
{
    public static TownSystem Instance { get; private set; }
    // Context hint for the HUD (GameUI.HintText), rewritten every frame.
    public static string Hint { get; private set; }

    const float TickStep = 1f;
    const float ResettleBlock = 1200f;      // s after clearing before ants may settle in the POI again (one game day)
    const float RazedShare = 0.6f;          // share of ruined buildings that razes a POI
    const float InfestMargin = 40f;         // hills this far past the built-up radius still hold the POI
    const float RazedRewardMul = 0.3f;

    public class Site
    {
        public int index;
        public PoiSite poi;
        public TownSiteSave s;
        public Vector3 center;
        public float radius;
        public readonly List<PoiBuilding> buildings = new List<PoiBuilding>();
        public int hills;                   // living anthills holding it (refreshed every tick)
        public float ruinedShare;
        public float ambushReadyAt;
        public float outpostHurtAt = -1e9f;
        public GameObject infestRoot;
        // phase objects
        public TownPump pump;
        internal readonly List<BlueprintCache> caches = new List<BlueprintCache>();
        public Vector3[] ruinStops;
        public GameObject recorderWreck;
        public Vector3 outpostSpot;
        public GameObject outpostRoot;
        public readonly List<OutpostTower> towers = new List<OutpostTower>();

        public TownOwner Owner => (TownOwner)s.owner;
        public bool Razed => ruinedShare >= RazedShare;
        public string Name => string.IsNullOrEmpty(poi.name) ? KindName(poi.kind) : poi.name;
        public bool Revealed => FogOfWar.Revealed(center);
    }

    readonly List<Site> sites = new List<Site>();
    public IReadOnlyList<Site> Sites => sites;
    GameManager game;
    float tickTimer;
    bool begun, firstTick;
    int[] perks = new int[5];
    int[] legacyPerks = new int[4];

    float Now => game != null ? game.GameTime : 0f;
    TruckEntity Truck => game != null ? game.LocalTruck : null;

    public static TownSystem Create(GameManager game)
    {
        var t = game.gameObject.AddComponent<TownSystem>();
        t.game = game;
        Instance = t;
        return t;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ---------- start / save ----------

    // New game (null) or a loaded save. Called before the ants are initialised on a new game (their town sites ask BlocksSettle).
    public void Begin(TownSave saved)
    {
        foreach (var st in sites) DestroySiteObjects(st);
        ClearLarvae();
        sites.Clear();
        var pois = PoiSystem.Sites;
        int villageIndex = 0;
        for (int i = 0; i < pois.Length; i++)
        {
            var p = pois[i];
            // Plain villages follow the same baked order as MapIntel's settings.villages labels.
            if (p.kind == PoiKind.Village) p.name = MapNames.Village(villageIndex++);
            var st = new Site { index = i, poi = p, radius = Mathf.Max(40f, p.radius) };
            st.center = new Vector3(p.center.x, PoiSystem.Height(p.center), p.center.y);
            st.s = new TownSiteSave { site = i };
            if (saved != null && saved.sites != null)
                foreach (var r in saved.sites) if (r != null && r.site == i) st.s = r;
            sites.Add(st);
        }
        foreach (var b in PoiSystem.Buildings)
            if (b != null && b.SiteIndex >= 0 && b.SiteIndex < sites.Count) sites[b.SiteIndex].buildings.Add(b);

        villageLarvaeMask = saved != null && saved.villageLarvae != null ? (long[])saved.villageLarvae.Clone() : new long[0];
        perks = new int[5];
        legacyPerks = saved?.legacyPerks ?? saved?.perks ?? new int[4];
        if (saved != null && saved.perks != null)
            for (int i = 0; i < Mathf.Min(perks.Length, saved.perks.Length); i++) perks[i] = saved.perks[i];
        unlockedWeapons.Clear();
        if (saved != null && saved.unlockedWeapons != null) unlockedWeapons.UnionWith(saved.unlockedWeapons);

        BeginPumps();
        BeginCaches();
        BeginSurvivors(saved);
        BeginOutposts();
        BeginMissions(saved);
        begun = true;
        firstTick = true;
        tickTimer = 0f;
    }

    public TownSave Capture()
    {
        if (!begun) return null;
        var list = new TownSiteSave[sites.Count];
        for (int i = 0; i < sites.Count; i++) list[i] = sites[i].s;
        var save = new TownSave
        {
            sites = list,
            perks = (int[])perks.Clone(),
            legacyPerks = (int[])legacyPerks.Clone(),
            unlockedWeapons = new List<string>(unlockedWeapons).ToArray(),
            villageLarvae = villageLarvaeMask,
        };
        CaptureSurvivors(save);
        CaptureMissions(save);
        return save;
    }

    void DestroySiteObjects(Site st)
    {
        if (st.infestRoot != null) Destroy(st.infestRoot);
        if (st.pump != null) Destroy(st.pump.gameObject);
        DestroyCaches(st);
        if (st.recorderWreck != null) Destroy(st.recorderWreck);
        if (st.outpostRoot != null) Destroy(st.outpostRoot);
        st.towers.Clear();
    }

    // ---------- tick ----------

    void Update()
    {
        Hint = null;
        if (!begun || game == null || !game.IsStarted || game.IsPaused) return;
        float dt = Time.deltaTime;
        UpdateFueling(dt);
        tickTimer -= dt;
        if (tickTimer <= 0f)
        {
            tickTimer = TickStep;
            TickOwners();
            TickLarvae();
            TickAmbush();
            TickPumps();
            TickSurvivors(TickStep);
            TickOutposts(TickStep);
            TickMissions();
            TickPerks(TickStep);
            firstTick = false;
        }
        UpdateTruckSite();
        UpdateLarvae();
        UpdateOutpostServices(dt);
        UpdateHints();
    }

    void TickOwners()
    {
        var anthills = game.anthills;
        foreach (var st in sites)
        {
            int hills = 0;
            if (anthills != null)
                foreach (var h in anthills.Anthills)
                {
                    if (h == null || !h.IsAlive) continue;
                    Vector3 d = h.position - st.center; d.y = 0f;
                    if (d.magnitude <= st.radius + InfestMargin) hills++;
                }
            st.hills = hills;
            int ruined = 0;
            foreach (var b in st.buildings) if (b != null && b.Ruined) ruined++;
            st.ruinedShare = st.buildings.Count > 0 ? ruined / (float)st.buildings.Count : 0f;

            var owner = st.Owner;
            if (hills > 0)
            {
                if (owner == TownOwner.Outpost) LoseOutpost(st, "муравьи заняли заставу");
                if (st.Owner != TownOwner.Infested)
                {
                    st.s.owner = (int)TownOwner.Infested;
                    st.s.rewarded = false;
                    if (!firstTick && st.Revealed) Toast($"Муравьи заняли {st.Name}");
                }
            }
            else if (owner == TownOwner.Infested)
            {
                st.s.owner = (int)(st.Razed ? TownOwner.Razed : TownOwner.Cleared);
                st.s.clearedAt = Now;
                if (!st.s.rewarded && !firstTick) PayClearReward(st);
                st.s.rewarded = true;
            }
            else if ((owner == TownOwner.Neutral || owner == TownOwner.Cleared) && st.Razed)
            {
                st.s.owner = (int)TownOwner.Razed;
                if (!firstTick && st.Revealed) Toast($"{st.Name} стёрт с лица земли");
            }
            SyncInfestation(st);
        }
    }

    void PayClearReward(Site st)
    {
        int level = Truck != null && Truck.Experience != null ? Truck.Experience.Level : 1;
        float kind = KindReward(st.poi.kind);
        float mul = st.Razed ? RazedRewardMul : 1f;
        int bio = Mathf.RoundToInt((150f + 4f * level) * kind * mul);
        int xp = Mathf.RoundToInt(12f * level * kind * mul);
        game.baseController.Storage += bio;
        if (Truck != null && Truck.Experience != null) Truck.Experience.Add(xp);
        Sfx.Play2D(Sfx.Id.LevelUp, 0.7f);
        Toast(st.Razed
            ? $"{st.Name}: муравьи выбиты, но от посёлка остались руины. +{bio} био, +{xp} опыта"
            : $"{st.Name} очищен от муравьёв! +{bio} био, +{xp} опыта");
        OnSiteCleared(st);
    }

    static float KindReward(PoiKind k)
    {
        switch (k)
        {
            case PoiKind.Town: return 1.3f;
            case PoiKind.City: return 2.4f;
            case PoiKind.Sanatorium: return 1.5f;
            case PoiKind.Factory: return 1.8f;
            case PoiKind.Institute: return 2.1f;
            default: return 1f;
        }
    }

    public static string KindName(PoiKind k)
    {
        switch (k)
        {
            case PoiKind.Town: return "посёлок";
            case PoiKind.City: return "город";
            case PoiKind.Sanatorium: return "санаторий";
            case PoiKind.Factory: return "завод";
            case PoiKind.Institute: return "НИИ";
            default: return "деревня";
        }
    }

    public static string OwnerName(TownOwner o)
    {
        switch (o)
        {
            case TownOwner.Infested: return "занят муравьями";
            case TownOwner.Cleared: return "очищен";
            case TownOwner.Outpost: return "застава";
            case TownOwner.Razed: return "руины";
            default: return "заброшен";
        }
    }

    void Toast(string text)
    {
        if (game != null && game.ui != null) game.ui.ShowToast(text);
    }

    // ---------- ants: settling, Director ----------

    // A cleared POI keeps ants out for a game day; an outpost keeps them out while it stands (they raid it instead).
    public static bool BlocksSettle(Vector3 pos)
    {
        var t = Instance;
        if (t == null || !t.begun) return false;
        foreach (var st in t.sites)
        {
            var o = st.Owner;
            if (o == TownOwner.Neutral || o == TownOwner.Infested) continue;
            Vector3 d = pos - st.center; d.y = 0f;
            if (d.magnitude > st.radius + InfestMargin) continue;
            if (o == TownOwner.Outpost) return true;
            if (t.Now - st.s.clearedAt < ResettleBlock) return true;
        }
        return false;
    }

    // Share of the non-village POIs held by ants (a small Director pressure input).
    public static float InfestedShare
    {
        get
        {
            var t = Instance;
            if (t == null || t.sites.Count == 0) return 0f;
            int n = 0, all = 0;
            foreach (var st in t.sites)
            {
                if (st.poi.kind == PoiKind.Village) continue;
                all++;
                if (st.Owner == TownOwner.Infested) n++;
            }
            return all > 0 ? n / (float)all : 0f;
        }
    }

    public IReadOnlyList<Site> SiteList => sites;

    public Site SiteNear(Vector3 pos, float margin)
    {
        Site best = null;
        float bd = float.MaxValue;
        foreach (var st in sites)
        {
            Vector3 d = pos - st.center; d.y = 0f;
            float m = d.magnitude;
            if (m <= st.radius + margin && m < bd) { bd = m; best = st; }
        }
        return best;
    }

    // ---------- infestation look (placeholder: dirt mounds and dark resin at the buildings) ----------

    void SyncInfestation(Site st)
    {
        bool want = st.Owner == TownOwner.Infested;
        if (want == (st.infestRoot != null)) return;
        if (!want) { Destroy(st.infestRoot); st.infestRoot = null; return; }
        st.infestRoot = new GameObject("Infestation_" + st.index);
        st.infestRoot.transform.SetParent(transform, false);
        var rng = new System.Random(st.poi.seed * 7 + 11);
        int made = 0;
        foreach (var b in st.buildings)
        {
            if (b == null || made > 40) break;
            int n = 1 + rng.Next(3);
            for (int i = 0; i < n; i++)
            {
                var spec = b.Spec;
                float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                Vector3 local = rng.NextDouble() < 0.6
                    ? new Vector3(((float)rng.NextDouble() - 0.5f) * spec.width, 0f, side * (spec.depth * 0.5f + 1.2f))
                    : new Vector3(side * (spec.width * 0.5f + 1.2f), 0f, ((float)rng.NextDouble() - 0.5f) * spec.depth);
                Vector3 w = b.transform.TransformPoint(local);
                w.y = PoiSystem.Height(new Vector2(w.x, w.z));
                TownProps.Mound(st.infestRoot.transform, w, 1.6f + (float)rng.NextDouble() * 2.2f, rng);
                made++;
            }
        }
    }

    // ---------- HUD hints / E ----------

    void UpdateHints()
    {
        var truck = Truck;
        if (truck == null || !truck.IsAlive || (game.garage != null && game.garage.IsOpen)) return;
        Vector3 p = truck.transform.position;
        Hint = SurvivorHint(p) ?? PumpHint(p) ?? CacheHint(p) ?? RecorderHint(p) ?? OutpostHint(p);
    }

    // E from GameManager.ProcessActions (after the hidden trucks). True = used.
    public bool HandleInteract(TruckEntity truck)
    {
        if (!begun || truck == null || !truck.IsAlive) return false;
        Vector3 p = truck.transform.position;
        return TryPump(truck, p) || TryCache(p) || TryRecorder(p) || TryOutpost(truck, p);
    }

    // ---------- map markers (MinimapUI) ----------

    public struct Mark
    {
        public Vector3 pos;
        public float px;
        public Color color;
        public MapIcon icon;
        public bool always;     // ignores the fog
    }

    public static MapIcon KindIcon(PoiKind k)
    {
        switch (k)
        {
            case PoiKind.Town: return MapIcon.Town;
            case PoiKind.City: return MapIcon.Town;
            case PoiKind.Sanatorium: return MapIcon.Sanatorium;
            case PoiKind.Factory: return MapIcon.Factory;
            case PoiKind.Institute: return MapIcon.Institute;
            default: return MapIcon.House;
        }
    }

    public static readonly Color ColNeutral = new Color(0.75f, 0.72f, 0.62f, 0.8f);
    public static readonly Color ColInfested = new Color(0.85f, 0.32f, 0.12f, 0.95f);
    public static readonly Color ColCleared = new Color(0.45f, 0.85f, 0.4f, 0.95f);
    public static readonly Color ColRazed = new Color(0.35f, 0.33f, 0.3f, 0.9f);

    public void GetMarks(List<Mark> list, float pulse)
    {
        list.Clear();
        if (!begun) return;
        foreach (var st in sites)
        {
            if (st.poi.kind == PoiKind.Village) continue;
            var o = st.Owner;
            Color c = o == TownOwner.Infested ? ColInfested : o == TownOwner.Razed ? ColRazed : o == TownOwner.Neutral ? ColNeutral : ColCleared;
            // Our outposts are always known: the flag replaces the building icon.
            if (o != TownOwner.Outpost) list.Add(new Mark { pos = st.center, px = 17f, color = c, icon = KindIcon(st.poi.kind) });
            if (o == TownOwner.Outpost)
            {
                bool hit = st.s.outpostHp < OutpostMaxHp(st) * 0.99f && Now - st.outpostHurtAt < 5f;
                list.Add(new Mark { pos = st.center, px = 19f, color = hit ? new Color(1f, 0.2f, 0.1f, pulse) : ColCleared, icon = MapIcon.Outpost, always = true });
            }
            if (st.pump != null && !st.s.pumpDestroyed)
                list.Add(new Mark { pos = st.pump.transform.position, px = 11f, color = new Color(0.35f, 0.7f, 1f, 0.95f), icon = MapIcon.Pump });
            if (st.caches.Count > 0)
                list.Add(new Mark { pos = st.center + new Vector3(0f, 0f, 14f), px = 12f, color = new Color(1f, 0.8f, 0.2f, 0.95f), icon = MapIcon.Cache });
        }
        AddSurvivorMarks(list, pulse);
        AddMissionMarks(list, pulse);
    }

    // ---------- debug ----------

    public string DebugLabel(int site)
    {
        if (site < 0 || site >= sites.Count) return "—";
        var st = sites[site];
        string extra = "";
        if (st.pump != null) extra += st.s.pumpDestroyed ? ", колонка взорвана" : ", колонка";
        if (st.caches.Count > 0) extra += $", тайников: {st.caches.Count}";
        return $"{OwnerName(st.Owner)}, холмов {st.hills}, руин {st.ruinedShare:P0}{extra}";
    }

    public void DebugSetOwner(int site, TownOwner owner)
    {
        if (site < 0 || site >= sites.Count) return;
        var st = sites[site];
        if (owner == TownOwner.Outpost) { BuildOutpost(st, false); return; }
        if (st.Owner == TownOwner.Outpost && owner != TownOwner.Outpost) LoseOutpost(st, "отладка");
        st.s.owner = (int)owner;
        if (owner == TownOwner.Cleared) st.s.clearedAt = Now;
        SyncInfestation(st);
    }

    public void DebugClearAnts(int site)
    {
        if (site < 0 || site >= sites.Count || game.anthills == null) return;
        var st = sites[site];
        foreach (var h in game.anthills.Anthills)
        {
            if (h == null || !h.IsAlive) continue;
            Vector3 d = h.position - st.center; d.y = 0f;
            // Overkill: Kill() passes health+1 through the difficulty damage multiplier and may leave it alive.
            if (d.magnitude <= st.radius + InfestMargin) game.anthills.DamageAnthill(h, h.health * 10f + 1000f, game.LocalTruck != null ? game.LocalTruck.Id : 0);
        }
    }
}
