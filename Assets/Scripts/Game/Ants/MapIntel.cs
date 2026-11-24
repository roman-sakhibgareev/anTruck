using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// What the player knows of the world (Docs/Design/MAP_INTEL.md). Vision sources (the truck, the base, our outposts,
// the base radar and its scan sweep) cover cells of the FogOfWar grid; covered cells are explored and "visible".
// Every frame the live map objects (hills, ant towns, queens, foragers, raids, POI states) are gathered; in visible
// cells they replace what the memory held there, elsewhere the memory keeps the last thing seen. So the maps show
// live objects where we can see and a frozen, dimmed snapshot everywhere else (Factorio-style). The memory is saved.
// Static, like FogOfWar; the big map MinimapUI drives Tick once per frame.
public static class MapIntel
{
    public struct Snap
    {
        public Vector3 pos;
        public float px, pxY;           // size on the corner minimap (the big map scales it); pxY <= 0 = square
        public float metres, metresY;   // world size; the drawn size is max(px, metres * scale)
        public Color32 color;
        public MapIcon icon;
        public byte order;              // draw pass: 0 under, 1 normal, 2 on top
        public int cell;
    }

    public struct Place
    {
        public Vector3 pos;
        public string name;
        public bool poi;                // POI (always labelled) or plain village (labelled when zoomed in)
    }

    // Vision radii, metres (the truck's is FogOfWar.RevealRadius).
    public const float BaseSight = 220f;
    public const float OutpostSight = 170f;
    const float VisionInterval = 0.25f;
    const int MaxMemory = 6000;
    const int MaxAnts = 400;

    public static readonly List<Snap> Memory = new List<Snap>();     // known objects (visible ones are live)
    public static readonly List<Snap> Live = new List<Snap>();       // gathered this frame (debug reveal draws these)
    public static readonly List<Snap> Always = new List<Snap>();     // ignore the fog (missions, survivors, outposts)
    public static readonly List<Vector3> Ants = new List<Vector3>(); // single ants in visible cells
    public static readonly List<Place> Places = new List<Place>();

    static readonly List<TownSystem.Mark> townMarks = new List<TownSystem.Mark>();
    static int lastFrame = -1;
    static float visionTimer;
    static bool seedPending;
    static int placesFor = -1;

    // Fog picture shared by both maps: unexplored = dark, explored but not visible = dimmed, visible = clear.
    static Texture2D fogTexture;
    static Color32[] fogPixels;
    static Sprite fogSprite;
    static int fogVersion = -1, fogVisVersion = -1;
    static bool fogDebug;

    public static readonly Color SiteColor = new Color(1f, 0.85f, 0.2f);
    public static readonly Color ForagerColor = new Color(0.4f, 0.9f, 0.9f, 0.95f);
    public static readonly Color ForagerLoadedColor = new Color(0.5f, 1f, 0.35f, 0.95f);
    public static readonly Color QueenColor = new Color(0.85f, 0.35f, 1f);
    public static readonly Color RaidColor = new Color(1f, 0.55f, 0.1f);
    public static readonly Color SiegeColor = new Color(1f, 0.1f, 0.1f);
    public static readonly Color RuinsColor = new Color(0.5f, 0.5f, 0.5f);
    public static readonly Color HiveColor = new Color(0.3f, 1f, 0.35f);
    // Giant classes A / B / C (hive kind 0 / 1 / 2): green, amber, magenta-red; size, icon and colour all differ.
    public static readonly Color[] GiantColors = { new Color(0.3f, 1f, 0.35f), new Color(1f, 0.78f, 0.1f), new Color(1f, 0.25f, 0.55f) };
    public static Color GiantColor(int kind) => GiantColors[Mathf.Clamp(kind, 0, 2)];
    public static MapIcon HiveIcon(int kind) => kind <= 0 ? MapIcon.Hive : kind == 1 ? MapIcon.HiveB : MapIcon.HiveC;
    public static float HivePx(int kind) => 16f + 6f * Mathf.Clamp(kind, 0, 2);
    public static readonly Color VillageColor = new Color(0.82f, 0.78f, 0.68f, 0.9f);

