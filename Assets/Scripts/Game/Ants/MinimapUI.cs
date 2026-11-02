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
    static readonly Color AntDotColor = new Color(0.95f, 0.2f, 0.15f, 0.9f);
    const int MaxRadarAnts = 200;
    static readonly Color HiveColor =new Color(0.3f, 1f, 0.35f);
    // Town outlines on the big map by how covered they are: 0, 1, 2+ shields.
    static readonly Color[] TownColors = { new Color(1f, 1f, 1f, 0.25f), new Color(1f, 0.8f, 0.2f, 0.4f), new Color(1f, 0.2f, 0.15f, 0.55f) };
    static readonly Color BaseColor = new Color(0.85f, 0.85f, 0.85f);
    static readonly Color StarColor = new Color(0.85f, 0.12f, 0.08f);
    static readonly Color PlayerColor = new Color(0.3f, 0.9f, 1f);
    static readonly Color OtherTruckColor = new Color(0.95f, 0.95f, 0.95f);

    Transform player => game.LocalTruck.transform;

    GameObject frame;
    RectTransform map;
    RectTransform playerMarker;
    RectTransform baseArrow;
    Image baseArrowImage;
    readonly List<Image> markers = new List<Image>();
    int usedMarkers;
    Sprite dot, ring, triangle, square, star;
    bool open;
    float scale;                       // pixels per metre

    // Big map only: zoom (1 = whole terrain), follow the truck or a panned centre, fog texture.
    public static bool BigMapOpen;     // the big map owns the mouse (camera does not steer)
    const float MaxZoom = 16f;
    float zoom = 1f;
    bool follow = true;
    bool dragging;
    Vector3 panCenter;
    RectTransform terrainRt, fogRt;
    Texture2D fogTexture;
    Color32[] fogPixels;
    int fogVersion = -1;
    bool fogDebug;
    bool alwaysShow;                   // base markers ignore the fog
    readonly List<TownSystem.Mark> townMarks = new List<TownSystem.Mark>();
    Text zoomLabel;
    Canvas canvas;

    // Mini-nuke targeting (COMMAND_CENTER_NUKE.md): the big map picks a point, the panel confirms the launch.
    bool targeting, hasTarget;
    Vector3 targetPoint;
    Vector2 pressPos;
    GameObject nukePanel;
    Text nukeLabel;
    Button nukeLaunchButton;

    void Awake()
    {
        if (fullMap)
        {
            BigMapOpen = false;
            FogOfWar.Configure(terrain);
        }
        dot = CircleSprite(false);
        ring = CircleSprite(true);
        triangle = TriangleSprite();
        square = SquareSprite();
        star = StarSprite();
        Build();
    }

    Vector3 Center
    {
        get
        {
            if (!fullMap) return player.position;
            // The view never leaves the terrain: at zoom 1 this is the terrain centre.
            Vector3 o = terrain.transform.position, s = terrain.terrainData.size;
            float half = View * 0.5f;
            Vector3 want = follow ? player.position : panCenter;
            return new Vector3(Mathf.Clamp(want.x, o.x + half, o.x + s.x - half), 0f, Mathf.Clamp(want.z, o.z + half, o.z + s.z - half));
        }
    }

    float View => fullMap ? terrain.terrainData.size.x / zoom : viewSize;

    void ZoomBy(float factor) => SetZoom(zoom * factor);

    void SetZoom(float value)
    {
        if (!follow) panCenter = Center;
        zoom = Mathf.Clamp(value, 1f, MaxZoom);
    }

    void Recenter()
    {
        follow = true;
        dragging = false;
    }

    void HandleBigMapInput()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb != null)
        {
            if (kb.equalsKey.wasPressedThisFrame || kb.numpadPlusKey.wasPressedThisFrame) ZoomBy(1.4f);
            if (kb.minusKey.wasPressedThisFrame || kb.numpadMinusKey.wasPressedThisFrame) ZoomBy(1f / 1.4f);
            if (kb.homeKey.wasPressedThisFrame) Recenter();
        }
        if (mouse == null) return;
        Vector2 pos = mouse.position.ReadValue();
        bool inside = RectTransformUtility.RectangleContainsScreenPoint(map, pos, null);
        float wheel = mouse.scroll.ReadValue().y;
        if (inside && Mathf.Abs(wheel) > 0.01f) ZoomBy(wheel > 0f ? 1.25f : 0.8f);
        if (mouse.leftButton.wasPressedThisFrame && inside)
        {
            dragging = true;
            if (follow) panCenter = Center;
            follow = false;
        }
        if (!mouse.leftButton.isPressed) dragging = false;
        if (mouse.leftButton.wasPressedThisFrame && inside) pressPos = pos;
        if (targeting && inside && mouse.leftButton.wasReleasedThisFrame && (pos - pressPos).sqrMagnitude < 64f) PickTarget(pos);
        if (dragging)
        {
            Vector2 d = mouse.delta.ReadValue() / (scale * Mathf.Max(0.01f, canvas.scaleFactor));
            panCenter -= new Vector3(d.x, 0f, d.y);
        }
    }

    // A click (not a drag) on the big map while targeting: the point under the cursor becomes the target.
    void PickTarget(Vector2 screen)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(map, screen, null, out var local)) return;
        Vector2 bl = local + Vector2.Scale(map.pivot, map.rect.size);
        Vector3 c = Center;
        targetPoint = new Vector3(c.x + (bl.x - size * 0.5f) / scale, 0f, c.z + (bl.y - size * 0.5f) / scale);
        targetPoint.y = terrain.SampleHeight(targetPoint) + terrain.transform.position.y;
        hasTarget = true;
    }

    void ConfirmLaunch()
    {
        var gm = GameManager.Instance;
        if (!hasTarget || gm == null || gm.LocalPlayer == null) return;
        if (WorldActions.TryLaunchNuke(gm.LocalPlayer.id, targetPoint))
        {
            targeting = false;
            hasTarget = false;
            open = false;
        }
    }

    void UpdateNukePanel()
    {
        bool show = fullMap && targeting;
        if (nukePanel == null) return;
        if (nukePanel.activeSelf != show) nukePanel.SetActive(show);
        if (!show) return;
        var cc = CommandCenter.Instance;
        string text = "ЦЕЛЬ ПУСКА\nЩёлкните по карте";
        bool ok = false;
        if (hasTarget && cc != null)
        {
            ok = cc.CheckTarget(targetPoint, out string reason);
            float dist = Mathf.Sqrt((targetPoint.x - cc.transform.position.x) * (targetPoint.x - cc.transform.position.x) + (targetPoint.z - cc.transform.position.z) * (targetPoint.z - cc.transform.position.z));
            text = $"Цель: {targetPoint.x:0}, {targetPoint.z:0}\nОт базы: {dist:0} м\n" + (ok ? "Радиус поражения показан кольцом" : reason);
        }
        nukeLabel.text = text;
        nukeLaunchButton.interactable = ok;
    }

    void UpdateFog()
    {
        if (fogTexture == null) return;
        bool debug = DebugOptions.RevealMap;
        if (fogVersion == FogOfWar.Version && fogDebug == debug) return;
        fogVersion = FogOfWar.Version;
        fogDebug = debug;
        var hidden = new Color32(8, 10, 8, 255);
        var clear = new Color32(0, 0, 0, 0);
        const int n = FogOfWar.N;
        for (int z = 0; z < n; z++)
        for (int x = 0; x < n; x++)
            fogPixels[z * n + x] = debug || FogOfWar.Get(x, z) ? clear : hidden;
        fogTexture.SetPixels32(fogPixels);
        fogTexture.Apply();
    }

    void LateUpdate()
    {
        var gm = GameManager.Instance;
        bool started = gm == null || gm.IsStarted;
        if (fullMap)
        {
            var kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame && started) open = !open;
            if (!started || (gm != null && gm.IsDefeated)) open = false;
            if (CommandCenter.TargetingRequested)
            {
                CommandCenter.TargetingRequested = false;
                if (started) { open = true; targeting = true; hasTarget = false; }
            }
            if (!open) targeting = false;
            if (started && gm != null && !gm.IsDefeated && gm.LocalTruck != null) FogOfWar.RevealAround(player.position);
            if (open && !BigMapOpen) Recenter();
            BigMapOpen = open;
        }
        bool inGarage = gm != null && gm.garage != null && gm.garage.IsOpen;
        bool visible = started && !inGarage && (!fullMap || open);
        if (frame.activeSelf != visible) frame.SetActive(visible);
        if (!visible) return;
        usedMarkers = 0;
        scale = size / View;
        if (fullMap)
        {
            HandleBigMapInput();
            scale = size / View;
            Vector3 tc = terrain.transform.position + terrain.terrainData.size * 0.5f;
            Vector2 tsize = new Vector2(terrain.terrainData.size.x, terrain.terrainData.size.z) * scale;
            if (terrainRt != null)
            {
                terrainRt.anchoredPosition = ToMap(tc);
                terrainRt.sizeDelta = tsize;
            }
            if (fogRt != null)
            {
                fogRt.anchoredPosition = ToMap(tc);
                fogRt.sizeDelta = tsize;
                UpdateFog();
            }
            zoomLabel.text = $"Масштаб ×{zoom:0.#}  {(follow ? "· слежение" : "· свободно")}\nИсследовано: {FogOfWar.Fraction * 100f:0.#}%";
        }
        else if (terrainRt != null)
        {
            Vector3 tc = terrain.transform.position + terrain.terrainData.size * 0.5f;
            terrainRt.anchoredPosition = ToMap(tc);
            terrainRt.sizeDelta = new Vector2(terrain.terrainData.size.x, terrain.terrainData.size.z) * scale;
        }
        float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 7f);

        var defense = BaseDefense.Instance;
        bool baseAttacked = defense != null && gm != null && (gm.GameTime - defense.LastAttackTime < 10f || defense.Invaded);
        Vector3 basePos = defense != null ? defense.Center : settings != null ? settings.baseCenter : Vector3.zero;
        float baseSize = Mathf.Max(8f, (defense != null ? defense.OuterHalfX * 2f : 60f) * scale);
        float baseSizeLong = Mathf.Max(16f, (defense != null ? defense.OuterHalfZ * 2f : 60f) * scale);
        alwaysShow = true;
        Marker(basePos, baseSize, baseAttacked ? new Color(1f, 0.15f, 0.1f, pulse) : BaseColor, square, baseSizeLong);
        Marker(basePos, fullMap ? 26f : 19f, baseAttacked ? new Color(1f, 0.2f, 0.12f, 0.6f + 0.4f * pulse) : StarColor, star);
        alwaysShow = false;

        if (anthills != null && anthills.Active)
        {
            float k = fullMap ? 1.3f : 1f;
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

        // POI gameplay (TOWNS.md): site owners, pumps, caches, outposts, survivor flares, missions.
        if (TownSystem.Instance != null)
        {
            float k = fullMap ? 1.3f : 1f;
            TownSystem.Instance.GetMarks(townMarks, pulse);
            foreach (var m in townMarks)
            {
                alwaysShow = m.always;
                Sprite sp = m.icon == TownSystem.MarkIcon.Ring ? ring : m.icon == TownSystem.MarkIcon.Square ? square
                    : m.icon == TownSystem.MarkIcon.Star ? star : m.icon == TownSystem.MarkIcon.Triangle ? triangle : dot;
                Marker(m.pos, m.px * k, m.color, sp);
            }
            alwaysShow = false;
        }

        // Opening quest: the hill to destroy, pulsing, always visible.
        if (StartQuest.MarkerPosition(out var questPos))
        {
            float k = fullMap ? 1.3f : 1f;
            alwaysShow = true;
            Marker(questPos, 46f * k, new Color(1f, 0.8f, 0.2f, 0.45f + 0.55f * pulse), ring);
            Marker(questPos, 20f * k, new Color(1f, 0.85f, 0.25f, 1f), star);
            alwaysShow = false;
        }

        // Mini-nuke: the chosen target while targeting, and the target, danger ring and missile while one is flying.
        var nuke = CommandCenter.Instance;
        if (nuke != null)
        {
            alwaysShow = true;
            float radiusPx = BaseUpgrades.NukeRadius * 2f * scale;
            if (fullMap && targeting && hasTarget)
            {
                Marker(targetPoint, radiusPx, new Color(1f, 0.15f, 0.1f, 0.35f + 0.25f * pulse), ring);
                Marker(targetPoint, 22f, new Color(1f, 0.2f, 0.1f, 1f), star);
            }
            if (nuke.Flying)
            {
                Marker(nuke.Target, radiusPx, new Color(1f, 0.1f, 0.05f, 0.3f + 0.4f * pulse), ring);
                Marker(nuke.Target, 20f, new Color(1f, 0.25f, 0.1f, 1f), star);
                if (nuke.MissilePosition(out var missilePos)) Marker(missilePos, 12f, new Color(1f, 0.9f, 0.3f, 1f), triangle);
            }
            alwaysShow = false;
        }
        if (fullMap) UpdateNukePanel();

        // Corner radar: ants around the truck (nearest MaxRadarAnts), so the map shows what is coming.
        var ants = AntManager.Instance;
        if (!fullMap && ants != null)
        {
            float r2 = View * 0.5f; r2 *= r2;
            Vector3 pc = player.position;
            int shown = 0;
            var alive = ants.Alive;
            for (int i = 0; i < alive.Count && shown < MaxRadarAnts; i++)
            {
                var a = alive[i];
                if (a == null || !a.alive) continue;
                Vector3 d = a.position - pc;
                if (d.x * d.x + d.z * d.z > r2) continue;
                Marker(a.position, 3f, AntDotColor, dot);
                shown++;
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

    void Marker(Vector3 world, float pixels, Color color, Sprite sprite, float pixelsY = -1f)
    {
        // Unexplored ground shows nothing on the big map (the corner minimap is a local radar).
        if (fullMap && !alwaysShow && !FogOfWar.Revealed(world)) return;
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
        img.rectTransform.sizeDelta = new Vector2(pixels, pixelsY > 0f ? pixelsY : pixels);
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
        canvas = canvasGo.GetComponent<Canvas>();
        if (fullMap) canvasGo.AddComponent<GraphicRaycaster>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = fullMap ? 4 : 1;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        if (!fullMap) UIFactory.RegisterScaler(scaler);
        scaler.matchWidthOrHeight = 0.5f;

        var frameImage = NewImage(fullMap ? "BigMap" : "Minimap", canvasGo.transform, Color.white);
        frameImage.sprite = SovietUI.MapFrameSprite;
        frameImage.type = Image.Type.Sliced;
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
        frameRt.sizeDelta = new Vector2(size + 28f, size + 28f);

        var mapImage = NewImage("Map", frameImage.transform, new Color(0.35f, 0.38f, 0.25f, 0.9f));
        map = mapImage.rectTransform;
        map.anchorMin = map.anchorMax = map.pivot = new Vector2(0.5f, 0.5f);
        map.sizeDelta = new Vector2(size, size);
        mapImage.gameObject.AddComponent<RectMask2D>();
        if (terrain != null)
        {
            // Terrain picture (and on the big map the fog) are children that LateUpdate scales and moves with the view.
            if (fullMap) mapImage.color = new Color(0.03f, 0.04f, 0.03f);
            var terrainSprite = TerrainSprite(terrain.terrainData);
            var terrainImage = NewImage("Terrain", map, terrainSprite != null ? new Color(0.95f, 0.88f, 0.72f) : new Color(0.35f, 0.38f, 0.25f));
            terrainImage.sprite = terrainSprite;
            terrainRt = terrainImage.rectTransform;
            terrainRt.anchorMin = terrainRt.anchorMax = Vector2.zero;
        }
        if (fullMap && terrain != null)
        {
            fogTexture = new Texture2D(FogOfWar.N, FogOfWar.N, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            fogPixels = new Color32[FogOfWar.N * FogOfWar.N];
            var fogImage = NewImage("Fog", map, Color.white);
            fogImage.sprite = Sprite.Create(fogTexture, new Rect(0, 0, FogOfWar.N, FogOfWar.N), new Vector2(0.5f, 0.5f));
            fogRt = fogImage.rectTransform;
            fogRt.anchorMin = fogRt.anchorMax = Vector2.zero;
        }

        // Truck: an arrow pointing where it faces.
        var marker = NewImage("Player", map, PlayerColor);
        marker.sprite = triangle;
        playerMarker = marker.rectTransform;
        playerMarker.anchorMin = playerMarker.anchorMax = Vector2.zero;
        playerMarker.sizeDelta = new Vector2(14f, 17f) * (fullMap ? 1.4f : 1f);

        baseArrowImage = NewImage("BaseArrow", map, new Color(0.95f, 0.95f, 0.95f));
        baseArrowImage.sprite = triangle;
        baseArrow = baseArrowImage.rectTransform;
        baseArrow.anchorMin = baseArrow.anchorMax = Vector2.zero;
        baseArrow.sizeDelta = new Vector2(18f, 18f);

        if (fullMap) BuildLegend(frameImage.transform);
        else
        {
            var north = SovietUI.Label("North", frameImage.transform, 20, TextAnchor.MiddleCenter);
            north.text = "С";
            UIFactory.PlaceCentered(north.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -7f), new Vector2(30f, 22f));
        }
    }

    // Symbol key beside the big map: the same sprites and colours the markers use.
    void BuildLegend(Transform frameTransform)
    {
        var plate = SovietUI.SidePanel("Legend", frameTransform);
        UIFactory.Place(plate.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(14f, -500f), new Vector2(364f, 0f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(270f, 60f));
        var title = SovietUI.Label("Title", banner.transform, 32, TextAnchor.MiddleCenter);
        title.text = "КАРТА (M)";
        UIFactory.Stretch(title.rectTransform);

        // Zoom / re-centre controls under the key.
        (string text, System.Action action, float x)[] buttons =
        {
            ("+", () => ZoomBy(1.4f), 14f),
            ("−", () => ZoomBy(1f / 1.4f), 134f),
            ("ЦЕНТР", Recenter, 254f),
        };
        foreach (var b in buttons)
        {
            var button = SovietUI.Button("Map" + b.text, frameTransform, b.action, out var bl, 28);
            bl.text = b.text;
            UIFactory.Place((RectTransform)button.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(b.x, -590f), new Vector2(b.x + 110f, -520f));
        }
        zoomLabel = SovietUI.Label("Zoom", frameTransform, 22, TextAnchor.UpperLeft, false);
        UIFactory.Place(zoomLabel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(14f, -680f), new Vector2(364f, -600f));

        // Launch panel (only while targeting): target text, ПУСК / ОТМЕНА.
        nukePanel = new GameObject("NukePanel", typeof(RectTransform));
        nukePanel.transform.SetParent(frameTransform, false);
        UIFactory.Place((RectTransform)nukePanel.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(14f, -920f), new Vector2(364f, -700f));
        nukeLabel = SovietUI.Label("NukeText", nukePanel.transform, 22, TextAnchor.UpperLeft, false);
        UIFactory.Place(nukeLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 80f), new Vector2(0f, 0f));
        var launch = SovietUI.Button("NukeLaunch", nukePanel.transform, ConfirmLaunch, out var launchText, 28);
        launchText.text = "ПУСК";
        UIFactory.Place((RectTransform)launch.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(170f, 70f));
        nukeLaunchButton = launch;
        var cancel = SovietUI.Button("NukeCancel", nukePanel.transform, () => { targeting = false; hasTarget = false; }, out var cancelText, 28);
        cancelText.text = "ОТМЕНА";
        UIFactory.Place((RectTransform)cancel.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(180f, 0f), new Vector2(350f, 70f));
        nukePanel.SetActive(false);

        var hill = new Color(0.9f, 0.55f, 0.3f);
        (Sprite sprite, Color color, string text)[] entries =
        {
            (dot, hill, "муравейник"),
            (dot, RuinsColor, "руины"),
            (dot, HiveColor, "улей-мерзость"),
            (ring, QueenColor, "молодая королева"),
            (ring, SiteColor, "стройка"),
            (dot, ForagerColor, "сборщики"),
            (dot, RaidColor, "рейд"),
            (dot, SiegeColor, "штурм базы"),
            (ring, TownColors[1] * 2f, "город (контур — щиты)"),
            (star, StarColor, "база"),
            (triangle, PlayerColor, "ваш грузовик"),
            (triangle, OtherTruckColor, "другие грузовики"),
        };
        float y = -112f;
        foreach (var e in entries)
        {
            var icon = NewImage("Icon", plate.transform, e.color);
            icon.sprite = e.sprite;
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0f, 1f);
            icon.rectTransform.sizeDelta = new Vector2(24f, 24f);
            icon.rectTransform.anchoredPosition = new Vector2(44f, y);
            var label = SovietUI.Label("Text", plate.transform, 20, TextAnchor.MiddleLeft, false);
            label.text = e.text;
            UIFactory.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(70f, y - 15f), new Vector2(-16f, y + 15f));
            y -= 32f;
        }
    }

    // The big map's background: roads, fields and ground of the terrain layers.
    static Sprite TerrainSprite(TerrainData data)
    {
        var textures = data.alphamapTextures;
        if (textures == null || textures.Length == 0 || !textures[0].isReadable || data.alphamapLayers < 5) return null;
        int w = textures[0].width;
        int res = w >= 1024 ? 512 : 256;   // zoomed in the big map needs the finer picture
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

    // Marker sprites are white with a black outline, so Image.color tints the fill only.
    static Sprite SquareSprite()
    {
        const int res = 16;
        var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
        var pixels = new Color[res * res];
        for (int i = 0; i < pixels.Length; i++)
        {
            int x = i % res, y = i / res;
            int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(res - 1 - x, res - 1 - y));
            pixels[i] = d == 0 ? new Color(0f, 0f, 0f, 0.9f) : d < 3 ? new Color(1f, 1f, 1f, 1f) : new Color(1f, 1f, 1f, 0.3f);
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f));
    }

    static Sprite TriangleSprite()
    {
        const int res = 64;
        var tex = new Texture2D(res, res, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        var pixels = new Color[res * res];
        for (int y = 0; y < res; y++)
        for (int x = 0; x < res; x++)
        {
            // Pointing up: width shrinks linearly towards the top.
            float halfWidth = (1f - y / (float)(res - 1)) * res * 0.5f;
            float dx = Mathf.Abs(x - (res - 1) * 0.5f);
            bool inside = dx <= halfWidth;
            bool inner = dx <= halfWidth - 9f && y > 8;
            pixels[y * res + x] = !inside ? new Color(0f, 0f, 0f, 0f) : inner ? Color.white : new Color(0f, 0f, 0f, 1f);
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f));
    }

    // Five-point star (the base marker).
    static Sprite StarSprite()
    {
        const int res = 64;
        var tex = new Texture2D(res, res, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
        var pixels = new Color[res * res];
        var pts = new Vector2[10];
        float c = (res - 1) * 0.5f;
        for (int i = 0; i < 10; i++)
        {
            float ang = Mathf.PI * 0.5f + i * Mathf.PI / 5f;
            float r = (i % 2 == 0 ? 0.48f : 0.2f) * res;
            pts[i] = new Vector2(c + Mathf.Cos(ang) * r, c + Mathf.Sin(ang) * r);
        }
        for (int y = 0; y < res; y++)
        for (int x = 0; x < res; x++)
        {
            var p = new Vector2(x, y);
            bool inside = false;
            float edge = 99f;
            for (int i = 0, j = 9; i < 10; j = i++)
            {
                if ((pts[i].y > p.y) != (pts[j].y > p.y) && p.x < (pts[j].x - pts[i].x) * (p.y - pts[i].y) / (pts[j].y - pts[i].y) + pts[i].x) inside = !inside;
                var ab = pts[j] - pts[i];
                float t = Mathf.Clamp01(Vector2.Dot(p - pts[i], ab) / ab.sqrMagnitude);
                edge = Mathf.Min(edge, Vector2.Distance(p, pts[i] + ab * t));
            }
            float a = inside ? 1f : Mathf.Clamp01(1.5f - edge);
            pixels[y * res + x] = a <= 0f ? new Color(0f, 0f, 0f, 0f) : (inside && edge > 4f) ? new Color(1f, 1f, 1f, 1f) : new Color(0f, 0f, 0f, a);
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
            float fill;
            if (hollow)
            {
                a *= Mathf.Clamp01((d - 0.6f) * res * 0.5f);
                fill = Mathf.Clamp01((0.12f - Mathf.Abs(d - 0.8f)) * res * 0.4f);
            }
            else fill = Mathf.Clamp01((0.78f - d) * res * 0.4f);
            pixels[y * res + x] = new Color(fill, fill, fill, a);
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, res, res), new Vector2(0.5f, 0.5f));
    }
}
