using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Garage 3D mode: the camera circles the truck (drag with the mouse, wheel to zoom), every weapon
// mount carries a clickable marker, and a side panel switches the platform (single / racks with
// more mounts) and picks the gun for the selected mount. Purchases go through WorldActions.
public class GarageMountView : MonoBehaviour
{
    public GameManager game;
    public PartCatalog catalog;
    public CameraFollow cameraFollow;

    TruckEntity Truck => game.LocalTruck;

    GameObject root;
    Text header, mountTitle, hint;
    readonly List<Button> setButtons = new List<Button>();
    readonly List<Text> setLabels = new List<Text>();
    readonly List<Button> mountButtons = new List<Button>();
    readonly List<Text> mountLabels = new List<Text>();
    class Row { public TruckPart single, twin; public Text body; public Button singleButton, twinButton; public Text singleLabel, twinLabel; public Image bg; }
    readonly List<Row> rows = new List<Row>();
    Button removeButton;

    readonly List<GameObject> markers = new List<GameObject>();
    int markersForSet = -1;
    Material markerMaterial;
    int selected;
    Vector2 pressPosition;
    bool dragging;
    readonly StringBuilder sb = new StringBuilder();

    static readonly Color Installed = new Color(0.2f, 0.35f, 0.25f, 1f);
    static readonly Color MarkerIdle = new Color(1f, 0.8f, 0.2f, 0.8f);
    static readonly Color MarkerSelected = new Color(0.3f, 1f, 0.45f, 0.95f);

    public bool IsOpen => root != null && root.activeSelf;
    public System.Action BackRequested;

    public void Open()
    {
        if (root == null) Build();
        selected = 0;
        root.SetActive(true);
        if (cameraFollow != null) cameraFollow.BeginGarageOrbit();
        Refresh();
    }

    public void Close()
    {
        if (!IsOpen) return;
        root.SetActive(false);
        if (cameraFollow != null) cameraFollow.EndGarageOrbit();
        ClearMarkers();
    }

