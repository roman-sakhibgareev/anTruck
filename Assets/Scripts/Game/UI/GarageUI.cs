using System.Text;
using UnityEngine;
using UnityEngine.UI;

// The garage, opened with E inside the hangar. Every truck upgrade (weapons, platforms, wheels,
// armor, bed, chassis) is done in the 3D view (GarageView: preview first, then buy). This class
// opens / closes it and owns the base window ("База" button): repair and restore walls, gate,
// towers and the garage building (price per health point; not while ants are inside) and the tower upgrade. The
// game keeps running while the garage is open (the truck just stands still).
public class GarageUI : MonoBehaviour
{
    public GameManager game;
    public BaseController baseController;
    public PartCatalog catalog;

    TruckEntity Truck => game.LocalTruck;

    GarageView view;
    GameObject baseWindow;
    Text baseHeader;

    class BaseRow
    {
        public StructureKind kind;
        public Text status;
        public Button repair, rebuild;
        public Text repairLabel, rebuildLabel;
    }
    readonly System.Collections.Generic.List<BaseRow> baseRows = new System.Collections.Generic.List<BaseRow>();
    Text baseWarning, towerText, upgradeLabel, wallText, wallUpgradeLabel;
    Button upgradeButton, wallUpgradeButton;
    readonly StringBuilder sb = new StringBuilder();

    public bool IsOpen => view != null && view.IsOpen;
    public bool BaseWindowOpen => baseWindow != null && baseWindow.activeSelf;
    public GarageView View => view;

    void Awake()
    {
        view = gameObject.AddComponent<GarageView>();
        view.game = game;
        view.catalog = catalog;
        view.BaseRequested = () => { view.CancelPreview(); baseWindow.SetActive(!baseWindow.activeSelf); };
        view.CloseRequested = Close;
        BuildBaseWindow();
        baseWindow.SetActive(false);
    }

    // Opening / closing with E arrives as the truck's Interact action (GameManager).
    void Update()
    {
        if (!IsOpen) return;
        if (!Truck.InGarage) Close();
        else if (BaseWindowOpen) RefreshBase();
    }

    public void Open()
    {
        if (IsOpen) return;
        view.cameraFollow = Camera.main != null ? Camera.main.GetComponent<CameraFollow>() : null;
        view.Open();
        game.SetDrivingEnabled(false);
    }

    public void Close()
    {
        baseWindow.SetActive(false);
        if (!IsOpen) return;
        view.Close();
        game.SetDrivingEnabled(true);
    }

    // Esc: the base window first, then the garage.
    public void Back()
    {
        if (BaseWindowOpen) baseWindow.SetActive(false);
        else Close();
    }

    // Undoes a garage preview (before saves: only bought parts are ever saved).
    public void CancelPreview()
    {
        if (view != null) view.CancelPreview();
    }

    // ---------- Base window ----------

    static string KindName(StructureKind kind)
    {
        switch (kind)
        {
            case StructureKind.Wall: return "Стены";
            case StructureKind.Gate: return "Ворота";
            case StructureKind.Tower: return "Башни";
            default: return "Гараж";
        }
    }

