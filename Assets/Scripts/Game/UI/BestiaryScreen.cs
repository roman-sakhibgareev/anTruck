using UnityEngine;
using UnityEngine.UI;

// The bestiary page (main menu and pause menu): four tabs of cards with 3D portraits,
// only entries the player has met (Bestiary.cs). Portraits: BestiaryPortraits.cs.
public class BestiaryScreen
{
    readonly GameObject root;
    readonly RectTransform content;
    readonly Text empty;
    readonly ScrollRect scroll;
    readonly Image[] tabImages = new Image[4];
    readonly System.Func<AntRoleType, AntRole> roleGet;
    readonly AnthillSettings Hills;
    int tab;

    static readonly string[] TabNames = { "Муравьи", "Свойства", "Эволюция", "Муравейники" };

    public bool IsOpen => root != null && root.activeSelf;

    public BestiaryScreen(Transform canvas, System.Func<AntRoleType, AntRole> roleGet, System.Func<AnthillSettings> hills)
    {
        this.roleGet = roleGet;
        Hills = hills?.Invoke();
        var bg = UIFactory.Image("BestiaryMenu", canvas, SovietUI.Dim);
        UIFactory.Stretch(bg.rectTransform);
        root = bg.gameObject;
        var plate = SovietUI.LargePanel("Plate", bg.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1160f, 900f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 404f), new Vector2(620f, 84f));
        var title = SovietUI.Label("Title", banner.transform, SovietUI.Size.Big, TextAnchor.MiddleCenter);
        title.text = "БЕСТИАРИЙ";
        UIFactory.Stretch(title.rectTransform);
        var t = plate.transform;

        for (int i = 0; i < 4; i++)
        {
            int index = i;
            var b = SovietUI.Button("Tab" + i, t, () => Select(index), out var label, SovietUI.Size.Sub, false);
            label.text = TabNames[i];
            UIFactory.PlaceCentered((RectTransform)b.transform, new Vector2(0.5f, 0.5f), new Vector2(-420f + i * 280f, 312f), new Vector2(262f, 62f));
            tabImages[i] = b.GetComponent<Image>();
        }

        var back = SovietUI.Inset("Back", t);
        UIFactory.PlaceCentered(back.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(1040f, 580f));
        var viewImg = UIFactory.Image("View", t, new Color(0f, 0f, 0f, 0f));
        viewImg.gameObject.AddComponent<RectMask2D>();
        var view = viewImg.rectTransform;
        UIFactory.PlaceCentered(view, new Vector2(0.5f, 0.5f), new Vector2(-8f, -20f), new Vector2(990f, 560f));

        var rows = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
        rows.SetParent(view, false);
        rows.anchorMin = new Vector2(0f, 1f);
        rows.anchorMax = new Vector2(1f, 1f);
        rows.pivot = new Vector2(0.5f, 1f);
        rows.sizeDelta = Vector2.zero;
        rows.anchoredPosition = Vector2.zero;
        var vlg = rows.gameObject.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 12f;
        vlg.padding = new RectOffset(4, 4, 4, 28);
        vlg.childControlWidth = vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        rows.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        content = rows;

        scroll = viewImg.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.content = rows;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;

        var bar = UIFactory.Image("Bar", t, new Color(0f, 0f, 0f, 0.6f));
        UIFactory.PlaceCentered(bar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(512f, -20f), new Vector2(14f, 560f));
        var area = new GameObject("Area", typeof(RectTransform)).GetComponent<RectTransform>();
        area.SetParent(bar.transform, false);
        UIFactory.Stretch(area);
        var handle = UIFactory.Image("Handle", area, SovietUI.Amber);
        UIFactory.Stretch(handle.rectTransform);
        var sb = bar.gameObject.AddComponent<Scrollbar>();
        sb.handleRect = handle.rectTransform;
        sb.targetGraphic = handle;
        sb.direction = Scrollbar.Direction.BottomToTop;
        scroll.verticalScrollbar = sb;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        empty = SovietUI.Label("Empty", t, SovietUI.Size.Row, TextAnchor.MiddleCenter, false);
        empty.horizontalOverflow = HorizontalWrapMode.Wrap;
        UIFactory.PlaceCentered(empty.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(900f, 200f));

