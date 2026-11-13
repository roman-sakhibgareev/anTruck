using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Elite ants: soldiers (and hoppers / giants) that carry one or more stackable affixes. Rolled
// when a group's ant materializes (AntManager.ApplyElite); the affixes change damage taken,
// speed, what happens on death or when a truck rams the ant. Design: Docs/Design/ENEMIES_ELITES_AND_NEW_TYPES.md
[Flags]
public enum EliteAffix
{
    None = 0,
    Armored = 1,        // takes much less damage (explosions less so)
    Regenerating = 2,   // constant heal from a pool, then a cooldown
    Berserker = 4,      // faster and harder-hitting the more it is hurt
    Splitter = 8,       // bursts into small ants when it dies
    AcidBlood = 16,     // leaves an acid pool when it dies
    Spiked = 32,        // ramming it hurts the truck
    Commander = 64,     // ants near it are faster and hit harder; it keeps away from trucks
    Exploder = 128,     // runs at a truck and bursts
    Shielded = 256,     // a shell that has to be broken first
    Venom = 512,        // its bite poisons the truck
    Thief = 1024,       // steals cargo from the truck bed and runs for the nearest anthill
    Burrower = 2048,    // dives underground and comes up beside the truck
    Bulk = 4096,        // x1.5 health and size
    Flash = 8192,       // x0.5 health, x1.5 speed
    Neo = 16384,        // blinks sideways out of a line of fire (3 blinks, then a long recharge)
}

// An elite that is not on the map right now (stored on its group, see AntGroup.StoreAnt).
public class EliteData
{
    public EliteAffix affixes;
    public string name;
}

public static class Elites
{
    // Bit order of the affixes (the icon row follows it).
    public static readonly EliteAffix[] All =
    {
        EliteAffix.Armored, EliteAffix.Regenerating, EliteAffix.Berserker,
        EliteAffix.Splitter, EliteAffix.AcidBlood, EliteAffix.Spiked,
        EliteAffix.Commander, EliteAffix.Exploder, EliteAffix.Shielded, EliteAffix.Venom, EliteAffix.Thief, EliteAffix.Burrower,
        EliteAffix.Bulk, EliteAffix.Flash, EliteAffix.Neo,
    };

    static readonly string[] titles = { "Бронированный", "Регенерация", "Ярость", "Делящийся", "Кислотная кровь", "Шипастый", "Лидер", "Взрывник", "Щитоносец", "Отрава", "Грабитель", "Землерой", "Массивный", "Скороход", "Телепортёр" };
    static readonly string[] glyphs = { "Б", "Р", "Я", "Д", "К", "Ш", "Л", "В", "Щ", "О", "Г", "З", "М", "С", "Т" };
    static readonly string[] hints =
    {
        "меньше урона от пуль",
        "постоянно лечится (мелкие быстрее, гиганты медленнее), пока не исчерпает запас; яд останавливает лечение",
        "чем меньше HP, тем быстрее и злее",
        "после смерти — стайка мелких",
        "после смерти — лужа кислоты",
        "таран ранит грузовик",
        "ближние муравьи быстрее и злее, сам держится в тылу",
        "бежит к грузовику и взрывается",
        "сначала нужно пробить панцирь",
        "укус отравляет грузовик",
        "крадёт груз из кузова и бежит в муравейник; убей — вернёшь",
        "ныряет под землю и всплывает рядом с грузовиком",
        "больше и живучее: HP x1.5, размер x1.5",
        "быстрый, но хрупкий: скорость x1.5, HP x0.5",
        "телепортируется в сторону из-под пуль: 3 раза, потом долгая перезарядка",
    };
    static readonly Color[] colors =
    {
        new Color(0.62f, 0.68f, 0.78f), new Color(0.3f, 0.9f, 0.4f), new Color(1f, 0.28f, 0.2f),
        new Color(1f, 0.75f, 0.2f), new Color(0.65f, 1f, 0.1f), new Color(0.75f, 0.45f, 1f),
        new Color(1f, 0.5f, 0.8f), new Color(1f, 0.5f, 0.1f), new Color(0.3f, 0.65f, 1f), new Color(0.2f, 0.8f, 0.7f),
        new Color(0.95f, 0.95f, 0.55f), new Color(0.7f, 0.5f, 0.3f),
        new Color(0.85f, 0.25f, 0.25f), new Color(1f, 0.95f, 0.2f), new Color(0.2f, 1f, 0.35f),
    };

