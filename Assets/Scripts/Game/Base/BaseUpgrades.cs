using UnityEngine;

// Numbers, names and colours of the base upgrades that are not gun/wall tiers: extra wall layers, spikes and
// barbed wire, camo paint, floor lamps and the minefield (Docs/Design/BASE_REWORK.md). One place to tune.
public static class BaseUpgrades
{
    // ---------- Towers ----------
    public const float TowerRateFactor = 0.75f;         // tower guns fire at this share of the truck rate of the same weapon

    // ---------- Wall layers ----------
    public const int MaxLayers = 2;                     // extra rings besides the perimeter wall
    public const float LayerGap = 4f;                   // free ground between two rings
    public static readonly PriceList LayerPrice = new PriceList(450, 825);   // layer 1, layer 2

    // ---------- Spikes / barbed wire ----------
    public const int MaxThorns = 2;                     // 1 = spikes, 2 = spikes + barbed wire
    public static readonly PriceList ThornPrice = new PriceList(375, 675);
    public const float SpikeDps = 14f;                  // damage per second to every ant touching a wall
    public const float WireDps = 9f;                    // extra, from level 2
    public const float WireSlowSeconds = 0.6f;          // frozen-style slow refreshed while an ant is in the wire
    public const float ThornReach = 2.2f;               // metres from the outer face of a ring

    // ---------- Paint ----------
    public struct Paint
    {
        public string name;
        public string note;
        public Color a, b, c;       // three blotch colours of the pattern (a = ground tone)
        public int basePrice;
        public int price { get => Balance.Price(basePrice); set => basePrice = value; }
    }

    public static readonly Paint[] Paints =
    {
        new Paint { name = "Заводская", note = "Как с завода", a = Color.white, b = Color.white, c = Color.white, price = 0 },
        new Paint { name = "Лесной камуфляж", note = "Зелёный, коричневый, чёрный", a = new Color(0.30f, 0.38f, 0.20f), b = new Color(0.40f, 0.30f, 0.17f), c = new Color(0.10f, 0.13f, 0.08f), price = 90 },
        new Paint { name = "Пустыня", note = "Песок, охра, рыжий", a = new Color(0.72f, 0.62f, 0.42f), b = new Color(0.60f, 0.45f, 0.27f), c = new Color(0.46f, 0.34f, 0.22f), price = 90 },
        new Paint { name = "Зима", note = "Белый, серый, сталь", a = new Color(0.86f, 0.89f, 0.91f), b = new Color(0.62f, 0.67f, 0.71f), c = new Color(0.40f, 0.45f, 0.50f), price = 90 },
        new Paint { name = "Ночной город", note = "Графит, тёмно-синий, серый", a = new Color(0.22f, 0.24f, 0.27f), b = new Color(0.13f, 0.15f, 0.20f), c = new Color(0.36f, 0.38f, 0.40f), price = 90 },
    };
    public static int PaintCount => Paints.Length;

    // ---------- Lamps ----------
    public const int MaxLamps = 2;
    public static readonly PriceList LampPrice = new PriceList(340, 600);
    public static readonly Color LampWarm = new Color(1f, 0.74f, 0.42f);        // level 1: dim, warm
    public static readonly Color LampNeutral = new Color(1f, 0.93f, 0.78f);     // level 2: bright, soft white (pure neutral white read as grey pools)
    public static Color LampColor(int level) => level >= 2 ? LampNeutral : LampWarm;
    public static float LampIntensity(int level) => level >= 2 ? 380f : 150f;
    public static float LampRange(int level) => level >= 2 ? 62f : 40f;
    public static float LampPoolAlpha(int level) => level >= 2 ? 0.2f : 0.26f;
    public static float LampPoolSize(int level) => level >= 2 ? 19f : 16f;