    void Update()
    {
        if (!IsOpen) return;
        HandlePointer();
        Refresh();
        for (int i = 0; i < markers.Count; i++)
        {
            float pulse = 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 4f + i);
            markers[i].transform.localScale = Vector3.one * (i == selected ? 0.5f : 0.38f) * pulse;
        }
    }

    // Drag = orbit, wheel = zoom, a click without drag on a marker = select the mount.
    void HandlePointer()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        Vector2 pos = mouse.position.ReadValue();
        if (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)
        {
            pressPosition = pos;
            dragging = !overUi;
        }
        float scroll = overUi ? 0f : mouse.scroll.ReadValue().y;
        Vector2 delta = Vector2.zero;
        if (dragging && (mouse.leftButton.isPressed || mouse.rightButton.isPressed)) delta = mouse.delta.ReadValue();
        else dragging = false;
        if (cameraFollow != null && (delta != Vector2.zero || scroll != 0f)) cameraFollow.OrbitGarage(delta, scroll);

        if (mouse.leftButton.wasReleasedThisFrame && !overUi && (pos - pressPosition).sqrMagnitude < 36f) PickMarker(pos);
    }

    void PickMarker(Vector2 screen)
    {
        var cam = Camera.main;
        if (cam == null) return;
        Ray ray = cam.ScreenPointToRay(screen);
        float best = float.MaxValue;
        int hit = -1;
        for (int i = 0; i < markers.Count; i++)
        {
            Vector3 to = markers[i].transform.position - ray.origin;
            float along = Vector3.Dot(to, ray.direction);
            if (along < 0f) continue;
            // Generous pick radius: the marker is small on screen from far away.
            float radius = 0.35f + along * 0.02f;
            if ((to - ray.direction * along).sqrMagnitude < radius * radius && along < best)
            {
                best = along;
                hit = i;
            }
        }
        if (hit >= 0) selected = hit;
    }

    // ---------- Markers ----------

    void ClearMarkers()
    {
        foreach (var m in markers) if (m != null) Destroy(m);
        markers.Clear();
        markersForSet = -1;
    }

    void SyncMarkers()
    {
        var weapons = Truck.Weapons;
        if (markersForSet != weapons.ActiveSet)
        {
            ClearMarkers();
            markersForSet = weapons.ActiveSet;
            if (markerMaterial == null)
                markerMaterial = new Material(Shader.Find("Sprites/Default"));
            foreach (var mount in weapons.mounts)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "MountMarker";
                Destroy(go.GetComponent<Collider>());
                var renderer = go.GetComponent<Renderer>();
                renderer.sharedMaterial = markerMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                go.transform.SetParent(mount, false);
                markers.Add(go);
            }
            selected = Mathf.Clamp(selected, 0, Mathf.Max(0, markers.Count - 1));
        }
        for (int i = 0; i < markers.Count; i++)
        {
            var slot = weapons.GetSlot(i);
            // Above the installed gun (barrel axis + a little), just over the mount when it is empty.
            float height = slot.weapon != null ? SpacerHeight(slot) + slot.weapon.barrelAxisHeight + 0.7f : 0.6f;
            markers[i].transform.position = weapons.mounts[i].position + Vector3.up * height;
            var color = i == selected ? MarkerSelected : MarkerIdle;
            markers[i].GetComponent<Renderer>().material.color = color;
        }
    }

    static float SpacerHeight(TruckWeapons.Slot slot) => SpacerCatalog.Height(slot.spacers);

    // ---------- Refresh ----------

    void Refresh()
    {
        var truck = Truck;
        if (truck == null) return;
        var weapons = truck.Weapons;
        var loadout = truck.Loadout;
        int storage = game.baseController.Storage;
        header.text = $"<b>МОНТАЖ ОРУДИЙ</b>     Склад: <b>{storage}</b> био";
        SyncMarkers();

        for (int i = 0; i < setButtons.Count; i++)
        {
            var set = weapons.mountSets[i];
            bool active = weapons.ActiveSet == i;
            bool owned = loadout.OwnsMountSet(i);
            setLabels[i].text = active ? $"{set.name} — установлена" : owned ? $"{set.name} — переставить" : $"{set.name} — {set.price} био";
            setButtons[i].interactable = !active && (owned || storage >= set.price);
            setButtons[i].GetComponent<Image>().color = active ? Installed : new Color(0.28f, 0.32f, 0.4f, 1f);
        }

        for (int m = 0; m < mountButtons.Count; m++)
        {
            bool exists = m < weapons.MountCount;
            mountButtons[m].gameObject.SetActive(exists);
            if (!exists) continue;
            var part = loadout.GetWeapon(m);
            mountLabels[m].text = $"Крепление {m + 1}: {(part != null ? part.displayName : "пусто")}";
            mountButtons[m].GetComponent<Image>().color = m == selected ? Installed : new Color(0.28f, 0.32f, 0.4f, 1f);
        }

        var current = loadout.GetWeapon(selected);
        mountTitle.text = $"<b>Крепление {selected + 1}</b>\n<size=18>сейчас: {(current != null ? current.displayName : "пусто")}</size>";
        foreach (var row in rows)
        {
            bool single = current == row.single;
            bool twin = row.twin != null && current == row.twin;
            row.body.text = Describe(twin ? row.twin : row.single, truck.Stats);
            row.bg.color = single || twin ? Installed : UIFactory.PanelColor;
            row.singleButton.interactable = !single && storage >= row.single.price;
            row.singleLabel.text = single ? "Установлено" : row.single.price > 0 ? $"Купить — {row.single.price}" : "Установить";
            if (row.twin != null)
            {
                row.twinButton.interactable = single && storage >= row.twin.price;
                row.twinLabel.text = twin ? "Сдвоенное ✓" : single ? $"Сдвоенное — {row.twin.price}" : "Сдвоенное (нужно одиночное)";
            }
        }
        removeButton.interactable = current != null;
    }

    string Describe(TruckPart part, TruckStats stats)
    {
        var w = part.weapon;
        sb.Clear();
        float damage = stats.GetWeapon(w, StatType.Damage);
        sb.Append("<b>").Append(part.displayName).Append("</b>\n<size=17>");
        sb.Append("Урон ").Append(StatInfo.Format(StatType.Damage, damage));
        if (w.pellets > 1) sb.Append(" ×").Append(w.pellets);
        sb.Append("  Темп ").Append(StatInfo.Format(StatType.FireRate, stats.GetWeapon(w, StatType.FireRate)));
        sb.Append("  Дальность ").Append(StatInfo.Format(StatType.Range, stats.GetWeapon(w, StatType.Range)));
        sb.Append("</size>");
        return sb.ToString();
    }

    // ---------- Actions ----------

    void BuyPart(TruckPart part)
    {
        if (game.LocalPlayer != null && WorldActions.TryPurchasePart(game.LocalPlayer.id, part.id, selected)) Refresh();
    }

    void BuySet(int set)
    {
        if (game.LocalPlayer != null && WorldActions.TryBuyMountSet(game.LocalPlayer.id, set)) Refresh();
    }

    void Remove()
    {
        if (game.LocalPlayer != null && WorldActions.TryRemoveWeapon(game.LocalPlayer.id, selected)) Refresh();
    }

    // ---------- UI ----------

    void Build()
    {
        var canvas = UIFactory.Canvas("GarageMountCanvas", transform, 6);
        var rootRt = new GameObject("Root", typeof(RectTransform)).GetComponent<RectTransform>();
        rootRt.SetParent(canvas, false);
        UIFactory.Stretch(rootRt);
        root = rootRt.gameObject;

        header = UIFactory.Text("Header", rootRt, 34, TextAnchor.MiddleLeft);
        UIFactory.Place(header.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -70f), new Vector2(-300f, -10f));
        var back = UIFactory.Button("Back", rootRt, () => BackRequested?.Invoke(), out var backLabel, 24);
        backLabel.text = "← В гараж";
        UIFactory.Place((RectTransform)back.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-260f, -64f), new Vector2(-20f, -16f));

        hint = UIFactory.Text("Hint", rootRt, 22, TextAnchor.LowerCenter);
        hint.text = "Мышь с зажатой кнопкой — вращать, колесо — масштаб, клик по жёлтому маркеру — выбрать крепление";
        UIFactory.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(400f, 50f), new Vector2(-640f, 100f));

        // Left panel: platforms and mount list.
        var left = UIFactory.Image("Left", rootRt, new Color(0.06f, 0.07f, 0.09f, 0.92f));
        UIFactory.Place(left.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(20f, 20f), new Vector2(380f, -90f));
        var setTitle = UIFactory.Text("SetTitle", left.transform, 24, TextAnchor.MiddleLeft);
        setTitle.text = "<b>Платформа</b>";
        UIFactory.Place(setTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -50f), new Vector2(-14f, -10f));
        int setCount = Truck != null ? Truck.Weapons.mountSets.Length : 4;
        float y = -56f;
        for (int i = 0; i < setCount; i++)
        {
            int index = i;
            var b = UIFactory.Button("Set" + i, left.transform, () => BuySet(index), out var label, 19);
            UIFactory.Place((RectTransform)b.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, y - 52f), new Vector2(-10f, y));
            setButtons.Add(b);
            setLabels.Add(label);
            y -= 58f;
        }
        var mountsTitle = UIFactory.Text("MountsTitle", left.transform, 24, TextAnchor.MiddleLeft);
        mountsTitle.text = "<b>Крепления</b>";
        UIFactory.Place(mountsTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, y - 44f), new Vector2(-14f, y - 4f));
        y -= 50f;
        for (int m = 0; m < 4; m++)
        {
            int index = m;
            var b = UIFactory.Button("Mount" + m, left.transform, () => selected = index, out var label, 19);
            UIFactory.Place((RectTransform)b.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, y - 46f), new Vector2(-10f, y));
            mountButtons.Add(b);
            mountLabels.Add(label);
            y -= 52f;
        }

        // Right panel: gun picker for the selected mount.
        var right = UIFactory.Image("Right", rootRt, new Color(0.06f, 0.07f, 0.09f, 0.92f));
        UIFactory.Place(right.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-620f, 20f), new Vector2(-20f, -90f));
        mountTitle = UIFactory.Text("MountTitle", right.transform, 26, TextAnchor.MiddleLeft);
        UIFactory.Place(mountTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -74f), new Vector2(-14f, -8f));
        removeButton = UIFactory.Button("Remove", right.transform, Remove, out var removeLabel, 18);
        removeLabel.text = "Снять оружие";
        UIFactory.Place((RectTransform)removeButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-190f, -62f), new Vector2(-10f, -16f));

        float ry = -84f;
        foreach (var single in catalog.ForSlot(PartSlot.Weapon).Where(p => p.upgradeOf == null))
        {
            var twin = catalog.parts.FirstOrDefault(p => p != null && p.upgradeOf == single);
            var bg = UIFactory.Image("Row_" + single.id, right.transform, UIFactory.PanelColor);
            UIFactory.Place(bg.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, ry - 118f), new Vector2(-10f, ry));
            var row = new Row { single = single, twin = twin, bg = bg };
            row.body = UIFactory.Text("Body", bg.transform, 20, TextAnchor.UpperLeft);
            UIFactory.Place(row.body.rectTransform, Vector2.zero, Vector2.one, new Vector2(10f, 52f), new Vector2(-10f, -6f));
            var s = single;
            row.singleButton = UIFactory.Button("Single", bg.transform, () => BuyPart(s), out row.singleLabel, 18);
            UIFactory.Place((RectTransform)row.singleButton.transform, new Vector2(0f, 0f), new Vector2(0.5f, 0f), new Vector2(8f, 8f), new Vector2(-4f, 46f));
            if (twin != null)
            {
                var t = twin;
                row.twinButton = UIFactory.Button("Twin", bg.transform, () => BuyPart(t), out row.twinLabel, 18);
                row.twinButton.GetComponent<Image>().color = new Color(0.4f, 0.32f, 0.2f, 1f);
                UIFactory.Place((RectTransform)row.twinButton.transform, new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(4f, 8f), new Vector2(-8f, 46f));
            }
            rows.Add(row);
            ry -= 124f;
        }
    }
}