        var close = SovietUI.Button("Close", t, Hide, out var cLabel, SovietUI.Size.Sub, false);
        cLabel.text = "Назад";
        UIFactory.PlaceCentered((RectTransform)close.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -390f), new Vector2(420f, 70f));
        SovietUI.Ants(t, 6);
        root.SetActive(false);
    }

    public void Show()
    {
        Select(tab);
        root.SetActive(true);
    }

    public void Hide() { if (root != null) root.SetActive(false); }

    void Select(int index)
    {
        tab = index;
        for (int i = 0; i < 4; i++) tabImages[i].color = i == index ? Color.white : new Color(0.62f, 0.62f, 0.62f);
        for (int i = content.childCount - 1; i >= 0; i--) Object.DestroyImmediate(content.GetChild(i).gameObject);
        if (index == 0) Ants(); else if (index == 1) Affixes(); else if (index == 2) EvolutionCards(); else HillCards();
        empty.text = content.childCount == 0 ? SovietUI.Rich.Mute(NothingYet[index]) : "";
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        scroll.verticalNormalizedPosition = 1f;
    }

    static readonly string[] NothingYet =
    {
        "Вы ещё не встретили ни одного муравья.\nЗапись появится, когда увидите его в игре.",
        "Вы ещё не встречали муравьёв с особыми свойствами.",
        "Вы ещё не видели эволюцию муравьёв.\nОна начнётся, когда вы перебьёте достаточно муравьёв.",
        "Вы ещё не видели муравейников.",
    };

    // ---- card building ----

    void Intro(string text)
    {
        var t = SovietUI.Body("Intro", content, SovietUI.Size.Body, TextAnchor.UpperLeft, SovietUI.Muted);
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.text = text;
        t.gameObject.AddComponent<LayoutElement>().minHeight = 30f;
    }


    // A card: framed portrait (or a colour bar when there is no model) on the left, name / text / stats on the right.
    void Card(Texture portrait, Color accent, string title, string desc, string stats)
    {
        var card = SovietUI.Inset("Card", content);
        card.gameObject.AddComponent<LayoutElement>().minHeight = 150f;
        var h = card.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.padding = new RectOffset(10, 14, 10, 10);
        h.spacing = 16f;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;
        h.childAlignment = TextAnchor.MiddleLeft;

        var slot = UIFactory.Image("Slot", card.transform, new Color(0.30f, 0.34f, 0.26f, 0.95f));
        slot.raycastTarget = false;
        var slotLe = slot.gameObject.AddComponent<LayoutElement>();
        slotLe.minWidth = slotLe.preferredWidth = portrait != null ? 150f : 14f;
        slotLe.minHeight = slotLe.preferredHeight = 130f;
        if (portrait != null)
        {
            var raw = new GameObject("Portrait", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            raw.transform.SetParent(slot.transform, false);
            raw.texture = portrait;
            raw.raycastTarget = false;
            UIFactory.Place(raw.rectTransform, Vector2.zero, Vector2.one, new Vector2(4f, 4f), new Vector2(-4f, -4f));
            var edge = UIFactory.Image("Edge", slot.transform, new Color(accent.r, accent.g, accent.b, 0.9f));
            edge.raycastTarget = false;
            UIFactory.Place(edge.rectTransform, Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 5f));
        }
        else slot.color = accent;

        var col = new GameObject("Col", typeof(RectTransform)).GetComponent<RectTransform>();
        col.SetParent(card.transform, false);
        var v = col.gameObject.AddComponent<VerticalLayoutGroup>();
        v.spacing = 6f;
        v.childControlWidth = v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
        col.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

        var name = SovietUI.Label("Name", col, SovietUI.Size.Sub, TextAnchor.UpperLeft, true, SovietUI.Amber);
        name.horizontalOverflow = HorizontalWrapMode.Wrap;
        name.text = title;
        if (!string.IsNullOrEmpty(desc))
        {
            var d = SovietUI.Body("Desc", col, SovietUI.Size.Body, TextAnchor.UpperLeft);
            d.horizontalOverflow = HorizontalWrapMode.Wrap;
            d.supportRichText = true;
            d.text = desc;
        }
        if (!string.IsNullOrEmpty(stats))
        {
            var st = SovietUI.Body("Stats", col, SovietUI.Size.Body, TextAnchor.UpperLeft, SovietUI.Muted);
            st.horizontalOverflow = HorizontalWrapMode.Wrap;
            st.supportRichText = true;
            st.text = stats;
        }
    }

    static readonly string[] AntInfo =
    {
        /*Worker*/ "Таскает еду в муравейник, чинит и строит. Не дерётся: заметив грузовик, бежит в убежище, если до него можно добраться.",
        /*Soldier*/ "Охраняет муравейник, ходит в набеги на базу и бросается на грузовик.",
        /*Queen*/ "Живёт в муравейнике и откладывает муравьёв. Раненая убегает, оставляя кровавый след, и основывает новое гнездо. Её смерть стоит как десять убийств.",
        /*Hopper*/ "Прыгает на грузовик издалека: перед посадкой на земле виден круг тени.",
        /*Giant*/ "Огромный, в десять раз живучее обычных. Топчет всё на пути; при ранениях теряет куски панциря. Приходит от своего улья.",
        /*Titan*/ "Ещё больше громилы.",
        /*Horror*/ "Самый крупный из гигантов.",
        /*Exploder*/ "Бежит к грузовику и взрывается рядом с ним. Лучше убрать издалека.",
        /*Leafcutter*/ "Подбегает к кузову, крадёт груз и тащит его в муравейник. Убейте — груз вернётся.",
        /*Burrower*/ "Ныряет под землю и всплывает рядом с грузовиком.",
        /*Spitter*/ "Плюётся кислотой издалека; на земле остаются лужи кислоты.",
        /*Shield*/ "Несёт щит, закрывающий соседей: подвижная стена. Обходите его или бейте сбоку.",
        /*Light*/ "Быстрее и слабее обычного солдата. Таких около восьми из десяти солдат.",
    };

    void Ants()
    {
        for (int i = 0; i < AntRole.Count; i++)
        {
            var type = (AntRoleType)i;
            if (!Bestiary.SeenRole(type)) continue;
            var role = roleGet(type);
            string name = role != null && !string.IsNullOrEmpty(role.displayName) ? role.displayName : type.ToString();
            string stats = null;
            if (role != null)
            {
                float speed = role.runSpeed > 0f ? role.runSpeed : role.walkSpeed;
                stats = $"здоровье {role.health:0}   укус {role.damageToUnits:0}";
                if (speed > 0f) stats += $"   скорость {speed:0.#} м/с";
            }
            var tex = role != null ? BestiaryPortraits.Get("role" + i, role.prefab) : null;
            Card(tex, SovietUI.Amber, name, AntInfo[Mathf.Min(i, AntInfo.Length - 1)], stats);
        }
    }

    void Affixes()
    {
        bool any = false;
        foreach (var a in Elites.All)
        {
            if (!Bestiary.SeenAffix(a)) continue;
            if (!any) { Intro("Элитные муравьи несут одно или несколько свойств. Над ними горят значки свойств."); any = true; }
            Card(null, Elites.AffixColor(a), Elites.Title(a), Elites.Hint(a), null);
        }
    }

    void EvolutionCards()
    {
        int max = Bestiary.MaxTier;
        if (max <= 0) return;
        Intro("Чем больше муравьёв вы убиваете (и муравейников разрушаете), тем сильнее становятся все остальные. Эволюционировавшие муравьи сохраняют свой вид, но получают полосы цвета ступени.");
        for (int i = 1; i <= Mathf.Min(max, Evolution.MaxTier); i++)
        {
            string stats = $"здоровье x{Evolution.hpMultiplier[i]:0.#}   урон x{Evolution.damageMultiplier[i]:0.#}   скорость x{Evolution.speedMultiplier[i]:0.#}   награда x{Evolution.rewardMultiplier[i]:0.#}";
            string desc = $"Наступает после {Evolution.killsForTier[i]} убийств, либо после {Evolution.mixedKills[i]} убийств и {Evolution.mixedHills[i]} разрушенных муравейников.";
            Card(null, Evolution.tints[i], Evolution.names[i].ToUpper(), desc, stats);
        }
    }

    void HillCards()
    {
        bool anyHill = false;
        for (int lvl = 1; lvl <= 9; lvl++)
        {
            if (!Bestiary.SeenHill(lvl)) continue;
            if (!anyHill)
            {
                Intro("Муравейник растёт, пока его муравьи носят еду. Из него выходят строители и солдаты, а в глубине сидит королева. Чем он выше уровнем, тем крепче и тем больше в нём муравьёв.");
                anyHill = true;
            }
            string stats = null;
            Texture tex = null;
            if (Hills != null)
            {
                var l = Hills.GetLevel(lvl);
                float diameter = l.diameter * (l.modelScale > 0f ? l.modelScale : 1f);
                stats = $"диаметр около {diameter:0} м   прочность {l.health:0}   до {l.workerCap} строителей и {l.soldierCap} солдат";
                tex = BestiaryPortraits.Get("hill" + lvl, l.prefab, l.modelScale);
            }
            Card(tex, SovietUI.Amber, $"Муравейник, уровень {lvl}", null, stats);
        }
        for (int v = 0; v < 20; v++)
        {
            if (!Bestiary.SeenHive(v)) continue;
            Texture tex = null;
            if (Hills != null && Hills.hiveModels != null && v < Hills.hiveModels.Length)
                tex = BestiaryPortraits.Get("hive" + v, Hills.hiveModels[v].prefab);
            Card(tex, new Color(0.75f, 0.25f, 0.2f), $"Мега-улей, вид {v + 1}",
                "Эволюционировавший муравейник. Не растёт, зато рожает гигантов и ходит в набеги вместе с ними.", null);
        }
    }
}
