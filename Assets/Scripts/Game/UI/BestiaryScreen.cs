using System.Text;
using UnityEngine;
using UnityEngine.UI;

// The bestiary page (main menu and pause menu): four tabs, only entries the player has met (Bestiary.cs).
public class BestiaryScreen
{
    readonly GameObject root;
    readonly Text body, empty;
    readonly ScrollRect scroll;
    readonly Image[] tabImages = new Image[4];
    readonly System.Func<AntRoleType, string> roleName;
    readonly AnthillSettings Hills;
    int tab;

    static readonly string[] TabNames = { "Муравьи", "Свойства", "Эволюция", "Муравейники" };

    public bool IsOpen => root != null && root.activeSelf;

    public BestiaryScreen(Transform canvas, System.Func<AntRoleType, string> roleName, System.Func<AnthillSettings> hills)
    {
        this.roleName = roleName;
        Hills = hills?.Invoke();
        var bg = UIFactory.Image("BestiaryMenu", canvas, SovietUI.Dim);
        UIFactory.Stretch(bg.rectTransform);
        root = bg.gameObject;
        var plate = SovietUI.LargePanel("Plate", bg.transform);
        UIFactory.PlaceCentered(plate.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1160f, 900f));
        var banner = SovietUI.RedPlate("Banner", plate.transform);
        UIFactory.PlaceCentered(banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 390f), new Vector2(620f, 84f));
        var title = SovietUI.Label("Title", banner.transform, SovietUI.Size.Big, TextAnchor.MiddleCenter);
        title.text = "БЕСТИАРИЙ";
        UIFactory.Stretch(title.rectTransform);
        var t = plate.transform;

        for (int i = 0; i < 4; i++)
        {
            int index = i;
            var b = SovietUI.Button("Tab" + i, t, () => Select(index), out var label, SovietUI.Size.Sub, false);
            label.text = TabNames[i];
            UIFactory.PlaceCentered((RectTransform)b.transform, new Vector2(0.5f, 0.5f), new Vector2(-420f + i * 280f, 318f), new Vector2(262f, 62f));
            tabImages[i] = b.GetComponent<Image>();
        }

        var back = SovietUI.Inset("Back", t);
        UIFactory.PlaceCentered(back.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -20f), new Vector2(1040f, 580f));
        var viewImg = UIFactory.Image("View", t, new Color(0f, 0f, 0f, 0f));
        viewImg.gameObject.AddComponent<RectMask2D>();
        var view = viewImg.rectTransform;
        UIFactory.PlaceCentered(view, new Vector2(0.5f, 0.5f), new Vector2(-8f, -20f), new Vector2(990f, 560f));
        body = SovietUI.Body("Text", view, SovietUI.Size.Body, TextAnchor.UpperLeft);
        body.supportRichText = true;
        body.horizontalOverflow = HorizontalWrapMode.Wrap;
        body.verticalOverflow = VerticalWrapMode.Overflow;
        var rows = body.rectTransform;
        rows.anchorMin = new Vector2(0f, 1f);
        rows.anchorMax = new Vector2(1f, 1f);
        rows.pivot = new Vector2(0.5f, 1f);
        rows.sizeDelta = Vector2.zero;
        rows.anchoredPosition = Vector2.zero;
        body.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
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
        string text = index == 0 ? Ants() : index == 1 ? Affixes() : index == 2 ? EvolutionText() : HillsText();
        body.text = text;
        empty.text = text.Length == 0 ? SovietUI.Rich.Mute(NothingYet[index]) : "";
        scroll.verticalNormalizedPosition = 1f;
    }

    static readonly string[] NothingYet =
    {
        "Вы ещё не встретили ни одного муравья.\nЗапись появится, когда увидите его в игре.",
        "Вы ещё не встречали муравьёв с особыми свойствами.",
        "Вы ещё не видели эволюцию муравьёв.\nОна начнётся, когда вы перебьёте достаточно муравьёв.",
        "Вы ещё не видели муравейников.",
    };

    static string Head(string s) => SovietUI.Rich.Hi(s);
    static string Col(Color c, string s) => "<color=#" + SovietUI.Hex(c) + ">" + s + "</color>";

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

    string Ants()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < AntRole.Count; i++)
        {
            var r = (AntRoleType)i;
            if (!Bestiary.SeenRole(r)) continue;
            sb.Append(Head(roleName(r))).Append('\n').Append(AntInfo[Mathf.Min(i, AntInfo.Length - 1)]).Append("\n\n");
        }
        return sb.ToString();
    }

    string Affixes()
    {
        var sb = new StringBuilder();
        bool any = false;
        foreach (var a in Elites.All)
        {
            if (!Bestiary.SeenAffix(a)) continue;
            if (!any)
            {
                sb.Append("Элитные муравьи несут одно или несколько свойств. Над ними горят значки свойств.\n\n");
                any = true;
            }
            sb.Append(Col(Elites.AffixColor(a), Elites.Title(a))).Append(" — ").Append(Elites.Hint(a)).Append("\n\n");
        }
        return sb.ToString();
    }

    string EvolutionText()
    {
        int max = Bestiary.MaxTier;
        if (max <= 0) return "";
        var sb = new StringBuilder();
        sb.Append("Чем больше муравьёв вы убиваете (и муравейников разрушаете), тем сильнее становятся все остальные. Эволюционировавшие муравьи сохраняют свой вид, но получают полосы цвета ступени.\n\n");
        for (int i = 1; i <= Mathf.Min(max, Evolution.MaxTier); i++)
        {
            var c = Evolution.tints[i];
            sb.Append(Col(c, Evolution.names[i].ToUpper())).Append('\n');
            sb.Append($"здоровье x{Evolution.hpMultiplier[i]:0.#}, урон x{Evolution.damageMultiplier[i]:0.#}, скорость x{Evolution.speedMultiplier[i]:0.#}, награда x{Evolution.rewardMultiplier[i]:0.#}\n");
            sb.Append($"наступает после {Evolution.killsForTier[i]} убийств, либо после {Evolution.mixedKills[i]} убийств и {Evolution.mixedHills[i]} разрушенных муравейников\n\n");
        }
        return sb.ToString();
    }

    string HillsText()
    {
        var sb = new StringBuilder();
        bool anyHill = false;
        for (int lvl = 1; lvl <= 9; lvl++)
        {
            if (!Bestiary.SeenHill(lvl)) continue;
            if (!anyHill)
            {
                sb.Append("Муравейник растёт, пока его муравьи носят еду. Из него выходят строители и солдаты, а в глубине сидит королева. Чем он выше уровнем, тем крепче и тем больше в нём муравьёв.\n\n");
                anyHill = true;
            }
            sb.Append(Head($"Муравейник, уровень {lvl}")).Append('\n');
            if (Hills != null)
            {
                var l = Hills.GetLevel(lvl);
                float diameter = l.diameter * (l.modelScale > 0f ? l.modelScale : 1f);
                sb.Append($"диаметр около {diameter:0} м, прочность {l.health:0}, до {l.workerCap} строителей и {l.soldierCap} солдат\n");
            }
            sb.Append('\n');
        }
        for (int v = 0; v < 20; v++)
        {
            if (!Bestiary.SeenHive(v)) continue;
            sb.Append(Head($"Мега-улей, вид {v + 1}")).Append('\n');
            sb.Append("Эволюционировавший муравейник. Не растёт, зато рожает гигантов и ходит в набеги вместе с ними.\n\n");
        }
        return sb.ToString();
    }
}