    void RefreshBase()
    {
        var defense = baseController.defense;
        if (defense == null) return;
        int storage = baseController.Storage;
        baseHeader.text = $"БАЗА     Склад: {storage} био";
        baseWarning.text = "Ремонт — за биомассу со склада";
        foreach (var row in baseRows)
        {
            int hp = defense.TotalHealth(row.kind, out float max);
            int repairCost = defense.RepairCost(row.kind, out float missing, out int damaged);
            int rebuildCost = defense.RebuildCost(row.kind, out int destroyed);
            row.status.text = $"{KindName(row.kind)}\n<size=18>прочность {hp} / {Mathf.RoundToInt(max)}" +
                              (destroyed > 0 ? ", <color=#" + SovietUI.Hex(SovietUI.Danger) + $">разрушено: {destroyed}</color>" : "") + "</size>";
            row.repair.interactable = damaged > 0 && storage >= repairCost;
            row.repairLabel.text = damaged > 0 ? $"Починить {Mathf.RoundToInt(missing)} HP — {repairCost} био" : "Целы";
            row.rebuild.interactable = destroyed > 0 && storage >= rebuildCost;
            row.rebuildLabel.text = destroyed > 0 ? $"Восстановить ({destroyed}) — {rebuildCost} био" : "Нечего восстанавливать";
        }

        // Walls tier (perimeter segments + gate).
        int wt = defense.WallTier, wmax = defense.MaxWallTier;
        bool wallMaxed = wt >= wmax;
        var cur = defense.WallTierDef(wt);
        sb.Clear();
        sb.Append($"Стены: уровень {wt} / {wmax} — {(wt >= 2 ? "усиленный бетон" : "обычные")}\n");
        sb.Append("<size=19>Прочность сегмента: ").Append(Mathf.RoundToInt(defense.settings.segmentHealth * cur.healthMultiplier));
        if (!wallMaxed)
        {
            var next = defense.WallTierDef(wt + 1);
            sb.Append(" → <color=#90ff90>").Append(Mathf.RoundToInt(defense.settings.segmentHealth * next.healthMultiplier)).Append("</color>");
        }
        sb.Append("\nПрочность ворот: ").Append(Mathf.RoundToInt(defense.settings.gateSegmentHealth * cur.healthMultiplier));
        if (!wallMaxed)
        {
            var next = defense.WallTierDef(wt + 1);
            sb.Append(" → <color=#90ff90>").Append(Mathf.RoundToInt(defense.settings.gateSegmentHealth * next.healthMultiplier)).Append("</color>");
        }
        sb.Append("</size>");
        wallText.text = sb.ToString();
        int wallPrice = wallMaxed ? 0 : defense.WallTierDef(wt + 1).price;
        wallUpgradeButton.interactable = !wallMaxed && storage >= wallPrice;
        wallUpgradeLabel.text = wallMaxed ? "Максимальный уровень" : $"Усилить стены до {wt + 1} — {wallPrice} био";

        var towers = defense.Towers;
        if (towers == null) return;
        int tier = towers.Tier;
        bool maxed = tier >= towers.MaxTier;
        sb.Clear();
        sb.Append($"Башенные пулемёты: уровень {tier} / {towers.MaxTier} — {(tier >= 2 ? "сдвоенный" : "одиночный")} 12,7 мм");
        if (!maxed) sb.Append(" → <color=#90ff90>сдвоенный 12,7 мм</color>");
        sb.Append("\n");
        StatType[] stats = { StatType.Damage, StatType.FireRate, StatType.Range, StatType.TurnSpeed, StatType.Spread };
        foreach (var stat in stats)
        {
            float now = towers.StatAt(tier, stat);
            sb.Append("<size=19>").Append(StatInfo.Name(stat)).Append(": ").Append(StatInfo.Format(stat, now));
            if (!maxed)
            {
                float next = towers.StatAt(tier + 1, stat);
                string color = Mathf.Approximately(next, now) ? "#cccccc" : (next > now) != StatInfo.LowerIsBetter(stat) ? "#90ff90" : "#ff9090";
                sb.Append(" → <color=").Append(color).Append('>').Append(StatInfo.Format(stat, next)).Append("</color>");
            }
            sb.Append("</size>\n");
        }
        bool standing = towers.AllStanding;
        if (!maxed && !standing) sb.Append("<color=#" + SovietUI.Hex(SovietUI.Danger) + ">Нужны все башни целыми — восстановите их выше.</color>");
        towerText.text = sb.ToString();
        int price = maxed ? 0 : towers.settings.towerTiers[tier].price;
        upgradeButton.interactable = !maxed && standing && storage >= price;
        upgradeLabel.text = maxed ? "Максимальный уровень" : $"Улучшить до {tier + 1} — {price} био";
    }

    void RepairBase(StructureKind kind, bool rebuild)
    {
        if (game.LocalPlayer != null && WorldActions.TryRepairBase(game.LocalPlayer.id, kind, rebuild)) RefreshBase();
    }