    public static Sprite FogSprite
    {
        get
        {
            if (fogSprite == null)
            {
                fogTexture = new Texture2D(FogOfWar.N, FogOfWar.N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "MapFog" };
                fogPixels = new Color32[FogOfWar.N * FogOfWar.N];
                fogSprite = Sprite.Create(fogTexture, new Rect(0, 0, FogOfWar.N, FogOfWar.N), new Vector2(0.5f, 0.5f));
                fogVersion = -1;
                UpdateFog();
            }
            return fogSprite;
        }
    }

    // ---------- run state ----------

    public static void Reset()
    {
        Memory.Clear();
        Live.Clear();
        Always.Clear();
        Ants.Clear();
        seedPending = false;
        visionTimer = 0f;
        if (BaseRadar.Instance != null) BaseRadar.Instance.ResetScan();
    }

    // ---------- per frame ----------

    public static void Tick(AnthillSystem anthills, AnthillSettings settings)
    {
        if (Time.frameCount == lastFrame) return;
        lastFrame = Time.frameCount;
        var gm = GameManager.Instance;
        if (gm == null || !gm.IsStarted) return;

        visionTimer -= Time.unscaledDeltaTime;     // also while paused (a teleport or the map opened in a pause)
        if (visionTimer <= 0f)
        {
            visionTimer = VisionInterval;
            RebuildVision(gm);
            UpdateFog();
        }

        Gather(anthills, settings);

        // Visible cells: the memory takes what is there now; elsewhere it keeps the old picture.
        int w = 0;
        for (int i = 0; i < Memory.Count; i++)
        {
            var s = Memory[i];
            if (!IsRaidMarker(s) && !FogOfWar.VisibleRaw(s.cell)) Memory[w++] = s;
        }
        if (w < Memory.Count) Memory.RemoveRange(w, Memory.Count - w);
        bool seed = seedPending && anthills != null && anthills.Active;
        foreach (var s in Live)
            if (FogOfWar.VisibleRaw(s.cell) || (seed && !IsRaidMarker(s) && FogOfWar.GetIndex(s.cell))) Memory.Add(s);
        if (seed) seedPending = false;
        if (Memory.Count > MaxMemory) Memory.RemoveRange(0, Memory.Count - MaxMemory);

        // Single ants where we can see (the corner minimap and the zoomed big map draw them).
        Ants.Clear();
        var ants = AntManager.Instance;
        if (ants != null)
        {
            var alive = ants.Alive;
            for (int i = 0; i < alive.Count && Ants.Count < MaxAnts; i++)
            {
                var a = alive[i];
                if (a == null || !a.alive) continue;
                if (FogOfWar.Visible(a.position)) Ants.Add(a.position);
            }
        }
        EnsurePlaces(settings);
    }

    static void RebuildVision(GameManager gm)
    {
        FogOfWar.BeginVision();
        FogOfWar.StampPulses();
        var truck = gm.LocalTruck;
        if (truck != null && truck.IsAlive && !gm.IsDefeated) FogOfWar.Stamp(truck.transform.position, FogOfWar.RevealRadius);
        var defense = BaseDefense.Instance;
        if (defense != null) FogOfWar.Stamp(defense.Center, BaseSight);
        var towns = TownSystem.Instance;
        if (towns != null)
            foreach (var st in towns.Sites)
                if (st.Owner == TownOwner.Outpost) FogOfWar.Stamp(st.center, OutpostSight);
        if (BaseRadar.Instance != null) BaseRadar.Instance.StampVision();
        FogOfWar.EndVision();
    }

    static bool IsRaidMarker(Snap snap) =>
        (snap.icon == MapIcon.Swarm && snap.order == 2) || (snap.icon == MapIcon.Dot && snap.order == 0);

