using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Corner minimap centred on the truck: base (with the anthill-free zone), anthills coloured by
// level, expansion squads, construction sites and roaming packs. When the base is off the
// map an arrow on the edge points to it. Markers are pooled UI images.
public class MinimapUI : MonoBehaviour
{
    public GameManager game;
    public Terrain terrain;
    public AnthillSystem anthills;
    public AnthillSettings settings;
    public float size = 280f;
    [Tooltip("World metres shown across the minimap.")]
    public float viewSize = 700f;

    static readonly Color SquadColor = Color.white;
    static readonly Color SiteColor = new Color(1f, 0.85f, 0.2f);
    static readonly Color PackColor = new Color(1f, 0.5f, 0.15f);
    static readonly Color QueenColor = new Color(0.85f, 0.35f, 1f);
    static readonly Color RaidColor = new Color(1f, 0.55f, 0.1f);
    static readonly Color SiegeColor = new Color(1f, 0.1f, 0.1f);
    static readonly Color PlayerColor = new Color(0.3f, 0.9f, 1f);
    static readonly Color OtherTruckColor = new Color(0.95f, 0.95f, 0.95f);

    // Centred on the local player's truck.
    Transform player => game.LocalTruck.transform;

    GameObject frame;
    RectTransform map;
    RectTransform playerMarker;
    RectTransform baseArrow;
    readonly List<Image> markers = new List<Image>();
    int usedMarkers;
    Sprite dot, ring, triangle;

    void Awake()
    {
        dot = CircleSprite(false);
        ring = CircleSprite(true);
        triangle = TriangleSprite();
        Build();
    }

    void LateUpdate()
    {
        var game = GameManager.Instance;
        bool visible = game == null || game.IsStarted;
        if (frame.activeSelf != visible) frame.SetActive(visible);
        if (!visible) return;
        usedMarkers = 0;

        if (settings != null)
        {
            float exclusion = settings.baseExclusionRadius * 2f * size / viewSize;
            Marker(settings.baseCenter, exclusion, new Color(1f, 0.3f, 0.3f, 0.5f), ring);
            Marker(settings.baseCenter, 6f, new Color(0.8f, 0.8f, 0.8f), null);
        }

        if (anthills != null && anthills.Active)
        {
            foreach (var h in anthills.Anthills)
                Marker(h.position, 6f + 2.5f * h.level, h.IsRuins ? new Color(0.45f, 0.45f, 0.45f) : settings.GetLevel(h.level).color * 1.3f, dot);
            foreach (var e in anthills.Expeditions)
            {
                // Young queen: purple ring with a dot; a construction site: yellow ring.
                Marker(e.Building ? e.target : e.position, 13f, e.Building ? new Color(1f, 0.85f, 0.2f) : QueenColor, ring);
                Marker(e.position, 6f, QueenColor, dot);
            }
            foreach (var r in anthills.Raids)
                Marker(r.position, 5f + Mathf.Sqrt(r.Population) * 1.2f, r.Storming ? SiegeColor : RaidColor, dot);
        }

        foreach (var truck in TruckEntity.All)
            if (truck != game.LocalTruck && truck.IsAlive) Marker(truck.transform.position, 8f, OtherTruckColor, triangle);

        for (int i = usedMarkers; i < markers.Count; i++)
            if (markers[i].gameObject.activeSelf) markers[i].gameObject.SetActive(false);

        playerMarker.anchoredPosition = ToMap(player.position);
        playerMarker.localEulerAngles = new Vector3(0f, 0f, -player.eulerAngles.y);
        playerMarker.SetAsLastSibling();
        UpdateBaseArrow();
    }

    void UpdateBaseArrow()
    {
        Vector3 basePos = settings != null ? settings.baseCenter : Vector3.zero;
        Vector2 offset = ToMap(basePos) - new Vector2(size, size) * 0.5f;
        float half = size * 0.5f - 12f;
        bool outside = Mathf.Abs(offset.x) > half || Mathf.Abs(offset.y) > half;
        baseArrow.gameObject.SetActive(outside);
        if (!outside) return;
        // Clamp the direction onto the square edge.
        float scale = half / Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.y));
        baseArrow.anchoredPosition = new Vector2(size, size) * 0.5f + offset * scale;
        baseArrow.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg - 90f);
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
        Vector3 center = player.position;
        return new Vector2(
            (world.x - center.x) / viewSize * size + size * 0.5f,
            (world.z - center.z) / viewSize * size + size * 0.5f);
    }

    void Build()
    {
        var canvasGo = new GameObject("MinimapCanvas", typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var frameImage = NewImage("Minimap", canvasGo.transform, new Color(0f, 0f, 0f, 0.75f));
        frame = frameImage.gameObject;
        var frameRt = frameImage.rectTransform;
        frameRt.anchorMin = frameRt.anchorMax = new Vector2(1f, 0f);
        frameRt.pivot = new Vector2(1f, 0f);
        frameRt.sizeDelta = new Vector2(size + 8f, size + 8f);
        frameRt.anchoredPosition = new Vector2(-16f, 70f);

        var mapImage = NewImage("Map", frameImage.transform, new Color(0.35f, 0.38f, 0.25f, 0.9f));
        map = mapImage.rectTransform;
        map.anchorMin = map.anchorMax = map.pivot = new Vector2(0.5f, 0.5f);
        map.sizeDelta = new Vector2(size, size);
        var mask = mapImage.gameObject.AddComponent<RectMask2D>();
        mask.enabled = true;

        // Truck: a dot with a short bar pointing where it faces.
        var marker = NewImage("Player", map, PlayerColor);
        marker.sprite = dot;
        playerMarker = marker.rectTransform;
        playerMarker.anchorMin = playerMarker.anchorMax = Vector2.zero;
        playerMarker.sizeDelta = new Vector2(9f, 9f);
        var nose = NewImage("Heading", playerMarker, PlayerColor);
        nose.rectTransform.sizeDelta = new Vector2(2.5f, 9f);
        nose.rectTransform.anchoredPosition = new Vector2(0f, 7f);

        var arrow = NewImage("BaseArrow", map, new Color(0.95f, 0.95f, 0.95f));
        arrow.sprite = triangle;
        baseArrow = arrow.rectTransform;
        baseArrow.anchorMin = baseArrow.anchorMax = Vector2.zero;
        baseArrow.sizeDelta = new Vector2(18f, 18f);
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