    void UpgradeWalls()
    {
        if (game.LocalPlayer != null && WorldActions.TryUpgradeWalls(game.LocalPlayer.id)) RefreshBase();
    }

    void UpgradeTowers()
    {
        if (game.LocalPlayer != null && WorldActions.TryUpgradeTowers(game.LocalPlayer.id)) RefreshBase();
    }

    void BuildBaseWindow()
    {
        var root = UIFactory.Canvas("GarageBaseCanvas", transform, 7);
        var panel = SovietUI.LargePanel("Base", root);
        UIFactory.PlaceCentered(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500f, 940f));
        baseWindow = panel.gameObject;

        baseHeader = SovietUI.Label("Header", panel.transform, 36, TextAnchor.MiddleLeft);
        UIFactory.Place(baseHeader.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -70f), new Vector2(-300f, -10f));
        var close = SovietUI.FlatButton("Close", panel.transform, () => baseWindow.SetActive(false), out var closeLabel, 24);
        closeLabel.text = "← К грузовику";
        UIFactory.Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-280f, -64f), new Vector2(-20f, -16f));

        var tab = panel.transform;
        baseWarning = SovietUI.Body("Warning", tab, 24, TextAnchor.MiddleLeft);
        UIFactory.Place(baseWarning.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(30f, -126f), new Vector2(-30f, -80f));
        StructureKind[] kinds = { StructureKind.Wall, StructureKind.Gate, StructureKind.Tower, StructureKind.Garage };
        float y = -134f;
        foreach (var kind in kinds)
        {
            var bg = SovietUI.Inset("Row_" + kind, tab);
            UIFactory.Place(bg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, y - 80f), new Vector2(1470f, y));
            var row = new BaseRow { kind = kind };
            row.status = SovietUI.Body("Status", bg.transform, 24, TextAnchor.MiddleLeft);
            UIFactory.Place(row.status.rectTransform, Vector2.zero, new Vector2(0f, 1f), new Vector2(16f, 0f), new Vector2(560f, 0f));
            var k = kind;
            row.repair = SovietUI.FlatButton("Repair", bg.transform, () => RepairBase(k, false), out row.repairLabel, 20);
            UIFactory.Place((RectTransform)row.repair.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-880f, 12f), new Vector2(-460f, -12f));
            row.rebuild = SovietUI.FlatButton("Rebuild", bg.transform, () => RepairBase(k, true), out row.rebuildLabel, 20);
            UIFactory.Place((RectTransform)row.rebuild.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-440f, 12f), new Vector2(-20f, -12f));
            baseRows.Add(row);
            y -= 90f;
        }

        var wallBg = SovietUI.Inset("WallUpgrade", tab);
        UIFactory.Place(wallBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, y - 130f), new Vector2(1470f, y - 6f));
        wallText = SovietUI.Body("Stats", wallBg.transform, 22, TextAnchor.UpperLeft);
        UIFactory.Place(wallText.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 8f), new Vector2(-460f, -8f));
        wallUpgradeButton = SovietUI.FlatButton("Upgrade", wallBg.transform, UpgradeWalls, out wallUpgradeLabel, 22);
        UIFactory.Place((RectTransform)wallUpgradeButton.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-440f, 20f), new Vector2(-20f, 90f));
        y -= 136f;

        var towerBg = SovietUI.Inset("TowerUpgrade", tab);
        UIFactory.Place(towerBg.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30f, y - 210f), new Vector2(1470f, y - 6f));
        towerText = SovietUI.Body("Stats", towerBg.transform, 22, TextAnchor.UpperLeft);
        UIFactory.Place(towerText.rectTransform, Vector2.zero, Vector2.one, new Vector2(16f, 8f), new Vector2(-460f, -8f));
        upgradeButton = SovietUI.FlatButton("Upgrade", towerBg.transform, UpgradeTowers, out upgradeLabel, 22);
        UIFactory.Place((RectTransform)upgradeButton.transform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-440f, 20f), new Vector2(-20f, 90f));
    }
}