    static readonly string[] firstNames =
    {
        "Острозуб", "Громила", "Жнец", "Тень", "Клещ", "Пожиратель", "Душитель", "Хрустун",
        "Костолом", "Скрежет", "Ржавый", "Багровый", "Могильщик", "Грызун",
    };
    static readonly string[] epithets =
    {
        "Безжалостный", "Древний", "Голодный", "Проклятый", "Ядовитый", "Неугомонный", "Свирепый", "Хитрый",
    };

    public static int Count(EliteAffix a)
    {
        int n = 0;
        for (int v = (int)a; v != 0; v &= v - 1) n++;
        return n;
    }

    public static int Index(EliteAffix a)
    {
        for (int i = 0; i < All.Length; i++) if (All[i] == a) return i;
        return 0;
    }

    public static string Title(EliteAffix a) => titles[Index(a)];
    public static string Glyph(EliteAffix a) => glyphs[Index(a)];
    public static string Hint(EliteAffix a) => hints[Index(a)];
    public static Color AffixColor(EliteAffix a) => colors[Index(a)];

    public static string Describe(EliteAffix a)
    {
        var parts = new List<string>();
        foreach (var f in All) if ((a & f) != 0) parts.Add(Title(f));
        return string.Join(", ", parts);
    }

    // Average colour of the affixes, for the model's tint.
    public static Color Tint(EliteAffix a)
    {
        Color sum = Color.black;
        int n = 0;
        foreach (var f in All)
        {
            if ((a & f) == 0) continue;
            sum += AffixColor(f);
            n++;
        }
        return n == 0 ? Color.white : sum / n;
    }

    // Pairs that are never rolled together.
    static bool Conflicts(EliteAffix chosen, EliteAffix next)
    {
        // A bursting ant can't split or lead from the back; a thief runs, so it doesn't burst or lead.
        const EliteAffix runners = EliteAffix.Exploder | EliteAffix.Commander;
        if (next == EliteAffix.Bulk) return (chosen & EliteAffix.Flash) != 0;
        if (next == EliteAffix.Flash) return (chosen & EliteAffix.Bulk) != 0;
        if (next == EliteAffix.Exploder) return (chosen & (EliteAffix.Splitter | EliteAffix.Commander | EliteAffix.Thief)) != 0;
        if (next == EliteAffix.Splitter) return (chosen & EliteAffix.Exploder) != 0;
        if (next == EliteAffix.Commander) return (chosen & (EliteAffix.Exploder | EliteAffix.Thief | EliteAffix.Burrower)) != 0;
        if (next == EliteAffix.Thief) return (chosen & (runners | EliteAffix.Burrower)) != 0;
        if (next == EliteAffix.Burrower) return (chosen & (EliteAffix.Thief | EliteAffix.Commander)) != 0;
        return false;
    }

    // 'count' distinct random affixes.
    public static EliteAffix Roll(int count, System.Random rng)
    {
        EliteAffix result = EliteAffix.None;
        count = Mathf.Clamp(count, 1, All.Length);
        for (int guard = 0; guard < 60 && Count(result) < count; guard++)
        {
            // An affix answering the driving style (DrivingStyle), otherwise uniform.
            var counter = DrivingStyle.PickAffix(rng);
            var next = counter != EliteAffix.None ? counter : All[rng.Next(All.Length)];
            if ((result & next) != 0 || Conflicts(result, next)) continue;
            result |= next;
        }
        return result;
    }

    public static string MakeName(System.Random rng) => firstNames[rng.Next(firstNames.Length)] + " " + epithets[rng.Next(epithets.Length)];

    public static EliteAffix Parse(int bits) => (EliteAffix)bits;

    static Sprite disc;
    public static Sprite Disc
    {
        get
        {
            if (disc != null) return disc;
            const int res = 48;
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            var pixels = new Color[res * res];
            float c = (res - 1) * 0.5f;
            for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                pixels[y * res + x] = new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * res * 0.5f));
            }
            tex.SetPixels(pixels);
            tex.Apply();
            disc = Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f));
            return disc;
        }
    }
}

// Acid pools left by AcidBlood elites: damage and slow every truck standing in them.
public class AcidPools : MonoBehaviour
{
    class Pool
    {
        public Vector3 position;
        public float radius, life, maxLife, tick, dpsScale, bubble, seed;
        public GroundDecals.Decal decal;
    }

