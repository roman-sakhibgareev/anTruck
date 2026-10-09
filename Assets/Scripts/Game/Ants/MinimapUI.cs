using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Maps of the ant world. The corner minimap is centred on the truck; the big map (fullMap,
// toggled with M) shows the whole terrain. Markers: the base (red and pulsing while it is
// attacked), anthills by level (grey = ruins), young queens on expedition (purple ring and
// dot) and their construction sites (yellow ring), raids (orange, size by numbers; storming
// ones red and pulsing), other trucks. On the minimap an arrow on the edge points to the base
// when it is off the map (red while the base is attacked). Markers are pooled UI images.
public class MinimapUI : MonoBehaviour
{
    public GameManager game;
    public Terrain terrain;
    public AnthillSystem anthills;
    public AnthillSettings settings;
    [Tooltip("Big map of the whole terrain (M) instead of the corner minimap.")]
    public bool fullMap;
    public float size = 280f;
    [Tooltip("World metres shown across the minimap (the big map shows the whole terrain).")]
    public float viewSize = 700f;

    static readonly Color SiteColor = new Color(1f, 0.85f, 0.2f);
    static readonly Color ForagerColor = new Color(0.4f, 0.9f, 0.9f, 0.9f);
    static readonly Color ForagerLoadedColor = new Color(0.5f, 1f, 0.35f, 0.95f);
    static readonly Color QueenColor = new Color(0.85f, 0.35f, 1f);
    static readonly Color RaidColor = new Color(1f, 0.55f, 0.1f);
    static readonly Color SiegeColor = new Color(1f, 0.1f, 0.1f);
    static readonly Color RuinsColor = new Color(0.45f, 0.45f, 0.45f);
    static readonly Color HiveColor = new Color(0.3f, 1f, 0.35f);
    // Town outlines on the big map by how covered they are: 0, 1, 2+ shields.
    static readonly Color[] TownColors = { new Color(1f, 1f, 1f, 0.25f), new Color(1f, 0.8f, 0.2f, 0.4f), new Color(1f, 0.2f, 0.15f, 0.55f) };
    static readonly Color BaseColor = new Color(0.85f, 0.85f, 0.85f);
    static readonly Color PlayerColor = new Color(0.3f, 0.9f, 1f);
    static readonly Color OtherTruckColor = new Color(0.95f, 0.95f, 0.95f);

    Transform player => game.LocalTruck.transform;

    GameObject frame;
    RectTransform map;
    RectTransform playerMarker;
    RectTransform baseArrow;
    Image baseArrowImage;
    Text legend;
    readonly List<Image> markers = new List<Image>();
    int usedMarkers;
    Sprite dot, ring, triangle, square;
    bool open;
    float scale;                       // pixels per metre

    void Awake()
    {
        dot = CircleSprite(false);
        ring = CircleSprite(true);
        triangle = TriangleSprite();
        Build();
    }

    Vector3 Center
    {
        get
        {
            if (!fullMap) return player.position;
            return terrain.transform.position + terrain.terrainData.size * 0.5f;
        }
    }

    float View => fullMap ? terrain.terrainData.size.x : viewSize;

    void LateUpdate()
    {
        var gm = GameManager.Instance;
        bool started = gm == null || gm.IsStarted;
        if (fullMap)
        {
            var kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame && started) open = !open;
            if (!started || (gm != null && gm.IsDefeated)) open = false;
        }
        bool inGarage = gm != null && gm.garage != null && gm.garage.IsOpen;
        bool visible = started && !inGarage && (!fullMap || open);
        if (frame.activeSelf != visible) frame.SetActive(visible);
        if (!visible) return;
        usedMarkers = 0;
        scale = size / View;
        float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 7f);

        var defense = BaseDefense.Instance;
        bool baseAttacked = defense != null && gm != null && (gm.GameTime - defense.LastAttackTime < 10f || defense.Invaded);
        Vector3 basePos = defense != null ? defense.Center : settings != null ? settings.baseCenter : Vector3.zero;
        float baseSize = Mathf.Max(8f, (defense != null ? defense.OuterHalf * 2f : 60f) * scale);
        Marker(basePos, baseSize, baseAttacked ? new Color(1f, 0.15f, 0.1f, pulse) : BaseColor, square);

        if (anthills != null && anthills.Active)
        {
            float k = fullMap ? 1.3f : 1f;
            if (fullMap)
                foreach (var c in anthills.Colonies)
                    Marker(c.center, Mathf.Max(10f, settings.townRadius * 2.2f * scale), TownColors[Mathf.Min(c.shields, TownColors.Length - 1)], ring);
            foreach (var h in anthills.Anthills)
            {
                if (h.abomination && !h.IsRuins)
                {
                    Marker(h.position, 22f * k, new Color(HiveColor.r, HiveColor.g, HiveColor.b, 0.4f * pulse), dot);
                    Marker(h.position, 13f * k, HiveColor, dot);
                    continue;
                }
                Marker(h.position, (6f + 2.5f * h.level) * k, h.IsRuins ? RuinsColor : settings.GetLevel(h.level).color * 1.3f, dot);
            }
            foreach (var e in anthills.Expeditions)
            {
                if (e.Building) Marker(e.target, 13f * k, SiteColor, ring);
                else Marker(e.target, 7f * k, new Color(QueenColor.r, QueenColor.g, QueenColor.b, 0.5f), ring);
                Marker(e.position, 14f * k, QueenColor, ring);
                Marker(e.position, 6f * k, QueenColor, dot);
            }
            foreach (var f in anthills.Foragers)
                Marker(f.position, 4.5f * k, f.carrying ? ForagerLoadedColor : ForagerColor, dot);
            foreach (var r in anthills.Raids)
            {
                float px = (5f + Mathf.Sqrt(r.Population * (r.giants ? 10f : 1f)) * 1.2f) * k;
                if (r.Storming) Marker(r.position, px * 1.6f, new Color(1f, 0.1f, 0.1f, 0.35f * pulse), dot);
                Marker(r.position, px, r.giants ? HiveColor : r.Storming ? SiegeColor : RaidColor, dot);
            }
        }

        foreach (var truck in TruckEntity.All)
            if (truck != game.LocalTruck && truck.IsAlive) Marker(truck.transform.position, 8f, OtherTruckColor, triangle);

        for (int i = usedMarkers; i < markers.Count; i++)
            if (markers[i].gameObject.activeSelf) markers[i].gameObject.SetActive(false);

        playerMarker.anchoredPosition = ToMap(player.position);
        playerMarker.localEulerAngles = new Vector3(0f, 0f, -player.eulerAngles.y);
        playerMarker.SetAsLastSibling();
        if (!fullMap) UpdateBaseArrow(basePos, baseAttacked);
        else baseArrow.gameObject.SetActive(false);
    }

    void UpdateBaseArrow(Vector3 basePos, bool attacked)
    {
        Vector2 offset = ToMap(basePos) - new Vector2(size, size) * 0.5f;
        float half = size * 0.5f - 12f;
        bool outside = Mathf.Abs(offset.x) > half || Mathf.Abs(offset.y) > half;
        baseArrow.gameObject.SetActive(outside);
        if (!outside) return;
        // Clamp the direction onto the square edge.
        float k = half / Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.y));
        baseArrow.anchoredPosition = new Vector2(size, size) * 0.5f + offset * k;
        baseArrow.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg - 90f);
        baseArrow.sizeDelta = Vector2.one * (attacked ? 24f : 18f);
        baseArrowImage.color = attacked ? new Color(1f, 0.2f, 0.15f) : new Color(0.95f, 0.95f, 0.95f);
        baseArrow.SetAsLastSibling();
    }

    void Marker(Vector3 world, float pixels, Color color, Sprite sprite)
    {
        Image img;
        if (usedMarkers < markers.Count)
        {
            img = markers[usedMarkers];
        }
        else
        {
            img = NewImage("Marker", map, Color.white);
            img.rectTransform.anchorMin = img.rectTransform.anchorMax = Vector2.zero;
            markers.Add(img);
        }
        usedMarkers++;
        if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
        img.sprite = sprite;
        img.color = color;
        img.rectTransform.sizeDelta = new Vector2(pixels, pixels);
        img.rectTransform.anchoredPosition = ToMap(world);
    }

    Vector2 ToMap(Vector3 world)
    {
        Vector3 c = Center;
        return new Vector2((world.x - c.x) * scale + size * 0.5f, (world.z - c.z) * scale + size * 0.5f);
    }

    void Build()
    {
        var canvasGo = new GameObject(fullMap ? "BigMapCanvas" : "MinimapCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = fullMap ? 4 : 1;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        if (!fullMap) UIFactory.RegisterScaler(scaler);
        scaler.matchWidthOrHeight = 0.5f;

        var frameImage = NewImage(fullMap ? "BigMap" : "Minimap", canvasGo.transform, new Color(0f, 0f, 0f, 0.8f));
        frame = frameImage.gameObject;
        var frameRt = frameImage.rectTransform;
        if (fullMap)
        {
            frameRt.anchorMin = frameRt.anchorMax = frameRt.pivot = new Vector2(0.5f, 0.5f);
            frameRt.anchoredPosition = Vector2.zero;
        }
        else
        {
            frameRt.anchorMin = frameRt.anchorMax = new Vector2(1f, 0f);
            frameRt.pivot = new Vector2(1f, 0f);
            frameRt.anchoredPosition = new Vector2(-16f, 70f);
        }
        frameRt.sizeDelta = new Vector2(size + 8f, size + 8f);

        var mapImage = NewImage("Map", frameImage.transform, new Color(0.35f, 0.38f, 0.25f, 0.9f));
        if (fullMap && terrain != null)
        {
            var terrainSprite = TerrainSprite(terrain.terrainData);
            if (terrainSprite != null)
            {
                mapImage.sprite = terrainSprite;
                mapImage.color = Color.white;
            }
        }
        map = mapImage.rectTransform;
        map.anchorMin = map.anchorMax = map.pivot = new Vector2(0.5f, 0.5f);
        map.sizeDelta = new Vector2(size, size);
        mapImage.gameObject.AddComponent<RectMask2D>();

        square = SquareSprite();

        // Truck: a dot with a short bar pointing where it faces.
        var marker = NewImage("Player", map, PlayerColor);
        marker.sprite = dot;
        playerMarker = marker.rectTransform;
        playerMarker.anchorMin = playerMarker.anchorMax = Vector2.zero;
        playerMarker.sizeDelta = new Vector2(9f, 9f) * (fullMap ? 1.4f : 1f);
        var nose = NewImage("Heading", playerMarker, PlayerColor);
        nose.rectTransform.sizeDelta = new Vector2(2.5f, 9f);
        nose.rectTransform.anchoredPosition = new Vector2(0f, 7f);

        baseArrowImage = NewImage("BaseArrow", map, new Color(0.95f, 0.95f, 0.95f));
        baseArrowImage.sprite = triangle;
        baseArrow = baseArrowImage.rectTransform;
        baseArrow.anchorMin = baseArrow.anchorMax = Vector2.zero;
        baseArrow.sizeDelta = new Vector2(18f, 18f);

        if (fullMap)
        {
            legend = UIFactory.Text("Legend", frameImage.transform, 20, TextAnchor.UpperLeft);
            legend.text = "<b>Карта</b> (M)\n<color=#d98c4d>●</color> муравейник  <color=#737373>●</color> руины\n" +
                          "<color=#d959ff>◎</color> молодая королева  <color=#ffd933>○</color> стройка\n" +
                          "<color=#ff8c1a>●</color> рейд  <color=#ff1a1a>●</color> штурм базы\n<color=#d9d9d9>■</color> база";
            UIFactory.Place(legend.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(12f, -170f), new Vector2(330f, 0f));
        }
    }

    // The big map's background: roads, fields and ground of the terrain layers.
    static Sprite TerrainSprite(TerrainData data)
    {
        var textures = data.alphamapTextures;
        if (textures == null || textures.Length == 0 || !textures[0].isReadable || data.alphamapLayers < 5) return null;
        const int res = 256;
        int w = textures[0].width;
        var first = textures[0].GetPixels32();
        var second = textures.Length > 1 ? textures[1].GetPixels32() : null;
        var pixels = new Color[res * res];
        Color grass = new Color(0.36f, 0.48f, 0.26f), dirt = new Color(0.45f, 0.36f, 0.26f), road = new Color(0.9f, 0.85f, 0.7f),
              wheat = new Color(0.85f, 0.7f, 0.25f), sun = new Color(0.95f, 0.8f, 0.1f);
        int step = w / res;
        for (int y = 0; y < res; y++)
        for (int x = 0; x < res; x++)
        {
            // Roads are thin: take the strongest road pixel of the block.
            float g = 0f, d = 0f, r = 0f, wh = 0f, sf = 0f;
            for (int dy = 0; dy < step; dy += 2)
            for (int dx = 0; dx < step; dx += 2)
            {
                int i = (y * step + dy) * w + x * step + dx;
                g += first[i].r; d += first[i].g; wh += first[i].a;
                r = Mathf.Max(r, first[i].b);
                if (second != null) sf += second[i].r;
            }
            float norm = 1f / (255f * (step / 2) * (step / 2));
            Color c = grass * (g * norm) + dirt * (d * norm) + wheat * (wh * norm) + sun * (sf * norm);
            c = Color.Lerp(c, road, Mathf.Clamp01(r / 255f * 1.6f));
            c.a = 1f;
            pixels[y * res + x] = c;
        }
        var tex = new Texture2D(res, res, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f));
    }

    static Sprite SquareSprite()
    {
        const int res = 16;
        var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
        var pixels = new Color[res * res];
        for (int i = 0; i < pixels.Length; i++)
        {
            int x = i % res, y = i / res;
            bool edge = x < 2 || y < 2 || x >= res - 2 || y >= res - 2;
            pixels[i] = new Color(1f, 1f, 1f, edge ? 1f : 0.35f);
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f));
    }

    static Sprite TriangleSprite()
    {
        const int res = 64;
        var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
        var pixels = new Color[res * res];
        for (int y = 0; y < res; y++)
        for (int x = 0; x < res; x++)
        {
            // Pointing up: width shrinks linearly towards the top.
            float halfWidth = (1f - y / (float)(res - 1)) * res * 0.5f;
            bool inside = Mathf.Abs(x - (res - 1) * 0.5f) <= halfWidth;
            pixels[y * res + x] = new Color(1f, 1f, 1f, inside ? 1f : 0f);
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f));
    }

    static Image NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static Sprite CircleSprite(bool hollow)
    {
        const int res = 64;
        var tex = new Texture2D(res, res, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        var pixels = new Color[res * res];
        float c = (res - 1) * 0.5f;
        for (int y = 0; y < res; y++)
        for (int x = 0; x < res; x++)
        {
            float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
            float a = Mathf.Clamp01((1f - d) * res * 0.5f);
            if (hollow) a *= Mathf.Clamp01((d - 0.85f) * res * 0.5f);
            pixels[y * res + x] = new Color(1f, 1f, 1f, a);
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f));
    }
}
