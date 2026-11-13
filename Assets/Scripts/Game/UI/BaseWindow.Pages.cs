using System.Collections.Generic;
using UnityEngine;

// Page content of the base window (cards per upgrade). All purchases go through WorldActions, as before the redesign.
public partial class BaseWindow
{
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

    static BaseIcon AmmoIcon(AmmoType a)
    {
        switch (a)
        {
            case AmmoType.Explosive: return BaseIcon.AmmoExplosive;
            case AmmoType.Piercing: return BaseIcon.AmmoPiercing;
            case AmmoType.Poison: return BaseIcon.AmmoPoison;
            case AmmoType.Fire: return BaseIcon.AmmoFire;
            case AmmoType.Electric: return BaseIcon.AmmoElectric;
            case AmmoType.Frozen: return BaseIcon.AmmoFrozen;
            default: return BaseIcon.Ammo;
        }
    }

    static BaseIcon KindIcon(StructureKind kind)
    {
        switch (kind)
        {
            case StructureKind.Wall: return BaseIcon.Wall;
            case StructureKind.Gate: return BaseIcon.Layers;
            case StructureKind.Tower: return BaseIcon.Tower;
            default: return BaseIcon.Garage;
        }
    }

    // Defence = walls, hangar, rings, spikes, mines, tower guns of the standing set; development adds services, detection, command.
    static void Progress(BaseDefense d, out int defCur, out int defMax, out int devCur, out int devMax)
    {
        defCur = defMax = devCur = devMax = 0;
        if (d == null) return;
        defMax += d.MaxWallTier - 1; defCur += d.WallTier - 1;
        defMax += BaseDefense.MaxGarageTier - 1; defCur += d.GarageTier - 1;
        defMax += BaseUpgrades.MaxLayers; defCur += d.WallLayers;
        defMax += BaseUpgrades.MaxThorns; defCur += d.ThornTier;
        if (d.Mines != null) { defMax += 1; defCur += d.Mines.Laid ? 1 : 0; }
        devCur = defCur; devMax = defMax;
        devMax += BaseUpgrades.MaxLamps; devCur += d.LampTier;
        if (d.Radar != null) { devMax += BaseUpgrades.MaxRadar; devCur += d.Radar.Tier; }
        if (d.Cameras != null) { devMax += BaseUpgrades.MaxCameras; devCur += d.Cameras.Tier; }
        devMax += 1; devCur += GigaMagnet.Built ? 1 : 0;
        if (d.Command != null) { devMax += 2; devCur += (d.Command.Built ? 1 : 0) + (d.Command.FieldUplink ? 1 : 0); }
    }

    // ---------- Overview ----------