    static AcidPools instance;
    static readonly Color Acid = new Color(0.45f, 0.95f, 0.1f);
    readonly List<Pool> pools = new List<Pool>();

    public int Count => pools.Count;
    public static int Active => instance != null ? instance.pools.Count : 0;

    public static void Spawn(Vector3 position, float radius, float seconds, float dpsScale = 1f)
    {
        if (instance == null) instance = new GameObject("AcidPools").AddComponent<AcidPools>();
        instance.Add(position, radius, seconds, dpsScale);
    }

    void Add(Vector3 position, float radius, float seconds, float dpsScale)
    {
        // Terrain-conforming blob with an irregular edge (GroundDecals), instead of a flat cylinder.
        var p = new Pool { position = position, radius = radius, life = seconds, maxLife = seconds, dpsScale = dpsScale, seed = UnityEngine.Random.value * 6.28f };
        p.decal = GroundDecals.Take(position, radius, GroundDecals.Style.Disc, Acid, 0.16f);
        pools.Add(p);
    }

    void OnDestroy()
    {
        foreach (var p in pools) if (p.decal != null) p.decal.Release();
        pools.Clear();
        if (instance == this) instance = null;
    }

    void Update()
    {
        var settings = AnthillSystem.Instance != null ? AnthillSystem.Instance.settings : null;
        float dt = Time.deltaTime;
        bool high = GameSettings.FxQuality > 0;
        var cam = Camera.main;
        for (int i = pools.Count - 1; i >= 0; i--)
        {
            var p = pools[i];
            p.life -= dt;
            if (p.life <= 0f)
            {
                p.decal.Release();
                pools.RemoveAt(i);
                continue;
            }
            // Shrinks away over its last third; the colour slowly pulses like a bubbling liquid.
            float fade = Mathf.Clamp01(p.life / (p.maxLife * 0.33f));
            p.decal.SetScale(Mathf.Lerp(0.7f, 1f, fade));
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3f + p.seed);
            var c = Color.Lerp(new Color(0.3f, 0.7f, 0.08f), new Color(0.6f, 1f, 0.2f), pulse);
            c.a = 0.85f * Mathf.Min(1f, fade * 1.5f);
            p.decal.SetColor(c);
            // Bubbles and steam (high tier only, only near the camera).
            if (high && cam != null)
            {
                p.bubble -= dt;
                if (p.bubble <= 0f && (cam.transform.position - p.position).sqrMagnitude < 3600f)
                {
                    p.bubble = UnityEngine.Random.Range(0.25f, 0.5f);
                    Vector2 q = UnityEngine.Random.insideUnitCircle * p.radius * 0.7f;
                    Vector3 at = p.position + new Vector3(q.x, 0.2f, q.y);
                    ImpactFx.Spray(at, Vector3.up * 1.8f, 0.4f, new Color(0.6f, 1f, 0.25f), 2, 0.18f);
                    if (UnityEngine.Random.value < 0.5f) ImpactFx.Puff(at + Vector3.up * 0.2f, 0.6f, new Color(0.7f, 0.9f, 0.6f), 1, 0.7f, 1f, 1.6f);
                }
            }
            p.tick -= dt;
            if (p.tick > 0f || settings == null) continue;
            p.tick = 0.5f;
            foreach (var truck in TruckEntity.All)
            {
                if (!truck.IsAlive) continue;
                Vector3 d = truck.transform.position - p.position;
                d.y = 0f;
                if (d.magnitude > p.radius + 2f) continue;
                if (BaseDefense.Instance != null && BaseDefense.Instance.CrossesWall(p.position, truck.transform.position)) continue;   // puddle against a wall
                WorldActions.ApplyDamage(truck.Id, settings.acidDps * 0.5f * p.dpsScale, 0);
                truck.ApplySlow(settings.acidSlow, 0.9f);
            }
        }
    }
}

// Name, health bar and a row of affix icons over every elite near the truck (HUD overlay).
public class EliteMarkers
{
    class Marker
    {
        public RectTransform root, hpFill, shellFill;
        public Text name;
        public readonly List<Image> discs = new List<Image>();
        public readonly List<Text> glyphs = new List<Text>();
    }

    const float Cell = 38f;
    const int PerRow = 4;
    const float BarWidth = 160f;