    static void Add(List<Snap> list, Vector3 pos, float px, Color color, MapIcon icon, byte order = 1, float metres = 0f, float metresY = 0f, float pxY = -1f)
    {
        int cell = FogOfWar.CellOf(pos);
        if (cell < 0) return;
        list.Add(new Snap { pos = pos, px = px, pxY = pxY, metres = metres, metresY = metresY, color = color, icon = icon, order = order, cell = cell });
    }

    static void Gather(AnthillSystem anthills, AnthillSettings settings)
    {
        Live.Clear();
        Always.Clear();
        float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 7f);
        if (anthills != null && anthills.Active && settings != null)
        {
            foreach (var h in anthills.Anthills)
            {
                if (h.IsRuins) { Add(Live, h.position, 12f, RuinsColor, MapIcon.Ruins); continue; }
                if (h.abomination) { Add(Live, h.position, HivePx(h.giantKind), GiantColor(h.giantKind), HiveIcon(h.giantKind)); continue; }
                Color lc = settings.GetLevel(h.level).color * 1.3f;
                lc.a = 1f;
                Add(Live, h.position, 11f + 2.5f * h.level, lc, MapIcon.Mound);
            }
            foreach (var e in anthills.Expeditions)
            {
                if (e.Building) Add(Live, e.target, 16f, SiteColor, MapIcon.Site, 0);
                else Add(Live, e.target, 10f, new Color(QueenColor.r, QueenColor.g, QueenColor.b, 0.55f), MapIcon.Site, 0);
                Add(Live, e.position, 15f, QueenColor, MapIcon.Queen, 2);
            }
            BossSystem.CollectMapMarks((pos, px, col, icon) => Add(Always, pos, px, col, icon, 2));
            foreach (var f in anthills.Foragers)
                Add(Live, f.position, 10f, f.carrying ? ForagerLoadedColor : ForagerColor, MapIcon.Dot);
            foreach (var r in anthills.Raids)
            {
                if (r.removed || r.Population <= 0 || !r.IsRaidSquad) continue;
                Vector3 point = r.MapPosition;
                float px = 10f + Mathf.Sqrt(r.Population * (r.giants ? 10f : 1f)) * 1.2f + (r.giants ? 3f * Mathf.Clamp(r.giantKind, 0, 2) : 0f);
                if (r.Storming) Add(Live, point, px * 1.7f, new Color(1f, 0.1f, 0.1f, 0.35f * pulse), MapIcon.Dot, 0);
                Add(Live, point, px, r.giants ? GiantColor(r.giantKind) : r.Storming ? SiegeColor : RaidColor, MapIcon.Swarm, 2);
            }
        }

        var radar = BaseRadar.Instance;
        if (radar != null && radar.Tier > 0)
            foreach (var a in radar.Alerts)
            {
                var raid = a.raid;
                if (raid == null || raid.removed || raid.Population <= 0 || !raid.IsRaidSquad || raid.muster == null || raid.muster.phase >= 2) continue;
                Vector3 point = raid.MapPosition;
                float px = 14f + Mathf.Sqrt(raid.Population) * 1.2f;
                Add(Always, point, px * 2.2f, new Color(1f, 0.1f, 0.1f, 0.6f * pulse), MapIcon.Ring, 0);
                Add(Always, point, px, a.moving ? SiegeColor : RaidColor, MapIcon.Swarm, 2);
            }