    // ---------- Minefield ----------
    public const int MineCount = 96;
    public static int MinefieldPrice => Balance.Price(525);         // lay the field
    public static int MineRearmPrice => Balance.Price(6);            // per missing mine
    public const float MineTrigger = 1.4f;              // an ant this close sets it off
    public const float MineRadius = 4f;
    public const float MineDamage = 240f;
    public const float MineBandNear = 12f;              // field starts this far outside the outermost possible ring
    public const float MineBandFar = 30f;
    public const float MineSpacing = 6.2f;              // along the perimeter

    // ---------- Command center / mini-nuke (Docs/Design/COMMAND_CENTER_NUKE.md) ----------
    public static int CommandCenterPrice => Balance.Price(3750);     // the building
    public static int FieldUplinkPrice => Balance.Price(2250);       // call strikes away from the base
    public static int Mk2ResearchPrice => Balance.Price(3000);       // unlocks the three Mk2 warheads
    public static int WarheadPrice => WarheadInfo.Price(WarheadKind.Nuke);   // (kept for old callers)
    public const int MaxWarheads = 3;                   // largest stock of one kind (see WarheadInfo.MaxStock)
    public const float NukeCooldown = 600f;             // longest reload, seconds of game time (see WarheadInfo.Cooldown)
    public const float NukeRushBioPerMinute = 90f;      // bio to finish the nuke reload now, per minute left (900 for a full 10 min)
    // Price to finish a reload at once (0 = nothing to rush); cheaper rockets rush cheaper.
    public static int RushPrice(WarheadKind k, float cooldownLeft) =>
        cooldownLeft <= 0f ? 0 : Mathf.Max(5, Balance.Price(Mathf.CeilToInt(cooldownLeft / 60f * NukeRushBioPerMinute * WarheadInfo.RushFactor(k))));
    public const float NukeRadius = 160f;               // kill zone, metres
    public const float NukeMinDistance = 300f;          // nuke: target must be this far from the base centre and every truck (see WarheadInfo.MinRange)
    public const float NukeMissileSpeed = 220f;         // m/s along the ground, sets the flight time
    public const float NukeGiantDamageNear = 0.9f;      // share of max HP a giant loses at the centre ...
    public const float NukeGiantDamageFar = 0.4f;       // ... and at the edge of the radius

    // ---------- Radar (Docs/Design/MAP_INTEL.md) ----------
    public const int MaxRadar = 2;
    public static readonly PriceList RadarPrice = new PriceList(600, 1125);   // tier 1, tier 2
    public static float RadarLiveRadius(int tier) => tier >= 2 ? 800f : tier == 1 ? 450f : 0f;     // always live on the maps
    public static float RadarScanRadius(int tier) => tier >= 2 ? 3600f : tier == 1 ? 1800f : 0f;   // the sector sweep reaches this far
    public static float RadarScanInterval(int tier) => tier >= 2 ? 3f : 6f;                         // seconds per sector
    public static string RadarName(int n) => n <= 0 ? "Нет" : n == 1 ? "Радар П-12" : "Радар П-18";

    // ---------- Security cameras (Docs/Design/BASE_CAMERAS.md) ----------
    public const int MaxCameras = 2;
    public static readonly PriceList CameraPrice = new PriceList(300, 525);   // tier 1 (4 corners), tier 2 (+ gates and long sides)

    public static string LayerName(int n) => n <= 0 ? "Одна стена" : n == 1 ? "Две стены" : "Три стены";
    public static string ThornName(int n) => n <= 0 ? "Нет" : n == 1 ? "Шипы" : "Шипы и колючая проволока";
    public static string LampName(int n) => n <= 0 ? "Нет" : n == 1 ? "Тёплый свет" : "Яркий белый свет";
}


// Missile warheads of the command center (COMMAND_CENTER_NUKE.md, "Warhead kinds").
public enum WarheadKind { Nuke = 0, Iskander = 1, Cluster = 2, NukeMk2 = 3, IskanderMk2 = 4, ClusterMk2 = 5 }