    readonly List<Marker> markers = new List<Marker>();
    readonly Transform parent;
    readonly RectTransform rect;

    public EliteMarkers(Transform parent, RectTransform rect)
    {
        this.parent = parent;
        this.rect = rect;
    }

    public int Shown { get; private set; }

    public void Refresh(Camera cam, Vector3 from, float range)
    {
        int used = 0;
        var ants = AntManager.Instance;
        if (cam != null && ants != null)
        {
            var alive = ants.Alive;
            for (int i = 0; i < alive.Count; i++)
            {
                var a = alive[i];
                if ((a.affixes == EliteAffix.None && a.stolen == 0 && a.guard == null) || !a.alive || a.Hidden) continue;
                if ((a.position - from).sqrMagnitude > range * range) continue;
                Vector3 screen = cam.WorldToScreenPoint(a.position + Vector3.up * (a.role.Height * a.eliteScale + 1.5f + Mathf.Max(0f, a.yOffset)));
                if (screen.z <= 0f) continue;
                if (used == markers.Count) markers.Add(Create());
                Show(markers[used], a, screen);
                used++;
            }
        }
        for (int i = used; i < markers.Count; i++)
            if (markers[i].root.gameObject.activeSelf) markers[i].root.gameObject.SetActive(false);
        Shown = used;
    }

    Marker Create()
    {
        var m = new Marker();
        var go = new GameObject("EliteMarker", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        m.root = (RectTransform)go.transform;
        m.root.anchorMin = m.root.anchorMax = new Vector2(0.5f, 0.5f);
        m.root.pivot = new Vector2(0.5f, 0f);
        m.root.sizeDelta = Vector2.zero;
        // Same riveted bar as the HUD; the label is not used, the name floats above.
        var fill = SovietUI.Bar("Bar", m.root, new Color(0.95f, 0.35f, 0.25f), out var unused, out _);
        unused.gameObject.SetActive(false);
        var bar = (RectTransform)fill.parent.parent;
        UIFactory.PlaceCentered(bar, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(BarWidth + 10f, 20f));
        m.hpFill = fill;
        // Shell (armour) strip along the top of the track.
        var shell = UIFactory.Image("Shell", fill.parent, new Color(0.4f, 0.7f, 1f));
        shell.raycastTarget = false;
        m.shellFill = shell.rectTransform;
        m.shellFill.anchorMin = new Vector2(0f, 1f);
        m.shellFill.anchorMax = new Vector2(1f, 1f);
        m.shellFill.pivot = new Vector2(0f, 1f);
        m.shellFill.offsetMin = new Vector2(0f, -3f);
        m.shellFill.offsetMax = Vector2.zero;
        m.name = SovietUI.Label("Name", m.root, 22, TextAnchor.LowerCenter);
        m.name.color = SovietUI.Amber;
        return m;
    }

    void Show(Marker m, AntManager.Ant a, Vector3 screen)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screen, null, out Vector2 local);
        m.root.anchoredPosition = local;
        if (!m.root.gameObject.activeSelf) m.root.gameObject.SetActive(true);

