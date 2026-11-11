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
    public Action BaseRequested, CloseRequested, SlotRequested;

    // Equipment = orb magnet + survive-death tiers (GARAGE_EQUIPMENT.md). Cargo = bio carried before overload slows the truck.
    enum Place { Chassis, Mount, Platform, Wheels, Armor, Cargo, Fuel, Engine, Ammo, Skills, Trailers, Equipment, Optics }

    class Option
    {
        public TruckPart part;          // weapon / wheels / armor / cargo
        public int set = -1;            // platform
        public TruckSpec chassis;
        public bool indent;             // twin under its single
        public string header;           // section heading row (weapon size group): not selectable
        public string headerNote;       // second line of the heading: where this group mounts
        public bool isAmmo;             // ammo kind to buy belt slots of, for the weapon on the selected mount (AMMO_BELT.md)
        public AmmoType ammo;
        public bool isOptics;           // next optics Mk tier of the weapon on the selected mount (WEAPON_RANGES.md)
        public bool isSkill;           // truck skill (SKILLS.md)
        public SkillType skill;
        public bool isTrailer;          // gun trailer (TRAILERS.md)
        public int trailer;             // 0 = first (hangs on the truck), 1 = second (behind the first), HeavyTrailer = heavy; armor: trailer index
        public bool isTrailerArmor;     // next armor tier of trailer 'trailer'
        public bool isEngine;           // engine upgrade (ENGINE_UPGRADES.md): engineStage 0..2 = stage, -1 = swap to the next engine
        public int engineStage;
    }

    struct Deal
    {
        public string label;
        public bool enabled;
        public Func<bool> run;
        public string confirm;   // non-null: Buy asks Yes/No first (a gun taken off another truck)
    }

    // ---------- Yes/No dialog (a gun moved from a parked truck, WEAPON_PLATFORMS.md) ----------
    GameObject confirmDialog;
    Text confirmText;
    Action confirmAction;

    void AskConfirm(string title, string detail, Action onYes)
    {
        if (confirmDialog == null) BuildConfirm((RectTransform)root.transform);
        confirmText.text = $"{title}\n<size=24>{detail}</size>";
        confirmAction = onYes;
        confirmDialog.transform.SetAsLastSibling();
        confirmDialog.SetActive(true);
    }

    void BuildConfirm(RectTransform parent)
    {
        var dim = UIFactory.Image("Confirm", parent, SovietUI.Dim);
        UIFactory.Stretch(dim.rectTransform);
        confirmDialog = dim.gameObject;
        var box = SovietUI.LargePanel("Box", dim.transform);
        UIFactory.PlaceCentered(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820f, 380f));
        confirmText = SovietUI.Label("Text", box.transform, 34, TextAnchor.MiddleCenter);
        UIFactory.PlaceCentered(confirmText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 70f), new Vector2(740f, 190f));
        var yes = SovietUI.Button("Yes", box.transform, () => { confirmDialog.SetActive(false); var a = confirmAction; confirmAction = null; a?.Invoke(); }, out var yLabel, 32);
        yLabel.text = "Да";
        UIFactory.PlaceCentered((RectTransform)yes.transform, new Vector2(0.5f, 0.5f), new Vector2(-190f, -105f), new Vector2(340f, 76f));
        var no = SovietUI.Button("No", box.transform, () => { confirmDialog.SetActive(false); confirmAction = null; }, out var nLabel, 32);
        nLabel.text = "Нет";
        UIFactory.PlaceCentered((RectTransform)no.transform, new Vector2(0.5f, 0.5f), new Vector2(190f, -105f), new Vector2(340f, 76f));
        confirmDialog.SetActive(false);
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
    GameObject slotButtonGo;
    GameObject baseButtonGo;   // hidden in the outpost ammo shop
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
    int ammoMount;                     // mount whose ammo belt / optics is edited (Place.Ammo, Place.Optics)
    int hoveredSlot = -1;              // belt slot under the mouse (details show its kind)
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
    // Speed is not listed: the real top speed and the 0-60 time come from the drivetrain (PerformanceLines).
    static readonly StatType[] TruckStatList = { StatType.MaxHealth, StatType.Grip, StatType.FuelCapacity, StatType.Capacity };
    CarController.Performance beforePerf;
    static readonly StatType[] WeaponStatList = { StatType.Damage, StatType.FireRate, StatType.Range, StatType.Spread, StatType.TurnSpeed };

    public bool IsOpen => root != null && root.activeSelf;
    public bool IsPreviewing => previewing != null;

    // ---------- Open / close ----------

    // Ammo-only mode: an outpost's shop (TOWNS.md) sells ammo belts and nothing else.
    public bool AmmoOnly { get; private set; }

    public void Open() => Open(false);

    public void Open(bool ammoOnly)
    {
        if (root == null) Build();
        root.SetActive(true);
        AmmoOnly = ammoOnly;
        place = ammoOnly ? Place.Ammo : Place.Mount;
        mount = 0;
        ammoMount = 0;
        if (cameraFollow != null)
        {
            var hangar = game.baseController.hangar;
            cameraFollow.BeginGarageOrbit(hangar != null && !ammoOnly ? hangar.InteriorBounds : (Bounds?)null);
        }
        RebuildOptions();
        Refresh();
    }

    public void Close()
    {
        if (!IsOpen) return;
        CancelPreview();
        if (confirmDialog != null) { confirmDialog.SetActive(false); confirmAction = null; }
        root.SetActive(false);
        if (cameraFollow != null) cameraFollow.EndGarageOrbit();
        ClearHotspots();
    }

    // Hides the whole garage UI (base preview shows the bare scene); the view stays open.
    public void SetHidden(bool hidden)
    {
        if (root == null) return;
        var g = root.GetComponent<CanvasGroup>();
        if (g == null) g = root.AddComponent<CanvasGroup>();
        g.alpha = hidden ? 0f : 1f;
        g.blocksRaycasts = !hidden;
        g.interactable = !hidden;
    }

    // Puts the committed loadout back (also called before every save).
    public void CancelPreview()
    {
        previewing = null;
        if (Truck != null && Loadout.Previewing) Loadout.EndPreview();
    }

    void Select(Place p, int mountIndex = 0)
    {
        if (AmmoOnly && p != Place.Ammo)
        {
            // Outpost shop: a mount button picks whose belt to edit, every other place is closed.
            if (p != Place.Mount) return;
            p = Place.Ammo;
        }
        CancelPreview();
        if (p != place) listScroll = 0;
        place = p;
        if (p == Place.Ammo || p == Place.Optics) ammoMount = Mathf.Clamp(mountIndex, 0, Mathf.Max(0, Truck.Weapons.MountCount - 1));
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
                // Sections by size group (WEAPON_SIZES.md); catalog order inside a section.
                var singles = new List<TruckPart>();
                foreach (var single in catalog.ForSlot(PartSlot.Weapon))
                    if (single.upgradeOf == null && !single.secretOnly && single.weapon != null) singles.Add(single);
                // Inside a section: by sustained damage per second, weakest first (catalog order breaks ties).
                var order = new Dictionary<TruckPart, int>();
                var dps = new Dictionary<TruckPart, float>();
                for (int i = 0; i < singles.Count; i++) { order[singles[i]] = i; dps[singles[i]] = SustainedDps(singles[i].weapon); }
                singles.Sort((a, b) =>
                {
                    int c = dps[a].CompareTo(dps[b]);
                    return c != 0 ? c : order[a].CompareTo(order[b]);
                });
                for (var size = WeaponSize.Small; size <= WeaponSize.Big; size++)
                {
                    bool head = false;
                    foreach (var single in singles)
                    {
                        if (single.weapon.Size != size) continue;
                        if (!head) { options.Add(new Option { header = WeaponDefinition.SizeName(size), headerNote = SizeNote(size) }); head = true; }
                        options.Add(new Option { part = single });
                        foreach (var twin in catalog.parts)
                        {
                            if (twin == null || twin.upgradeOf != single) continue;
                            options.Add(new Option { part = twin, indent = true });
                            foreach (var quad in catalog.parts)
                                if (quad != null && quad.upgradeOf == twin) options.Add(new Option { part = quad, indent = true });
                        }
                    }
                }
                break;
            case Place.Platform:
                for (int i = 0; i < Truck.Weapons.mountSets.Length; i++) options.Add(new Option { set = i });
                break;
            case Place.Wheels: AddSlot(PartSlot.Wheels); break;
            case Place.Armor:
                options.Add(new Option { header = "Броня", headerNote = "плиты корпуса и прицепов" });
                AddSlot(PartSlot.Armor);
                options.Add(new Option { header = "Бульдозерный отвал", headerNote = "таранит и расчищает путь" });
                AddSlot(PartSlot.Dozer);
                break;
            case Place.Cargo: AddSlot(PartSlot.Cargo); break;
            case Place.Fuel: AddSlot(PartSlot.Fuel); break;
            case Place.Equipment:
                AddEquipment(PartSlot.Magnet, "Магнит сфер", "радиус сбора биомассы и опыта");
                AddEquipment(PartSlot.Revive, "Второе дыхание", "переживает смертельный удар; заряды обновляются в ангаре");
                AddEquipment(PartSlot.NightVision, "Ночное видение", "видно в темноте");
                AddEquipment(PartSlot.SkillAmp, "Усилитель умений", "радиус льда, грома и огня");
                break;
            case Place.Chassis:
                foreach (var spec in TruckSpecs.Listed(game.baseController)) options.Add(new Option { chassis = spec });
                break;
            case Place.Ammo:
                var beltPart = Loadout.GetWeapon(ammoMount);
                foreach (var t in AmmoInfo.Special)
                    if (beltPart != null && beltPart.weapon != null && beltPart.weapon.Accepts(t)) options.Add(new Option { isAmmo = true, ammo = t });
                break;
            case Place.Optics:
                var optPart = Loadout.GetWeapon(ammoMount);
                if (optPart != null && optPart.weapon != null) options.Add(new Option { isOptics = true });
                break;
            case Place.Skills:
                for (int s = 0; s < SkillInfo.Count; s++) if ((SkillType)s != SkillType.Unstuck) options.Add(new Option { isSkill = true, skill = (SkillType)s });
                break;
            case Place.Trailers:
                for (int t = 0; t < TruckTrailers.Max; t++) options.Add(new Option { isTrailer = true, trailer = t });
                options.Add(new Option { isTrailer = true, trailer = HeavyTrailer });
                for (int t = 0; t < Loadout.CommittedTrailerCount && t < Truck.Trailers.Count; t++)
                    options.Add(new Option { isTrailerArmor = true, trailer = t });
                break;
            case Place.Engine:
                for (int s = 0; s < EngineConfig.StageCount; s++) options.Add(new Option { isEngine = true, engineStage = s });
                if (Truck.Engine.HasNextEngine) options.Add(new Option { isEngine = true, engineStage = -1 });
                break;
        }
        visibleRows = ComputeVisibleRows();
        listScroll = Mathf.Clamp(listScroll, 0, Mathf.Max(0, options.Count - visibleRows));
        for (int i = 0; i < rows.Count; i++)
        {
            int at = i + listScroll;
            rows[i].option = i < visibleRows && at < options.Count ? options[at] : null;
            rows[i].button.gameObject.SetActive(rows[i].option != null);
        }
        UpdateScrollbar();
        LayoutRows();
        LayoutDetails();
    }

    // The details box starts right under the last shown row (at least DetailsTop tall), so a short list leaves no empty
    // gap and long details (truck passport) get the room.
    RectTransform detailBox;
    void LayoutDetails()
    {
        if (detailBox == null || rightRt == null || rightRt.rect.height < 200f) return;
        float top = place == Place.Ammo ? ListTop - BeltPanelHeight : ListTop;
        int shown = Mathf.Min(visibleRows, options.Count);
        float fromBottom = rightRt.rect.height + top - shown * 62f - 6f;
        detailBox.offsetMax = new Vector2(detailBox.offsetMax.x, Mathf.Max(DetailsTop, fromBottom));
        lastDetails = null;
    }

    // Sets the details text; when it is taller than the box every size (base and <size=N>) shrinks in steps down to 60%.
    string lastDetails;
    float lastDetailsHeight;
    static readonly System.Text.RegularExpressions.Regex SizeTag = new System.Text.RegularExpressions.Regex(@"<size=(\d+)>");
    void SetDetails(string text)
    {
        float h = details.rectTransform.rect.height;
        if (text == lastDetails && Mathf.Abs(h - lastDetailsHeight) < 0.5f) return;
        lastDetails = text; lastDetailsHeight = h;
        details.fontSize = 22;
        details.text = text;
        for (float k = 0.92f; k >= 0.6f && details.preferredHeight > h; k -= 0.08f)
        {
            float kk = k;
            details.fontSize = Mathf.RoundToInt(22 * kk);
            details.text = SizeTag.Replace(text, m => "<size=" + Mathf.Max(11, Mathf.RoundToInt(int.Parse(m.Groups[1].Value) * kk)) + ">");
        }
    }

    // The list shows as many rows as fit between the title and the details box (the panel height depends on the screen).
    const float DetailsTop = 300f;      // details box top, from the panel bottom
    RectTransform rightRt;
    int visibleRows = 9;

    int ComputeVisibleRows()
    {
        float h = rightRt != null ? rightRt.rect.height : 0f;
        if (h < 200f) return Mathf.Min(9, rows.Count);
        float avail = h - DetailsTop + ListTop - (place == Place.Ammo ? BeltPanelHeight : 0f) - 4f;
        return Mathf.Clamp(Mathf.FloorToInt(avail / 62f), 3, rows.Count);
    }

    // The ammo place has the belt editor above the list: the rows start lower there.
    const float BeltPanelHeight = 178f;

    // Everything of the garage lives in one right-hand panel: group tabs, place chips, (mount chips), title, list, details, buy.
    // ListTop is where the option list starts, from the panel top (negative).
    static readonly Place[][] Groups =
    {
        new[] { Place.Chassis, Place.Engine, Place.Wheels, Place.Fuel },
        new[] { Place.Mount, Place.Platform, Place.Ammo, Place.Optics, Place.Trailers },
        new[] { Place.Armor, Place.Equipment, Place.Skills, Place.Cargo },
    };
    static readonly string[] GroupNames = { "ТЕХНИКА", "ОРУЖИЕ", "ЗАЩИТА И УМЕНИЯ" };
    const float TabRowH = 46f, ChipRowH = 44f, MountRowH = 42f, TitleH = 42f;
    bool ShowMountRow => place == Place.Mount || place == Place.Ammo || place == Place.Optics;
    float TabsBottom => (AmmoOnly ? 6f : 8f + TabRowH + 4f + ChipRowH + 6f) + (ShowMountRow ? MountRowH + 4f : 0f);
    float ListTop => -(TabsBottom + TitleH + 4f);
    static int GroupOf(Place p)
    {
        for (int g = 0; g < Groups.Length; g++) foreach (var q in Groups[g]) if (q == p) return g;
        return 0;
    }
    void LayoutRows()
    {
        float top = place == Place.Ammo ? ListTop - BeltPanelHeight : ListTop;
        if (beltRoot != null) UIFactory.Place(beltRoot, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, ListTop - BeltPanelHeight), new Vector2(0f, ListTop));
        for (int i = 0; i < rows.Count; i++)
            UIFactory.Place((RectTransform)rows[i].button.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(rows[i].option != null && rows[i].option.indent ? 44f : 10f, top - i * 62f - 58f), new Vector2(-34f, top - i * 62f));
        if (beltRoot != null) beltRoot.gameObject.SetActive(place == Place.Ammo);
    }

    // ---------- Scrollbar ----------

    Image scrollTrack, scrollHandle;
    bool scrollDragging;
    float scrollGrab;                  // where on the handle (0..1 of its height) the drag took hold

    int MaxScroll => Mathf.Max(0, options.Count - visibleRows);

    void UpdateScrollbar()
    {
        if (scrollTrack == null) return;
        bool needed = MaxScroll > 0;
        if (scrollTrack.gameObject.activeSelf != needed) scrollTrack.gameObject.SetActive(needed);
        if (!needed) return;
        var trackRt = scrollTrack.rectTransform;
        float listStart = place == Place.Ammo ? ListTop - BeltPanelHeight : ListTop;
        trackRt.offsetMax = new Vector2(trackRt.offsetMax.x, listStart);
        trackRt.offsetMin = new Vector2(trackRt.offsetMin.x, listStart - visibleRows * 62f + 4f);
        float h = trackRt.rect.height;
        float handleH = Mathf.Max(48f, h * visibleRows / options.Count);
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

    static int WeaponRank(WeaponDefinition w) => w.rocket ? 2 : w.id != null && w.id.StartsWith("rotary_") ? 1 : 0;

    // Where a size group mounts (WEAPON_SIZES.md).
    static string SizeNote(WeaponSize s) => s == WeaponSize.Small ? "встают на любое крепление"
        : s == WeaponSize.Medium ? "не на кольцо; на хвост от 6 т"
        : "основное крепление, тяжёлый прицеп";

    string OptionName(Option o)
    {
        if (o.chassis != null) return o.chassis.name;
        if (o.set >= 0) return Truck.Weapons.mountSets[o.set].name;
        if (o.isTrailer) return o.trailer == HeavyTrailer ? "Тяжёлый прицеп (вместо двух)" : o.trailer == 0 ? "Прицеп с орудием" : "Второй прицеп (за первым)";
        if (o.isTrailerArmor) return $"Броня прицепа {o.trailer + 1}  <size=15>(ур. {Truck.Trailers.ArmorOf(o.trailer)} из {TruckTrailers.MaxArmor})</size>";
        if (o.isEngine) return o.engineStage < 0 ? "Замена: " + EngineConfig.Engines[Truck.Engine.EngineIndex + 1].name : EngineConfig.Stages[o.engineStage].name;
        if (o.isSkill && o.skill == SkillType.Repair) return $"{SkillInfo.Name(o.skill)}  [{SkillInfo.KeyName(o.skill)}]  ур. {Truck.Skills.RepairLevel}";
        if (o.isSkill) return $"{SkillInfo.Name(o.skill)}  [{SkillInfo.KeyName(o.skill)}]";
        if (o.isAmmo) return AmmoInfo.Name(o.ammo);
        if (o.isOptics) return $"Оптика  <size=15>(Mk {OpticsLevel()} из {WeaponOptics.Tiers})</size>";
        string owned = "";
        if (o.part.slot == PartSlot.Weapon && Loadout.WeaponOwned(o.part) > 0)
        {
            int spare = Loadout.WeaponSpare(o.part);
            int away = Loadout.WeaponOnOtherTrucks(o.part);
            string awayText = away > 0 ? $", на др. грузовиках {away}" : "";
            owned = $"  <size=15>(уст. {Loadout.WeaponOwned(o.part) - spare - away}, склад {spare}{awayText})</size>";
        }
        return (o.indent ? "↳ " : "") + o.part.displayName + owned;   // the x2 / x4 is already in the name
    }

    // Is this option what the truck has now (outside the preview)?
    bool IsCommitted(Option o)
    {
        if (o.chassis != null) return o.chassis.id == (Loadout.CommittedChassis ?? TruckSpecs.StartingTruck);
        if (o.set >= 0) return o.set == Loadout.CommittedMountSet;
        if (o.isTrailer)
        {
            bool heavy = Loadout.CommittedTrailerLayout == TruckTrailers.HeavyLayout;
            return o.trailer == HeavyTrailer ? heavy : !heavy && o.trailer < Loadout.CommittedTrailerCount;
        }
        if (o.isTrailerArmor) return o.trailer >= Truck.Trailers.Count || Truck.Trailers.ArmorOf(o.trailer) >= TruckTrailers.MaxArmor;
        if (o.isEngine) return o.engineStage >= 0 && o.engineStage < Truck.Engine.Stage;
        if (o.isSkill && o.skill == SkillType.Repair) return Truck.Skills.RepairLevel >= SkillInfo.RepairMaxLevel;
        if (o.isSkill) return Truck.Skills.Owns(o.skill);
        if (o.isAmmo) return false;   // repeatable: a slot can be bought up to 4 times, see DealFor
        if (o.isOptics) return OpticsLevel() >= WeaponOptics.Tiers;
        if (o.part.slot == PartSlot.Weapon) return Loadout.CommittedWeapon(mount) == o.part;
        return Loadout.CommittedPart(o.part.slot) == o.part;
    }

    bool SameOption(Option a, Option b) => a != null && b != null && a.part == b.part && a.set == b.set && a.chassis == b.chassis
                                           && a.isAmmo == b.isAmmo && a.ammo == b.ammo && a.isOptics == b.isOptics && a.isSkill == b.isSkill && a.skill == b.skill
                                           && a.isTrailer == b.isTrailer && a.isTrailerArmor == b.isTrailerArmor && a.trailer == b.trailer
                                           && a.isEngine == b.isEngine && a.engineStage == b.engineStage;

    const int HeavyTrailer = 9;   // Option.trailer of the heavy trailer row

    // What buying / installing the option costs and does (run after the preview is undone). 'geometry' = also the
    // gun-vs-gun room check (pedestal + clearance runs, ~0.1-0.5 s per new gun): only for the selected option, never per row.
    Deal DealFor(Option o, bool geometry = true)
    {
        int pid = PlayerId;
        if (o.isTrailer && IsCommitted(o))
        {
            if (o.trailer != HeavyTrailer && o.trailer != Loadout.CommittedTrailerCount - 1) return new Deal { label = "Сначала сними последний прицеп", enabled = false };
            return new Deal { label = "Снять прицеп", enabled = true, run = () => WorldActions.TryRemoveTrailer(pid) };
        }
        if (o.isTrailerArmor)
        {
            int ti = o.trailer;
            // Worn plates first (base repairs never mend them, ARMOR_PLATES.md).
            if (ti < Truck.Trailers.Count && Truck.Trailers.ArmorRefitPrice(ti) > 0)
            {
                int rc = Truck.Trailers.ArmorRefitPrice(ti);
                return new Deal { label = $"Заменить плиты — {rc} био", enabled = Storage >= rc, run = () => WorldActions.TryRefitTrailerArmor(pid, ti) };
            }
            if (IsCommitted(o)) return new Deal { label = "Максимум", enabled = false };
            int ac = TruckTrailers.ArmorPrice(Truck.Trailers.KindOf(ti), Truck.Trailers.ArmorOf(ti) + 1);
            return new Deal { label = $"Усилить — {ac} био", enabled = Storage >= ac, run = () => WorldActions.TryBuyTrailerArmor(pid, ti) };
        }
        if (o.isTrailer && o.trailer == HeavyTrailer && !IsCommitted(o))
        {
            if (Loadout.CommittedTrailerLayout != 0) return new Deal { label = "Сначала сними малые прицепы", enabled = false };
            int hc = TruckTrailers.HeavyPrice;
            return new Deal { label = $"Купить — {hc} био", enabled = Storage >= hc, run = () => WorldActions.TryBuyHeavyTrailer(pid) };
        }
        if (o.isTrailer && !IsCommitted(o) && Loadout.CommittedTrailerLayout == TruckTrailers.HeavyLayout)
            return new Deal { label = "Сначала сними тяжёлый прицеп", enabled = false };
        if ((o.isSkill || o.isEngine) && IsCommitted(o)) return new Deal { label = o.isTrailer ? "Куплен" : "Куплено", enabled = false };
        if (o.part != null && o.part.slot == PartSlot.Armor && IsCommitted(o) && Truck.Armor != null && Truck.Armor.RefitPrice > 0)
        {
            int rc = Truck.Armor.RefitPrice;
            return new Deal { label = $"Заменить плиты — {rc} био", enabled = Storage >= rc, run = () => WorldActions.TryRefitArmor(pid) };
        }
        if (IsCommitted(o)) return new Deal { label = "Установлено", enabled = false };
        if (o.isTrailer)
        {
            int owned = Loadout.CommittedTrailerCount;
            int tr = o.trailer;
            int cost = WorldActions.TrailersPrice(owned, tr);   // missing trailers in front are paid too
            string withFirst = tr > owned ? $" (с {tr - owned} пред.)" : "";
            return new Deal { label = $"Купить — {cost} био{withFirst}", enabled = Storage >= cost, run = () => WorldActions.TryBuyTrailer(pid, tr) };
        }
        if (o.isEngine)
        {
            var eng = Truck.Engine;
            if (o.engineStage < 0)
            {
                int swapCost = EngineConfig.Engines[eng.EngineIndex + 1].swapPrice;
                return new Deal { label = $"Заменить двигатель — {swapCost} био", enabled = Storage >= swapCost, run = () => WorldActions.TryBuyEngineSwap(pid) };
            }
            int stageCost = WorldActions.EngineStagesPrice(eng.Stage, o.engineStage);   // skipped lower stages are paid too
            int target = o.engineStage;
            string skipped = o.engineStage > eng.Stage ? $" (с {o.engineStage - eng.Stage} пред. ступ.)" : "";
            return new Deal { label = $"Купить — {stageCost} био{skipped}", enabled = Storage >= stageCost, run = () => WorldActions.TryBuyEngineStage(pid, target) };
        }
        if (o.isSkill)
        {
            var skill = o.skill;
            if (skill == SkillType.Repair)
            {
                int repairCost = SkillInfo.RepairPrice(Truck.Skills.RepairLevel + 1);
                return new Deal { label = $"Улучшить до ур. {Truck.Skills.RepairLevel + 1} — {repairCost} био", enabled = Storage >= repairCost, run = () => WorldActions.TryUpgradeRepair(pid) };
            }
            int cost = SkillInfo.Price(skill);
            return new Deal { label = $"Купить — {cost} био", enabled = Storage >= cost, run = () => WorldActions.TryBuySkill(pid, skill) };
        }
        if (o.chassis != null)
        {
            string id = o.chassis.id;
            if (!game.baseController.IsTruckUnlocked(id)) return new Deal { label = "Не найден — притащи его на базу", enabled = false };
            return new Deal { label = "Пересесть — бесплатно", enabled = true, run = () => WorldActions.TrySelectChassis(pid, id) };
        }
        if (o.isOptics)
        {
            int at = ammoMount;
            var gun = Loadout.GetWeapon(at);
            if (gun == null) return new Deal { label = "На креплении нет оружия", enabled = false };
            int lvl = OpticsLevel();
            if (lvl >= WeaponOptics.Tiers) return new Deal { label = "Оптика Mk 3 уже стоит", enabled = false };
            int cost = WeaponOptics.Price(gun, lvl + 1);
            return new Deal { label = $"Купить оптику Mk {lvl + 1} — {cost} био", enabled = Storage >= cost, run = () => WorldActions.TryBuyOptics(pid, at) };
        }
        if (o.isAmmo)
        {
            var type = o.ammo;
            int at = ammoMount;
            var beltPart = Loadout.GetWeapon(at);
            if (beltPart == null) return new Deal { label = "На креплении нет оружия", enabled = false };
            int have = Truck.Ammo.OwnedSlots(beltPart, type);
            if (have >= AmmoInfo.BeltSlots) return new Deal { label = "Куплены все 4 слота", enabled = false };
            int cost = AmmoInfo.Price(type, beltPart);
            return new Deal { label = $"Купить слот {have + 1}/{AmmoInfo.BeltSlots} — {cost} био", enabled = Storage >= cost, run = () => BuyAmmoSlot(pid, at, type) };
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
            string problem = part.weapon != null ? Truck.Weapons.FitProblem(m, part.weapon, geometry) : null;
            if (problem != null) return new Deal { label = problem, enabled = false };
            int cost = WorldActions.WeaponCost(Loadout, part, m, out bool fromStorage, out _, out string fromTruck);
            if (fromStorage) return new Deal { label = "Установить со склада — бесплатно", enabled = true, run = buy };
            string locked = fromTruck == null ? TownSystem.LockReason(part) : null;   // rocket caches (TOWNS.md)
            if (locked != null && cost > 0) return new Deal { label = locked, enabled = false };
            if (fromTruck != null)
                return new Deal
                {
                    label = $"Снять с «{fromTruck}» — бесплатно", enabled = true, run = buy,
                    confirm = $"{part.displayName} уже куплено: деньги не спишутся, но орудие будет снято с грузовика «{fromTruck}».",
                };
            if (cost <= 0) return new Deal { label = "Установить — бесплатно", enabled = true, run = buy };
            return new Deal { label = $"Купить — {cost} био", enabled = Storage >= cost, run = buy };
        }
        if (IsEquipment(part.slot) && TierIndex(part) < TierIndex(Loadout.CommittedPart(part.slot))) return new Deal { label = "Уже стоит уровень выше", enabled = false };
        int partCost = WorldActions.PartCost(Loadout, part);   // skipped lower tiers are paid too
        if (partCost <= 0) return new Deal { label = "Установить — бесплатно", enabled = true, run = buy };
        int skippedTiers = WorldActions.SkippedTiers(Loadout, part);
        string skippedLabel = skippedTiers > 0 ? $" (с {skippedTiers} пред. ур.)" : "";
        return new Deal { label = $"Купить — {partCost} био{skippedLabel}", enabled = Storage >= partCost, run = buy };
    }

    // A gun too heavy for this mount or for the payload left with the other guns (the list rows; the deal also checks room).
    bool WeaponUnfit(TruckPart part) =>
        part != null && part.slot == PartSlot.Weapon && part.weapon != null
        && (Truck.Weapons.FitProblem(mount, part.weapon, false) != null || (TownSystem.LockReason(part) != null && Loadout.WeaponOwned(part) <= 0));

    // Weight of the guns on the truck's own mounts now, kg.
    float PayloadUsed()
    {
        float kg = 0f;
        for (int m = 0; m < Truck.Weapons.TruckMountCount; m++)
        {
            var p = Loadout.GetWeapon(m);
            if (p != null && p.weapon != null) kg += p.weapon.WeightKg;
        }
        return kg;
    }

    // The smallest truck whose payload takes a gun of this weight.
    static string MinTruckName(float kg)
    {
        foreach (var spec in TruckSpecs.All)
            if (spec.PayloadKg >= kg) return spec.name;
        return "-";
    }

    static bool IsEquipment(PartSlot slot) => slot == PartSlot.Magnet || slot == PartSlot.Revive || slot == PartSlot.NightVision || slot == PartSlot.SkillAmp;

    // Position of the part in its slot's catalog order (the default part is 0).
    int TierIndex(TruckPart part) => part != null ? catalog.ForSlot(part.slot).IndexOf(part) : 0;

    // ---------- Preview / buy ----------

    void Preview(Option o)
    {
        if (o.header != null || SameOption(o, previewing)) return;
        CancelPreview();
        if (o.isSkill || o.isAmmo || o.isOptics || o.isEngine || o.isTrailerArmor)
        {
            // Nothing goes on the truck; the option is only selected so the details and the buy button show.
            previewing = o;
            Refresh();
            return;
        }
        if (IsCommitted(o))
        {
            if (o.isTrailer) previewing = o;   // selected so the "remove trailer" button shows
            Refresh();
            return;
        }
        if (o.isTrailer)
        {
            // The trailers (and the second one behind the first) are put on the truck for a look; the buy button pays.
            Loadout.BeginPreview();
            Loadout.SetTrailerLayout(o.trailer == HeavyTrailer ? TruckTrailers.HeavyLayout : o.trailer + 1);
            previewing = o;
            Refresh();
            return;
        }
        for (int i = 0; i < before.Length; i++) before[i] = Truck.Stats.Get((StatType)i);
        if (Truck.Car != null) beforePerf = Truck.Car.EstimatePerformance();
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
        if (deal.enabled && deal.confirm != null)
        {
            var asked = previewing;
            AskConfirm("Снять орудие с другого грузовика?", deal.confirm, () =>
            {
                if (IsOpen && previewing != null && SameOption(previewing, asked)) BuyNow(DealFor(previewing));
            });
            return;
        }
        BuyNow(deal);
    }

    void BuyNow(Deal deal)
    {
        var bought = previewing;
        CancelPreview();
        if (deal.enabled && deal.run != null && deal.run()) Sfx.Play2D(Sfx.Id.Unload);
        RebuildOptions();
        if (bought.isAmmo || bought.isOptics) previewing = rows.Find(r => r.option != null && SameOption(r.option, bought))?.option;   // the next slot of the kind can be bought without picking it again
        Refresh();
    }

    // Pays for one more belt slot of the kind and puts it on the first plain slot of the belt (rearranging is free).
    bool BuyAmmoSlot(int pid, int mountIndex, AmmoType type)
    {
        if (!WorldActions.TryBuyAmmoSlot(pid, mountIndex, type)) return false;
        for (int i = 0; i < AmmoInfo.BeltSlots; i++)
            if (Truck.Ammo.Effective(mountIndex, i) == AmmoType.Standard && Truck.Ammo.CanSet(mountIndex, i, type))
            {
                WorldActions.TrySetBeltSlot(pid, mountIndex, i, type);
                break;
            }
        return true;
    }

    void CycleBeltSlot(int slot, int direction)
    {
        if (Loadout.GetWeapon(ammoMount) == null) return;
        var next = Truck.Ammo.NextKind(ammoMount, slot, direction);
        if (WorldActions.TrySetBeltSlot(PlayerId, ammoMount, slot, next)) Sfx.Play2D(Sfx.Id.Unload);
        Refresh();
    }

    void StepAmmoMount(int delta)
    {
        int count = Truck.Weapons.MountCount;
        if (count <= 0) return;
        CancelPreview();
        ammoMount = ((ammoMount + delta) % count + count) % count;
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
        if (ammoMount >= Truck.Weapons.MountCount) ammoMount = 0;
        if (place == Place.Ammo) HandleBeltPointer();
        else hoveredSlot = -1;
        SyncHotspots();
        Refresh();
    }

    // Belt slot buttons: hover shows the kind in the details, right click goes back one kind (left click is the button).
    void HandleBeltPointer()
    {
        hoveredSlot = -1;
        var mouse = Mouse.current;
        if (mouse == null || beltSlotButtons.Count == 0) return;
        Vector2 pos = mouse.position.ReadValue();
        for (int i = 0; i < beltSlotButtons.Count; i++)
        {
            if (!RectTransformUtility.RectangleContainsScreenPoint((RectTransform)beltSlotButtons[i].transform, pos, null)) continue;
            hoveredSlot = i;
            if (mouse.rightButton.wasPressedThisFrame) CycleBeltSlot(i, -1);
        }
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
        if (rows.Count > 0 && ComputeVisibleRows() != visibleRows) { RebuildOptions(); Refresh(); }   // screen size changed
        HandleScrollbar(mouse, pos);
        if (scrollDragging) dragging = false;
        float wheel = mouse.scroll.ReadValue().y;
        if (overUi && wheel != 0f && options.Count > visibleRows && pos.x > Screen.width - 740f)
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
        h.button = SovietUI.Button("Hotspot_" + p + m, hotspotLayer, () => HotspotClicked(p, m), out h.label, 18, true, 1, 0.5f);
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

    // A mount label: the weapon list in the weapon place, the belt of that gun in the ammo place.
    void HotspotClicked(Place p, int m)
    {
        if ((place == Place.Ammo || place == Place.Optics) && p == Place.Mount)
        {
            CancelPreview();
            ammoMount = m;
            RebuildOptions();
            Refresh();
        }
        else Select(p, m);
    }

    void SyncHotspots()
    {
        if (AmmoOnly) { if (hotspots.Count > 0) ClearHotspots(); return; }   // outpost ammo shop: no part markers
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
            AddHotspot(Place.Equipment);
            AddHotspot(Place.Engine);
            AddHotspot(Place.Chassis);
        }

        var cam = Camera.main;
        var canvas = (RectTransform)hotspotLayer.parent;
        foreach (var h in hotspots)
        {
            Vector3 world = HotspotPoint(h);
            bool selected = h.place == Place.Mount ? (place == Place.Mount && h.mount == mount) || ((place == Place.Ammo || place == Place.Optics) && h.mount == ammoMount) : h.place == place;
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
                if (place == Place.Ammo && w != null) return $"{who}: {BeltTag(h.mount)}";
                return $"{who}: {(w != null ? Short(w.displayName) : "пусто")}";
            case Place.Platform: return "Платформа";
            case Place.Trailers: return Truck.Trailers.Count > 0 ? $"Прицепы: {Truck.Trailers.Count}" : "Прицеп";
            case Place.Wheels: return "Колёса";
            case Place.Armor: return "Броня";
            case Place.Cargo: return "Кузов";
            case Place.Fuel: return "Бак";
            case Place.Engine: return "Двигатель";
            case Place.Equipment: return "Оснащение";
            default: return "Грузовик";
        }
    }

    // Four pips in kind colours (hotspot label in the ammo place).
    string BeltTag(int m)
    {
        var b = new StringBuilder();
        for (int i = 0; i < AmmoInfo.BeltSlots; i++)
        {
            var t = Truck.Ammo.Effective(m, i);
            b.Append("<color=#").Append(SovietUI.Hex(t == AmmoType.Standard ? SovietUI.Muted : AmmoInfo.Tint(t))).Append(">").Append(t == AmmoType.Standard ? "▪" : "■").Append("</color>");
        }
        return b.ToString();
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
                float height = slot.weapon != null ? slot.standHeight + slot.weapon.barrelAxisHeight + 0.6f : 0.5f;
                return weapons.mounts[h.mount].position + Vector3.up * height;
            case Place.Platform: return t.TransformPoint(new Vector3(-spec.halfWidth - 0.4f, spec.platformHeight + 0.3f, bedZ));
            case Place.Trailers: return t.TransformPoint(new Vector3(0f, 1.1f, spec.zRear - 0.5f));
            case Place.Wheels:
                var wheel = Truck.Car != null && Truck.Car.frontLeft != null ? Truck.Car.frontLeft.transform.position : t.position;
                return wheel + t.right * -0.6f + Vector3.up * 0.2f;
            case Place.Armor: return t.TransformPoint(new Vector3(spec.halfWidth + 0.4f, spec.cabRoof * 0.6f, (spec.cabRear + spec.windshield) * 0.5f));
            case Place.Cargo: return t.TransformPoint(new Vector3(spec.halfWidth + 0.4f, spec.platformHeight + 0.4f, spec.zRear + 0.8f));
            case Place.Fuel: return t.TransformPoint(new Vector3(-spec.halfWidth - 0.3f, 0.75f, (spec.cabRear + spec.rearAxleZ) * 0.5f));
            case Place.Engine: return t.TransformPoint(new Vector3(0f, spec.height * 0.85f, spec.zFront - 1.0f));
            case Place.Equipment: return t.TransformPoint(new Vector3(0f, spec.cabRoof + 0.4f, (spec.cabRear + spec.windshield) * 0.5f));
            default: return t.TransformPoint(new Vector3(0f, spec.height * 0.55f, spec.zFront + 0.6f));
        }
    }

    // ---------- Refresh ----------

    void Refresh()
    {
        header.text = AmmoOnly ? $"ЗАСТАВА: БОЕПРИПАСЫ     Склад: {Storage} био" : $"ГАРАЖ     Склад: {Storage} био";
        if (baseButtonGo != null) baseButtonGo.SetActive(!AmmoOnly);
        if (slotButtonGo != null) slotButtonGo.SetActive(!AmmoOnly);
        if (hotspotLayer != null) hotspotLayer.gameObject.SetActive(!AmmoOnly);
        UpdateLives();
        UpdateTabs();

        placeTitle.text = PlaceTitle();
        foreach (var row in rows)
        {
            var o = row.option;
            if (o == null) continue;
            if (o.header != null)
            {
                row.name.text = "<color=#" + SovietUI.Hex(SovietUI.Amber) + "><b>" + o.header + "</b></color>\n<size=16><color=#" + SovietUI.Hex(SovietUI.Muted) + ">" + o.headerNote + "</color></size>";
                row.tag.text = "";
                row.bg.color = new Color(0.42f, 0.44f, 0.38f, 1f);
                continue;
            }
            bool committed = IsCommitted(o);
            bool shown = SameOption(o, previewing);
            bool ownedAmmo = o.isAmmo && Truck.Ammo.Owns(Loadout.GetWeapon(ammoMount), o.ammo);
            var deal = DealFor(o, false);
            row.name.text = (o.chassis != null && !game.baseController.IsTruckUnlocked(o.chassis.id) ? "<color=#" + SovietUI.Hex(SovietUI.Muted) + ">" + OptionName(o) + "</color>" : "" + OptionName(o) + "")
                            + "\n<size=16>" + Summary(o) + "</size>";
            row.tag.text = committed ? (o.isTrailerArmor ? "максимум" : o.isSkill || o.isEngine ? "куплено" : "установлено") : shown && !o.isAmmo && !o.isOptics ? "<color=#" + SovietUI.Hex(SovietUI.Amber) + ">просмотр</color>" : PriceTag(o, deal);
            bool unfit = o.set < 0 && !committed && WeaponUnfit(o.part);
            row.bg.color = committed ? Installed : shown ? Previewed : ownedAmmo ? Installed : unfit ? new Color(0.72f, 0.72f, 0.72f, 1f) : Color.white;
        }

        if (place == Place.Ammo) RefreshBelt();
        SetDetails(Details());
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

    // Tab strip of the right panel: group tabs, the places of the open group as chips, and (weapons / ammo) one chip per mount.
    readonly List<Button> groupButtons = new List<Button>();
    readonly List<Button> mountButtons = new List<Button>();
    readonly List<Text> mountLabels = new List<Text>();
    Button livesButton;
    Text livesLabel, exitLabel;

    static void PlaceChip(Component c, int index, int count, float top, float height)
    {
        UIFactory.Place((RectTransform)c.transform, new Vector2(index / (float)count, 1f), new Vector2((index + 1) / (float)count, 1f),
            new Vector2(3f, -(top + height)), new Vector2(-3f, -top));
    }

    void UpdateTabs()
    {
        int group = GroupOf(place);
        float chipTop = 8f + TabRowH + 4f;
        for (int g = 0; g < groupButtons.Count; g++)
        {
            groupButtons[g].gameObject.SetActive(!AmmoOnly);
            groupButtons[g].GetComponent<Image>().color = g == group ? Installed : Selected;
        }
        for (int i = 0; i < placeButtons.Count; i++)
        {
            var p = (Place)i;
            int at = Array.IndexOf(Groups[GroupOf(p)], p);
            bool shown = !AmmoOnly && GroupOf(p) == group;
            placeButtons[i].gameObject.SetActive(shown);
            if (!shown) continue;
            PlaceChip(placeButtons[i], at, Groups[group].Length, chipTop, ChipRowH);
            placeButtons[i].GetComponent<Image>().color = p == place ? Installed : Selected;
        }
        float mountTop = AmmoOnly ? 6f : chipTop + ChipRowH + 6f;
        int count = Truck.Weapons.MountCount;
        for (int m = 0; m < mountButtons.Count; m++)
        {
            bool exists = ShowMountRow && m < count;
            mountButtons[m].gameObject.SetActive(exists);
            if (!exists) continue;
            PlaceChip(mountButtons[m], m, mountButtons.Count, mountTop, MountRowH);
            bool trailer = Truck.Weapons.IsTrailerMount(m);
            bool empty = Loadout.GetWeapon(m) == null;
            string name = trailer ? "Пр." + (Truck.Weapons.TrailerOfMount(m) + 1) : "Кр." + (m + 1);
            mountLabels[m].text = empty ? SovietUI.Rich.Mute(name) : name;
            int current = place == Place.Ammo || place == Place.Optics ? ammoMount : mount;
            mountButtons[m].GetComponent<Image>().color = m == current ? Installed : Selected;
        }
        UIFactory.Place(placeTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -(TabsBottom + TitleH)), new Vector2(-190f, -TabsBottom));
        UIFactory.Place((RectTransform)removeButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-186f, -(TabsBottom + TitleH)), new Vector2(-10f, -TabsBottom));
    }

    // "Второе дыхание" charges left (bought ones plus the level-25 card's one) over the bought maximum, always in the top bar.
    void UpdateLives()
    {
        if (livesLabel == null) return;
        livesButton.gameObject.SetActive(!AmmoOnly);
        int left = Truck.Health.Breaths;
        int max = Mathf.Max(left, Loadout.CommittedReviveCharges + Truck.Health.SuperBreaths);
        livesLabel.text = max <= 0
            ? SovietUI.Rich.Mute("Второе дыхание: нет")
            : "Второе дыхание: " + (left > 0 ? SovietUI.Rich.Hi(left + " / " + max) : SovietUI.Rich.Bad(left + " / " + max));
        SovietUI.EqualizeLabels(new[] { livesLabel, exitLabel });
    }

    string PlaceTitle()
    {
        string t = PlaceTitleBase();
        if (options.Count > visibleRows) t += $"  <size=15>{listScroll + 1}–{Mathf.Min(options.Count, listScroll + visibleRows)}/{options.Count} ↕</size>";
        return t;
    }

    string PlaceTitleBase()
    {
        switch (place)
        {
            case Place.Mount:
                return Truck.Weapons.IsTrailerMount(mount) ? $"Прицеп {Truck.Weapons.TrailerOfMount(mount) + 1}  <size=18>— орудие на прицепе</size>" : $"Крепление {mount + 1}  <size=18>— оружие</size>";
            case Place.Trailers: return "Прицепы  <size=18>— по одному орудию на прицеп: два малых или один тяжёлый</size>";
            case Place.Platform: return "Платформа  <size=18>— сколько креплений под оружие</size>";
            case Place.Wheels: return "Колёса";
            case Place.Armor: return "Броня";
            case Place.Cargo: return "Кузов  <size=18>— сколько биомассы везти без перегруза; сверх ёмкости грузовик тяжелеет и замедляется</size>";
            case Place.Fuel: return "Топливный бак  <size=18>— дальность поездки, заправка в ангаре</size>";
            case Place.Equipment: return "Оснащение  <size=18>— магнит сфер, «второе дыхание», ночное видение</size>";
            case Place.Engine: return "Двигатель  <size=18>— мощность и скорость, три ступени</size>";
            case Place.Skills: return "Умения  <size=18>— клавиши Z / V / G / B, перезарядка у каждого своя</size>";
            case Place.Optics: return "Оптика  <size=18>— дальность выбранного орудия, три уровня Mk</size>";
            case Place.Ammo: return "Боеприпасы  <size=18>— лента из 4 слотов на каждое орудие</size>";
            default: return "Грузовик  <size=18>— модели, привезённые на базу; вес решает, какое оружие встанет</size>";
        }
    }

    string PriceTag(Option o, Deal deal)
    {
        if (o.chassis != null) return game.baseController.IsTruckUnlocked(o.chassis.id) ? "есть" : "<color=#" + SovietUI.Hex(SovietUI.Muted) + ">не найден</color>";
        if (o.isTrailer)
        {
            if (IsCommitted(o)) return "куплен";
            int tp = o.trailer == HeavyTrailer ? TruckTrailers.HeavyPrice : WorldActions.TrailersPrice(Loadout.CommittedTrailerCount, o.trailer);
            return (Storage >= tp ? "" : "<color=#" + SovietUI.Hex(SovietUI.Danger) + ">") + tp + " био" + (Storage >= tp ? "" : "</color>");
        }
        if (o.isTrailerArmor)
        {
            if (IsCommitted(o)) return "максимум";
            int ap = TruckTrailers.ArmorPrice(Truck.Trailers.KindOf(o.trailer), Truck.Trailers.ArmorOf(o.trailer) + 1);
            return (Storage >= ap ? "" : "<color=#" + SovietUI.Hex(SovietUI.Danger) + ">") + ap + " био" + (Storage >= ap ? "" : "</color>");
        }
        if (o.isEngine)
        {
            if (IsCommitted(o)) return "куплено";
            int ep = o.engineStage < 0 ? EngineConfig.Engines[Truck.Engine.EngineIndex + 1].swapPrice : WorldActions.EngineStagesPrice(Truck.Engine.Stage, o.engineStage);
            return (Storage >= ep ? "" : "<color=#" + SovietUI.Hex(SovietUI.Danger) + ">") + ep + " био" + (Storage >= ep ? "" : "</color>");
        }
        if (o.isSkill)
        {
            int skillPrice = o.skill == SkillType.Repair ? SkillInfo.RepairPrice(Truck.Skills.RepairLevel + 1) : SkillInfo.Price(o.skill);
            return (Storage >= skillPrice ? "" : "<color=#" + SovietUI.Hex(SovietUI.Danger) + ">") + skillPrice + " био" + (Storage >= skillPrice ? "" : "</color>");
        }
        if (o.isOptics)
        {
            int lvl = OpticsLevel();
            if (lvl >= WeaponOptics.Tiers) return "Mk 3";
            int oc = WeaponOptics.Price(Loadout.GetWeapon(ammoMount), lvl + 1);
            return (Storage >= oc ? "" : "<color=#" + SovietUI.Hex(SovietUI.Danger) + ">") + oc + " био" + (Storage >= oc ? "" : "</color>");
        }
        if (o.isAmmo)
        {
            int cost = AmmoInfo.Price(o.ammo, Loadout.GetWeapon(ammoMount));
            int have = Truck.Ammo.OwnedSlots(Loadout.GetWeapon(ammoMount), o.ammo);
            if (have >= AmmoInfo.BeltSlots) return "все 4";
            return (Storage >= cost ? "" : "<color=#" + SovietUI.Hex(SovietUI.Danger) + ">") + cost + " био/слот" + (Storage >= cost ? "" : "</color>");
        }
        if (o.set >= 0 && Loadout.OwnsMountSet(o.set)) return "куплена";
        if (o.set < 0 && WeaponUnfit(o.part))
            return SovietUI.Rich.Mute(Truck.Weapons.TooBigFor(mount, o.part.weapon) ? "не по размеру" : $"{o.part.weapon.WeightKg / 1000f:0.#} т");
        if (o.part != null && IsEquipment(o.part.slot) && TierIndex(o.part) < TierIndex(Loadout.CommittedPart(o.part.slot)))
            return SovietUI.Rich.Mute("ниже");
        int price = o.set >= 0 ? Truck.Weapons.mountSets[o.set].price : WorldActions.PartCost(Loadout, o.part);
        if (o.set < 0 && o.part.slot == PartSlot.Weapon)
        {
            price = WorldActions.WeaponCost(Loadout, o.part, mount, out bool fromStorage, out _, out string fromTruck);
            if (fromStorage) return "на складе";
            if (fromTruck != null) return "на др. грузовике";
        }
        if (price <= 0) return "бесплатно";
        return (Storage >= price ? "" : "<color=#" + SovietUI.Hex(SovietUI.Danger) + ">") + price + " био" + (Storage >= price ? "" : "</color>");
    }

    // Installed optics Mk (0..3) of the weapon type on the Ammo page's mount.
    int OpticsLevel() => WeaponOptics.Level(Truck.State, Loadout.GetWeapon(ammoMount));

    // "Range now -> after the next tier" for the weapon on the Ammo page's mount.
    string OpticsSummary()
    {
        var gun = Loadout.GetWeapon(ammoMount);
        if (gun == null || gun.weapon == null) return "";
        int lvl = OpticsLevel();
        float baseRange = Truck.Stats.GetWeapon(gun.weapon, StatType.Range);
        string now = $"{baseRange * (1f + WeaponOptics.Bonus(gun.weapon, lvl)):0.#} м";
        if (lvl >= WeaponOptics.Tiers) return $"дальность {now} (+{Mathf.RoundToInt(WeaponOptics.Bonus(gun.weapon, lvl) * 100f)}%), максимум";
        float nb = WeaponOptics.Bonus(gun.weapon, lvl + 1);
        return $"дальность {now} → {baseRange * (1f + nb):0.#} м (+{Mathf.RoundToInt(nb * 100f)}%)";
    }

    string Summary(Option o)
    {
        if (o.chassis != null) return ChassisBonus(o.chassis);
        if (o.set >= 0) return $"креплений: {Truck.Weapons.mountSets[o.set].mounts.Length}, грузоподъёмность {TruckSpecs.Get(Loadout.CommittedChassis).PayloadKg / 1000f:0.#} т";
        if (o.isTrailer && o.trailer == HeavyTrailer)
            return $"двухосный, одно тяжёлое орудие до {TruckTrailers.HeavyPayloadKg / 1000f:0} т: БМ-13, БМ-21, ТОС-1А, «Ураган», «Смерч»; прочность {TruckTrailers.MaxHealthOf(TruckTrailers.Kind.Heavy, 0):0} + 50% здоровья грузовика";
        if (o.isTrailer) return (o.trailer == 0 ? "одно орудие до 1,5 т (и «Буря-6»), цепляется к грузовику" : "ещё одно орудие, цепляется к первому прицепу")
                                + $"; прочность {TruckTrailers.MaxHealthOf(TruckTrailers.Kind.Small, 0):0} + 50% здоровья грузовика";
        if (o.isTrailerArmor)
        {
            var trs = Truck.Trailers;
            if (o.trailer >= trs.Count) return "";
            int cur = trs.ArmorOf(o.trailer), next = Mathf.Min(cur + 1, TruckTrailers.MaxArmor);
            string plates = cur > 0 ? $"плиты {trs.ArmorHitsOf(o.trailer):0}/{trs.MaxArmorHitsOf(o.trailer)} ударов; " : "";
            return plates + $"ур. {next}: урон −{Mathf.RoundToInt((1f - TruckTrailers.ArmorDamageMult[next]) * 100f)}%, " +
                   $"плиты на {TruckTrailers.MaxArmorHits(trs.KindOf(o.trailer), next)} ударов, потом отваливаются";
        }
        if (o.isEngine) return EngineSummary(o);
        if (o.isSkill && o.skill == SkillType.Repair)
            return $"всегда доступно, клавиша {SkillInfo.KeyName(o.skill)}, {SkillInfo.RepairUseSeconds(Truck.Skills.RepairLevel):0} с работы, перезарядка {SkillInfo.RepairCooldown(Truck.Skills.RepairLevel):0} с";
        if (o.isSkill) return $"клавиша {SkillInfo.KeyName(o.skill)}, перезарядка {SkillInfo.BaseCooldown(o.skill) / 60f:0} мин";
        if (o.isOptics) return OpticsSummary();
        if (o.isAmmo) return $"куплено слотов: {Truck.Ammo.OwnedSlots(Loadout.GetWeapon(ammoMount), o.ammo)} из {AmmoInfo.BeltSlots}";
        var p = o.part;
        if (p.weapon != null)
        {
            var w = p.weapon;
            var stats = Truck.Stats;
            int volley = VolleyBarrels(w);
            string dmg = StatInfo.Format(StatType.Damage, stats.GetWeapon(w, StatType.Damage)) + (w.pellets > 1 ? " ×" + w.pellets : "") + (volley > 1 ? " ×" + volley : "");
            // One short line (the list row is two lines tall); reload and piercing are in the details panel.
            string dim = "<color=#" + SovietUI.Hex(SovietUI.Muted) + ">";
            string line = $"урон {dmg}  {dim}·</color>  {StatInfo.Format(StatType.FireRate, stats.GetWeapon(w, StatType.FireRate))}  {dim}·</color>  {StatInfo.Format(StatType.Range, stats.GetWeapon(w, StatType.Range))}";
            if (w.magazine > 0) line += $"  {dim}·</color>  обойма {w.magazine}";
            line += $"  {dim}·</color>  ≈{SustainedDps(w):0} ур/с";
            return GuidanceTag(w) + line;
        }
        if (p.slot == PartSlot.Fuel)
            return $"бак {Truck.Stats.Preview(StatType.FuelCapacity, TruckLoadout.SourceKey(PartSlot.Fuel), p.modifiers):0} л";
        if (p.slot == PartSlot.Wheels && p.modifiers.Length == 0) return p.tire.Summary();
        if (p.slot == PartSlot.Magnet) return $"радиус сбора био и опыта +{Mathf.RoundToInt(p.orbRadiusBonus * 100f)}%";
        if (p.slot == PartSlot.Revive) return $"переживает смертельный удар: {p.reviveCharges} {Charges(p.reviveCharges)} (разово)";
        if (p.slot == PartSlot.NightVision) return p.nvgLevel >= 2 ? "зелёно-синее изображение, 4 трубки, клавиша X" : "зелёное изображение, 1 трубка, клавиша X";
        if (p.slot == PartSlot.SkillAmp) return $"радиус льда, грома и огня +{Mathf.RoundToInt(p.skillRadiusBonus * 100f)}%";
        if (p.slot == PartSlot.Dozer)
        {
            // DOZER.md: front rams only.
            int dt = Mathf.Clamp(catalog.ForSlot(PartSlot.Dozer).IndexOf(p), 0, 3);
            if (dt <= 0) return "таран передом без бонусов";
            string s = $"таран передом: урон ×{TruckDozer.DamageMul[dt]:0.#}, с {Mathf.RoundToInt(TruckDozer.MinSpeed[dt] * 3.6f)} км/ч, грузовику −{Mathf.RoundToInt((1f - TruckDozer.SelfMul[dt]) * 100f)}%";
            if (dt >= 2) s += ", отбрасывает, шипы не ранят";
            if (p.modifiers.Length > 0) s += $", скорость {Mathf.RoundToInt(p.modifiers[0].value * 100f)}%";
            return s;
        }
        sb.Clear();
        if (p.slot == PartSlot.Armor && Truck.Armor != null)
        {
            // Breakable plates (ARMOR_PLATES.md): totals with the lower tiers, wear of the bought ones.
            int tier = Truck.Armor.TierOf(p);
            if (tier <= 0) return "без плит";
            if (Loadout.CommittedPart(PartSlot.Armor) == p)
                sb.Append("плиты ").Append(Mathf.CeilToInt(Truck.Armor.Hits)).Append('/').Append(Truck.Armor.MaxHits).Append(" ударов; ");
            sb.Append("урон −").Append(Mathf.RoundToInt(TruckArmor.ReductionOfTier(tier) * 100f)).Append("%, ")
              .Append(TruckArmor.MaxHitsOfTier(tier)).Append(" ударов");
            foreach (var mod in p.modifiers)
                sb.Append(", ").Append(StatInfo.Name(mod.stat)).Append(' ').Append(mod.kind == ModifierKind.Percent ? (mod.value > 0 ? "+" : "") + Mathf.RoundToInt(mod.value * 100f) + "%" : mod.value.ToString("0.#"));
            return sb.ToString();
        }
        if (TruckPart.Stacks(p.slot) && p.modifiers.Length > 0)
        {
            // Stacking tier: the increment it adds and the total with the lower tiers.
            var total = Loadout.StackedModifiers(p);
            foreach (var mod in p.modifiers)
            {
                if (mod.stat == StatType.Capacity || mod.stat == StatType.MaxHealth)
                {
                    if (sb.Length > 0) sb.Append(", ");
                    string add = mod.kind == ModifierKind.Percent ? (mod.value > 0 ? "+" : "") + Mathf.RoundToInt(mod.value * 100f) + "%" : "+" + mod.value.ToString("0.#");
                    sb.Append(StatInfo.Name(mod.stat)).Append(' ').Append(add).Append(" (всего ").Append(StatInfo.Format(mod.stat, Truck.Stats.Preview(mod.stat, TruckLoadout.SourceKey(p.slot), total))).Append(")");
                }
            }
            foreach (var mod in p.modifiers)
                if (mod.stat != StatType.Capacity && mod.stat != StatType.MaxHealth)
                    sb.Append(", ").Append(StatInfo.Name(mod.stat)).Append(' ').Append(mod.kind == ModifierKind.Percent ? (mod.value > 0 ? "+" : "") + Mathf.RoundToInt(mod.value * 100f) + "%" : mod.value.ToString("0.#"));
            sb.Append("; складывается с нижними");
            return sb.ToString();
        }
        foreach (var mod in p.modifiers)
        {
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(StatInfo.Name(mod.stat)).Append(' ');
            sb.Append(mod.kind == ModifierKind.Percent ? (mod.value > 0 ? "+" : "") + Mathf.RoundToInt(mod.value * 100f) + "%"
                    : mod.kind == ModifierKind.Flat ? (mod.value > 0 ? "+" : "") + mod.value.ToString("0.#") : "×" + mod.value.ToString("0.##"));
        }
        return sb.Length > 0 ? sb.ToString() : "стандарт";
    }

    // Rocket kind shown first in the list row: guided (homing / top attack) or unguided.
    static string GuidanceTag(WeaponDefinition w)
    {
        if (!w.rocket) return "";
        string tag = w.guidance == WeaponDefinition.Guidance.Homing ? "самонаведение"
                   : w.guidance == WeaponDefinition.Guidance.TopAttack ? "сверху" : "неуправляемая";
        return "<color=#" + SovietUI.Hex(w.guidance == WeaponDefinition.Guidance.None ? SovietUI.Muted : SovietUI.Amber) + ">" + tag + "</color> · ";
    }

    static string Charges(int n) => n == 1 ? "раз" : "раза";

    static string ChassisBonuses(TruckSpec s)
    {
        var b = new StringBuilder();
        void Add(string name, float v)
        {
            if (v == 0f) return;
            if (b.Length > 0) b.Append(", ");
            b.Append(name).Append(' ').Append(v > 0f ? "+" : "").Append(Mathf.RoundToInt(v * 100f)).Append('%');
        }
        Add("прочность", s.healthBonus);
        Add("урон от муравьёв", -s.antResist);
        Add("скорость", s.speedBonus);
        Add("кузов", s.capacityBonus);
        Add("сцепление", s.gripBonus);
        return b.ToString();
    }

    static string ChassisBonus(TruckSpec s)
    {
        return s.Layout + " " + (s.diesel ? "диз." : "бенз.") + " " + s.powerHp.ToString("0") + " л.с., " + (s.massKg / 1000f).ToString("0.#") + " т, " + s.DriveFormula;
    }

    // Stats of the truck (or of the selected mount's weapon): now → with the previewed option.
    string Details()
    {
        sb.Clear();
        var stats = Truck.Stats;
        if (place == Place.Skills) return SkillDetails();
        if (place == Place.Engine) return EngineDetails();
        if (place == Place.Trailers) return TrailerDetails();
        if (place == Place.Ammo) return AmmoDetails();
        if (place == Place.Optics) return OpticsDetails();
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
            sb.Append("<size=18><color=#").Append(SovietUI.Hex(SovietUI.Amber)).Append('>').Append(GunTitleLine(w)).Append("</color></size>\n");
            if (w.rocket) sb.Append("<size=18>").Append(w.guidance == WeaponDefinition.Guidance.Homing ? "Управляемые ракеты: самонаведение на цель"
                : w.guidance == WeaponDefinition.Guidance.TopAttack ? "Управляемые ракеты: заходят на цель сверху" : "Неуправляемые ракеты: летят по прямой").Append("</size>\n");
            if (w.magazine > 0) sb.Append($"<size=18>Обойма {Mathf.Max(w.magazine, Mathf.RoundToInt(w.magazine * Truck.Stats.MagazineFactor))}, перезарядка {w.reloadTime / Truck.Stats.ReloadSpeed:0.#} с</size>\n");
            sb.Append($"<size=18>Масса {w.WeightKg:0} кг (с {MinTruckName(w.WeightKg)}); загрузка {PayloadUsed():0} из {TruckSpecs.Get(Loadout.CommittedChassis).PayloadKg:0} кг</size>\n");
            if (w.splashRadius > 0f) sb.Append($"<size=18>Разрыв: {w.splashRadius:0.#} м</size>\n");
            if (w.HasFalloff) sb.Append($"<size=18>Урон {w.FalloffMin * 100f:0}% на {(w.falloffEnd > w.falloffStart ? w.falloffEnd : w.range):0} м</size>\n");
            if (w.piercingChance > 0f) sb.Append("<size=20>").Append(PierceTip(w)).Append("</size>\n");
            return sb.ToString();
        }
        sb.Append(previewing != null ? "Сравнение\n" : "Грузовик\n");
        PerformanceLines(previewing != null);
        foreach (var stat in TruckStatList)
            Line(stat, previewing != null ? before[(int)stat] : stats.Get(stat), stats.Get(stat), previewing != null);
        if (place == Place.Wheels) sb.Append('\n').Append(stats.Tire.Details());
        if (place == Place.Equipment) EquipmentDetails();
        if (place == Place.Chassis) TruckPassport(TruckSpecs.Get(Truck.Chassis != null ? Truck.Chassis.Current : null));
        if (place == Place.Platform || place == Place.Chassis)
        {
            var spec = TruckSpecs.Get(Truck.Chassis != null ? Truck.Chassis.Current : null);
            sb.Append($"<size=18>Креплений под оружие: {Truck.Weapons.TruckMountCount} из {spec.MaxMounts}, оружие {PayloadUsed():0}/{spec.PayloadKg:0} кг</size>\n");
        }
        if (previewing == null && place != Place.Chassis) sb.Append("\n<size=17><color=#" + SovietUI.Hex(SovietUI.Muted) + ">Выбери вариант в списке — он встанет на грузовик для просмотра.</color></size>");
        return sb.ToString();
    }

    // ---------- Equipment place ----------

    void EquipmentDetails()
    {
        var eco = game.economy;
        float radius = (eco != null ? eco.pickupRadius : 0f) * Truck.Stats.OrbPickupRadiusMultiplier;
        sb.Append("\n<size=19>Радиус сбора сфер: ").Append(radius.ToString("0.#")).Append(" м (гараж ×")
          .Append(Truck.Stats.OrbRadiusGarageMultiplier.ToString("0.##")).Append(", карты ×").Append(Truck.Stats.OrbRadiusCardMultiplier.ToString("0.##")).Append(")</size>\n");
        int max = Loadout.CommittedReviveCharges;
        sb.Append("<size=19>Второе дыхание: ").Append(max > 0 ? $"{max} {Charges(max)} за выезд" : "нет").Append("</size>\n");
        sb.Append("<size=17><color=#" + SovietUI.Hex(SovietUI.Muted) + ">Смертельный удар оставляет " + Mathf.RoundToInt(TruckHealth.reviveHealthShare * 100f) + "% прочности и "
          + Truck.Health.reviveInvulnSeconds.ToString("0.#") + " с неуязвимости. Заряд тратится при спасении и покупается заново.</color></size>\n");
        int nvg = Loadout.CommittedNvgLevel;
        sb.Append("<size=19>Ночное видение: ").Append(nvg >= 2 ? "II (4 трубки)" : nvg == 1 ? "I (1 трубка)" : "нет").Append("</size>\n");
    }

    // ---------- Truck passport (ENGINE_SPECS.md) ----------

    // Factory data of the truck on the stand (the previewed chassis while previewing) with the installed engine upgrades.
    void TruckPassport(TruckSpec spec)
    {
        sb.Append("<size=20><b>").Append(spec.name).Append("</b></size><size=17>");
        if (spec.year > 0) sb.Append("  выпуск с ").Append(spec.year).Append(" г.");
        sb.Append(", ").Append(spec.DriveFormula).Append(", ").Append(spec.gears).Append(spec.gears % 10 >= 2 && spec.gears % 10 <= 4 && (spec.gears % 100 < 12 || spec.gears % 100 > 14) ? " передачи" : " передач").Append("</size>\n");
        EngineLines(spec);
        sb.Append("<size=18>Масса ").Append((spec.massKg / 1000f).ToString("0.0#")).Append(" т, груз до ").Append(spec.PayloadKg.ToString("0")).Append(" кг</size>\n");
        string bonus = ChassisBonuses(spec);
        if (bonus.Length > 0) sb.Append("<size=18>Шасси: ").Append(bonus).Append("</size>\n");
    }

    // Engine name / layout / size, power and torque at their rpm, fuel use (full throttle and idle, real litres per hour) and
    // how long the tank lasts at full throttle in game minutes.
    void EngineLines(TruckSpec spec, bool withPower = true)
    {
        var eng = Truck.Engine;
        var boost = eng != null ? eng.Boost : EngineBoost.None;
        bool swapped = eng != null && eng.Swapped;
        int cyl = eng != null ? eng.Cylinders(spec) : spec.cylinders;
        bool vee = eng != null ? eng.Vee(spec) : spec.vee, diesel = eng != null ? eng.Diesel(spec) : spec.diesel;
        float disp = eng != null ? eng.Displacement(spec) : spec.displacementL;
        sb.Append("<size=18>Двигатель ").Append(swapped ? eng.Def.name : spec.engineName).Append(": ").Append(vee ? "V" + cyl : cyl + " цил. в ряд")
          .Append(", ").Append(diesel ? "дизель" : "бензин");
        if (disp > 0f) sb.Append(", ").Append(disp.ToString("0.0")).Append(" л");
        sb.Append("</size>\n");
        float hp = spec.powerHp * boost.torque;
        if (withPower)
        {
            sb.Append("<size=18>Мощность ").Append(hp.ToString("0")).Append(" л.с.");
            if (spec.ratedRpm > 0f && !swapped) sb.Append(" при ").Append(spec.ratedRpm.ToString("0")).Append(" об/мин");
            sb.Append("</size>\n");
        }
        if (spec.torqueNm > 0f)
        {
            sb.Append("<size=18>Крутящий момент ").Append((spec.torqueNm * boost.torque).ToString("0")).Append(" Н·м");
            if (!swapped) sb.Append(" при ").Append(spec.torqueRpm.ToString("0")).Append(" об/мин");
            sb.Append("</size>\n");
        }
        sb.Append("<size=17><color=#").Append(SovietUI.Hex(SovietUI.Muted)).Append('>').Append(EngineCharacter(spec, swapped, diesel)).Append("</color></size>\n");
        var fuel = Truck.Fuel;
        if (fuel != null)
        {
            float mult = Truck.Stats.FuelBurnMultiplier;
            float full = fuel.FullBurnOf(spec) * mult, idle = Mathf.Min(fuel.IdleBurnOf(spec, eng), fuel.FullBurnOf(spec) * 0.5f) * mult;
            float minutes = fuel.Capacity / Mathf.Max(0.001f, fuel.FullBurn * mult) / 60f;
            sb.Append("<size=18>Расход ").Append(full.ToString("0")).Append(" л/ч в полный газ, ").Append(idle.ToString("0.0")).Append(" л/ч на холостых</size>\n");
            sb.Append("<size=18>Бака ").Append(fuel.Capacity.ToString("0")).Append(" л хватит на ~").Append(minutes.ToString("0")).Append(" мин полного газа</size>\n");
        }
    }

    // One line of what the engine is like to drive, from where its torque sits (Drivetrain.CurveOf) and what it is.
    static string EngineCharacter(TruckSpec spec, bool swapped, bool diesel)
    {
        if (swapped) return "Огромный дизель: тянет с самого низа, на холостых ест больше всех.";
        float peak = spec.redlineRpm > 0f && spec.torqueRpm > 0f ? spec.torqueRpm / spec.redlineRpm : 0.5f;
        if (!spec.vee && !diesel) return "Старый нижнеклапанный мотор: тянет на малых оборотах, крутить его бесполезно, расход большой.";
        if (diesel) return spec.cylinders == 6 ? "Дизель: ровная тяга от холостых, экономичный; V6 с характерным неровным рокотом."
                                              : "Дизель: ровная тяга от холостых, экономичный, но большой объём ест топливо и на холостых.";
        return peak > 0.6f ? "Бензиновый V8: внизу слабоват, любит обороты, прожорлив." : "Бензиновый V8: тянет со средних оборотов, прожорлив.";
    }

    // ---------- Engine place ----------

    static string Pct(float v) => (v >= 0f ? "+" : "") + Mathf.RoundToInt(v * 100f) + "%";

    // The boost the option would give (stage i: the installed engine with i + 1 stages; swap: the next engine, stage 0).
    EngineBoost EngineAfter(Option o)
    {
        var eng = Truck.Engine;
        return o.engineStage < 0 ? EngineConfig.Boost(eng.EngineIndex + 1, 0) : EngineConfig.Boost(eng.EngineIndex, o.engineStage + 1);
    }

    string EngineSummary(Option o)
    {
        if (o.engineStage < 0)
        {
            var d = EngineConfig.Engines[Truck.Engine.EngineIndex + 1];
            return $"мощность {Pct(d.torque - 1f)}, скорость {Pct(d.speed - 1f)}, ступени заново";
        }
        var s = EngineConfig.Stages[o.engineStage];
        return s.speed > 0f ? $"мощность +{Mathf.RoundToInt(s.torque * 100f)}%, скорость +{Mathf.RoundToInt(s.speed * 100f)}%"
                            : $"мощность +{Mathf.RoundToInt(s.torque * 100f)}%";
    }

    // Top speed and 0-60 km/h of the truck as it stands (with the previewed option), from the drivetrain.
    void PerformanceLines(bool compare)
    {
        if (Truck.Car == null) return;
        var after = Truck.Car.EstimatePerformance();
        var now = compare ? beforePerf : after;
        string Accel(float s) => s < 0f ? "не набирает" : $"{s:0.0} с";
        int AccelBetter(float a, float b) => Mathf.Abs(a - b) < 0.05f ? 0 : (b < 0f ? -1 : a < 0f ? 1 : b < a ? 1 : -1);
        EngineLine("Макс. скорость", $"{now.topKmh:0} км/ч", $"{after.topKmh:0} км/ч", compare,
            Mathf.Abs(after.topKmh - now.topKmh) < 0.5f ? 0 : after.topKmh > now.topKmh ? 1 : -1);
        EngineLine("Разгон 0–60 км/ч", Accel(now.accel60), Accel(after.accel60), compare, AccelBetter(now.accel60, after.accel60));
    }

    void EngineLine(string name, string now, string after, bool compare, int better)
    {
        sb.Append("<size=19>").Append(name).Append(": ").Append(now);
        if (compare && after != now)
            sb.Append(" → <color=").Append(better > 0 ? "#90ff90" : better < 0 ? "#ff9090" : "#ffffff").Append('>').Append(after).Append("</color>");
        sb.Append("</size>\n");
    }

    // Engine place: the installed engine and, for the picked option, now → after (power, top speed, fuel burn, weight).
    string EngineDetails()
    {
        var eng = Truck.Engine;
        var now = eng.Boost;
        bool compare = previewing != null && previewing.isEngine && !IsCommitted(previewing);
        var after = compare ? EngineAfter(previewing) : now;
        float topNow = Truck.Car != null ? Truck.Car.EstimatePerformance().topKmh : Truck.Stats.TopSpeed * 3.6f;
        float topAfter = topNow / Mathf.Max(0.01f, now.speed) * after.speed;
        sb.Append("<size=21><b>").Append(eng.Def.name).Append("</b></size>  <size=17>ступень ").Append(eng.Stage).Append(" из ").Append(EngineConfig.StageCount).Append("</size>\n");
        EngineLines(TruckSpecs.Get(Truck.Chassis != null ? Truck.Chassis.Current : null), false);
        EngineLine("Мощность", $"{eng.Horsepower(now):0} л.с.", $"{eng.Horsepower(after):0} л.с.", compare, after.torque > now.torque ? 1 : after.torque < now.torque ? -1 : 0);
        EngineLine("Макс. скорость", $"{topNow:0} км/ч", $"{topAfter:0} км/ч", compare, after.speed > now.speed ? 1 : after.speed < now.speed ? -1 : 0);
        EngineLine("Расход топлива", $"{Mathf.RoundToInt(now.fuel * 100f)}%", $"{Mathf.RoundToInt(after.fuel * 100f)}%", compare, after.fuel > now.fuel ? -1 : after.fuel < now.fuel ? 1 : 0);
        EngineLine("Вес двигателя", $"+{now.mass:0} кг", $"+{after.mass:0} кг", compare, after.mass > now.mass ? -1 : after.mass < now.mass ? 1 : 0);
        if (previewing != null && previewing.isEngine && previewing.engineStage >= 0)
            sb.Append("<size=17>").Append(EngineConfig.Stages[previewing.engineStage].what).Append("</size>\n");
        if (previewing != null && previewing.isEngine && previewing.engineStage < 0)
            sb.Append("<size=17><color=#").Append(SovietUI.Hex(SovietUI.Danger)).Append(">Замена необратима: ступени старого двигателя пропадают, у нового они покупаются заново. Звук мотора станет гуще.</color></size>\n");
        else if (previewing == null)
            sb.Append("\n<size=17><color=#").Append(SovietUI.Hex(SovietUI.Muted)).Append(">Ступени покупаются по порядку и складываются. Двигатель пропадает вместе с грузовиком. Мощность и скорость показаны с картами уровня.</color></size>");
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
        sb.Append("<size=19>Прицеп нужен для ещё одного орудия на своём креплении. Малых прицепов можно два (второй за первым), тяжёлый — один, зато он везёт реактивную артиллерию. ");
        sb.Append("Муравьи грызут прицеп: если его разобьют, он пропадает вместе с орудием. На базе прицеп чинится вместе с грузовиком. Орудие ставится на крепление «Прицеп N» слева.</size>\n");
        sb.Append($"<size=18>Сейчас прицепов: {Loadout.CommittedTrailerCount}");
        if (tr.Count > 0) sb.Append($", масса {tr.TotalMass:0} кг");
        if (!Loadout.Previewing)
            for (int i = 0; i < tr.Count; i++)
                sb.Append($"\nПрицеп {i + 1}{(tr.KindOf(i) == TruckTrailers.Kind.Heavy ? " (тяжёлый)" : "")}: прочность {tr.HealthOf(i):0}/{tr.MaxHealthOf(i):0}, броня {tr.ArmorOf(i)}");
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
        if (s == SkillType.Repair)
        {
            int lv = skills.RepairLevel;
            sb.Append("<size=17><color=#").Append(SovietUI.Hex(SovietUI.Good)).Append(">Уровень ").Append(lv).Append(" из ").Append(SkillInfo.RepairMaxLevel)
              .Append(": работа ").Append(SkillInfo.RepairUseSeconds(lv).ToString("0")).Append(" с, перезарядка ").Append(SkillInfo.RepairCooldown(lv).ToString("0")).Append(" с");
            if (lv < SkillInfo.RepairMaxLevel)
                sb.Append(". Следующий: ").Append(SkillInfo.RepairUseSeconds(lv + 1).ToString("0")).Append(" с и ").Append(SkillInfo.RepairCooldown(lv + 1).ToString("0")).Append(" с");
            sb.Append("</color></size>\n");
        }
        else if (skills.Owns(s))
            sb.Append("<size=17><color=#").Append(SovietUI.Hex(SovietUI.Good)).Append(">Куплено. Перезарядка сейчас: ").Append(skills.Cooldown(s) > 0f ? skills.Cooldown(s).ToString("0") + " с" : "готово")
              .Append(" (всего ").Append(skills.CooldownTotal(s).ToString("0")).Append(" с)</color></size>\n");
        sb.Append("<size=16><color=#").Append(SovietUI.Hex(SovietUI.Muted)).Append(">Карточки: ");
        var cards = SkillInfo.Cards(s);
        for (int i = 0; i < cards.Length; i++) sb.Append(i > 0 ? ", " : "").Append(Cards.Title(cards[i]));
        sb.Append("</color></size>");
        return sb.ToString();
    }

    // Ammo place: what the picked (or hovered belt slot's) kind does, how many of its slots are bought, and how the belt works.
    string AmmoDetails()
    {
        var ammo = Truck.Ammo;
        var part = Loadout.GetWeapon(ammoMount);
        if (part == null) return "<size=19>На этом креплении нет оружия. Поставь орудие — у него появится своя лента.</size>";
        AmmoType shownKind = AmmoType.Standard;
        bool have = false;
        if (hoveredSlot >= 0) { shownKind = ammo.Effective(ammoMount, hoveredSlot); have = true; }
        else if (previewing != null && previewing.isAmmo) { shownKind = previewing.ammo; have = true; }
        if (have)
        {
            sb.Append("<size=21><b><color=#").Append(SovietUI.Hex(shownKind == AmmoType.Standard ? SovietUI.Muted : AmmoInfo.Tint(shownKind))).Append(">").Append(AmmoInfo.Name(shownKind)).Append("</color></b></size>\n");
            sb.Append("<size=18>").Append(AmmoInfo.Description(shownKind)).Append("</size>\n");
            if (shownKind != AmmoType.Standard)
            {
                int owned = ammo.OwnedSlots(part, shownKind);
                int onBelt = 0;
                for (int i = 0; i < AmmoInfo.BeltSlots; i++) if (ammo.Effective(ammoMount, i) == shownKind) onBelt++;
                sb.Append("<size=18>Куплено слотов для «").Append(part.displayName).Append("»: ").Append(owned).Append("/").Append(AmmoInfo.BeltSlots)
                  .Append(", на ленте: ").Append(onBelt).Append(" (").Append(onBelt * 25).Append("% выстрелов). Слот стоит ").Append(AmmoInfo.Price(shownKind, part)).Append(" био, цена не растёт.</size>\n");
            }
        }
        sb.Append("<size=17><color=#").Append(SovietUI.Hex(SovietUI.Muted)).Append(">Выстрелы идут по ленте 1→4 и по кругу, один слот на выстрел. Патроны не кончаются (счёта нет). ")
          .Append("Купленные слоты принадлежат типу орудия (сдвоенное делит с одинарным) и пропадают вместе с ним. Смена слотов бесплатна.</color></size>");
        return sb.ToString();
    }

    // Optics place: range tiers of the weapon on the picked mount.
    string OpticsDetails()
    {
        sb.Clear();
        var part = Loadout.GetWeapon(ammoMount);
        if (part == null || part.weapon == null) return "<size=19>На этом креплении нет оружия. Поставь орудие — для него можно купить оптику.</size>";
        {
            int lvl = OpticsLevel();
            sb.Append("<size=21><b>Оптика «").Append(part.displayName).Append("»</b></size>\n");
            sb.Append("<size=18>").Append(OpticsSummary()).Append(". Уровни Mk 1-3 не складываются: действует установленный. ");
            for (int t = 1; t <= WeaponOptics.Tiers; t++)
                sb.Append("Mk ").Append(t).Append(" +").Append(Mathf.RoundToInt(WeaponOptics.Bonus(part.weapon, t) * 100f)).Append("% за ").Append(WeaponOptics.Price(part, t)).Append(" био").Append(t < WeaponOptics.Tiers ? "; " : ".");
            sb.Append(" Уровень уже куплен: ").Append(lvl).Append(".</size>\n");
        
        }
        return sb.ToString();
    }

    float WeaponValue(WeaponDefinition w, StatType stat)
    {
        float v = Truck.Stats.GetWeapon(w, stat);
        return stat == StatType.Damage ? v * Mathf.Max(1, w.pellets) * VolleyBarrels(w) : v;
    }

    // Barrels of the model (muzzle nodes), cached; 1 when the model is missing.
    readonly Dictionary<WeaponDefinition, int> barrelCache = new Dictionary<WeaponDefinition, int>();
    // Damage per second of one mounted gun with no cards: all barrels, splash / pierce / falloff weights, magazine duty
    // and the coaxial PKTs (same weights as AnthillSystem.TruckDps, minus the owner's stats and ammo belt).
    float SustainedDps(WeaponDefinition w)
    {
        if (w == null) return 0f;
        int barrels = w.salvo ? Barrels(w) : 1;
        float rate = w.fireRate;
        float gun = w.damage * Mathf.Max(1, w.pellets) * barrels * rate;
        if (w.splashRadius > 0f) gun *= 1f + 0.35f * 0.75f * Mathf.Min(w.splashRadius, 8f);   // same as the Director: blast falloff
        gun *= 1f + w.piercingChance;
        if (w.pierceTargets > 1) gun *= 1f + 0.5f * w.pierceTargets;
        if (w.HasFalloff) gun *= 0.5f * (1f + w.FalloffMin);
        if (w.magazine > 0 && rate > 0f)
        {
            float burst = w.magazine / (barrels * rate);
            gun *= burst / (burst + Mathf.Max(0f, w.reloadTime));
        }
        if (w.coaxCount > 0 && w.coaxRate > 0f)
        {
            float burst = w.coaxMagazine / (w.coaxRate * w.coaxCount);
            gun += w.coaxDamage * w.coaxRate * w.coaxCount * burst / (burst + Mathf.Max(0f, w.coaxReload));
        }
        return gun;
    }

    int Barrels(WeaponDefinition w)
    {
        if (w == null || w.model == null) return 1;
        if (barrelCache.TryGetValue(w, out int n)) return n;
        n = 0;
        foreach (var t in w.model.GetComponentsInChildren<Transform>(true)) if (t.name.Contains("_Muzzle_")) n++;
        n = Mathf.Max(1, n);
        barrelCache[w] = n;
        return n;
    }
    // Projectiles per shot: all barrels of a salvo gun together, one for the rest.
    int VolleyBarrels(WeaponDefinition w) => w != null && w.salvo ? Barrels(w) : 1;

    // "23 мм · 4 ствола + 4 ПКТ" style line for the details header.
    string GunTitleLine(WeaponDefinition w)
    {
        string s = WeaponDefinition.SizeAdjective(w.Size) + " орудие";
        if (!w.rocket) s += $" · {w.CaliberMm:0.##} мм";
        int b = Barrels(w);
        if (b > 1) s += $" · стволов {b}";
        if (w.coaxCount > 0) s += $" + {w.coaxCount} ПКТ";
        return s;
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

    RectTransform beltRoot;
    Button beltPrev, beltNext;
    Text beltMountLabel, beltHint;
    readonly List<Button> beltSlotButtons = new List<Button>();
    readonly List<Text> beltSlotLabels = new List<Text>();
    readonly List<Image> beltSlotImages = new List<Image>();

    // Belt editor (ammo place): mount switcher, the four belt slots (click = next kind, right click = previous), a hint line.
    void BuildBeltPanel(Transform parent)
    {
        beltRoot = new GameObject("Belt", typeof(RectTransform)).GetComponent<RectTransform>();
        beltRoot.SetParent(parent, false);
        UIFactory.Place(beltRoot, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -58f - BeltPanelHeight), new Vector2(0f, -58f));
        beltPrev = SovietUI.FlatButton("BeltPrev", beltRoot, () => StepAmmoMount(-1), out var pl, 22);
        pl.text = "◄";
        UIFactory.Place((RectTransform)beltPrev.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, -46f), new Vector2(60f, 0f));
        beltNext = SovietUI.FlatButton("BeltNext", beltRoot, () => StepAmmoMount(1), out var nl, 22);
        nl.text = "►";
        UIFactory.Place((RectTransform)beltNext.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-60f, -46f), new Vector2(-10f, 0f));
        beltMountLabel = SovietUI.Body("Mount", beltRoot, 20, TextAnchor.MiddleCenter);
        UIFactory.Place(beltMountLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(68f, -46f), new Vector2(-68f, 0f));
        for (int i = 0; i < AmmoInfo.BeltSlots; i++)
        {
            int index = i;
            var b = SovietUI.FlatButton("Slot" + i, beltRoot, () => CycleBeltSlot(index, 1), out var dummy, 18);
            dummy.text = "";
            float w = 1f / AmmoInfo.BeltSlots;
            var rt = (RectTransform)b.transform;
            rt.anchorMin = new Vector2(i * w, 1f);
            rt.anchorMax = new Vector2((i + 1) * w, 1f);
            rt.offsetMin = new Vector2(i == 0 ? 10f : 4f, -142f);
            rt.offsetMax = new Vector2(i == AmmoInfo.BeltSlots - 1 ? -10f : -4f, -54f);
            var label = SovietUI.Body("Label", b.transform, 19, TextAnchor.MiddleCenter);
            UIFactory.Place(label.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));
            beltSlotButtons.Add(b);
            beltSlotLabels.Add(label);
            beltSlotImages.Add(b.GetComponent<Image>());
        }
        beltHint = SovietUI.Body("Hint", beltRoot, 16, TextAnchor.UpperLeft, SovietUI.Muted);
        UIFactory.Place(beltHint.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -176f), new Vector2(-14f, -146f));
        beltRoot.gameObject.SetActive(false);
    }

    void RefreshBelt()
    {
        var part = Loadout.GetWeapon(ammoMount);
        var ammo = Truck.Ammo;
        string who = Truck.Weapons.IsTrailerMount(ammoMount) ? $"Прицеп {Truck.Weapons.TrailerOfMount(ammoMount) + 1}" : $"Крепление {ammoMount + 1}";
        beltMountLabel.text = part != null ? $"{who}: <b>{part.displayName}</b>" : $"{who}: пусто";
        beltPrev.interactable = beltNext.interactable = Truck.Weapons.MountCount > 1;
        for (int i = 0; i < beltSlotButtons.Count; i++)
        {
            var t = part != null ? ammo.Effective(ammoMount, i) : AmmoType.Standard;
            bool special = t != AmmoType.Standard;
            beltSlotButtons[i].interactable = part != null;
            beltSlotImages[i].color = special ? Color.Lerp(Color.white, AmmoInfo.Tint(t), 0.6f) : Color.white;
            beltSlotLabels[i].text = $"<size=16>слот {i + 1}</size>\n<size=15><b>{AmmoInfo.Name(t)}</b></size>";
        }
        beltHint.text = "Клик по слоту — сменить тип (только купленные), ПКМ — назад. Ниже покупка слотов.";
    }

    void AddEquipment(PartSlot slot, string title, string note)
    {
        bool head = false;
        foreach (var p in catalog.ForSlot(slot))
        {
            if (p.isDefault) continue;
            if (!head) { options.Add(new Option { header = title, headerNote = note }); head = true; }
            options.Add(new Option { part = p });
        }
    }

    void BuildTabs(Transform parent)
    {
        for (int g = 0; g < Groups.Length; g++)
        {
            int group = g;
            var b = SovietUI.FlatButton("Group" + g, parent, () => Select(Groups[group][0], Groups[group][0] == Place.Mount ? mount : 0), out var label, SovietUI.Size.Row);
            label.text = GroupNames[g];
            UIFactory.Place((RectTransform)b.transform, new Vector2(g / 3f, 1f), new Vector2((g + 1) / 3f, 1f), new Vector2(3f, -(8f + TabRowH)), new Vector2(-3f, -8f));
            groupButtons.Add(b);
        }
        foreach (Place p in Enum.GetValues(typeof(Place)))
        {
            var pp = p;
            var b = SovietUI.FlatButton("Place_" + p, parent, () => Select(pp, pp == Place.Mount ? mount : pp == Place.Ammo || pp == Place.Optics ? ammoMount : 0), out var label, SovietUI.Size.Small);
            label.text = p == Place.Skills ? "Умения" : p == Place.Platform ? "Платформа" : p == Place.Wheels ? "Колёса" : p == Place.Armor ? "Броня" : p == Place.Cargo ? "Кузов" : p == Place.Fuel ? "Бак" : p == Place.Engine ? "Двигатель" : p == Place.Chassis ? "Грузовик" : p == Place.Ammo ? "Патроны" : p == Place.Optics ? "Оптика" : p == Place.Trailers ? "Прицепы" : p == Place.Equipment ? "Оснащение" : "Оружие";
            placeButtons.Add(b);
            placeLabels.Add(label);
        }
        for (int m = 0; m < 4 + TruckTrailers.Max; m++)
        {
            int index = m;
            var mb = SovietUI.FlatButton("Mount" + m, parent, () => Select(place == Place.Ammo || place == Place.Optics ? place : Place.Mount, index), out var ml, SovietUI.Size.Small);
            mountButtons.Add(mb);
            mountLabels.Add(ml);
        }
    }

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
        var exit = SovietUI.FlatButton("Exit", top.transform, () => CloseRequested?.Invoke(), out exitLabel, SovietUI.Size.Row);
        exitLabel.text = "Выехать (E / Esc)";
        UIFactory.Place((RectTransform)exit.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-260f, 12f), new Vector2(-20f, -12f));
        livesButton = SovietUI.FlatButton("Lives", top.transform, () => Select(Place.Equipment), out livesLabel, SovietUI.Size.Row);
        UIFactory.Place((RectTransform)livesButton.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-640f, 12f), new Vector2(-280f, -12f));
        livesButton.GetComponent<Image>().color = new Color(1f, 0.93f, 0.7f, 1f);

        // The base (repair, towers) is a big button of its own in the bottom-left corner, easy to find.
        var baseButton = SovietUI.FlatButton("Base", rootRt, () => BaseRequested?.Invoke(), out var baseLabel, SovietUI.Size.Sub);
        baseLabel.text = "БАЗА: ремонт, башни";
        baseButton.GetComponent<Image>().color = new Color(1f, 0.82f, 0.45f, 1f);
        baseButtonGo = baseButton.gameObject;
        UIFactory.Place((RectTransform)baseButton.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(20f, 20f), new Vector2(360f, 100f));

        // The slot machine lives here now: a shiny button above the base button to lure the player in.
        var slotButton = SovietUI.FlatButton("Slot", rootRt, () => SlotRequested?.Invoke(), out var slotLabel, SovietUI.Size.Sub);
        slotButton.GetComponent<Image>().color = new Color(1f, 0.78f, 0.15f, 1f);
        UIFactory.Place((RectTransform)slotButton.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(20f, 112f), new Vector2(360f, 212f));
        slotButton.gameObject.AddComponent<ShinyButton>().Init(slotLabel, SlotMachine.ButtonLabel);
        slotButtonGo = slotButton.gameObject;

        hint = SovietUI.Body("Hint", rootRt, 20, TextAnchor.LowerCenter);
        hint.text = "Мышь с зажатой кнопкой — вращать, колесо — масштаб. Метки на грузовике — что можно поменять. Клик по варианту — примерить, покупка — отдельной кнопкой";
        UIFactory.Place(hint.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(380f, 16f), new Vector2(-740f, 70f));

        // Right: options of the selected place, comparison and the buy button.
        var right = SovietUI.SidePanel("Right", rootRt);
        right.color = new Color(1f, 1f, 1f, 0.97f);
        UIFactory.Place(right.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-720f, 20f), new Vector2(-20f, -96f));
        rightRt = right.rectTransform;
        BuildTabs(right.transform);
        placeTitle = SovietUI.Label("Title", right.transform, 26, TextAnchor.MiddleLeft);
        float ry = -58f;
        for (int i = 0; i < 16; i++)
        {
            var row = new Row();
            int index = i;
            row.button = SovietUI.FlatButton("Option" + i, right.transform, () => { if (rows[index].option != null) Preview(rows[index].option); }, out var dummy, 18);
            dummy.text = "";
            row.bg = row.button.GetComponent<Image>();
            UIFactory.Place((RectTransform)row.button.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, ry - 58f), new Vector2(-34f, ry));
            row.name = SovietUI.Body("Name", row.button.transform, 20, TextAnchor.MiddleLeft);
            row.name.horizontalOverflow = HorizontalWrapMode.Wrap;
            row.name.verticalOverflow = VerticalWrapMode.Truncate;   // never spill into the next row
            UIFactory.Place(row.name.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 2f), new Vector2(-150f, -2f));
            row.tag = SovietUI.Body("Tag", row.button.transform, 18, TextAnchor.MiddleRight);
            UIFactory.Place(row.tag.rectTransform, Vector2.zero, Vector2.one, new Vector2(-150f, 0f), new Vector2(-12f, 0f));
            row.tag.rectTransform.anchorMin = new Vector2(1f, 0f);
            rows.Add(row);
            ry -= 62f;
        }

        // Scrollbar of the option list: a dark groove on the right edge with a plate handle (shown only when the list is longer than its rows).
        float listTop = -58f, listBottom = -58f - 9 * 62f + 4f;   // repositioned by UpdateScrollbar
        scrollTrack = UIFactory.Image("ScrollTrack", right.transform, new Color(0.03f, 0.04f, 0.02f, 0.75f));
        UIFactory.Place(scrollTrack.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, listBottom), new Vector2(-10f, listTop));
        scrollHandle = UIFactory.Image("Handle", scrollTrack.transform, SovietUI.Amber);
        scrollHandle.raycastTarget = false;
        scrollTrack.gameObject.SetActive(false);

        BuildBeltPanel(right.transform);

        var detailBg = SovietUI.Inset("Details", right.transform);
        detailBox = detailBg.rectTransform;
        UIFactory.Place(detailBg.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(10f, 70f), new Vector2(-10f, DetailsTop));
        details = SovietUI.Body("Text", detailBg.transform, 22, TextAnchor.UpperLeft);
        UIFactory.Place(details.rectTransform, Vector2.zero, Vector2.one, new Vector2(12f, 8f), new Vector2(-12f, -8f));

        buyButton = SovietUI.FlatButton("Buy", right.transform, Buy, out buyLabel, 20);
        buyButton.GetComponent<Image>().color = new Color(0.7f, 1f, 0.7f, 1f);
        UIFactory.Place((RectTransform)buyButton.transform, new Vector2(0f, 0f), new Vector2(0.62f, 0f), new Vector2(10f, 12f), new Vector2(-5f, 60f));
        cancelButton = SovietUI.FlatButton("Cancel", right.transform, () => { CancelPreview(); Refresh(); }, out var cancelLabel, 20);
        cancelLabel.text = "Отмена";
        UIFactory.Place((RectTransform)cancelButton.transform, new Vector2(0.62f, 0f), new Vector2(1f, 0f), new Vector2(5f, 12f), new Vector2(-10f, 60f));
        removeButton = SovietUI.FlatButton("Remove", right.transform, Remove, out var removeLabel, 17);
        removeLabel.text = "Снять оружие";
        removeButton.gameObject.SetActive(false);
    }
}