        var towns = TownSystem.Instance;
        if (towns != null)
        {
            towns.GetMarks(townMarks, pulse);
            foreach (var m in townMarks)
                Add(m.always ? Always : Live, m.pos, m.px, m.color, m.icon, (byte)(m.icon == MapIcon.Ring ? 0 : 1));
        }
    }

    // POI and village names for the map labels.
    static void EnsurePlaces(AnthillSettings settings)
    {
        int key = (settings != null && settings.villages != null ? settings.villages.Length : 0) * 1000 + PoiSystem.Sites.Length;
        if (key == placesFor) return;
        placesFor = key;
        Places.Clear();
        var pois = PoiSystem.Sites;
        for (int i = 0; i < pois.Length; i++)
            if (pois[i].kind != PoiKind.Village)    // villages are listed below (settings.villages), with their map names
            Places.Add(new Place { pos = new Vector3(pois[i].center.x, 0f, pois[i].center.y), poi = true,
                name = string.IsNullOrEmpty(pois[i].name) ? TownSystem.KindName(pois[i].kind) : pois[i].name });
        if (settings == null || settings.villages == null) return;
        int n = 0;
        foreach (var v in settings.villages)
        {
            if (v.kind != PoiKind.Village) continue;
            Places.Add(new Place { pos = new Vector3(v.center.x, 0f, v.center.y), poi = false, name = MapNames.Village(n++) });
        }
    }

    static void UpdateFog()
    {
        if (fogTexture == null) return;
        bool debug = DebugOptions.RevealMap;
        if (fogVersion == FogOfWar.Version && fogVisVersion == FogOfWar.VisibleVersion && fogDebug == debug) return;
        fogVersion = FogOfWar.Version;
        fogVisVersion = FogOfWar.VisibleVersion;
        fogDebug = debug;
        var hidden = new Color32(8, 10, 8, 255);
        var stale = new Color32(0, 0, 0, 150);
        var clear = new Color32(0, 0, 0, 0);
        int count = FogOfWar.N * FogOfWar.N;
        for (int i = 0; i < count; i++)
            fogPixels[i] = debug || FogOfWar.VisibleRaw(i) ? clear : FogOfWar.GetIndex(i) ? stale : hidden;
        fogTexture.SetPixels32(fogPixels);
        fogTexture.Apply();
    }

    // ---------- save ----------

    public static string Encode()
    {
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms))
        {
            bw.Write((byte)1);
            bw.Write(Memory.Count);
            foreach (var s in Memory)
            {
                bw.Write(s.pos.x); bw.Write(s.pos.y); bw.Write(s.pos.z);
                bw.Write(s.px); bw.Write(s.pxY); bw.Write(s.metres); bw.Write(s.metresY);
                bw.Write(s.color.r); bw.Write(s.color.g); bw.Write(s.color.b); bw.Write(s.color.a);
                bw.Write((byte)s.icon); bw.Write(s.order);
            }
            bw.Flush();
            return Convert.ToBase64String(ms.ToArray());
        }
    }

    // Old saves (no memory): the explored part of the map is filled from the live state on the first frame.
    public static void Restore(string encoded)
    {
        Reset();
        if (string.IsNullOrEmpty(encoded)) { seedPending = true; return; }
        try
        {
            using (var ms = new MemoryStream(Convert.FromBase64String(encoded)))
            using (var br = new BinaryReader(ms))
            {
                if (br.ReadByte() != 1) { seedPending = true; return; }
                int n = Mathf.Min(br.ReadInt32(), MaxMemory);
                for (int i = 0; i < n; i++)
                {
                    var s = new Snap();
                    s.pos = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                    s.px = br.ReadSingle(); s.pxY = br.ReadSingle(); s.metres = br.ReadSingle(); s.metresY = br.ReadSingle();
                    s.color = new Color32(br.ReadByte(), br.ReadByte(), br.ReadByte(), br.ReadByte());
                    s.icon = (MapIcon)br.ReadByte(); s.order = br.ReadByte();
                    if ((int)s.icon >= (int)MapIcon.Count) s.icon = MapIcon.Dot;
                    s.cell = FogOfWar.CellOf(s.pos);
                    if (s.cell >= 0 && !IsRaidMarker(s)) Memory.Add(s);
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("MapIntel: bad saved memory, starting from the live state: " + e.Message);
            Memory.Clear();
            seedPending = true;
        }
    }
}