        int n = Elites.Count(a.affixes);
        int rows = (n + PerRow - 1) / PerRow;
        m.hpFill.anchorMax = new Vector2(Mathf.Clamp01(a.health / Mathf.Max(1f, a.maxHealth)), 1f);
        bool shelled = a.shellHp > 0f;
        if (m.shellFill.gameObject.activeSelf != shelled) m.shellFill.gameObject.SetActive(shelled);
        if (shelled) m.shellFill.anchorMax = new Vector2(Mathf.Clamp01(a.shellHp / Mathf.Max(1f, a.shellMax)), 1f);
        UIFactory.PlaceCentered(m.name.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 12f + rows * Cell + 14f), new Vector2(320f, 28f));
        string title = string.IsNullOrEmpty(a.eliteName) ? a.role.displayName : a.eliteName;
        m.name.text = a.stolen > 0 ? $"{title}  (несёт {a.stolen})" : title;

        int shown = 0;
        foreach (var f in Elites.All)
        {
            if ((a.affixes & f) == 0) continue;
            if (shown == m.discs.Count) AddIcon(m);
            int row = shown / PerRow, col = shown % PerRow;
            int inRow = Mathf.Min(PerRow, n - row * PerRow);
            float x = (col - (inRow - 1) * 0.5f) * Cell;
            float y = 12f + Cell * 0.5f + row * Cell;
            var disc = m.discs[shown];
            UIFactory.PlaceCentered(disc.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(Cell - 2f, Cell - 2f));
            disc.color = Elites.AffixColor(f);
            m.glyphs[shown].text = Elites.Glyph(f);
            disc.gameObject.SetActive(true);
            shown++;
        }
        for (int i = shown; i < m.discs.Count; i++) m.discs[i].gameObject.SetActive(false);
    }

    void AddIcon(Marker m)
    {
        var disc = UIFactory.Image("Icon", m.root, Color.white);
        disc.sprite = Elites.Disc;
        disc.raycastTarget = false;
        var rim = disc.gameObject.AddComponent<Outline>();
        rim.effectColor = new Color(0.05f, 0.04f, 0.02f, 0.95f);
        rim.effectDistance = new Vector2(2f, -2f);
        var glyph = UIFactory.Text("Glyph", disc.transform, 23, TextAnchor.MiddleCenter);
        glyph.fontStyle = FontStyle.Bold;
        glyph.color = new Color(0.08f, 0.08f, 0.1f);
        glyph.GetComponent<Outline>().effectColor = new Color(1f, 1f, 1f, 0.35f);
        UIFactory.Stretch(glyph.rectTransform);
        m.discs.Add(disc);
        m.glyphs.Add(glyph);
    }
}

// Short expanding burst (a truck-killing ant bursting, a shell breaking).
public class BlastFx : MonoBehaviour
{
    class Fx
    {
        public Transform view;
        public Renderer renderer;
        public float life, maxLife, radius;
    }

    static BlastFx instance;
    static Material material;
    static MaterialPropertyBlock block;
    readonly List<Fx> active = new List<Fx>();
    readonly Stack<Fx> pool = new Stack<Fx>();

    public static void Spawn(Vector3 position, float radius, Color color)
    {
        if (instance == null) instance = new GameObject("BlastFx").AddComponent<BlastFx>();
        MapGrass.Clear(position, radius);
        instance.Add(position, radius, color);
    }

    void Add(Vector3 position, float radius, Color color)
    {
        Fx fx = pool.Count > 0 ? pool.Pop() : Create();
        fx.life = fx.maxLife = 0.35f;
        fx.radius = radius;
        fx.view.position = position;
        fx.view.localScale = Vector3.zero;
        fx.view.gameObject.SetActive(true);
        if (block == null) block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", color);
        fx.renderer.SetPropertyBlock(block);
        active.Add(fx);
    }

    Fx Create()
    {
        var go = Ps1Style.Primitive(PrimitiveType.Sphere);
        go.name = "Blast";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        var r = go.GetComponent<Renderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        if (material == null && AntManager.Instance != null && AntManager.Instance.cubeMaterial != null)
            material = new Material(AntManager.Instance.cubeMaterial) { name = "Blast" };
        if (material != null) r.sharedMaterial = material;
        return new Fx { view = go.transform, renderer = r };
    }

    void Update()
    {
        float dt = Time.deltaTime;
        for (int i = active.Count - 1; i >= 0; i--)
        {
            var fx = active[i];
            fx.life -= dt;
            if (fx.life <= 0f)
            {
                fx.view.gameObject.SetActive(false);
                pool.Push(fx);
                active.RemoveAt(i);
                continue;
            }
            // Grows fast to the full radius over the first third, then shrinks away.
            float t = 1f - fx.life / fx.maxLife;
            float size = t < 0.33f ? t / 0.33f : 1f - (t - 0.33f) / 0.67f;
            fx.view.localScale = Vector3.one * (fx.radius * 2f * Mathf.Clamp01(size));
        }
    }
}

// Acid globs of the spitters: lobbed on an arc at roughly where the truck is heading (partial lead,
// spread, no steering after launch; an orange ground marker shows the landing spot). They burst on the
// ground (or on a truck's hull), hurt every truck within spitRadius and leave an acid puddle
// (AcidPools: damage over time and slow).
public class AcidShots : MonoBehaviour
{
    class Shot
    {
        public Transform view;
        public Vector3 position, velocity, prev;
        public float damage, life, markerAge;
        public int owner;
        public GroundDecals.Decal marker, inner;
        public float flight;
    }