    void OverviewTab(BaseDefense d)
    {
        hintText = "Сводка по базе. Наведите на карточку — подробности внизу, «Открыть» — перейти к улучшению";
        Progress(d, out int defCur, out int defMax, out int devCur, out int devMax);
        float defF = defMax > 0 ? (float)defCur / defMax : 0f, devF = devMax > 0 ? (float)devCur / devMax : 0f;

        // Summary: storage, defence and development bars, repair-all.
        int repairTotal = 0, damagedKinds = 0;
        var kinds = new[] { StructureKind.Wall, StructureKind.Gate, StructureKind.Tower, StructureKind.Garage };
        foreach (var k in kinds)
        {
            int rc = d.RepairCost(k, out _, out int damaged);
            int bc = d.RebuildCost(k, out int destroyed);
            if (damaged > 0) repairTotal += rc;
            if (destroyed > 0) repairTotal += bc;
            if (damaged > 0 || destroyed > 0) damagedKinds++;
        }
        var summary = Card(BaseIcon.Overview, "Состояние базы", damagedKinds > 0 ? Badge.Available : Badge.Owned, damagedKinds > 0 ? "ЕСТЬ ПОВРЕЖДЕНИЯ" : "ВСЁ ЦЕЛО",
            D("Состояние базы", $"Склад: {Storage} био.\nОборона: стены, ангар, кольца, шипы и минное поле ({defCur} из {defMax} ступеней).\nРазвитие: оборона плюс свет, радар, камеры, магнит и штаб ({devCur} из {devMax})."), 150f);
        Line($"Оборона {defCur}/{defMax}");
        Fill(defF, SovietUI.Amber);
        Line($"Развитие {devCur}/{devMax}");
        Fill(devF, SovietUI.Good);
        summary.GetComponent<BaseHover>().click = () => SelectPlace(0, -1);
        Buy(summary, damagedKinds > 0 ? $"Починить всё\n{Pr(repairTotal)}" : "Всё цело", damagedKinds > 0 && Storage >= repairTotal, RepairAll);

        Heading("Оборона");
        var towers = d.Towers;
        int tn = towers != null ? towers.Towers.Count : 0, tdead = 0;
        if (towers != null) foreach (var t in towers.Towers) if (t.structure != null && t.structure.destroyed) tdead++;
        OverviewRow(BaseIcon.Tower, "Башни", 1, tdead > 0 ? Badge.Locked : Badge.Info, tdead > 0 ? $"РАЗРУШЕНО: {tdead}" : "В СТРОЮ",
            $"Орудие и патроны покупаются для каждой башни отдельно. Башен: {tn}, разрушено: {tdead}.", $"Башен: {tn}, разрушено: {tdead}", 0, 0);
        int wt = d.WallTier, wmax = d.MaxWallTier;
        Tiered(BaseIcon.Wall, "Стены", 2, wt, wmax, wt >= wmax ? 0 : d.WallTierDef(wt + 1).price, $"Mk{wt}: {BaseDefense.WallTierName(wt)}", "Тир периметровых стен: прочность сегмента растёт с каждым уровнем.", 1);
        Tiered(BaseIcon.Garage, "Ангар", 2, d.GarageTier, BaseDefense.MaxGarageTier, d.settings.garageMk2Price, $"Mk{d.GarageTier}", "Ангар — цель налётов: проиграть можно, потеряв его. Mk2 прочнее и даёт новые стены.", 1);
        Tiered(BaseIcon.Layers, "Слои стен", 2, d.WallLayers, BaseUpgrades.MaxLayers, d.WallLayers >= BaseUpgrades.MaxLayers ? 0 : BaseUpgrades.LayerPrice[d.WallLayers], BaseUpgrades.LayerName(d.WallLayers), "Дополнительные кольца стен снаружи.");
        Tiered(BaseIcon.Thorns, "Шипы и проволока", 2, d.ThornTier, BaseUpgrades.MaxThorns, d.ThornTier >= BaseUpgrades.MaxThorns ? 0 : BaseUpgrades.ThornPrice[d.ThornTier], BaseUpgrades.ThornName(d.ThornTier), "Урон муравьям у стены, с проволокой — ещё и замедление.");
        if (d.Mines != null)
            Tiered(BaseIcon.Mines, "Минное поле", 5, d.Mines.Laid ? 1 : 0, 1, BaseUpgrades.MinefieldPrice, d.Mines.Laid ? $"Мин: {d.Mines.Alive} из {BaseUpgrades.MineCount}" : "Не заложено", "Мины срабатывают только на муравьёв.");

        Heading("Службы");
        Tiered(BaseIcon.Lamp, "Свет", 3, d.LampTier, BaseUpgrades.MaxLamps, d.LampTier >= BaseUpgrades.MaxLamps ? 0 : BaseUpgrades.LampPrice[d.LampTier], BaseUpgrades.LampName(d.LampTier), "Лампы вдоль стен и у ангара светят ночью.");
        OverviewRow(BaseIcon.Paint, "Окраска", 4, Badge.Info, "ЦВЕТ", "Краска меняет цвет стен, башен, ворот и ангара.", BaseUpgrades.Paints[Mathf.Clamp(d.Paint, 0, BaseUpgrades.PaintCount - 1)].name, 0, 0);

        Heading("Штаб");
        if (d.Radar != null)
            Tiered(BaseIcon.Radar, "Радар", 6, d.Radar.Tier, BaseUpgrades.MaxRadar, d.Radar.Tier >= BaseUpgrades.MaxRadar ? 0 : BaseUpgrades.RadarPrice[d.Radar.Tier], BaseUpgrades.RadarName(d.Radar.Tier), "Показывает карту вокруг базы и предупреждает о налётах.");
        if (d.Cameras != null)
            Tiered(BaseIcon.Camera, "Камеры", 6, d.Cameras.Tier, BaseUpgrades.MaxCameras, d.Cameras.Tier >= BaseUpgrades.MaxCameras ? 0 : BaseUpgrades.CameraPrice[d.Cameras.Tier], d.Cameras.Tier > 0 ? BaseCameras.Name(d.Cameras.Tier) : "Не установлены", "Клавиша P — смотреть с камер базы.");
        Tiered(BaseIcon.Magnet, "Гига-магнит", 6, GigaMagnet.Built ? 1 : 0, 1, GigaMagnet.Price, GigaMagnet.Built ? "Построен" : "Не построен", "Притягивает все шарики на карте к грузовику.");
        var cc = d.Command;
        if (cc != null)
        {
            Tiered(BaseIcon.Command, "Командный центр", 6, cc.Built ? 1 : 0, 1, BaseUpgrades.CommandCenterPrice, cc.Built ? "Построен" : "Не построен", "Нужен для запуска ракет.");
            if (cc.Built) Tiered(BaseIcon.Uplink, "Узел связи", 6, cc.FieldUplink ? 1 : 0, 1, BaseUpgrades.FieldUplinkPrice, cc.FieldUplink ? "Установлен" : "Не установлен", "Ракетные удары из любой точки карты.");
        }

        var towns = TownSystem.Instance;
        if (towns != null)
        {
            Heading("Посёлки");
            int outposts = 0;
            foreach (var st in towns.Sites) if (st.Owner == TownOwner.Outpost) outposts++;
            OverviewRow(BaseIcon.Outpost, "Заставы", 7, Badge.Info, outposts > 0 ? $"ЗАСТАВ: {outposts}" : "НЕТ", "Заставы строятся на месте очищенных объектов.", $"Застав: {outposts}", 0, 0);
            OverviewRow(BaseIcon.Mission, "Задания", 8, Badge.Info, $"ПРИНЯТО {towns.AcceptedCount}/2", "Задания жителей: награда приходит сразу.", $"Доступно: {towns.Missions.Count}", 0, 0);
        }
    }

    // Overview row for an upgrade with a tier ladder; badge shows maxed / affordable / short of bio.
    void Tiered(BaseIcon icon, string title, int page, int cur, int max, int nextPrice, string status, string detail, int baseline = 0)
    {
        bool maxed = cur >= max;
        var badge = maxed ? Badge.Owned : Afford(nextPrice);
        string text = maxed ? "МАКСИМУМ" : badge == Badge.Available ? $"ДАЛЕЕ: {nextPrice} БИО" : $"НУЖНО {nextPrice} БИО";
        OverviewRow(icon, title, page, badge, text, detail, status, cur, max, baseline);
    }

    void OverviewRow(BaseIcon icon, string title, int page, Badge badge, string badgeText, string detail, string status, int cur, int max, int baseline = 0)
    {
        var card = Card(icon, title, badge, badgeText, D(title, detail), 100f);
        Line(status);
        Pips(cur - baseline, max - baseline);
        card.GetComponent<BaseHover>().click = () => SelectPlace(page, -1);
        Buy(card, "Открыть", true, () => { SelectPlace(page, -1); return false; }, 150f);
    }

    // Repair and rebuild every kind (the same WorldActions calls as the per-kind buttons).
    bool RepairAll()
    {
        bool any = false;
        foreach (var k in new[] { StructureKind.Wall, StructureKind.Gate, StructureKind.Tower, StructureKind.Garage })
        {
            if (WorldActions.TryRepairBase(PlayerId, k, false)) any = true;
            if (WorldActions.TryRepairBase(PlayerId, k, true)) any = true;
        }
        return any;
    }

    // ---------- Services ----------

