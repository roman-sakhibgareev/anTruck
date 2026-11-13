using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Maps of the ant world. The corner minimap is centred on the truck; the big map (fullMap,
// toggled with M) shows the whole terrain. Both draw what MapIntel knows (Docs/Design/MAP_INTEL.md):
// unexplored ground is dark, explored ground out of sight is dimmed and shows the objects as they were
// last seen (dimmed icons), ground in sight (truck, base, radar, outposts) shows live objects and single
// ants. Names of POIs and villages are labelled. The base, the truck, missions, survivors, outposts and
// the radar ignore the fog. On the minimap an arrow on the edge points to the base when it is off the
// map (red while the base is attacked). Markers and labels are pooled UI objects.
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

    static readonly Color AntDotColor = new Color(0.95f, 0.2f, 0.15f, 0.9f);
    const int MaxRadarAnts = 200;
    const float StaleAlpha = 0.75f;          // remembered (not live) icons
    static readonly Color BaseColor = new Color(0.85f, 0.85f, 0.85f);
    static readonly Color StarColor = new Color(0.85f, 0.12f, 0.08f);
    static readonly Color PlayerColor = new Color(0.3f, 0.9f, 1f);

    Transform player => game.LocalTruck.transform;

    GameObject frame;
    RectTransform map;
    RectTransform playerMarker;
    RectTransform baseArrow;
    Image baseArrowImage;
    readonly List<Image> markers = new List<Image>();
    int usedMarkers;
    readonly List<Text> labels = new List<Text>();
    int usedLabels;
    RectTransform labelLayer;
    Sprite triangle;
    bool open;
    float scale;                       // pixels per metre

    // Big map only: zoom (1 = whole terrain), follow the truck or a panned centre, fog texture.
    public static bool CloseRequested; // Esc closes the big map first (GameManager), instead of opening the pause menu
    // "Show on map" from the base window / journal: opens the big map centred on the point and pins it until the map closes.
    static bool showRequested, pinned;
    static Vector3 showPoint;
    public static void ShowOnMap(Vector3 world) { showRequested = true; showPoint = world; }
    public static bool BigMapOpen;     // the big map owns the mouse (camera does not steer)
    const float MaxZoom = 16f;
    float zoom = 1f;
    bool follow = true;
    bool dragging;
    Vector3 panCenter;
    RectTransform terrainRt, fogRt;
    Text zoomLabel;
    Canvas canvas;

    // Mini-nuke targeting (COMMAND_CENTER_NUKE.md): the big map picks a point, the panel confirms the launch.
    bool targeting, hasTarget;
    Vector3 targetPoint;
    Vector2 pressPos;
    GameObject nukePanel;
    GameObject legendRoot;    Text nukeLabel;
    Button nukeLaunchButton, nukeRushButton;
    Text nukeRushLabel;
    readonly Button[] kindButtons = new Button[WarheadInfo.Count];
    readonly Text[] kindLabels = new Text[WarheadInfo.Count];

    void Awake()
    {
        if (fullMap)
        {
            BigMapOpen = false;
            FogOfWar.Configure(terrain);
        }
        triangle = TriangleSprite();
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

    // Wheel zoom keeps the world point under the cursor fixed (the view re-centres around it, so follow mode ends).
    void ZoomAt(float factor, Vector2 screen)
    {
        float oldZoom = zoom;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(map, screen, null, out var local)) { ZoomBy(factor); return; }
        Vector2 bl = local + Vector2.Scale(map.pivot, map.rect.size);
        Vector2 off = (bl - new Vector2(size * 0.5f, size * 0.5f)) / size;   // -0.5..0.5 of the view
        Vector3 c = Center;
        float oldView = View;
        SetZoom(zoom * factor);
        if (Mathf.Approximately(zoom, oldZoom)) return;
        Vector3 under = c + new Vector3(off.x * oldView, 0f, off.y * oldView);
        panCenter = under - new Vector3(off.x * View, 0f, off.y * View);
        follow = false;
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
        if (inside && Mathf.Abs(wheel) > 0.01f) ZoomAt(wheel > 0f ? 1.25f : 0.8f, pos);
        if (mouse.leftButton.wasPressedThisFrame && inside)
        {
            dragging = true;
            if (follow) panCenter = Center;
            follow = false;
        }
        if (!mouse.leftButton.isPressed) dragging = false;
        if (mouse.leftButton.wasPressedThisFrame && inside) pressPos = pos;
        // Dev: F7 over the open big map teleports the truck to the point under the cursor.
        if (inside && kb != null && DevMode.Enabled && kb.f7Key.wasPressedThisFrame) TeleportTo(pos);
        if (targeting && inside && mouse.leftButton.wasReleasedThisFrame && (pos - pressPos).sqrMagnitude < 64f) PickTarget(pos);
        if (dragging)
        {
            Vector2 d = mouse.delta.ReadValue() / (scale * Mathf.Max(0.01f, canvas.scaleFactor));
            panCenter -= new Vector3(d.x, 0f, d.y);
        }
    }

    void TeleportTo(Vector2 screen)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(map, screen, null, out var local)) return;
        Vector2 bl = local + Vector2.Scale(map.pivot, map.rect.size);
        Vector3 c = Center;
        var p = new Vector3(c.x + (bl.x - size * 0.5f) / scale, 0f, c.z + (bl.y - size * 0.5f) / scale);
        p.x = Mathf.Clamp(p.x, terrain.transform.position.x + 30f, terrain.transform.position.x + terrain.terrainData.size.x - 30f);
        p.z = Mathf.Clamp(p.z, terrain.transform.position.z + 30f, terrain.transform.position.z + terrain.terrainData.size.z - 30f);
        var dbg = FindAnyObjectByType<DebugOptions>();
        if (dbg != null) dbg.TeleportTruck(p);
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
        if (nukePanel.activeSelf != show)
        {
            nukePanel.SetActive(show);
            // The launch panel takes the legend's place; never draw both in the same column.
            if (legendRoot != null) legendRoot.SetActive(!show);
        }
        if (!show) return;
        var cc = CommandCenter.Instance;
        if (cc == null) return;
        var sel = cc.Selected;
        for (int i = 0; i < WarheadInfo.Count; i++)
        {
            var k = (WarheadKind)i;
            float cd = cc.CooldownOf(k);
            kindLabels[i].text = (k == sel ? "► " : "") + ShortName(k) + "\n" + cc.Stock(k) + " шт" + (cd > 0f ? " " + CommandCenter.FormatTime(cd) : cc.Stock(k) > 0 ? " готов" : "");
            bool researched = !WarheadInfo.IsMk2(k) || cc.Mk2Researched;
            kindButtons[i].gameObject.SetActive(researched);
            kindButtons[i].interactable = !cc.Flying;
        }
        float left = cc.CooldownOf(sel);
        string text = $"{WarheadInfo.Name(sel).ToUpper()}\nВ шахте: {cc.Stock(sel)}, " + (left > 0f ? "перезарядка " + CommandCenter.FormatTime(left) : "перезарядка не нужна")
                    + $"\nРадиус {WarheadInfo.Radius(sel):0} м, не ближе {WarheadInfo.MinRange(sel):0} м\n";
        bool ok = false;
        if (hasTarget)
        {
            ok = cc.CheckTarget(targetPoint, sel, out string reason);
            float dist = Mathf.Sqrt((targetPoint.x - cc.transform.position.x) * (targetPoint.x - cc.transform.position.x) + (targetPoint.z - cc.transform.position.z) * (targetPoint.z - cc.transform.position.z));
            text += $"Цель: {targetPoint.x:0}, {targetPoint.z:0} ({dist:0} м от базы)\n" + (ok ? "Радиус поражения показан кольцом" : reason);
        }
        else text += "Щёлкните по карте";
        string blocker = cc.LaunchBlocker();
        if (blocker != null) { text += "\n" + blocker; ok = false; }
        nukeLabel.text = text;
        nukeLaunchButton.interactable = ok;
        int price = BaseUpgrades.RushPrice(sel, left);
        nukeRushButton.gameObject.SetActive(left > 0f);
        nukeRushLabel.text = $"УСКОРИТЬ {price} био";
    }

    static string ShortName(WarheadKind k) { var b = WarheadInfo.Base(k); string n = b == WarheadKind.Nuke ? "ЯДЕРНАЯ" : b == WarheadKind.Iskander ? "ИСКАНДЕР" : "КАССЕТНАЯ"; return WarheadInfo.IsMk2(k) ? n + " Mk2" : n; }

    void LateUpdate()
    {
        var gm = GameManager.Instance;
        bool started = gm == null || gm.IsStarted;
        if (fullMap)
        {
            var kb = Keyboard.current;
            if (kb != null && !MenuUI.Typing && kb.mKey.wasPressedThisFrame && started) open = !open;
            if (CloseRequested) { CloseRequested = false; open = false; }
            if (!started || (gm != null && gm.IsDefeated)) open = false;
            if (CommandCenter.TargetingRequested)
            {
                CommandCenter.TargetingRequested = false;
                if (started) { open = true; targeting = true; hasTarget = false; }
            }
            if (showRequested)
            {
                showRequested = false;
                if (started) { open = true; targeting = false; pinned = true; Recenter(); follow = false; panCenter = showPoint; BigMapOpen = true; }
            }
            if (!open) { targeting = false; pinned = false; }
            if (open && !BigMapOpen) Recenter();
            BigMapOpen = open;
        }
        if (started) MapIntel.Tick(anthills, settings);     // once per frame (vision, memory, fog picture)
        bool inGarage = gm != null && gm.garage != null && gm.garage.IsOpen;
        bool visible = started && !inGarage && (fullMap ? open : !BigMapOpen);   // the corner minimap hides under the big map's side column
        if (frame.activeSelf != visible) frame.SetActive(visible);
        if (!visible) return;
        usedMarkers = 0;
        usedLabels = 0;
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
            var rd = BaseRadar.Instance;
            string radarLine = rd != null && rd.Tier > 0 ? $"\nРадар: {BaseUpgrades.RadarName(rd.Tier)}, секторов {rd.ScansDone}" : "\nРадара нет (строится на базе: Штаб)";
            zoomLabel.text = $"Масштаб ×{zoom:0.#}  {(follow ? "· слежение" : "· свободно")}\nИсследовано: {FogOfWar.Fraction * 100f:0.#}%" + radarLine;
        }
        else if (terrainRt != null)
        {
            Vector3 tc = terrain.transform.position + terrain.terrainData.size * 0.5f;
            terrainRt.anchoredPosition = ToMap(tc);
            terrainRt.sizeDelta = new Vector2(terrain.terrainData.size.x, terrain.terrainData.size.z) * scale;
        }
        if (fogRt != null && terrainRt != null)
        {
            fogRt.anchoredPosition = terrainRt.anchoredPosition;
            fogRt.sizeDelta = terrainRt.sizeDelta;
        }
        float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 7f);

        var defense = BaseDefense.Instance;
        bool baseAttacked = defense != null && gm != null && (gm.GameTime - defense.LastAttackTime < 10f || defense.Invaded);
        Vector3 basePos = defense != null ? defense.Center : settings != null ? settings.baseCenter : Vector3.zero;
        float baseSize = Mathf.Max(8f, (defense != null ? defense.OuterHalfX * 2f : 60f) * scale);
        float baseSizeLong = Mathf.Max(16f, (defense != null ? defense.OuterHalfZ * 2f : 60f) * scale);
        float k = fullMap ? 1.3f : 1f;
        bool debugAll = DebugOptions.RevealMap;

        // Radar: live range ring and the sector being swept, the scan reach on the big map.
        var radar = BaseRadar.Instance;
        if (radar != null && radar.Tier > 0)
        {
            Marker(radar.Position, 0f, new Color(0.45f, 1f, 0.55f, 0.3f), MapIcon.ThinRing, radar.LiveRadius * 2f * scale);
            if (fullMap) Marker(radar.Position, 0f, new Color(0.45f, 1f, 0.55f, 0.14f), MapIcon.ThinRing, radar.ScanRadius * 2f * scale);
            if (radar.CurrentScan(out var sc, out float ss, out float fade))
                Marker(sc, 0f, new Color(0.45f, 1f, 0.55f, 0.3f * fade), MapIcon.Square, ss * scale * 1.5f);
        }

        // Plain villages (static): a small house once explored.
        foreach (var pl in MapIntel.Places)
            if (!pl.poi && FogOfWar.Revealed(pl.pos)) Marker(pl.pos, 11f * k, MapIntel.VillageColor, MapIcon.House);

        // Known objects: live where we see, the last seen picture elsewhere (dimmed). Three passes for the order.
        var known = debugAll ? MapIntel.Live : MapIntel.Memory;
        for (int pass = 0; pass < 3; pass++)
            foreach (var sn in known)
            {
                if (sn.order != pass) continue;
                bool stale = !debugAll && !FogOfWar.VisibleRaw(sn.cell);
                Color c = sn.color;
                if (stale)
                {
                    float grey = (c.r + c.g + c.b) / 3f;     // faded towards grey: old news
                    c = new Color(Mathf.Lerp(c.r, grey, 0.3f) * 0.85f, Mathf.Lerp(c.g, grey, 0.3f) * 0.85f, Mathf.Lerp(c.b, grey, 0.3f) * 0.85f, c.a * StaleAlpha);
                }
                float w = Mathf.Max(sn.px * k, sn.metres * scale);
                float h = sn.pxY > 0f || sn.metresY > 0f ? Mathf.Max(sn.pxY * k, sn.metresY * scale) : -1f;
                Marker(sn.pos, sn.px * k, c, sn.icon, w, h);
            }

        // Single ants in sight (corner minimap always, big map when zoomed in).
        if (!fullMap || zoom >= 2.5f)
        {
            int shown = 0;
            float half = View * 0.6f;
            Vector3 cc = Center;
            foreach (var a in MapIntel.Ants)
            {
                if (shown >= MaxRadarAnts) break;
                if (Mathf.Abs(a.x - cc.x) > half || Mathf.Abs(a.z - cc.z) > half) continue;
                Marker(a, 3f * k, AntDotColor, MapIcon.Dot);
                shown++;
            }
        }

        // Ours and the quests: ignore the fog.
        foreach (var sn in MapIntel.Always) Marker(sn.pos, sn.px * k, sn.color, sn.icon);
        Marker(basePos, baseSize, baseAttacked ? new Color(1f, 0.15f, 0.1f, pulse) : BaseColor, MapIcon.Square, baseSize, baseSizeLong);
        Marker(basePos, fullMap ? 26f : 19f, baseAttacked ? new Color(1f, 0.2f, 0.12f, 0.6f + 0.4f * pulse) : StarColor, MapIcon.Star);
        if (radar != null && radar.Tier > 0 && (!fullMap || zoom >= 3f)) Marker(radar.Position, 13f * k, new Color(0.55f, 1f, 0.6f), MapIcon.Radar);

        // Opening quest: the hill to destroy, pulsing, always visible.
        if (StartQuest.MarkerPosition(out var questPos))
        {
            Marker(questPos, 46f * k, new Color(1f, 0.8f, 0.2f, 0.45f + 0.55f * pulse), MapIcon.ThinRing);
            Marker(questPos, 20f * k, new Color(1f, 0.85f, 0.25f, 1f), MapIcon.Star);
        }

        if (pinned && fullMap)
        {
            Marker(showPoint, 54f * k, new Color(0.3f, 0.9f, 1f, 0.4f + 0.6f * pulse), MapIcon.ThinRing);
            Marker(showPoint, 24f * k, new Color(0.4f, 0.95f, 1f, 1f), MapIcon.Star);
        }

        // Mini-nuke: the chosen target while targeting, and the target, danger ring and missile while one is flying.
        var nuke = CommandCenter.Instance;
        if (nuke != null)
        {
            float radiusPx = WarheadInfo.Radius(nuke.Flying ? nuke.FlightKind : nuke.Selected) * 2f * scale;
            if (fullMap && targeting)
                Marker(nuke.transform.position, WarheadInfo.MinRange(nuke.Selected) * 2f * scale, new Color(1f, 0.7f, 0.15f, 0.45f), MapIcon.ThinRing);
            if (fullMap && targeting && hasTarget)
            {
                Marker(targetPoint, radiusPx, new Color(1f, 0.15f, 0.1f, 0.35f + 0.25f * pulse), MapIcon.ThinRing);
                Marker(targetPoint, 22f, new Color(1f, 0.2f, 0.1f, 1f), MapIcon.Star);
            }
            if (nuke.Flying)
            {
                Marker(nuke.Target, radiusPx, new Color(1f, 0.1f, 0.05f, 0.3f + 0.4f * pulse), MapIcon.ThinRing);
                Marker(nuke.Target, 20f, new Color(1f, 0.25f, 0.1f, 1f), MapIcon.Star);
                if (nuke.MissilePosition(out var missilePos)) Marker(missilePos, 12f, new Color(1f, 0.9f, 0.3f, 1f), MapIcon.Triangle);
            }
        }
        if (fullMap) UpdateNukePanel();

        DrawNames();

        for (int i = usedMarkers; i < markers.Count; i++)
            if (markers[i].gameObject.activeSelf) markers[i].gameObject.SetActive(false);
        for (int i = usedLabels; i < labels.Count; i++)
            if (labels[i].gameObject.activeSelf) labels[i].gameObject.SetActive(false);
        labelLayer.SetAsLastSibling();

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

    // Draws one pooled icon; 'width' / 'height' override the square size (world-sized rings, the base).
    void Marker(Vector3 world, float pixels, Color color, MapIcon icon, float width = -1f, float height = -1f)
    {
        float w = width > 0f ? width : pixels;
        if (w <= 0.5f) return;
        Vector2 at = ToMap(world);
        float reach = Mathf.Max(w, height) * 0.5f;
        if (at.x < -reach || at.y < -reach || at.x > size + reach || at.y > size + reach) return;   // off the view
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
        img.sprite = icon == MapIcon.ThinRing ? MapIcons.Ring(w) : MapIcons.Get(icon);
        img.color = color;
        img.rectTransform.sizeDelta = new Vector2(w, height > 0f ? height : w);
        img.rectTransform.anchoredPosition = at;
    }

    // POI names once explored; village names on the corner minimap and on the big map when zoomed in.
    void DrawNames()
    {
        bool villages = !fullMap || zoom >= 2.4f;
        foreach (var pl in MapIntel.Places)
        {
            if (!pl.poi && !villages) continue;
            if (!FogOfWar.Revealed(pl.pos)) continue;
            Vector2 at = ToMap(pl.pos);
            if (at.x < -60f || at.y < -20f || at.x > size + 60f || at.y > size + 20f) continue;
            Text t;
            if (usedLabels < labels.Count) t = labels[usedLabels];
            else
            {
                t = SovietUI.Label("Name", labelLayer, 16, TextAnchor.UpperCenter, false);
                t.raycastTarget = false;
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                var rt = t.rectTransform;
                rt.anchorMin = rt.anchorMax = Vector2.zero;
                rt.pivot = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(220f, 24f);
                labels.Add(t);
            }
            usedLabels++;
            if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
            if (t.text != pl.name) t.text = pl.name;
            t.fontSize = fullMap ? (pl.poi ? 18 : 15) : (pl.poi ? 14 : 12);
            t.color = pl.poi ? new Color(1f, 0.93f, 0.75f) : new Color(0.9f, 0.88f, 0.8f, 0.85f);
            t.rectTransform.anchoredPosition = at - new Vector2(0f, (pl.poi ? 12f : 7f) * (fullMap ? 1.3f : 1f));
        }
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
            var terrainSprite = TerrainSprite(terrain.terrainData);
            var terrainImage = NewImage("Terrain", map, terrainSprite != null ? new Color(0.95f, 0.88f, 0.72f) : new Color(0.35f, 0.38f, 0.25f));
            terrainImage.sprite = terrainSprite;
            terrainRt = terrainImage.rectTransform;
            terrainRt.anchorMin = terrainRt.anchorMax = Vector2.zero;
        }
        if (terrain != null)
        {
            mapImage.color = new Color(0.03f, 0.04f, 0.03f, fullMap ? 1f : 0.9f);
            var fogImage = NewImage("Fog", map, Color.white);
            fogImage.sprite = MapIntel.FogSprite;
            fogRt = fogImage.rectTransform;
            fogRt.anchorMin = fogRt.anchorMax = Vector2.zero;
        }
        labelLayer = new GameObject("Names", typeof(RectTransform)).GetComponent<RectTransform>();
        labelLayer.SetParent(map, false);
        labelLayer.anchorMin = labelLayer.anchorMax = labelLayer.pivot = Vector2.zero;
        labelLayer.sizeDelta = new Vector2(size, size);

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
        UIFactory.Place(plate.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(14f, -LegendHeight), new Vector2(364f, 0f));
        legendRoot = plate.gameObject;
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
            UIFactory.Place((RectTransform)button.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(b.x, -LegendHeight - 68f), new Vector2(b.x + 110f, -LegendHeight - 12f));        }
        zoomLabel = SovietUI.Label("Zoom", frameTransform, 19, TextAnchor.UpperLeft, false);
        UIFactory.Place(zoomLabel.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(14f, -LegendHeight - 156f), new Vector2(364f, -LegendHeight - 76f));
        // Launch panel (only while targeting): target text, ПУСК / ОТМЕНА.
        nukePanel = new GameObject("NukePanel", typeof(RectTransform));
        nukePanel.transform.SetParent(frameTransform, false);
        UIFactory.Place((RectTransform)nukePanel.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(14f, -400f), new Vector2(364f, -60f));   // takes the legend's place at the top of the column (the legend is hidden while it shows)
        var nukeBg = SovietUI.SidePanel("NukeBg", nukePanel.transform);
        UIFactory.Place(nukeBg.rectTransform, Vector2.zero, Vector2.one, new Vector2(-8f, -8f), new Vector2(8f, 8f));
        nukeLabel = SovietUI.Label("NukeText", nukePanel.transform, 19, TextAnchor.UpperLeft, false);
        UIFactory.Place(nukeLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 130f), new Vector2(0f, -136f));
        for (int i = 0; i < WarheadInfo.Count; i++)
        {
            var kind = (WarheadKind)i;
            var kb = SovietUI.Button("Kind" + i, nukePanel.transform, () => { if (CommandCenter.Instance != null) CommandCenter.Instance.Selected = kind; }, out var kl, 17);
            UIFactory.Place((RectTransform)kb.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2((i % 3) * 118f, -64f - (i / 3) * 66f), new Vector2((i % 3) * 118f + 114f, -(i / 3) * 66f));
            kindButtons[i] = kb;
            kindLabels[i] = kl;
        }
        var rush = SovietUI.Button("NukeRush", nukePanel.transform, () => { var g = GameManager.Instance; var c = CommandCenter.Instance; if (g != null && g.LocalPlayer != null && c != null) WorldActions.TryRushCooldown(g.LocalPlayer.id, c.Selected); }, out nukeRushLabel, 22);
        UIFactory.Place((RectTransform)rush.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 76f), new Vector2(350f, 124f));
        nukeRushButton = rush;
        var launch = SovietUI.Button("NukeLaunch", nukePanel.transform, ConfirmLaunch, out var launchText, 28);
        launchText.text = "ПУСК";
        UIFactory.Place((RectTransform)launch.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(170f, 70f));
        nukeLaunchButton = launch;
        var cancel = SovietUI.Button("NukeCancel", nukePanel.transform, () => { targeting = false; hasTarget = false; }, out var cancelText, 28);
        cancelText.text = "ОТМЕНА";
        UIFactory.Place((RectTransform)cancel.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(180f, 0f), new Vector2(350f, 70f));
        nukePanel.SetActive(false);

        var hill = new Color(0.95f, 0.6f, 0.32f);
        foreach (var e in LegendEntries(hill))
        {
            var icon = NewImage("Icon", plate.transform, e.color);
            icon.sprite = e.sprite;
            icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0f, 1f);
            icon.rectTransform.sizeDelta = new Vector2(20f, 20f);
            icon.rectTransform.anchoredPosition = new Vector2(40f, legendY);
            var label = SovietUI.Label("Text", plate.transform, 17, TextAnchor.MiddleLeft, false);
            label.text = e.text;
            UIFactory.Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(62f, legendY - 11f), new Vector2(-12f, legendY + 11f));
            legendY -= LegendStep;
        }
    }

    const float LegendStep = 21f;
    const float LegendTop = -100f;
    float legendY = LegendTop;
    static float LegendHeight => -LegendTop + LegendRows * LegendStep + 8f;
    const int LegendRows = 28;

    // Every symbol the maps draw, in the colours they use.
    (Sprite sprite, Color color, string text)[] LegendEntries(Color hill) => new (Sprite, Color, string)[]
    {
        (MapIcons.Get(MapIcon.Mound), hill, "муравейник (цвет — уровень)"),
        (MapIcons.Get(MapIcon.Ruins), MapIntel.RuinsColor, "мёртвый муравейник"),
        (MapIcons.Get(MapIcon.Hive), MapIntel.GiantColor(0), "улей великанов, класс A"),
        (MapIcons.Get(MapIcon.HiveB), MapIntel.GiantColor(1), "улей великанов, класс B"),
        (MapIcons.Get(MapIcon.HiveC), MapIntel.GiantColor(2), "улей великанов, класс C"),
        (MapIcons.Get(MapIcon.Queen), MapIntel.QueenColor, "молодая королева"),
        (MapIcons.Get(MapIcon.Boss), new Color(1f, 0.25f, 0.2f), "босс / кокон босса"),
        (MapIcons.Get(MapIcon.Site), MapIntel.SiteColor, "стройка муравейника"),
        (MapIcons.Get(MapIcon.Swarm), MapIntel.ForagerColor, "сборщики"),
        (MapIcons.Get(MapIcon.Swarm), MapIntel.RaidColor, "рейд (размер — число)"),
        (MapIcons.Get(MapIcon.Swarm), MapIntel.SiegeColor, "штурм базы"),
        (MapIcons.Get(MapIcon.Swarm), MapIntel.GiantColor(0), "великаны: A зелёные, B жёлтые, C розовые"),
        (MapIcons.Get(MapIcon.Dot), AntDotColor, "муравей в поле зрения"),
        (MapIcons.Get(MapIcon.House), MapIntel.VillageColor, "деревня"),
        (MapIcons.Get(MapIcon.Town), TownSystem.ColNeutral, "посёлок"),
        (MapIcons.Get(MapIcon.Factory), TownSystem.ColNeutral, "завод"),
        (MapIcons.Get(MapIcon.Sanatorium), TownSystem.ColNeutral, "санаторий"),
        (MapIcons.Get(MapIcon.Institute), TownSystem.ColNeutral, "НИИ"),
        (MapIcons.Get(MapIcon.Square), TownSystem.ColInfested, "объект занят муравьями"),
        (MapIcons.Get(MapIcon.Square), TownSystem.ColCleared, "объект очищен"),
        (MapIcons.Get(MapIcon.Pump), new Color(0.35f, 0.7f, 1f), "колонка с топливом"),
        (MapIcons.Get(MapIcon.Cache), new Color(1f, 0.8f, 0.2f), "тайник с оружием"),
        (MapIcons.Get(MapIcon.Outpost), TownSystem.ColCleared, "застава"),
        (MapIcons.Get(MapIcon.Flare), new Color(1f, 0.35f, 0.25f), "выжившие ждут"),
        (MapIcons.Get(MapIcon.Ring), new Color(1f, 0.8f, 0.2f), "цель задания"),
        (MapIcons.Get(MapIcon.Star), StarColor, "база"),
        (MapIcons.Get(MapIcon.Radar), new Color(0.55f, 1f, 0.6f), "радар (кольцо — обзор)"),
        (triangle, PlayerColor, "ваш грузовик"),
        (MapIcons.Get(MapIcon.Square), new Color(0.3f, 0.3f, 0.3f), "тёмное — давно не видели"),
    };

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

    static Image NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

}
