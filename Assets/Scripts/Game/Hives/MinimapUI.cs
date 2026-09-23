using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Corner minimap: truck, base (with the hive-free zone), hives coloured by level, expansion
// squads, construction sites and roaming packs. Markers are pooled UI images.
public class MinimapUI : MonoBehaviour
{
    public Transform player;
    public Terrain terrain;
    public HiveSystem hives;
    public HiveSettings settings;
    public float size = 280f;

    static readonly Color SquadColor = Color.white;
    static readonly Color SiteColor = new Color(1f, 0.85f, 0.2f);
    static readonly Color PackColor = new Color(1f, 0.5f, 0.15f);
    static readonly Color PlayerColor = new Color(0.3f, 0.9f, 1f);

    RectTransform map;
    RectTransform playerMarker;
    readonly List<Image> markers = new List<Image>();
    int usedMarkers;
    Sprite dot, ring;
    Vector2 worldMin, worldSize;

    void Awake()
    {
        Vector3 p = terrain.transform.position;
        Vector3 s = terrain.terrainData.size;
        worldMin = new Vector2(p.x, p.z);
        worldSize = new Vector2(s.x, s.z);
        dot = CircleSprite(false);
        ring = CircleSprite(true);
        Build();
    }

    void LateUpdate()
    {
        usedMarkers = 0;

        if (settings != null)
        {
            float exclusion = settings.baseExclusionRadius * 2f * size / worldSize.x;
            Marker(settings.baseCenter, exclusion, new Color(1f, 0.3f, 0.3f, 0.5f), ring);
            Marker(settings.baseCenter, 6f, new Color(0.8f, 0.8f, 0.8f), null);
        }

        if (hives != null && hives.Active)
        {
            foreach (var h in hives.Hives)
                Marker(h.position, 6f + 2.5f * h.level, settings.GetLevel(h.level).color * 1.6f, dot);
            foreach (var sq in hives.Squads)
            {
                if (sq.building) Marker(sq.position, 10f, SiteColor, ring);
                else Marker(sq.position, 5f, SquadColor, dot);
            }
            foreach (var pk in hives.Packs)
                Marker(pk.position, 4f, PackColor, dot);
        }

        for (int i = usedMarkers; i < markers.Count; i++)
            if (markers[i].gameObject.activeSelf) markers[i].gameObject.SetActive(false);

        playerMarker.anchoredPosition = ToMap(player.position);
        playerMarker.localEulerAngles = new Vector3(0f, 0f, -player.eulerAngles.y);
        playerMarker.SetAsLastSibling();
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
        return new Vector2(
            (world.x - worldMin.x) / worldSize.x * size,
            (world.z - worldMin.y) / worldSize.y * size);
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

        var frame = NewImage("Minimap", canvasGo.transform, new Color(0f, 0f, 0f, 0.75f));
        var frameRt = frame.rectTransform;
        frameRt.anchorMin = frameRt.anchorMax = new Vector2(1f, 0f);
        frameRt.pivot = new Vector2(1f, 0f);
        frameRt.sizeDelta = new Vector2(size + 8f, size + 8f);
        frameRt.anchoredPosition = new Vector2(-16f, 70f);

        var mapImage = NewImage("Map", frame.transform, new Color(0.35f, 0.38f, 0.25f, 0.9f));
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
