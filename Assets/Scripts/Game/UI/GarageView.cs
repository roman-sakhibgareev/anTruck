using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The garage, in 3D: the camera orbits the truck inside the hangar (drag to turn, wheel to
// zoom) and every upgrade is picked on the truck itself. Hotspot labels float over the truck
// (each weapon mount, the platform, wheels, armor, bed, chassis); the left panel lists the
// same places. Clicking an option first PREVIEWS it — the part goes onto the truck and the
// stats show "now → with it" — and only the buy button pays for it. The preview is undone
// (TruckLoadout.EndPreview) when another option, place or the exit is chosen, and every
// purchase goes through WorldActions after that, so a previewed part is never kept for free.
public class GarageView : MonoBehaviour
{
    public GameManager game;
    public PartCatalog catalog;
    public CameraFollow cameraFollow;
    public Action BaseRequested, CloseRequested;

    enum Place { Mount, Platform, Wheels, Armor, Cargo, Fuel, Chassis, Ammo, Skills, Trailers }

    class Option
    {
        public TruckPart part;          // weapon / wheels / armor / cargo
        public int set = -1;            // platform
        public TruckSpec chassis;
        public bool indent;             // twin under its single
        public bool isAmmo;             // ammo pack for the selected pack slot (Standard = empty slot)
        public AmmoType ammo;
        public bool isSkill;            // truck skill (SKILLS.md)
        public SkillType skill;
        public bool isTrailer;          // gun trailer (TRAILERS.md)
        public int trailer;             // 0 = first (hangs on the truck), 1 = second (behind the first)
    }

    struct Deal
    {
        public string label;
        public bool enabled;
        public Func<bool> run;
    }

    class Row
    {
        public Button button;
        public Image bg;
        public Text name, tag;
        public Option option;
    }

    class Hotspot
    {
        public Place place;
        public int mount;
        public Button button;
        public Text label;
        public RectTransform rect;
        public GameObject marker;
    }

    TruckEntity Truck => game.LocalTruck;
    TruckLoadout Loadout => Truck.Loadout;
    int Storage => game.baseController.Storage;
    int PlayerId => game.LocalPlayer != null ? game.LocalPlayer.id : 0;

    GameObject root;
    RectTransform hotspotLayer;
    Text header, placeTitle, details, hint;
    Button buyButton, cancelButton, removeButton;
    Text buyLabel;
    readonly List<Button> placeButtons = new List<Button>();
    readonly List<Text> placeLabels = new List<Text>();
    readonly List<Row> rows = new List<Row>();
    readonly List<Option> options = new List<Option>();
    readonly List<Hotspot> hotspots = new List<Hotspot>();
    readonly float[] before = new float[StatInfo.Count];
    readonly StringBuilder sb = new StringBuilder();
    Material markerMaterial;

    Place place = Place.Mount;
    int mount;
    int ammoSlot;                      // selected ammo pack slot (Place.Ammo)
    Option previewing;
    TruckPart beforeWeapon;            // weapon on the selected mount before the preview
    int hotspotsForSet = -2;
    int hotspotsForTrailers = -1;
    string hotspotsForChassis;
    Vector2 pressPosition;
    bool dragging;

    // Tints multiplied onto the khaki button plates (not flat colours).
    static readonly Color Installed = new Color(0.62f, 0.95f, 0.62f, 1f);
    static readonly Color Previewed = new Color(1f, 0.82f, 0.45f, 1f);
    static readonly Color Selected = Color.white;
    static readonly Color MarkerIdle = new Color(1f, 0.8f, 0.2f, 0.8f);
    static readonly Color MarkerSelected = new Color(0.3f, 1f, 0.45f, 0.95f);
    static readonly StatType[] TruckStatList = { StatType.MaxHealth, StatType.Speed, StatType.Grip, StatType.Capacity, StatType.FuelCapacity };
    static readonly StatType[] WeaponStatList = { StatType.Damage, StatType.FireRate, StatType.Range, StatType.Spread, StatType.TurnSpeed };

    public bool IsOpen => root != null && root.activeSelf;
    public bool IsPreviewing => previewing != null;

    // ---------- Open / close ----------

    public void Open()
    {
        if (root == null) Build();
        root.SetActive(true);
        place = Place.Mount;
        mount = 0;
        if (cameraFollow != null)
        {
            var hangar = game.baseController.hangar;
            cameraFollow.BeginGarageOrbit(hangar != null ? hangar.InteriorBounds : (Bounds?)null);
        }
        RebuildOptions();
        Refresh();
    }

    public void Close()
    {
        if (!IsOpen) return;
        CancelPreview();
        root.SetActive(false);
        if (cameraFollow != null) cameraFollow.EndGarageOrbit();
        ClearHotspots();
    }

    // Puts the committed loadout back (also called before every save).
    public void CancelPreview()
    {
        previewing = null;
        if (Truck != null && Loadout.Previewing) Loadout.EndPreview();
        if (Truck != null && Truck.Ammo != null) Truck.Ammo.ClearPreview();
    }

    void Select(Place p, int mountIndex = 0)
    {
        CancelPreview();
        if (p != place) listScroll = 0;
        place = p;
        if (p == Place.Ammo) ammoSlot = Mathf.Clamp(mountIndex, 0, AmmoInfo.Slots - 1);
        else mount = mountIndex;
        RebuildOptions();
        Refresh();
    }

    // ---------- Options ----------

    // First option shown in the list (the weapon list has more entries than rows: wheel over the list scrolls it).
    int listScroll;

    void RebuildOptions()
    {
        options.Clear();
        switch (place)
        {
            case Place.Mount:
                foreach (var single in catalog.ForSlot(PartSlot.Weapon))
                {
                    if (single.upgradeOf != null) continue;
                    options.Add(new Option { part = single });
                    foreach (var twin in catalog.parts)
                        if (twin != null && twin.upgradeOf == single) options.Add(new Option { part = twin, indent = true });
                }
                break;
            case Place.Platform:
                for (int i = 0; i < Truck.Weapons.mountSets.Length; i++) options.Add(new Option { set = i });
                break;
            case Place.Wheels: AddSlot(PartSlot.Wheels); break;
            case Place.Armor: AddSlot(PartSlot.Armor); break;
            case Place.Cargo: AddSlot(PartSlot.Cargo); break;
            case Place.Fuel: AddSlot(PartSlot.Fuel); break;
            case Place.Chassis:
                foreach (var spec in TruckSpecs.All) options.Add(new Option { chassis = spec });
                break;
            case Place.Ammo:
                options.Add(new Option { isAmmo = true, ammo = AmmoType.Standard });
                foreach (var t in AmmoInfo.Special) options.Add(new Option { isAmmo = true, ammo = t });
                break;
            case Place.Skills:
                for (int s = 0; s < SkillInfo.Count; s++) options.Add(new Option { isSkill = true, skill = (SkillType)s });
                break;
            case Place.Trailers:
                for (int t = 0; t < TruckTrailers.Max; t++) options.Add(new Option { isTrailer = true, trailer = t });
                break;
        }
        listScroll = Mathf.Clamp(listScroll, 0, Mathf.Max(0, options.Count - rows.Count));
        for (int i = 0; i < rows.Count; i++)
        {
            int at = i + listScroll;
            rows[i].option = at < options.Count ? options[at] : null;
            rows[i].button.gameObject.SetActive(rows[i].option != null);
        }
        UpdateScrollbar();
    }

    // ---------- Scrollbar ----------

    Image scrollTrack, scrollHandle;
    bool scrollDragging;
    float scrollGrab;                  // where on the handle (0..1 of its height) the drag took hold

    int MaxScroll => Mathf.Max(0, options.Count - rows.Count);

    void UpdateScrollbar()
    {
        if (scrollTrack == null) return;
        bool needed = MaxScroll > 0;
        if (scrollTrack.gameObject.activeSelf != needed) scrollTrack.gameObject.SetActive(needed);
        if (!needed) return;
        float h = scrollTrack.rectTransform.rect.height;
        float handleH = Mathf.Max(48f, h * rows.Count / options.Count);
        float t = listScroll / (float)MaxScroll;
        var rt = scrollHandle.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(scrollTrack.rectTransform.rect.width - 4f, handleH);
        rt.anchoredPosition = new Vector2(0f, -2f - t * (h - handleH - 4f));
    }

    // Press on the track starts a drag (a press off the handle centres it there); the wheel keeps working too.
    void HandleScrollbar(Mouse mouse, Vector2 pos)
    {
        if (scrollTrack == null || !scrollTrack.gameObject.activeSelf) { scrollDragging = false; return; }
        var track = scrollTrack.rectTransform;
        if (mouse.leftButton.wasPressedThisFrame && RectTransformUtility.RectangleContainsScreenPoint(track, pos, null))
        {
            scrollDragging = true;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(track, pos, null, out var local);
            float h = track.rect.height, handleH = scrollHandle.rectTransform.rect.height;
            float top = -scrollHandle.rectTransform.anchoredPosition.y - 2f;   // handle top below the track top
            float fromTop = track.rect.yMax - local.y;
            scrollGrab = fromTop >= top && fromTop <= top + handleH ? fromTop - top : handleH * 0.5f;
        }
        if (!scrollDragging) return;
        if (!mouse.leftButton.isPressed) { scrollDragging = false; return; }
        RectTransformUtility.ScreenPointToLocalPointInRectangle(track, pos, null, out var p);
        float trackH = track.rect.height, hh = scrollHandle.rectTransform.rect.height;
        float handleTop = track.rect.yMax - p.y - scrollGrab - 2f;
        float tt = Mathf.Clamp01(handleTop / Mathf.Max(1f, trackH - hh - 4f));
        int want = Mathf.RoundToInt(tt * MaxScroll);
        if (want != listScroll)
        {
            listScroll = want;
            RebuildOptions();
            Refresh();
        }
    }

    void AddSlot(PartSlot slot)
    {
        foreach (var p in catalog.ForSlot(slot)) options.Add(new Option { part = p });
    }

    string OptionName(Option o)
    {
        if (o.chassis != null) return o.chassis.name;
        if (o.set >= 0) return Truck.Weapons.mountSets[o.set].name;
        if (o.isTrailer) return o.trailer == 0 ? "Прицеп с орудием" : "Второй прицеп (за первым)";
        if (o.isSkill) return $"{SkillInfo.Name(o.skill)}  [{SkillInfo.KeyName(o.skill)}]";
        if (o.isAmmo) return o.ammo == AmmoType.Standard ? "Пусто (снять пакет)" : $"{AmmoInfo.Name(o.ammo)} ×{AmmoInfo.PackRounds}";
        string owned = "";
        if (o.part.slot == PartSlot.Weapon && Loadout.WeaponOwned(o.part) > 0)
        {
            int spare = Loadout.WeaponSpare(o.part);
            owned = $"  (установлено: {Loadout.WeaponOwned(o.part) - spare}, на складе: {spare})";
        }
        return (o.indent ? "   ↳ " : "") + o.part.displayName + owned;
    }

    // Is this option what the truck has now (outside the preview)?
    bool IsCommitted(Option o)
    {
        if (o.chassis != null) return o.chassis.id == (Loadout.CommittedChassis ?? TruckSpecs.StartingTruck);
        if (o.set >= 0) return o.set == Loadout.CommittedMountSet;
        if (o.isTrailer) return o.trailer < Loadout.CommittedTrailerCount;
        if (o.isSkill) return Truck.Skills.Owns(o.skill);
        if (o.isAmmo) return Truck.Ammo.PackType(ammoSlot) == o.ammo;
        if (o.part.slot == PartSlot.Weapon) return Loadout.CommittedWeapon(mount) == o.part;
        return Loadout.CommittedPart(o.part.slot) == o.part;
    }

    bool SameOption(Option a, Option b) => a != null && b != null && a.part == b.part && a.set == b.set && a.chassis == b.chassis
                                           && a.isAmmo == b.isAmmo && a.ammo == b.ammo && a.isSkill == b.isSkill && a.skill == b.skill
                                           && a.isTrailer == b.isTrailer && a.trailer == b.trailer;

    // What buying / installing the option costs and does (run after the preview is undone).
    Deal DealFor(Option o)
    {
        int pid = PlayerId;
        if ((o.isSkill || o.isTrailer) && IsCommitted(o)) return new Deal { label = o.isTrailer ? "Куплен" : "Куплено", enabled = false };
        if (IsCommitted(o)) return new Deal { label = "Установлено", enabled = false };
        if (o.isTrailer)
        {
            int owned = Loadout.CommittedTrailerCount;
            if (o.trailer > owned) return new Deal { label = "Сначала купи первый прицеп", enabled = false };
            int cost = WorldActions.TrailerPrice(owned);
            return new Deal { label = $"Купить — {cost} био", enabled = Storage >= cost, run = () => WorldActions.TryBuyTrailer(pid) };
        }
        if (o.isSkill)
        {
            var skill = o.skill;
            int cost = SkillInfo.Price(skill);
            return new Deal { label = $"Купить — {cost} био", enabled = Storage >= cost, run = () => WorldActions.TryBuySkill(pid, skill) };
        }
        if (o.chassis != null)
        {
            string id = o.chassis.id;
            if (!game.baseController.IsTruckUnlocked(id)) return new Deal { label = "Не найден — притащи его на базу", enabled = false };
            return new Deal { label = "Пересесть — бесплатно", enabled = true, run = () => WorldActions.TrySelectChassis(pid, id) };
        }
        if (o.isAmmo)
        {
            int slot = ammoSlot;
            var type = o.ammo;
            if (type == AmmoType.Standard) return new Deal { label = "Снять пакет", enabled = true, run = () => WorldActions.TryRemoveAmmoPack(pid, slot) };
            int cost = AmmoInfo.Price(type);
            return new Deal { label = $"Купить — {cost} био", enabled = Storage >= cost, run = () => WorldActions.TryBuyAmmoPack(pid, slot, type) };
        }
        if (o.set >= 0)
        {
            int set = o.set;
            if (Loadout.OwnsMountSet(set)) return new Deal { label = "Переставить — бесплатно", enabled = true, run = () => WorldActions.TryBuyMountSet(pid, set) };
            int price = Truck.Weapons.mountSets[set].price;
            return new Deal { label = $"Купить — {price} био", enabled = Storage >= price, run = () => WorldActions.TryBuyMountSet(pid, set) };
        }
        var part = o.part;
        int m = mount;
        Func<bool> buy = () => WorldActions.TryPurchasePart(pid, part.id, m);
        if (part.slot == PartSlot.Weapon)
        {
            if (part.weapon != null && !Truck.Weapons.IsTrailerMount(m) && !part.weapon.FitsChassis(TruckSpecs.Get(Loadout.CommittedChassis)))
                return new Deal { label = $"Нужна машина от {part.weapon.minChassisMassKg / 1000f:0.#} т", enabled = false };
            int cost = WorldActions.WeaponCost(Loadout, part, m, out bool fromStorage, out _);
            if (fromStorage) return new Deal { label = "Установить со склада — бесплатно", enabled = true, run = buy };
            if (cost <= 0) return new Deal { label = "Установить — бесплатно", enabled = true, run = buy };
            return new Deal { label = $"Купить — {cost} био", enabled = Storage >= cost, run = buy };
        }
        if (part.price <= 0) return new Deal { label = "Установить — бесплатно", enabled = true, run = buy };
        return new Deal { label = $"Купить — {part.price} био", enabled = Storage >= part.price, run = buy };
    }

    // ---------- Preview / buy ----------

    void Preview(Option o)
    {
        if (SameOption(o, previewing)) return;
        CancelPreview();
        if (o.isSkill)
        {
            // Nothing goes on the truck; the option is only selected so the details and the buy button show.
            previewing = o;
            Refresh();
            return;
        }
        if (IsCommitted(o))
        {
            Refresh();
            return;
        }
        if (o.isTrailer)
        {
            // The trailers (and the second one behind the first) are put on the truck for a look; the buy button pays.
            Loadout.BeginPreview();
            Loadout.SetTrailerCount(o.trailer + 1);
            previewing = o;
            Refresh();
            return;
        }
        if (o.isAmmo)
        {
            // Only the look changes; rounds are given when bought.
            Truck.Ammo.PreviewSlot(ammoSlot, o.ammo);
            previewing = o;
            Refresh();
            return;
        }
        for (int i = 0; i < before.Length; i++) before[i] = Truck.Stats.Get((StatType)i);
        beforeWeapon = Loadout.GetWeapon(mount);
        Loadout.BeginPreview();
        if (o.chassis != null) Truck.Chassis.Select(o.chassis.id);
        else if (o.set >= 0) Loadout.SetMountSet(o.set, false);
        else if (o.part.slot == PartSlot.Weapon) Loadout.InstallWeapon(mount, o.part);
        else Loadout.Install(o.part);
        previewing = o;
        Refresh();
    }

    void Buy()
    {
        if (previewing == null) return;
        var deal = DealFor(previewing);
        CancelPreview();
        if (deal.enabled && deal.run != null && deal.run()) Sfx.Play2D(Sfx.Id.Unload);
        RebuildOptions();
        Refresh();
    }

    void Remove()
    {
        CancelPreview();
        WorldActions.TryRemoveWeapon(PlayerId, mount);
        Refresh();
    }

    // ---------- Frame ----------

    void Update()
    {
        if (!IsOpen || Truck == null) return;
        HandlePointer();
        if (mount >= Truck.Weapons.MountCount) mount = 0;
        SyncHotspots();
        Refresh();
    }

    // Drag = orbit, wheel = zoom (not over the panels).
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
        HandleScrollbar(mouse, pos);
        if (scrollDragging) dragging = false;
        float wheel = mouse.scroll.ReadValue().y;
        if (overUi && wheel != 0f && options.Count > rows.Count && pos.x > Screen.width - 660f)
        {
            listScroll += wheel > 0f ? -1 : 1;
            RebuildOptions();
            Refresh();
        }
        float scroll = overUi ? 0f : wheel;
        Vector2 delta = Vector2.zero;
        if (dragging && (mouse.leftButton.isPressed || mouse.rightButton.isPressed)) delta = mouse.delta.ReadValue();
        else dragging = false;
        if (cameraFollow != null && (delta != Vector2.zero || scroll != 0f)) cameraFollow.OrbitGarage(delta, scroll);
    }

    // ---------- Hotspots (labels over the truck) ----------

    void ClearHotspots()
    {
        foreach (var h in hotspots)
        {
            if (h.button != null) Destroy(h.button.gameObject);
            if (h.marker != null) Destroy(h.marker);
        }
        hotspots.Clear();
        hotspotsForSet = -2;
        hotspotsForTrailers = -1;
        hotspotsForChassis = null;
    }

    void AddHotspot(Place p, int m = 0)
    {
        var h = new Hotspot { place = p, mount = m };
        h.button = SovietUI.Button("Hotspot_" + p + m, hotspotLayer, () => Select(p, m), out h.label, 18, true, 1, 0.5f);
        h.rect = (RectTransform)h.button.transform;
        h.rect.anchorMin = h.rect.anchorMax = Vector2.zero;
        h.rect.pivot = new Vector2(0.5f, 0f);
        h.rect.sizeDelta = new Vector2(170f, 34f);
        if (markerMaterial == null) markerMaterial = new Material(Shader.Find("Sprites/Default"));
        h.marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        h.marker.name = "GarageMarker";
        Destroy(h.marker.GetComponent<Collider>());
        var r = h.marker.GetComponent<Renderer>();
        r.sharedMaterial = markerMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        hotspots.Add(h);
    }

    void SyncHotspots()
    {
        var weapons = Truck.Weapons;
        string chassis = Truck.Chassis != null ? Truck.Chassis.Current : null;
        if (hotspotsForSet != weapons.ActiveSet || hotspotsForChassis != chassis || hotspotsForTrailers != Truck.Trailers.Count)
        {
            ClearHotspots();
            hotspotsForTrailers = Truck.Trailers.Count;
            hotspotsForSet = weapons.ActiveSet;
            hotspotsForChassis = chassis;
            for (int m = 0; m < weapons.MountCount; m++) AddHotspot(Place.Mount, m);
            AddHotspot(Place.Platform);
            AddHotspot(Place.Trailers);
            AddHotspot(Place.Wheels);
            AddHotspot(Place.Armor);
            AddHotspot(Place.Cargo);
            AddHotspot(Place.Fuel);
            AddHotspot(Place.Chassis);
            for (int s = 0; s < AmmoInfo.Slots; s++) AddHotspot(Place.Ammo, s);
        }

        var cam = Camera.main;
        var canvas = (RectTransform)hotspotLayer.parent;
        foreach (var h in hotspots)
        {
            Vector3 world = HotspotPoint(h);
            bool selected = h.place == place && (h.place == Place.Mount ? h.mount == mount : h.place != Place.Ammo || h.mount == ammoSlot);
            float pulse = 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 4f + h.mount);
            h.marker.transform.position = world;
            h.marker.transform.localScale = Vector3.one * (selected ? 0.42f : 0.3f) * pulse;
            h.marker.GetComponent<Renderer>().material.color = selected ? MarkerSelected : MarkerIdle;
            h.label.text = HotspotName(h);
            h.button.GetComponent<Image>().color = selected ? Installed : Color.white;

            Vector3 screen = cam != null ? cam.WorldToScreenPoint(world + Vector3.up * 0.35f) : Vector3.back;
            bool visible = screen.z > 0f;
            h.button.gameObject.SetActive(visible);
            if (visible && RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screen, null, out var local))
                h.rect.anchoredPosition = local + canvas.rect.size * 0.5f;
        }
    }

    string HotspotName(Hotspot h)
    {
        switch (h.place)
        {
            case Place.Mount:
                var w = Loadout.GetWeapon(h.mount);
                string who = Truck.Weapons.IsTrailerMount(h.mount) ? "Пр." + (Truck.Weapons.TrailerOfMount(h.mount) + 1) : (h.mount + 1).ToString();
                return $"{who}: {(w != null ? Short(w.displayName) : "пусто")}";
            case Place.Platform: return "Платформа";
            case Place.Trailers: return Truck.Trailers.Count > 0 ? $"Прицепы: {Truck.Trailers.Count}" : "Прицеп";
            case Place.Wheels: return "Колёса";
            case Place.Armor: return "Броня";
            case Place.Cargo: return "Кузов";
            case Place.Fuel: return "Бак";
            case Place.Ammo:
                var type = Truck.Ammo.DisplayType(h.mount);
                return $"Пак {h.mount + 1}: {(type == AmmoType.Standard ? "пусто" : AmmoInfo.Tag(type))}";
            default: return "Шасси";
        }
    }

    static string Short(string name) => name.Length > 16 ? name.Substring(0, 15) + "…" : name;

    // Where a hotspot sits on the truck (world space).
    Vector3 HotspotPoint(Hotspot h)
    {
        var t = Truck.transform;
        var spec = TruckSpecs.Get(Truck.Chassis != null ? Truck.Chassis.Current : null);
        float bedZ = (spec.cabRear + spec.zRear) * 0.5f;
        switch (h.place)
        {
            case Place.Mount:
                var weapons = Truck.Weapons;
                if (h.mount >= weapons.MountCount) return t.position;
                var slot = weapons.GetSlot(h.mount);
                float height = slot.weapon != null ? SpacerCatalog.Height(slot.spacers) + slot.weapon.barrelAxisHeight + 0.6f : 0.5f;
                return weapons.mounts[h.mount].position + Vector3.up * height;
            case Place.Platform: return t.TransformPoint(new Vector3(-spec.halfWidth - 0.4f, spec.platformHeight + 0.3f, bedZ));
            case Place.Trailers: return t.TransformPoint(new Vector3(0f, 1.1f, spec.zRear - 0.5f));
            case Place.Wheels:
                var wheel = Truck.Car != null && Truck.Car.frontLeft != null ? Truck.Car.frontLeft.transform.position : t.position;
                return wheel + t.right * -0.6f + Vector3.up * 0.2f;
            case Place.Armor: return t.TransformPoint(new Vector3(spec.halfWidth + 0.4f, spec.cabRoof * 0.6f, (spec.cabRear + spec.windshield) * 0.5f));
            case Place.Cargo: return t.TransformPoint(new Vector3(spec.halfWidth + 0.4f, spec.platformHeight + 0.4f, spec.zRear + 0.8f));
            case Place.Fuel: return t.TransformPoint(new Vector3(-spec.halfWidth - 0.3f, 0.75f, (spec.cabRear + spec.rearAxleZ) * 0.5f));
            case Place.Ammo: return t.TransformPoint(AmmoPackVisuals.SlotPosition(spec, h.mount) + Vector3.up * 0.3f);
            default: return t.TransformPoint(new Vector3(0f, spec.height * 0.55f, spec.zFront + 0.6f));
        }
    }

    // ---------- Refresh ----------

    void Refresh()
    {
        header.text = $"ГАРАЖ     Склад: {Storage} био";
        for (int i = 0; i < placeButtons.Count; i++)
        {
            var p = (Place)i;
            bool sel = p == place;
            placeButtons[i].GetComponent<Image>().color = sel ? Installed : Selected;
            if (p == Place.Mount) placeLabels[i].text = "Оружие";
        }
        UpdateMountButtons();

        placeTitle.text = PlaceTitle();
        foreach (var row in rows)
        {
            var o = row.option;
            if (o == null) continue;
            bool committed = IsCommitted(o);
            bool shown = SameOption(o, previewing);
            var deal = DealFor(o);
            row.name.text = (o.chassis != null && !game.baseController.IsTruckUnlocked(o.chassis.id) ? "<color=#" + SovietUI.Hex(SovietUI.Muted) + ">" + OptionName(o) + "</color>" : "" + OptionName(o) + "")
                            + "\n<size=16>" + Summary(o) + "</size>";
            row.tag.text = committed ? (o.isSkill ? "куплено" : "установлено") : shown ? "<color=#" + SovietUI.Hex(SovietUI.Amber) + ">просмотр</color>" : PriceTag(o, deal);
            row.bg.color = committed ? Installed : shown ? Previewed : Color.white;
        }

        details.text = Details();
        if (previewing != null)
        {
            var deal = DealFor(previewing);
            buyButton.gameObject.SetActive(true);
            cancelButton.gameObject.SetActive(true);
            buyButton.interactable = deal.enabled;
            buyLabel.text = deal.label;
        }
        else
        {
            buyButton.gameObject.SetActive(false);
            cancelButton.gameObject.SetActive(false);
        }
        removeButton.gameObject.SetActive(place == Place.Mount);
        removeButton.interactable = previewing == null && Loadout.GetWeapon(mount) != null;
    }

    // Mount buttons under "Оружие" in the left panel: one per mount of the current platform.
    readonly List<Button> mountButtons = new List<Button>();
    readonly List<Text> mountLabels = new List<Text>();

    void UpdateMountButtons()
    {
        int count = Truck.Weapons.MountCount;
        // Stack: "Оружие", its mounts, then the other places.
        float y = -12f;
        for (int i = 0; i < placeButtons.Count; i++)
        {
            UIFactory.Place((RectTransform)placeButtons[i].transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, y - 50f), new Vector2(-10f, y));
            y -= 56f;
            if (i != (int)Place.Mount) continue;
            for (int m = 0; m < Mathf.Min(count, mountButtons.Count); m++)
            {
                UIFactory.Place((RectTransform)mountButtons[m].transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(34f, y - 40f), new Vector2(-10f, y));
                y -= 44f;
            }
            y -= 6f;
        }
        for (int m = 0; m < mountButtons.Count; m++)
        {
            bool exists = m < count;
            mountButtons[m].gameObject.SetActive(exists);
            if (!exists) continue;
            var w = Loadout.GetWeapon(m);
            string what = w != null ? w.displayName : "пусто";
            mountLabels[m].text = Truck.Weapons.IsTrailerMount(m) ? $"Прицеп {Truck.Weapons.TrailerOfMount(m) + 1}: {what}" : $"Крепление {m + 1}: {what}";
            mountButtons[m].GetComponent<Image>().color = place == Place.Mount && m == mount ? Installed : Selected;
        }
    }

    string PlaceTitle()
    {
        string t = PlaceTitleBase();
        if (options.Count > rows.Count) t += $"  <size=15>{listScroll + 1}–{Mathf.Min(options.Count, listScroll + rows.Count)}/{options.Count} ↕</size>";
        return t;
    }

    string PlaceTitleBase()
    {
        switch (place)
        {
            case Place.Mount:
                return Truck.Weapons.IsTrailerMount(mount) ? $"Прицеп {Truck.Weapons.TrailerOfMount(mount) + 1}  <size=18>— орудие на прицепе</size>" : $"Крепление {mount + 1}  <size=18>— оружие</size>";
            case Place.Trailers: return "Прицепы  <size=18>— по одному орудию на прицеп, до двух в «поезде»</size>";
            case Place.Platform: return "Платформа  <size=18>— сколько креплений под оружие</size>";
            case Place.Wheels: return "Колёса";
            case Place.Armor: return "Броня";
            case Place.Cargo: return "Кузов  <size=18>— сколько биомассы везти</size>";
            case Place.Fuel: return "Топливный бак  <size=18>— дальность поездки, заправка на базе</size>";
            case Place.Skills: return "Умения  <size=18>— клавиши Z / V / G / B, перезарядка у каждого своя</size>";
            case Place.Ammo: return $"Пакет боеприпасов {ammoSlot + 1}  <size=18>— {AmmoInfo.PackRounds} патронов, пополняется на базе</size>";
            default: return "Шасси  <size=18>— грузовики, привезённые на базу</size>";
        }
    }

    string PriceTag(Option o, Deal deal)
    {
        if (o.chassis != null) return game.baseController.IsTruckUnlocked(o.chassis.id) ? "есть" : "<color=#" + SovietUI.Hex(SovietUI.Muted) + ">не найден</color>";
        if (o.isTrailer)
        {
            if (IsCommitted(o)) return "куплен";
            int tp = WorldActions.TrailerPrice(o.trailer);
            return (Storage >= tp ? "" : "<color=#" + SovietUI.Hex(SovietUI.Danger) + ">") + tp + " био" + (Storage >= tp ? "" : "</color>");
        }
        if (o.isSkill)
        {
            int skillPrice = SkillInfo.Price(o.skill);
            return (Storage >= skillPrice ? "" : "<color=#" + SovietUI.Hex(SovietUI.Danger) + ">") + skillPrice + " био" + (Storage >= skillPrice ? "" : "</color>");
        }
        if (o.isAmmo)
        {
            int cost = AmmoInfo.Price(o.ammo);
            if (cost <= 0) return "";
            return (Storage >= cost ? "" : "<color=#" + SovietUI.Hex(SovietUI.Danger) + ">") + cost + " био" + (Storage >= cost ? "" : "</color>");
        }
        if (o.set >= 0 && Loadout.OwnsMountSet(o.set)) return "куплена";
        int price = o.set >= 0 ? Truck.Weapons.mountSets[o.set].price : o.part.price;
        if (o.set < 0 && o.part.slot == PartSlot.Weapon)
        {
            price = WorldActions.WeaponCost(Loadout, o.part, mount, out bool fromStorage, out _);
            if (fromStorage) return "на складе";
        }
        if (price <= 0) return "бесплатно";
        return (Storage >= price ? "" : "<color=#" + SovietUI.Hex(SovietUI.Danger) + ">") + price + " био" + (Storage >= price ? "" : "</color>");
    }

    string Summary(Option o)
    {
        if (o.chassis != null) return ChassisBonus(o.chassis);
        if (o.set >= 0) return $"креплений: {Truck.Weapons.mountSets[o.set].mounts.Length}";
        if (o.isTrailer) return o.trailer == 0 ? "одно орудие, цепляется к грузовику" : "ещё одно орудие, цепляется к первому прицепу";
        if (o.isSkill) return $"клавиша {SkillInfo.KeyName(o.skill)}, перезарядка {SkillInfo.BaseCooldown(o.skill) / 60f:0} мин";
        if (o.isAmmo) return o.ammo == AmmoType.Standard ? "слот без патронов" : AmmoInfo.Description(o.ammo);
        var p = o.part;
        if (p.weapon != null)
        {
            var w = p.weapon;
            var stats = Truck.Stats;
            string dmg = StatInfo.Format(StatType.Damage, stats.GetWeapon(w, StatType.Damage)) + (w.pellets > 1 ? " ×" + w.pellets : "");
            string line = $"урон {dmg}, темп {StatInfo.Format(StatType.FireRate, stats.GetWeapon(w, StatType.FireRate))}, дальность {StatInfo.Format(StatType.Range, stats.GetWeapon(w, StatType.Range))}";
            return w.piercingChance > 0f ? line + "\n" + PierceTip(w) : line;
        }
        if (p.slot == PartSlot.Fuel)
            return $"бак {Truck.Stats.Preview(StatType.FuelCapacity, TruckLoadout.SourceKey(PartSlot.Fuel), p.modifiers):0} л";
        if (p.slot == PartSlot.Wheels && p.modifiers.Length == 0) return p.tire.Summary();
        sb.Clear();
        foreach (var mod in p.modifiers)
        {
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(StatInfo.Name(mod.stat)).Append(' ');
            sb.Append(mod.kind == ModifierKind.Percent ? (mod.value > 0 ? "+" : "") + Mathf.RoundToInt(mod.value * 100f) + "%"
                    : mod.kind == ModifierKind.Flat ? (mod.value > 0 ? "+" : "") + mod.value.ToString("0.#") : "×" + mod.value.ToString("0.##"));
        }
        return sb.Length > 0 ? sb.ToString() : "стандарт";
    }

    static string ChassisBonus(TruckSpec s)
    {
        var b = new StringBuilder();
        void Add(string name, float v)
        {
            if (v == 0f) return;
            if (b.Length > 0) b.Append(", ");
            b.Append(name).Append(' ').Append(v > 0f ? "+" : "").Append(Mathf.RoundToInt(v * 100f)).Append('%');
        }
        Add("прочность", s.healthBonus);
        Add("скорость", s.speedBonus);
        Add("кузов", s.capacityBonus);
        Add("сцепление", s.gripBonus);
        return b.Length > 0 ? b.ToString() : "базовые характеристики";
    }

    // Stats of the truck (or of the selected mount's weapon): now → with the previewed option.
    string Details()
    {
        sb.Clear();
        var stats = Truck.Stats;
        if (place == Place.Skills) return SkillDetails();
        if (place == Place.Trailers) return TrailerDetails();
        if (place == Place.Ammo) return AmmoDetails();
        if (place == Place.Mount)
        {
            var after = Loadout.GetWeapon(mount);
            var now = previewing != null ? beforeWeapon : after;
            sb.Append(previewing != null ? "Сравнение\n" : "Сейчас на креплении\n");
            if (now == null && after == null) return sb.Append("<size=18>пусто</size>").ToString();
            foreach (var stat in WeaponStatList)
            {
                float a = now != null ? WeaponValue(now.weapon, stat) : 0f;
                float b = after != null ? WeaponValue(after.weapon, stat) : 0f;
                Line(stat, a, b, previewing != null);
            }
            var w = (after ?? now).weapon;
            if (w.splashRadius > 0f) sb.Append($"<size=18>Разрыв: {w.splashRadius:0.#} м</size>\n");
            if (w.falloffMinFactor < 1f) sb.Append($"<size=18>Урон {w.falloffMinFactor * 100f:0}% на {w.falloffEnd:0} м</size>\n");
            if (w.piercingChance > 0f) sb.Append("<size=20>").Append(PierceTip(w)).Append("</size>\n");
            return sb.ToString();
        }
        sb.Append(previewing != null ? "Сравнение\n" : "Грузовик\n");
        foreach (var stat in TruckStatList)
            Line(stat, previewing != null ? before[(int)stat] : stats.Get(stat), stats.Get(stat), previewing != null);
        if (place == Place.Wheels) sb.Append('\n').Append(stats.Tire.Details());
        if (place == Place.Platform || place == Place.Chassis)
            sb.Append($"<size=18>Креплений под оружие: {Truck.Weapons.MountCount}</size>\n");
        if (previewing == null) sb.Append("\n<size=17><color=#" + SovietUI.Hex(SovietUI.Muted) + ">Выбери вариант в списке — он встанет на грузовик для просмотра.</color></size>");
        return sb.ToString();
    }

    // Highlighted weapon perk line, e.g. "20% — пробивающий выстрел".
    static string PierceTip(WeaponDefinition w)
        => "<color=#" + SovietUI.Hex(SovietUI.Amber) + "><b>" + Mathf.RoundToInt(w.piercingChance * 100f) + "% — пробивающий выстрел</b></color>";

    // Trailers place: what a trailer is and what it costs the truck.
    string TrailerDetails()
    {
        var tr = Truck.Trailers;
        var tuning = DriveTuning.Instance;
        sb.Append("<size=19>Прицеп нужен только для ещё одного орудия на своём креплении. Купленный прицеп едет за грузовиком (до двух, второй за первым) и пропадает вместе с грузовиком. ");
        sb.Append("Муравьи прицеп не трогают. Орудие ставится на крепление «Прицеп N» слева.</size>\n");
        sb.Append($"<size=18>Сейчас прицепов: {Loadout.CommittedTrailerCount}");
        if (tr.Count > 0) sb.Append($", масса {tr.TotalMass:0} кг");
        sb.Append($"\nРуль −{Mathf.RoundToInt(tuning.trailerSteerPenalty * 100f)}% за прицеп, разгон и торможение тяжелее.</size>\n");
        if (previewing == null) sb.Append("\n<size=17><color=#" + SovietUI.Hex(SovietUI.Muted) + ">Выбери прицеп в списке — он прицепится к грузовику для просмотра.</color></size>");
        return sb.ToString();
    }

    // Skills place: description of the selected skill and the card bonuses it unlocks.
    string SkillDetails()
    {
        var skills = Truck.Skills;
        var s = previewing != null && previewing.isSkill ? previewing.skill : SkillType.Caltrops;
        if (previewing == null || !previewing.isSkill)
            return "<size=19>Умения покупаются один раз (за биомассу со склада) и применяются клавишами. После покупки в набор карточек уровня добавляются карточки этого умения. Умения пропадают вместе с грузовиком.</size>\n\n<size=17><color=#" + SovietUI.Hex(SovietUI.Muted) + ">Выбери умение в списке.</color></size>";
        sb.Append("<size=20><b>").Append(SkillInfo.Name(s)).Append("</b>  [").Append(SkillInfo.KeyName(s)).Append("]</size>\n");
        sb.Append("<size=17>").Append(SkillInfo.Description(s)).Append("</size>\n");
        if (skills.Owns(s))
            sb.Append("<size=17><color=#").Append(SovietUI.Hex(SovietUI.Good)).Append(">Куплено. Перезарядка сейчас: ").Append(skills.Cooldown(s) > 0f ? skills.Cooldown(s).ToString("0") + " с" : "готово")
              .Append(" (всего ").Append(skills.CooldownTotal(s).ToString("0")).Append(" с)</color></size>\n");
        sb.Append("<size=16><color=#").Append(SovietUI.Hex(SovietUI.Muted)).Append(">Карточки: ");
        var cards = SkillInfo.Cards(s);
        for (int i = 0; i < cards.Length; i++) sb.Append(i > 0 ? ", " : "").Append(Cards.Title(cards[i]));
        sb.Append("</color></size>");
        return sb.ToString();
    }

    // Ammo place: what every pack holds and the totals per kind. Previewed packs show as "просмотр".
    string AmmoDetails()
    {
        var ammo = Truck.Ammo;
        sb.Append("Пакеты на грузовике\n");
        for (int s = 0; s < AmmoInfo.Slots; s++)
        {
            var type = ammo.PackType(s);
            string line = type == AmmoType.Standard ? "пусто" : $"{AmmoInfo.Name(type)}  {ammo.PackRounds(s)}/{AmmoInfo.PackRounds}";
            if (ammo.IsPreviewing(s) && ammo.DisplayType(s) != type) line += "  → <color=#" + SovietUI.Hex(SovietUI.Amber) + ">" + (ammo.DisplayType(s) == AmmoType.Standard ? "пусто" : AmmoInfo.Name(ammo.DisplayType(s))) + "</color>";
            sb.Append(s == ammoSlot ? "<size=19>" : "<size=19>").Append(s + 1).Append(": ").Append(line).Append(s == ammoSlot ? "</size>\n" : "</size>\n");
        }
        sb.Append("<size=17><color=#" + SovietUI.Hex(SovietUI.Muted) + ">Обычные патроны бесконечны. Типы можно смешивать: 4 пакета — это 1000 патронов одного типа, 500+500 или по 250 каждого. Пополнение — на базе, бесплатно. Тип для каждого орудия — клавиша Q.</color></size>");
        return sb.ToString();
    }

    float WeaponValue(WeaponDefinition w, StatType stat)
    {
        float v = Truck.Stats.GetWeapon(w, stat);
        return stat == StatType.Damage ? v * Mathf.Max(1, w.pellets) : v;
    }

    void Line(StatType stat, float now, float after, bool compare)
    {
        sb.Append("<size=19>").Append(StatInfo.Name(stat)).Append(": ").Append(StatInfo.Format(stat, now));
        if (compare && Mathf.Abs(after - now) > 0.001f)
        {
            string color = (after > now) != StatInfo.LowerIsBetter(stat) ? "#90ff90" : "#ff9090";
            sb.Append(" → <color=").Append(color).Append('>').Append(StatInfo.Format(stat, after)).Append("</color>");
        }
        sb.Append("</size>\n");
    }

    // ---------- UI ----------

    void Build()
    {
        var canvas = UIFactory.Canvas("GarageCanvas", transform, 6);
        var rootRt = new GameObject("Root", typeof(RectTransform)).GetComponent<RectTransform>();
        rootRt.SetParent(canvas, false);
        UIFactory.Stretch(rootRt);
        root = rootRt.gameObject;

        hotspotLayer = new GameObject("Hotspots", typeof(RectTransform)).GetComponent<RectTransform>();
        hotspotLayer.SetParent(rootRt, false);
        UIFactory.Stretch(hotspotLayer);

        var top = SovietUI.Slab("Top", rootRt);
        UIFactory.Place(top.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -76f), Vector2.zero);
        header = SovietUI.Label("Header", top.transform, 34, TextAnchor.MiddleLeft);
        UIFactory.Place(header.rectTransform, Vector2.zero, Vector2.one, new Vector2(30f, 0f), new Vector2(-600f, 0f));
        var exit = SovietUI.FlatButton("Exit", top.transform, () => CloseRequested?.Invoke(), out var exitLabel, 22);
        exitLabel.text = "Выехать (E / Esc)";
        UIFactory.Place((RectTransform)exit.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-260f, 12f), new Vector2(-20f, -12f));
        var baseButton = SovietUI.FlatButton("Base", top.transform, () => BaseRequested?.Invoke(), out var baseLabel, 22);
        baseLabel.text = "База: ремонт, башни";
        UIFactory.Place((RectTransform)baseButton.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-540f, 12f), new Vector2(-280f, -12f));

        hint = SovietUI.Body("Hint", rootRt, 20, TextAnchor.LowerCenter);
        hint.text = "Мышь с зажатой кнопкой — вращать, колесо — масштаб. Метки на грузовике — что можно поменять. Клик по варианту — примерить, покупка — отдельной кнопкой";
        UIFactory.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(400f, 16f), new Vector2(-660f, 70f));

        // Left: places on the truck.
        var left = SovietUI.SidePanel("Left", rootRt);
        left.color = new Color(1f, 1f, 1f, 0.97f);
        UIFactory.Place(left.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(20f, 90f), new Vector2(380f, -96f));
        float y = -12f;
        foreach (Place p in Enum.GetValues(typeof(Place)))
        {
            var pp = p;
            var b = SovietUI.FlatButton("Place_" + p, left.transform, () => Select(pp, pp == Place.Mount ? mount : 0), out var label, 22);
            label.text = p == Place.Skills ? "Умения" : p == Place.Platform ? "Платформа" : p == Place.Wheels ? "Колёса" : p == Place.Armor ? "Броня" : p == Place.Cargo ? "Кузов" : p == Place.Fuel ? "Топливный бак" : p == Place.Chassis ? "Шасси" : p == Place.Ammo ? "Боеприпасы" : p == Place.Trailers ? "Прицепы" : "Оружие";
            UIFactory.Place((RectTransform)b.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, y - 50f), new Vector2(-10f, y));
            placeButtons.Add(b);
            placeLabels.Add(label);
            y -= 56f;
            if (p == Place.Mount)
            {
                for (int m = 0; m < 4 + TruckTrailers.Max; m++)
                {
                    int index = m;
                    var mb = SovietUI.FlatButton("Mount" + m, left.transform, () => Select(Place.Mount, index), out var ml, 17);
                    ml.alignment = TextAnchor.MiddleLeft;
                    UIFactory.Place((RectTransform)mb.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(34f, y - 40f), new Vector2(-10f, y));
                    mountButtons.Add(mb);
                    mountLabels.Add(ml);
                    y -= 44f;
                }
                y -= 6f;
            }
        }

        // Right: options of the selected place, comparison and the buy button.
        var right = SovietUI.SidePanel("Right", rootRt);
        right.color = new Color(1f, 1f, 1f, 0.97f);
        UIFactory.Place(right.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-640f, 20f), new Vector2(-20f, -96f));
        placeTitle = SovietUI.Label("Title", right.transform, 26, TextAnchor.MiddleLeft);
        UIFactory.Place(placeTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -52f), new Vector2(-14f, -6f));
        float ry = -58f;
        for (int i = 0; i < 9; i++)
        {
            var row = new Row();
            int index = i;
            row.button = SovietUI.FlatButton("Option" + i, right.transform, () => { if (rows[index].option != null) Preview(rows[index].option); }, out var dummy, 18);
            dummy.text = "";
            row.bg = row.button.GetComponent<Image>();
            UIFactory.Place((RectTransform)row.button.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, ry - 58f), new Vector2(-34f, ry));
            row.name = SovietUI.Body("Name", row.button.transform, 20, TextAnchor.MiddleLeft);
            UIFactory.Place(row.name.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 2f), new Vector2(-150f, -2f));
            row.tag = SovietUI.Body("Tag", row.button.transform, 18, TextAnchor.MiddleRight);
            UIFactory.Place(row.tag.rectTransform, Vector2.zero, Vector2.one, new Vector2(-150f, 0f), new Vector2(-12f, 0f));
            row.tag.rectTransform.anchorMin = new Vector2(1f, 0f);
            rows.Add(row);
            ry -= 62f;
        }

        // Scrollbar of the option list: a dark groove on the right edge with a plate handle (shown only when the list is longer than its rows).
        float listTop = -58f, listBottom = ry + 4f;
        scrollTrack = UIFactory.Image("ScrollTrack", right.transform, new Color(0.03f, 0.04f, 0.02f, 0.75f));
        UIFactory.Place(scrollTrack.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, listBottom), new Vector2(-10f, listTop));
        scrollHandle = UIFactory.Image("Handle", scrollTrack.transform, SovietUI.Amber);
        scrollHandle.raycastTarget = false;
        scrollTrack.gameObject.SetActive(false);

        var detailBg = SovietUI.Inset("Details", right.transform);
        UIFactory.Place(detailBg.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 70f), new Vector2(-10f, 300f));
        details = SovietUI.Body("Text", detailBg.transform, 19, TextAnchor.UpperLeft);
        UIFactory.Place(details.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 8f), new Vector2(-12f, -8f));

        buyButton = SovietUI.FlatButton("Buy", right.transform, Buy, out buyLabel, 20);
        buyButton.GetComponent<Image>().color = new Color(0.7f, 1f, 0.7f, 1f);
        UIFactory.Place((RectTransform)buyButton.transform, new Vector2(0f, 0f), new Vector2(0.62f, 0f), new Vector2(10f, 12f), new Vector2(-5f, 60f));
        cancelButton = SovietUI.FlatButton("Cancel", right.transform, () => { CancelPreview(); Refresh(); }, out var cancelLabel, 20);
        cancelLabel.text = "Отмена";
        UIFactory.Place((RectTransform)cancelButton.transform, new Vector2(0.62f, 0f), new Vector2(1f, 0f), new Vector2(5f, 12f), new Vector2(-10f, 60f));
        removeButton = SovietUI.FlatButton("Remove", right.transform, Remove, out var removeLabel, 17);
        removeLabel.text = "Снять оружие";
        UIFactory.Place((RectTransform)removeButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-180f, -50f), new Vector2(-10f, -10f));
    }
}