    const float Gravity = 16f, MinFlight = 0.7f;
    static readonly Color MarkerColor = new Color(1f, 0.55f, 0.1f);
    static AcidShots instance;
    static Material material;
    static MaterialPropertyBlock block;
    readonly List<Shot> shots = new List<Shot>();
    readonly Stack<Transform> viewPool = new Stack<Transform>();

    public static int Active => instance != null ? instance.shots.Count : 0;

    public static void Launch(Vector3 from, TruckEntity target, float damage, int ownerId)
    {
        var settings = AnthillSystem.Instance != null ? AnthillSystem.Instance.settings : null;
        if (settings == null || target == null) return;
        if (instance == null) instance = new GameObject("AcidShots").AddComponent<AcidShots>();
        Vector3 aim = target.transform.position + Vector3.up * 1.2f;
        Vector3 flat = aim - from;
        flat.y = 0f;
        float t = Mathf.Max(MinFlight, flat.magnitude / Mathf.Max(1f, settings.spitSpeed));
        // Only part of the lead (spitLead 0..1): a truck that keeps its line still gets hit, one that
        // turns or changes speed after the spit has time to leave. No steering after launch.
        Vector3 predicted = aim + target.Velocity * (t * settings.spitLead);
        flat = predicted - from;
        flat.y = 0f;
        t = Mathf.Max(MinFlight, flat.magnitude / Mathf.Max(1f, settings.spitSpeed));
        predicted = aim + target.Velocity * (t * settings.spitLead);
        Vector2 spread = UnityEngine.Random.insideUnitCircle * settings.spitSpread;
        predicted += new Vector3(spread.x, 0f, spread.y);
        Vector3 d = predicted - from;
        // Never through or over the base walls (to the truck or to the landing spot).
        var bd = BaseDefense.Instance;
        if (bd != null && (bd.CrossesWall(from, target.transform.position) || bd.CrossesWall(from, predicted))) return;
        var shot = new Shot
        {
            position = from,
            velocity = new Vector3(d.x / t, d.y / t + 0.5f * Gravity * t, d.z / t),
            damage = damage,
            owner = ownerId,
            life = t + 2f,
            view = instance.TakeView(),
            flight = t,
        };
        // Ground marker where the glob will land, so the player can see it coming and drive out of it.
        var ants = AntManager.Instance;
        float gy = ants != null ? ants.GroundHeight(predicted) : 0f;
        // Terrain-conforming warning ring; the high tier adds an inner fill that closes in as the glob lands.
        Vector3 spot = new Vector3(predicted.x, gy, predicted.z);
        shot.marker = GroundDecals.Take(spot, settings.spitRadius, GroundDecals.Style.Ring, MarkerColor, 0.04f);
        if (GameSettings.FxQuality > 0) shot.inner = GroundDecals.Take(spot, settings.spitRadius, GroundDecals.Style.Soft, MarkerColor, 0.04f);
        shot.markerAge = 0f;
        shot.view.position = from;
        shot.view.gameObject.SetActive(true);
        instance.shots.Add(shot);
    }

    Transform TakeView()
    {
        if (viewPool.Count > 0) return viewPool.Pop();
        var go = Ps1Style.Primitive(PrimitiveType.Sphere);
        go.name = "AcidGlob";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(transform, false);
        go.transform.localScale = Vector3.one * 0.9f;
        var r = go.GetComponent<Renderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (material == null && AntManager.Instance != null && AntManager.Instance.cubeMaterial != null)
        {
            material = new Material(AntManager.Instance.cubeMaterial) { name = "AcidGlob" };
            material.SetColor("_BaseColor", new Color(0.55f, 1f, 0.1f));
        }
        if (material != null) r.sharedMaterial = material;
        return go.transform;
    }

    void OnDestroy()
    {
        foreach (var sh in shots)
        {
            if (sh.marker != null) sh.marker.Release();
            if (sh.inner != null) sh.inner.Release();
        }
        shots.Clear();
        if (instance == this) instance = null;
    }