    void RepairTab(BaseDefense d)
    {
        hintText = "Ремонт и восстановление — за биомассу со склада. Починка лечит повреждённое, восстановление строит разрушенное заново";
        foreach (StructureKind kind in new[] { StructureKind.Wall, StructureKind.Gate, StructureKind.Tower, StructureKind.Garage })
        {
            int hp = d.TotalHealth(kind, out float max);
            int repairCost = d.RepairCost(kind, out float missing, out int damaged);
            int rebuildCost = d.RebuildCost(kind, out int destroyed);
            var badge = destroyed > 0 ? Badge.Locked : damaged > 0 ? Afford(repairCost) : Badge.Owned;
            string badgeText = destroyed > 0 ? $"РАЗРУШЕНО: {destroyed}" : damaged > 0 ? "ПОВРЕЖДЕНО" : "ЦЕЛО";
            var card = Card(KindIcon(kind), KindName(kind), badge, badgeText,
                D(KindName(kind), $"Прочность {hp} из {Mathf.RoundToInt(max)}. Повреждённое чинится по цене недостающего здоровья, разрушенное строится заново. Пока муравьи внутри стен, ремонт грузовика недоступен, а базу чинить можно."));
            Line($"Прочность {hp} / {Mathf.RoundToInt(max)}");
            Fill(max > 0f ? hp / max : 1f, hp >= max ? SovietUI.Good : hp > max * 0.4f ? SovietUI.Amber : SovietUI.Danger);
            var k = kind;
            Pair(card,
                damaged > 0 ? $"Починить · {Pr(repairCost)}" : "Всё цело", damaged > 0 && Storage >= repairCost, () => WorldActions.TryRepairBase(PlayerId, k, false),
                destroyed > 0 ? $"Построить ({destroyed}) · {Pr(rebuildCost)}" : "Нечего строить", destroyed > 0 && Storage >= rebuildCost, () => WorldActions.TryRepairBase(PlayerId, k, true));
        }
    }

    void LampsTab(BaseDefense d)
    {
        hintText = "Светят ночью. Лампы стоят на земле вдоль стен и у ангара";
        for (int level = 1; level <= BaseUpgrades.MaxLamps; level++)
        {
            bool owned = d.LampTier >= level, ready = d.LampTier == level - 1;
            int price = BaseUpgrades.LampPrice[level - 1];
            string desc = level == 1 ? "Приглушённый тёплый свет, небольшой радиус." : "Яркий нейтральный белый свет, большой радиус.";
            var badge = owned ? Badge.Owned : !ready ? Badge.Locked : Afford(price);
            var card = Card(BaseIcon.Lamp, BaseUpgrades.LampName(level), badge, owned ? "УСТАНОВЛЕНО" : !ready ? "НУЖЕН УРОВЕНЬ 1" : badge == Badge.Available ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО",
                D(BaseUpgrades.LampName(level), desc + " Лампы работают ночью."));
            Line(desc);
            Pips(Mathf.Min(d.LampTier, level), level);
            if (!owned)
            {
                int lvl = level;
                Look(card, BasePreview.Kind.Lamps, -1, "Свет: " + BaseUpgrades.LampName(lvl), price, () => ready, () => WorldActions.TryUpgradeLamps(PlayerId), () => d.SetLamps(lvl));
            }
            Buy(card, owned ? "Установлено" : !ready ? "Нужен\nуровень 1" : $"Установить\n{Pr(price)}", ready && Storage >= price, () => WorldActions.TryUpgradeLamps(PlayerId));
        }
    }

    void PaintTab(BaseDefense d)
    {
        hintText = "Краска меняет цвет стен, башен, ворот и ангара";
        for (int i = 0; i < BaseUpgrades.PaintCount; i++)
        {
            var p = BaseUpgrades.Paints[i];
            bool current = d.Paint == i;
            var badge = current ? Badge.Owned : p.price > 0 ? Afford(p.price) : Badge.Available;
            var card = Card(BaseIcon.Paint, p.name, badge, current ? "ВЫБРАНО" : badge == Badge.Poor ? "НЕ ХВАТАЕТ БИО" : "ДОСТУПНО", D(p.name, p.note + " Окраска косметическая."));
            Line(SovietUI.Rich.Mute(p.note));
            var sw = new GameObject("Swatches", typeof(RectTransform));
            sw.transform.SetParent(curCol, false);
            var swRow = sw.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            swRow.spacing = 4f;
            swRow.childControlWidth = swRow.childControlHeight = true;
            swRow.childForceExpandWidth = swRow.childForceExpandHeight = true;
            Fit(sw, 0f, 14f, 1f);
            foreach (var c in new[] { p.a, p.b, p.c }) { var dot = UIFactory.Image("Dot", sw.transform, c); dot.raycastTarget = false; Fit(dot.gameObject, 0f, 14f, 1f); }
            int index = i;
            if (!current) Look(card, BasePreview.Kind.Paint, -1, "Окраска: " + p.name, p.price, () => true, () => WorldActions.TrySetPaint(PlayerId, index), () => d.SetPaint(index));
            Buy(card, current ? "Выбрано" : p.price > 0 ? $"Покрасить\n{Pr(p.price)}" : "Вернуть\nзаводскую", !current && Storage >= p.price, () => WorldActions.TrySetPaint(PlayerId, index));
        }
    }

    // ---------- Defence ----------