public static class WarheadInfo
{
    public const int Count = 6;
    // Mk2 kinds reuse the behaviour of their base kind (flight, model, siren); only numbers and effects differ.
    public static bool IsMk2(WarheadKind k) => (int)k >= 3;
    public static WarheadKind Base(WarheadKind k) => (int)k >= 3 ? (WarheadKind)((int)k - 3) : k;
    public const float Mk2NukeRadius = BaseUpgrades.NukeRadius * 1.5f;
    public static string Name(WarheadKind k)
    {
        switch (k)
        {
            case WarheadKind.Nuke: return "Мини-ядерная";
            case WarheadKind.Iskander: return "Искандер";
            case WarheadKind.Cluster: return "Кассетная";
            case WarheadKind.NukeMk2: return "Мини-ядерная Mk2";
            case WarheadKind.IskanderMk2: return "Искандер Mk2";
            default: return "Кассетная Mk2";
        }
    }
    public static string Blurb(WarheadKind k)
    {
        switch (k)
        {
            case WarheadKind.Nuke: return "огромный взрыв, гриб, выжженная земля";
            case WarheadKind.Iskander: return "тяжёлый фугасный взрыв, быстрая ракета";
            case WarheadKind.Cluster: return "раскрывается в воздухе и засыпает зону мелкими бомбами";
            case WarheadKind.NukeMk2: return "радиус поражения в 1,5 раза больше";
            case WarheadKind.IskanderMk2: return "объёмный (термобарический) взрыв: шире и мощнее";
            default: return "делится надвое в воздухе, затем каждая часть раскрывается; больше урон и площадь";
        }
    }
    static int Pick(WarheadKind k, int a, int b, int c, int d, int e, int f) { switch (k) { case WarheadKind.Nuke: return a; case WarheadKind.Iskander: return b; case WarheadKind.Cluster: return c; case WarheadKind.NukeMk2: return d; case WarheadKind.IskanderMk2: return e; default: return f; } }
    static float PickF(WarheadKind k, float a, float b, float c, float d, float e, float f) => (k == WarheadKind.Nuke ? a : k == WarheadKind.Iskander ? b : k == WarheadKind.Cluster ? c : k == WarheadKind.NukeMk2 ? d : k == WarheadKind.IskanderMk2 ? e : f);
    public static int Price(WarheadKind k) => Balance.Price(Pick(k, 1350, 600, 850, 2400, 1000, 1350));
    public static int MaxStock(WarheadKind k) => Pick(k, 2, 3, 3, 1, 2, 2);
    // Minimum distance of a target from the base centre and from every truck (each rocket has its own).
    public static float MinRange(WarheadKind k) => PickF(k, BaseUpgrades.NukeMinDistance, 150f, 260f, 450f, 200f, 340f);
    public static float RushFactor(WarheadKind k) => PickF(k, 1f, 0.6f, 0.75f, 1.2f, 0.7f, 0.85f);
    public static float Cooldown(WarheadKind k) => PickF(k, 600f, 240f, 360f, 840f, 300f, 450f);
    // Danger zone shown on the map: blast radius, or the scatter radius of the bomblets.
    public static float Radius(WarheadKind k) => PickF(k, BaseUpgrades.NukeRadius, 75f, 190f, Mk2NukeRadius, 105f, 260f);
    public static float Speed(WarheadKind k) => Base(k) == WarheadKind.Nuke ? BaseUpgrades.NukeMissileSpeed : Base(k) == WarheadKind.Iskander ? 380f : 300f;
    public static float ApexShare(WarheadKind k) => Base(k) == WarheadKind.Nuke ? 0.3f : Base(k) == WarheadKind.Iskander ? 0.14f : 0.22f;
    public static Vector2 ApexRange(WarheadKind k) => Base(k) == WarheadKind.Nuke ? new Vector2(250f, 1200f) : Base(k) == WarheadKind.Iskander ? new Vector2(140f, 600f) : new Vector2(200f, 900f);
}