    void Update()
    {
        var ants = AntManager.Instance;
        var settings = AnthillSystem.Instance != null ? AnthillSystem.Instance.settings : null;
        if (ants == null || settings == null) return;
        float dt = Time.deltaTime;
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            s.velocity.y -= Gravity * dt;
            s.prev = s.position;
            s.position += s.velocity * dt;
            s.view.position = s.position;
            s.life -= dt;
            // Marker pulses (a thin disc the size of the burst radius) until the glob lands.
            s.markerAge += dt;
            float pulse = 0.85f + 0.15f * Mathf.Sin(s.markerAge * 14f);
            s.marker.SetScale(pulse);
            float urgency = Mathf.Clamp01(s.markerAge / Mathf.Max(0.2f, s.flight));
            var mc = MarkerColor;
            mc.a = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(s.markerAge * (6f + 10f * urgency)));
            s.marker.SetColor(mc);
            if (s.inner != null)
            {
                s.inner.SetScale(Mathf.Max(0.05f, 1f - urgency));
                var ic = MarkerColor; ic.a = 0.15f + 0.4f * urgency;
                s.inner.SetColor(ic);
            }
            s.view.localScale = Vector3.one * (0.9f + 0.15f * Mathf.Sin(s.markerAge * 18f));
            float ground = ants.GroundHeight(s.position);
            bool hit = s.position.y <= ground + 0.1f || s.life <= 0f;
            // Walls stop the glob, even one arcing over the top: it bursts on the near side.
            var defense = BaseDefense.Instance;
            if (!hit && defense != null && defense.CrossesWall(s.prev, s.position)) { s.position = s.prev; hit = true; }
            s.prev = s.position;
            if (!hit)
            {
                foreach (var truck in TruckEntity.All)
                {
                    if (!truck.IsAlive) continue;
                    Vector3 p = truck.ClosestHullPoint(s.position);
                    Vector3 off = p - s.position;
                    off.y = 0f;
                    if (off.magnitude < 1.2f && s.position.y < truck.transform.position.y + 4f) { hit = true; break; }
                }
            }
            if (!hit) continue;
            Burst(s, ground, settings);
            s.view.gameObject.SetActive(false);
            viewPool.Push(s.view);
            s.marker.Release();
            if (s.inner != null) s.inner.Release();
            shots.RemoveAt(i);
        }
    }

    void Burst(Shot s, float ground, AnthillSettings settings)
    {
        Vector3 at = new Vector3(s.position.x, ground, s.position.z);
        foreach (var truck in TruckEntity.All)
        {
            if (!truck.IsAlive || truck.IgnoredByAnts) continue;
            Vector3 off = truck.ClosestHullPoint(s.position) - s.position;
            off.y = 0f;
            if (off.magnitude > settings.spitRadius) continue;
            if (BaseDefense.Instance != null && BaseDefense.Instance.CrossesWall(s.position, truck.transform.position)) continue;
            WorldActions.ApplyDamage(truck.Id, s.damage, s.owner);
            truck.ApplySlow(settings.acidSlow, 2.5f);
            Vector3 hit = truck.ClosestHullPoint(s.position);
            Vector3 n = new Vector3(s.position.x - hit.x, 0f, s.position.z - hit.z);
            n = n.sqrMagnitude > 0.0001f ? n.normalized : Vector3.up;
            ImpactFx.Hit(new Vector3(hit.x, truck.transform.position.y + 1f, hit.z), n, -n, ImpactFx.Surface.Metal, 0.8f);
        }
        AcidPools.Spawn(at, settings.spitPuddle, settings.spitPuddleSeconds, settings.spitPuddleDamage);
        BlastFx.Spawn(s.position, 2f, new Color(0.55f, 1f, 0.1f));
        // Splash: droplets thrown out of the burst, a bigger fan and a green mist on the high tier.
        bool high = GameSettings.FxQuality > 0;
        int drops = high ? 16 : 5;
        for (int k = 0; k < drops; k++)
        {
            float ang = UnityEngine.Random.value * 6.28f, sp = UnityEngine.Random.Range(2f, 6f);
            ImpactFx.Spray(at + Vector3.up * 0.2f, new Vector3(Mathf.Cos(ang) * sp, UnityEngine.Random.Range(3f, 6f), Mathf.Sin(ang) * sp), 0.5f, new Color(0.55f, 1f, 0.15f), 1, 0.22f);
        }
        if (high) ImpactFx.Puff(at + Vector3.up * 0.4f, 1.2f, new Color(0.6f, 0.95f, 0.4f), 3, 0.8f, 0.6f, 1.1f);
        Sfx.Play(Sfx.Id.Squash, s.position, 0.7f, 1.3f);
    }
}