    void TowersTab(BaseDefense d)
    {
        var towers = d.Towers;
        if (towers == null || towers.Towers.Count == 0) { hintText = "Башен нет"; return; }
        tower = Mathf.Clamp(tower, 0, towers.Towers.Count - 1);
        hintText = "Орудие покупается для каждой башни отдельно, патроны — один вид на башню";

        // Tower picker and summary stay pinned above the scrolling list.
        stickyUsed = true;
        useSticky = true;
        var pick = Row(64f);
        for (int i = 0; i < towers.Towers.Count; i++)
        {
            int index = i;
            var t = towers.Towers[i];
            var b = SovietUI.FlatButton("Tower" + i, pick, () => { tower = index; selKey = null; dirty = true; }, out var label, SovietUI.Size.Sub);
            bool selected = i == tower;
            bool broken = t.structure != null && t.structure.destroyed;
            label.text = (i + 1).ToString();
            label.color = broken ? SovietUI.Danger : selected ? SovietUI.Amber : SovietUI.Cream;
            b.GetComponent<UnityEngine.UI.Image>().color = selected ? Color.white : new Color(0.6f, 0.6f, 0.6f, 1f);   // Button.image is null for code-built buttons
            Fit(b.gameObject, 0f, 56f, 1f);
        }

        var tw = towers.Towers[tower];
        bool destroyedTower = tw.structure != null && tw.structure.destroyed;
        var summary = Card(BaseIcon.Tower, $"Башня {tower + 1}", destroyedTower ? Badge.Locked : Badge.Info, destroyedTower ? "РАЗРУШЕНА" : "В СТРОЮ",
            D($"Башня {tower + 1}", $"Орудие: {tw.WeaponName}. Дальность {Mathf.RoundToInt(tw.Range)} м, урон в секунду примерно {Mathf.RoundToInt(tw.Dps)}. Патроны: {AmmoInfo.Name(tw.ammo)}."), 112f);
        Line($"{SovietUI.Rich.Hi(tw.WeaponName)}  {Mathf.RoundToInt(tw.Range)} м  ≈{Mathf.RoundToInt(tw.Dps)}/с");
        Line($"Патроны: {SovietUI.Rich.Hi(AmmoInfo.Name(tw.ammo))}");
        useSticky = false;

        Heading("Орудие");
        var groupOrder = new List<TruckPart>();
        var groups = new Dictionary<TruckPart, List<TruckPart>>();
        foreach (var gp in towers.Weapons())
        {
            var gr = gp.Root;
            if (!groups.TryGetValue(gr, out var gl)) { gl = new List<TruckPart>(); groups[gr] = gl; groupOrder.Add(gr); }
            gl.Add(gp);
        }
        foreach (var gr in groupOrder)
        {
            var members = groups[gr];
            bool hasInstalled = members.Contains(tw.part);
            string gkey = "wg_" + gr.id;
            if (hasInstalled && seenGroupInit.Add(tower + gkey)) expanded.Add(gkey);
            if (!GroupHeader(gkey, gr.displayName, hasInstalled ? SovietUI.Rich.Ok("на башне " + (tower + 1)) : "", members.Count)) continue;
        foreach (var part in members)
        {
            var w = part.weapon;
            bool installed = tw.part == part;
            int rest = 0;
            foreach (var other in towers.Towers) if (other.part != part && !(other.structure != null && other.structure.destroyed)) rest++;
            int price = part.FullPrice;
            string lockWhy = TownSystem.LockReason(part);
            int barrels = 0;
            if (w.salvo && w.model != null)
                foreach (var tr in w.model.GetComponentsInChildren<Transform>(true)) if (tr.name.Contains("_Muzzle_")) barrels++;
            barrels = Mathf.Max(1, barrels);
            float shots = w.BaseStat(StatType.FireRate) * BaseUpgrades.TowerRateFactor * TownSystem.TowerRateMul;
            float perShot = w.BaseStat(StatType.Damage) * Mathf.Max(1, w.pellets) * barrels;
            int range = Mathf.RoundToInt(Mathf.Max(BaseTowers.MinCoverRange, w.BaseStat(StatType.Range)));
            bool canBuy = !installed && !destroyedTower && lockWhy == null;
            var badge = installed ? Badge.Owned : lockWhy != null ? Badge.Locked : destroyedTower ? Badge.Info : Afford(price);
            string badgeText = installed ? "НА БАШНЕ" : lockWhy != null ? "ЗАКРЫТО" : destroyedTower ? "БАШНЯ РАЗРУШЕНА" : badge == Badge.Available ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО";
            var card = Card(BaseIcon.Gun, (part.upgradeOf != null ? "» " : "") + part.displayName, badge, badgeText,
                D(part.displayName, $"Урон за выстрел {perShot:0.#}, {shots:0.0} выстрелов в секунду, дальность {range} м. Цена {price} био." + (lockWhy != null ? "\nЗакрыто: " + lockWhy : "")));
            Line($"урон {SovietUI.Rich.Hi(perShot.ToString("0.#"))} x {shots:0.0}/с");
            Line(lockWhy != null ? SovietUI.Rich.Bad(lockWhy) : $"дальность {range} м");
            string partId = part.id;
            if (!canBuy) LookGap(card);
            if (canBuy)
            {
                int ti = tower;
                var twc = tw;
                var partRef = part;
                Look(card, BasePreview.Kind.Tower, ti, $"Башня {ti + 1}: {part.displayName}", price, () => true,
                    () => WorldActions.TrySetTowerGun(PlayerId, ti, partId), () => towers.SetGun(twc, partRef));
            }
            var captured = part;
            Pair(card,
                installed ? "Установлено" : $"На башню {tower + 1} · {Pr(price)}", canBuy && Storage >= price, () => WorldActions.TrySetTowerGun(PlayerId, tower, partId),
                rest == 0 ? "Везде" : $"На все ({rest}) · {Pr(rest * price)}", rest > 0 && lockWhy == null && Storage >= rest * price, () => SetAll(captured));
        }
        }

        Heading("Патроны для башни " + (tower + 1));
        var ammoTypes = new List<AmmoType> { AmmoType.Standard };
        ammoTypes.AddRange(AmmoInfo.Special);
        foreach (var ammo in ammoTypes)
        {
            if (tw.def != null && !tw.def.Accepts(ammo)) continue;
            bool current = tw.ammo == ammo, owned = tw.Owns(ammo);
            int price = AmmoInfo.TowerPrice(ammo);
            var badge = current ? Badge.Owned : owned ? Badge.Available : Afford(price);
            string badgeText = current ? "ЗАРЯЖЕНО" : owned ? "КУПЛЕНО" : badge == Badge.Available ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО";
            var card = Card(AmmoIcon(ammo), AmmoInfo.Name(ammo), badge, badgeText, D(AmmoInfo.Name(ammo), AmmoInfo.Description(ammo)), 104f);
            Line(SovietUI.Rich.Mute(AmmoInfo.Description(ammo)));
            var a = ammo;
            string label = current ? "Заряжено" : owned ? "Зарядить" : $"Купить · {Pr(price)}";
            int rest = 0, cost = 0;
            foreach (var other in towers.Towers)
            {
                if ((other.structure != null && other.structure.destroyed) || other.ammo == ammo || (other.def != null && !other.def.Accepts(ammo))) continue;
                rest++;
                if (!other.Owns(ammo)) cost += price;
            }
            Pair(card,
                label, !current && !destroyedTower && (owned || Storage >= price), () => WorldActions.TrySetTowerAmmo(PlayerId, tower, a),
                rest == 0 ? "Везде" : $"На все ({rest}) · {Pr(cost)}", rest > 0 && Storage >= cost, () => SetAllAmmo(a));
        }
    }

    // One ammo kind on every standing tower, as far as the storage reaches.
    bool SetAllAmmo(AmmoType ammo)
    {
        var towers = Defense.Towers;
        bool any = false;
        for (int i = 0; i < towers.Towers.Count; i++)
        {
            var t = towers.Towers[i];
            if (t.ammo == ammo || (t.structure != null && t.structure.destroyed) || (t.def != null && !t.def.Accepts(ammo))) continue;
            if (!WorldActions.TrySetTowerAmmo(PlayerId, i, ammo)) break;
            any = true;
        }
        return any;
    }

    // One weapon on every standing tower that does not have it, as far as the storage reaches.
    bool SetAll(TruckPart part)
    {
        var towers = Defense.Towers;
        bool any = false;
        for (int i = 0; i < towers.Towers.Count; i++)
        {
            var t = towers.Towers[i];
            if (t.part == part || (t.structure != null && t.structure.destroyed)) continue;
            if (!WorldActions.TrySetTowerGun(PlayerId, i, part.id)) break;
            any = true;
        }
        return any;
    }

    // Generic tier card: pips, now -> next line, Look + Buy.
    void WallsTab(BaseDefense d)
    {
        hintText = "Внешние кольца и шипы работают на всех стенах";
        int storage = Storage;

        // Tier of the perimeter wall.
        int wt = d.WallTier, wmax = d.MaxWallTier;
        bool maxed = wt >= wmax;
        var cur = d.WallTierDef(wt);
        int hpNow = Mathf.RoundToInt(d.settings.segmentHealth * cur.healthMultiplier);
        string stats = $"Прочность сегмента {hpNow}";
        if (!maxed) stats += " → " + SovietUI.Rich.Ok(Mathf.RoundToInt(d.settings.segmentHealth * d.WallTierDef(wt + 1).healthMultiplier).ToString());
        int tierPrice = maxed ? 0 : d.WallTierDef(wt + 1).price;
        var tierCard = Card(BaseIcon.Wall, $"Стены Mk{wt} / Mk{wmax}", maxed ? Badge.Owned : Afford(tierPrice), maxed ? "МАКСИМУМ" : storage >= tierPrice ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО",
            D("Стены", $"{BaseDefense.WallTierName(wt)}. {stats}. Улучшение действует на весь периметр и ворота."));
        Line(BaseDefense.WallTierName(wt));
        Line(stats);
        Pips(wt - 1, wmax - 1);   // stock tier = empty bar, like every other upgrade
        if (!maxed) Look(tierCard, BasePreview.Kind.Walls, -1, $"Стены Mk{wt + 1}", tierPrice, () => true, () => WorldActions.TryUpgradeWalls(PlayerId), () => d.SetWallTier(wt + 1));
        Buy(tierCard, maxed ? "Максимум" : $"Стены Mk{wt + 1}\n{Pr(tierPrice)}", !maxed && storage >= tierPrice, () => WorldActions.TryUpgradeWalls(PlayerId));

        // The garage itself.
        int gt = d.GarageTier;
        bool gMaxed = gt >= BaseDefense.MaxGarageTier;
        float gNow = d.Headquarters.maxHealth, gNext = gNow / (gt >= 2 ? d.settings.garageMk2HealthMultiplier : 1f) * d.settings.garageMk2HealthMultiplier;
        int gPrice = gMaxed ? 0 : d.settings.garageMk2Price;
        string gStats = $"Прочность {Mathf.RoundToInt(gNow)}" + (gMaxed ? "" : " → " + SovietUI.Rich.Ok(Mathf.RoundToInt(gNext).ToString()));
        var garageCard = Card(BaseIcon.Garage, $"Ангар Mk{gt} / Mk{BaseDefense.MaxGarageTier}", gMaxed ? Badge.Owned : Afford(gPrice), gMaxed ? "МАКСИМУМ" : storage >= gPrice ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО",
            D("Ангар", gStats + ". Улучшение даёт и новые стены вокруг ангара. Ангар — цель налётов."));
        Line(gStats);
        Pips(gt - 1, BaseDefense.MaxGarageTier - 1);
        if (!gMaxed) Look(garageCard, BasePreview.Kind.Garage, -1, "Ангар Mk2", gPrice, () => true, () => WorldActions.TryUpgradeGarage(PlayerId), () => d.SetGarageTier(gt + 1));
        Buy(garageCard, gMaxed ? "Максимум" : $"Ангар Mk{gt + 1}\n{Pr(gPrice)}", !gMaxed && storage >= gPrice, () => WorldActions.TryUpgradeGarage(PlayerId));

        // Extra rings.
        int layers = d.WallLayers;
        bool layersMaxed = layers >= BaseUpgrades.MaxLayers;
        int layerPrice = layersMaxed ? 0 : BaseUpgrades.LayerPrice[layers];
        string layerNow = BaseUpgrades.LayerName(layers) + (layersMaxed ? "" : " → " + SovietUI.Rich.Ok(BaseUpgrades.LayerName(layers + 1)));
        var layerCard = Card(BaseIcon.Layers, "Слои стен", layersMaxed ? Badge.Owned : Afford(layerPrice), layersMaxed ? "МАКСИМУМ" : storage >= layerPrice ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО",
            D("Слои стен", "Дополнительное кольцо снаружи с проездом у ворот. Муравьям придётся прогрызать несколько стен."));
        Line(layerNow);
        Pips(layers, BaseUpgrades.MaxLayers);
        if (!layersMaxed) Look(layerCard, BasePreview.Kind.Walls, -1, $"Слои стен: {BaseUpgrades.LayerName(layers + 1)}", layerPrice, () => true, () => WorldActions.TryBuildWallLayer(PlayerId), () => d.SetWallLayers(layers + 1));
        Buy(layerCard, layersMaxed ? "Максимум" : $"Кольцо {layers + 1}\n{Pr(layerPrice)}", !layersMaxed && storage >= layerPrice, () => WorldActions.TryBuildWallLayer(PlayerId));

        // Spikes and barbed wire.
        int th = d.ThornTier;
        bool thMaxed = th >= BaseUpgrades.MaxThorns;
        int thPrice = thMaxed ? 0 : BaseUpgrades.ThornPrice[th];
        string thNow = BaseUpgrades.ThornName(th) + (thMaxed ? "" : " → " + SovietUI.Rich.Ok(BaseUpgrades.ThornName(th + 1)));
        var thornCard = Card(BaseIcon.Thorns, "Защита стен", thMaxed ? Badge.Owned : Afford(thPrice), thMaxed ? "МАКСИМУМ" : storage >= thPrice ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО",
            D("Защита стен", $"Шипы: {BaseUpgrades.SpikeDps:0} урона/с каждому муравью у стены. Проволока: ещё {BaseUpgrades.WireDps:0} урона/с и замедление."));
        Line(thNow);
        Pips(th, BaseUpgrades.MaxThorns);
        if (!thMaxed) Look(thornCard, BasePreview.Kind.Walls, -1, $"Защита стен: {BaseUpgrades.ThornName(th + 1)}", thPrice, () => true, () => WorldActions.TryUpgradeThorns(PlayerId), () => d.SetThorns(th + 1));
        Buy(thornCard, thMaxed ? "Максимум" : $"{(th == 0 ? "Шипы" : "Проволока")}\n{Pr(thPrice)}", !thMaxed && storage >= thPrice, () => WorldActions.TryUpgradeThorns(PlayerId));
    }

    void MinesTab(BaseDefense d)
    {
        var mines = d.Mines;
        if (mines == null) { hintText = "Минные поля недоступны"; return; }
        hintText = "Мины срабатывают только на муравьёв. Грузовик безопасно проезжает";
        string state = mines.Laid ? $"Мин в поле: {SovietUI.Rich.Hi(mines.Alive.ToString())} / {BaseUpgrades.MineCount}" : "Поле не заложено";
        int price = mines.Laid ? mines.RearmCost : BaseUpgrades.MinefieldPrice;
        bool full = mines.Laid && mines.Missing == 0;
        var badge = full ? Badge.Owned : Afford(price);
        var card = Card(BaseIcon.Mines, "Минное поле", badge, full ? "ВСЕ НА МЕСТЕ" : !mines.Laid ? (badge == Badge.Available ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО") : "ЕСТЬ ПОТЕРИ",
            D("Минное поле", $"Урон {BaseUpgrades.MineDamage:0}, радиус взрыва {BaseUpgrades.MineRadius:0} м. Мины лежат вокруг базы за внешними кольцами стен. Сработавшие мины восстанавливаются за биомассу."));
        Line(state);
        Fill(mines.Laid ? (float)mines.Alive / BaseUpgrades.MineCount : 0f, SovietUI.Amber);
        string label;
        bool can;
        if (!mines.Laid) { label = $"Заложить\n{Pr(BaseUpgrades.MinefieldPrice)}"; can = Storage >= BaseUpgrades.MinefieldPrice; }
        else if (mines.Missing == 0) { label = "Все мины\nна месте"; can = false; }
        else { label = $"Восстановить ({mines.Missing})\n{Pr(mines.RearmCost)}"; can = Storage >= mines.RearmCost; }
        if (!mines.Laid || mines.Missing > 0)
            Look(card, BasePreview.Kind.Mines, -1, "Минное поле", price, () => true, () => WorldActions.TryLayMines(PlayerId), () => mines.Preview(true));
        Buy(card, label, can, () => WorldActions.TryLayMines(PlayerId));
    }

    // ---------- Command ----------

    void CommandTab(BaseDefense d)
    {
        var cc = d.Command;
        if (cc == null) { hintText = "Штаб недоступен"; return; }
        hintText = "Радар показывает карту вокруг базы. Ракетный удар: цель не ближе " + WarheadInfo.MinRange(WarheadKind.Iskander).ToString("0") + "-" + WarheadInfo.MinRange(WarheadKind.Nuke).ToString("0") + " м от базы и грузовика (у каждой ракеты своё)";
        Heading("Обнаружение");
        RadarCard(d);
        CamerasCard(d);
        Heading("Снабжение");
        MagnetCard();
        Heading("Командный центр");
        int ccPrice = BaseUpgrades.CommandCenterPrice;
        var card = Card(BaseIcon.Command, "Командный центр", cc.Built ? Badge.Owned : Afford(ccPrice), cc.Built ? "ПОСТРОЕН" : Storage >= ccPrice ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО",
            D("Командный центр", "Радар, антенна и ракетная шахта на территории базы. Нужен для запуска ракет."));
        Line(cc.Built ? "Радар, антенна и ракетная шахта" : SovietUI.Rich.Mute("Нужен для запуска ракет"));
        Buy(card, cc.Built ? "Построен" : $"Построить\n{Pr(ccPrice)}", !cc.Built && Storage >= ccPrice, () => WorldActions.TryBuildCommandCenter(PlayerId));
        if (!cc.Built) return;

        int upPrice = BaseUpgrades.FieldUplinkPrice;
        card = Card(BaseIcon.Uplink, "Узел полевой связи", cc.FieldUplink ? Badge.Owned : Afford(upPrice), cc.FieldUplink ? "УСТАНОВЛЕН" : Storage >= upPrice ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО",
            D("Узел полевой связи", "Ракетные удары можно вызывать из любой точки карты (K). Без узла пуск возможен только на базе."));
        Line(cc.FieldUplink ? "Пуск из любой точки карты (K)" : SovietUI.Rich.Mute("Без него пуск возможен только на базе"));
        Buy(card, cc.FieldUplink ? "Установлен" : $"Установить\n{Pr(upPrice)}", !cc.FieldUplink && Storage >= upPrice, () => WorldActions.TryBuyFieldUplink(PlayerId));

        Heading("Ракеты");
        // Mk1 / Mk2 selector so the list shows one generation at a time; Mk2 needs a one-time research.
        var gens = Row(60f);
        for (int g = 0; g < 2; g++)
        {
            int gen = g;
            var gb = SovietUI.FlatButton("Gen" + g, gens, () => { warheadGen = gen; dirty = true; }, out var gl, SovietUI.Size.Sub);
            gl.text = g == 0 ? "Mk1" : cc.Mk2Researched ? "Mk2" : "Mk2 (закрыто)";
            gl.color = warheadGen == g ? SovietUI.Amber : SovietUI.Cream;
            gb.GetComponent<UnityEngine.UI.Image>().color = warheadGen == g ? Color.white : new Color(0.6f, 0.6f, 0.6f, 1f);   // Button.image can be null for code-built buttons
            Fit(gb.gameObject, 0f, 52f, 1f);
        }
        if (warheadGen == 1 && !cc.Mk2Researched)
        {
            int rp = BaseUpgrades.Mk2ResearchPrice;
            card = Card(BaseIcon.Rocket, "Исследование Mk2", Afford(rp), Storage >= rp ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО",
                D("Исследование Mk2", "Открывает три ракеты Mk2: мини-ядерная (радиус x1,5), «Искандер» с объёмным взрывом, кассетная с двойным разделением."), 112f);
            Line("Мини-ядерная, «Искандер» и кассетная второго поколения");
            Buy(card, $"Исследовать\n{Pr(rp)}", Storage >= rp, () => WorldActions.TryResearchMk2(PlayerId));
        }
        for (int i = warheadGen * 3; i < warheadGen * 3 + 3 && (warheadGen == 0 || cc.Mk2Researched); i++)
        {
            var kind = (WarheadKind)i;
            int stock = cc.Stock(kind), max = WarheadInfo.MaxStock(kind), price = WarheadInfo.Price(kind);
            bool selected = cc.Selected == kind;
            var badge = stock >= max ? Badge.Owned : Afford(price);
            card = Card(BaseIcon.Rocket, WarheadInfo.Name(kind), badge, selected ? "ВЫБРАНА" : stock >= max ? "ШАХТА ПОЛНА" : badge == Badge.Available ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО",
                D(WarheadInfo.Name(kind), $"{WarheadInfo.Blurb(kind)}.\nРадиус {WarheadInfo.Radius(kind):0} м, перезарядка {WarheadInfo.Cooldown(kind) / 60f:0} мин, цель не ближе {WarheadInfo.MinRange(kind):0} м.\n{(cc.CooldownOf(kind) > 0f ? "Осталось: " + CommandCenter.FormatTime(cc.CooldownOf(kind)) : "Перезарядка не нужна")}"), 112f);
            Line($"В шахте: {SovietUI.Rich.Hi(stock.ToString())} / {max}" + (cc.CooldownOf(kind) > 0f ? "   " + CommandCenter.FormatTime(cc.CooldownOf(kind)) : ""));
            Pips(stock, max);
            Pair(card,
                stock >= max ? "Шахта полна" : $"Купить · {Pr(price)}", stock < max && Storage >= price, () => WorldActions.TryBuyWarhead(PlayerId, kind),
                selected ? "Выбрана" : "Выбрать", !selected, () => { cc.Selected = kind; return true; });
        }

        Heading("Пуск");
        string blocker = cc.LaunchBlocker();
        card = Card(BaseIcon.Rocket, "Пуск: " + WarheadInfo.Name(cc.Selected), blocker == null ? Badge.Available : Badge.Locked, blocker == null ? "ГОТОВ К ПУСКУ" : "НЕ ГОТОВ",
            D("Пуск", (blocker ?? "Готов к пуску") + $". Перезарядка {WarheadInfo.Cooldown(cc.Selected) / 60f:0} мин. Клавиша K на базе (с узлом связи — везде)."), 112f);
        Line(blocker == null ? SovietUI.Rich.Ok("готов к пуску") : SovietUI.Rich.Bad(blocker));
        Buy(card, "Выбрать цель\nна карте", blocker == null, () =>
        {
            game.garage.Close();
            cc.RequestTargeting(game);
            return false;
        });

        if (cc.CooldownLeft <= 0f) return;
        var rushKind = cc.Selected;
        int rush = BaseUpgrades.RushPrice(rushKind, cc.CooldownLeft);
        card = Card(BaseIcon.Rocket, "Перезарядка: " + WarheadInfo.Name(rushKind), Afford(rush), "ИДЁТ ПЕРЕЗАРЯДКА",
            D("Перезарядка", "Срочная подготовка ракеты за био: цена падает по мере перезарядки."), 112f);
        Line($"Осталось: {SovietUI.Rich.Hi(CommandCenter.FormatTime(cc.CooldownLeft))}");
        Buy(card, $"Ускорить\n{Pr(rush)}", Storage >= rush, () => WorldActions.TryRushCooldown(PlayerId, rushKind));
    }

    // Giga magnet (ROADMAP_2026_11 item 7): pulls every loose orb to the truck; reload in game time.
    void MagnetCard()
    {
        var badge = GigaMagnet.Built ? Badge.Owned : Afford(GigaMagnet.Price);
        string badgeText = !GigaMagnet.Built ? (badge == Badge.Available ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО") : GigaMagnet.Pulling ? "РАБОТАЕТ" : GigaMagnet.Cooldown > 0f ? "ПЕРЕЗАРЯДКА" : "ГОТОВ";
        var card = Card(BaseIcon.Magnet, "Гига-магнит", badge, badgeText, D("Гига-магнит", "Притягивает к грузовику все шарики на карте (био и опыт). Перезарядка идёт в игровом времени."));
        Line(!GigaMagnet.Built ? SovietUI.Rich.Mute("Притягивает все шарики к грузовику")
            : GigaMagnet.Pulling ? $"Тянет шарики, ещё {Mathf.CeilToInt(GigaMagnet.PullLeft)} с"
            : GigaMagnet.Cooldown > 0f ? $"Перезарядка: {SovietUI.Rich.Hi(CommandCenter.FormatTime(GigaMagnet.Cooldown))}" : SovietUI.Rich.Ok("готов"));
        if (!GigaMagnet.Built) Buy(card, $"Построить\n{Pr(GigaMagnet.Price)}", Storage >= GigaMagnet.Price, () => WorldActions.TryBuildMagnet(PlayerId));
        else Buy(card, GigaMagnet.Ready ? "Включить" : GigaMagnet.Pulling ? "Работает" : "Перезарядка", GigaMagnet.Ready, () => WorldActions.TryFireMagnet(PlayerId));
    }

    // Base radar (MAP_INTEL.md): live map around the base and a sector sweep further out.
    void RadarCard(BaseDefense d)
    {
        var radar = d.Radar;
        if (radar == null) return;
        int t = radar.Tier;
        bool max = t >= BaseUpgrades.MaxRadar;
        int price = max ? 0 : BaseUpgrades.RadarPrice[t];
        string now = t <= 0 ? "Не построен" : $"Вживую {BaseUpgrades.RadarLiveRadius(t):0} м, разведка до {BaseUpgrades.RadarScanRadius(t) / 1000f:0.#} км";
        string detail = t <= 0 ? "Радар показывает карту вокруг базы и предупреждает о налётах." :
            $"{BaseUpgrades.RadarName(t)}. Видно вживую: {BaseUpgrades.RadarLiveRadius(t):0} м, разведка до {BaseUpgrades.RadarScanRadius(t) / 1000f:0.#} км ({BaseUpgrades.RadarScanInterval(t):0} с на сектор). " +
            (t >= 2 ? "Предупреждает о налётах ещё на сборе. Сам открывает всю карту на 10 с раз в 10 минут." : "Предупреждает о налётах при выдвижении.");
        if (!max) detail += $"\nДалее: {BaseUpgrades.RadarName(t + 1)} — вживую {BaseUpgrades.RadarLiveRadius(t + 1):0} м, разведка до {BaseUpgrades.RadarScanRadius(t + 1) / 1000f:0.#} км" + (t + 1 >= 2 ? ", налёты ещё на сборе, обзор всей карты раз в 10 минут." : ".");
        detail += "\nВдали от радара и грузовика карта показывает то, что видели последним.";
        var card = Card(BaseIcon.Radar, t > 0 ? BaseUpgrades.RadarName(t) : "Радар", max ? Badge.Owned : Afford(price), max ? "МАКСИМУМ" : Storage >= price ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО", D("Радар", detail));
        Line(now);
        Pips(t, BaseUpgrades.MaxRadar);
        Buy(card, max ? "Лучший радар" : $"{(t == 0 ? "Построить" : "Улучшить")}\n{Pr(price)}", !max && Storage >= price, () => WorldActions.TryUpgradeRadar(PlayerId));
    }

    // Security cameras (BASE_CAMERAS.md): P switches the game camera to the base cameras.
    void CamerasCard(BaseDefense d)
    {
        var cams = d.Cameras;
        if (cams == null) return;
        int t = cams.Tier;
        bool max = t >= BaseUpgrades.MaxCameras;
        int price = max ? 0 : BaseUpgrades.CameraPrice[t];
        string next = max ? "" : t == 0 ? "Далее: 4 камеры по углам стен." : "Далее: ещё 4 камеры — у ворот и на длинных сторонах.";
        var card = Card(BaseIcon.Camera, "Камеры наблюдения", max ? Badge.Owned : Afford(price), max ? "ВСЕ КАМЕРЫ" : Storage >= price ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО",
            D("Камеры наблюдения", (t <= 0 ? "Не установлены. " : $"{BaseCameras.Name(t)}, камер: {cams.Count}. ") + "Клавиша P — смотреть с камер базы. " + next));
        Line(t <= 0 ? "Не установлены" : $"{BaseCameras.Name(t)}, камер: {cams.Count}. P — смотреть");
        Pips(t, BaseUpgrades.MaxCameras);
        Buy(card, max ? "Все камеры" : $"{(t == 0 ? "Установить" : "Добавить")}\n{Pr(price)}", !max && Storage >= price, () => WorldActions.TryUpgradeCameras(PlayerId));
    }

    // ---------- POIs (TOWNS.md) ----------

    void OutpostsTab()
    {
        var towns = TownSystem.Instance;
        if (towns == null) { hintText = "Нет объектов на карте"; return; }
        hintText = "Строятся на месте: E у проходной очищенного объекта. Ремонт до 70%, заправка, патроны";
        int shown = 0;
        foreach (var st in towns.Sites)
        {
            if (st.Owner != TownOwner.Outpost) continue;
            shown++;
            int hp = Mathf.RoundToInt(st.s.outpostHp / TownSystem.OutpostMaxHp(st) * 100f);
            bool two = st.s.outpostTier >= 2;
            var card = Card(BaseIcon.Outpost, st.Name, two ? Badge.Owned : Afford(TownSystem.UpgradeCost), two ? "ДВЕ БАШНИ" : Storage >= TownSystem.UpgradeCost ? "ДОСТУПНО" : "НЕ ХВАТАЕТ БИО",
                D(st.Name, $"Прочность {hp}%, башен: {st.s.outpostTier}. Вторая башня усиливает оборону заставы."), 110f);
            Line($"Прочность {hp}%, башен: {st.s.outpostTier}");
            Pips(st.s.outpostTier, 2);
            int site = st.index;
            Buy(card, two ? "Две башни" : $"Вторая башня\n{Pr(TownSystem.UpgradeCost)}", !two && Storage >= TownSystem.UpgradeCost, () => towns.TryUpgradeOutpost(site));
        }
        if (shown == 0)
        {
            Card(BaseIcon.Outpost, "Застав нет", Badge.Info, "НЕТ", D("Заставы", $"Постройка {TownSystem.BuildCost(false)} био, восстановление {TownSystem.BuildCost(true)} био."), 100f);
            Line(SovietUI.Rich.Mute($"Постройка {TownSystem.BuildCost(false)} био, восстановление {TownSystem.BuildCost(true)} био"));
        }
        Heading("Выжившие на базе");
        foreach (TownPerk p in System.Enum.GetValues(typeof(TownPerk)))
        {
            int n = towns.Perk(p);
            Card(BaseIcon.Survivor, TownSystem.PerkName(p) + (n > 0 ? $" ×{n}" : ""), n > 0 ? Badge.Owned : Badge.Info, n > 0 ? "НА БАЗЕ" : "НЕТ", D(TownSystem.PerkName(p), TownSystem.PerkText(p)), 100f);
            Line(n > 0 ? TownSystem.PerkText(p) : SovietUI.Rich.Mute(TownSystem.PerkText(p)));
        }
    }

    void MissionsTab()
    {
        var towns = TownSystem.Instance;
        if (towns == null) { hintText = "Нет заданий"; return; }
        hintText = $"Принято {towns.AcceptedCount} из 2. Награда приходит сразу, где бы ни был грузовик";
        var list = towns.Missions;
        if (list.Count == 0)
        {
            Card(BaseIcon.Mission, "Заданий пока нет", Badge.Info, "ПУСТО", D("Задания", "Новые появляются со временем."), 100f);
            Line(SovietUI.Rich.Mute("Новые появляются со временем"));
            return;
        }
        for (int i = 0; i < list.Count; i++)
        {
            var m = list[i];
            int mins = Mathf.Max(0, Mathf.CeilToInt(towns.MissionTimeLeft(m) / 60f));
            bool canAccept = !m.accepted && towns.AcceptedCount < 2;
            var card = Card(BaseIcon.Mission, towns.MissionTitle(m), m.accepted ? Badge.Owned : canAccept ? Badge.Available : Badge.Locked, m.accepted ? "ПРИНЯТО" : canAccept ? "ДОСТУПНО" : "ЛИМИТ 2",
                D(towns.MissionTitle(m), towns.MissionText(m) + $"\nНаграда: +{m.rewardBio} био, +{m.rewardXp} опыта. Осталось {mins} мин."), 110f);
            Line(SovietUI.Rich.Hi($"+{m.rewardBio} био, +{m.rewardXp} опыта") + $" · {mins} мин");
            int index = i;
            Buy(card, m.accepted ? "Принято" : "Принять", canAccept, () => towns.AcceptMission(index), 200f);
        }
    }
}
