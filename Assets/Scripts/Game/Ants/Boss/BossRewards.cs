using System.Collections.Generic;
using UnityEngine;

// Choose-1-of-3 reward after a boss kill (BOSSES.md). Always: a trophy weapon a notch above the best gun on the truck; plus one
// free base upgrade or a weapon optics level; plus level-up cards or a supply drop. Strength grows with the boss index.
public class BossOffer
{
    public string title, desc;
    public System.Func<bool> apply;
}

public static class BossRewards
{
    static readonly int[] SupplyBio = { 1200, 2400, 4200, 7000, 11000, 18000 };
    static readonly CardTier[] CardTiers = { CardTier.Rare, CardTier.Rare, CardTier.Epic, CardTier.Epic, CardTier.Legendary, CardTier.Legendary };

    public static List<BossOffer> Roll(BossDef def, TruckEntity truck)
    {
        var list = new List<BossOffer>();
        int idx = (int)def.kind;
        var w = WeaponOffer(truck, idx);
        if (w != null) list.Add(w);
        list.Add(Random.value < 0.5f ? BaseOffer(truck) : OpticsOffer(truck));
        list.Add(Random.value < 0.5f ? CardsOffer(truck, idx) : SupplyOffer(idx));
        while (list.Count < 3) list.Add(SupplyOffer(idx));
        return list;
    }

    static int Best(TruckLoadout lo)
    {
        int best = 0;
        for (int m = 0; m < 8; m++)
        {
            var p = lo.GetWeapon(m);
            if (p != null) best = Mathf.Max(best, p.basePrice);
        }
        return best;
    }

    static BossOffer WeaponOffer(TruckEntity truck, int idx)
    {
        var lo = truck.Loadout;
        var list = lo.catalog.ForSlot(PartSlot.Weapon);
        int best = Best(lo);
        TruckPart pick = null, top = null;
        foreach (var p in list)
        {
            if (p == null || p.secretOnly || p.weapon == null) continue;
            if (top == null || p.basePrice > top.basePrice) top = p;
            if (p.basePrice <= best * 1.1f + 1) continue;
            if (pick == null || p.basePrice < pick.basePrice) pick = p;
        }
        if (pick == null) pick = top;
        if (pick == null) return null;
        var part = pick;
        return new BossOffer
        {
            title = "Трофейное оружие",
            desc = part.displayName + "\nляжет на склад гаража",
            apply = () => { lo.AddWeaponStock(part, 1); return true; },
        };
    }

    static BossOffer BaseOffer(TruckEntity truck)
    {
        return new BossOffer
        {
            title = "Улучшение базы",
            desc = "Бесплатно: стены, башни,\nгараж, мины или лампы",
            apply = () =>
            {
                int pid = truck.PlayerId;
                BaseController.FreeUpgrade = true;
                try
                {
                    return WorldActions.TryUpgradeWalls(pid) || WorldActions.TryBuildWallLayer(pid) || WorldActions.TryUpgradeThorns(pid)
                        || WorldActions.TryUpgradeGarage(pid) || WorldActions.TryUpgradeRadar(pid) || WorldActions.TryUpgradeCameras(pid)
                        || WorldActions.TryUpgradeLamps(pid) || WorldActions.TryLayMines(pid);
                }
                finally { BaseController.FreeUpgrade = false; }
            },
        };
    }

    static BossOffer OpticsOffer(TruckEntity truck)
    {
        return new BossOffer
        {
            title = "Улучшение оружия",
            desc = "Оптика +1 уровень\nна всех стволах",
            apply = () =>
            {
                bool any = false;
                BaseController.FreeUpgrade = true;
                try { for (int m = 0; m < 8; m++) any |= WorldActions.TryBuyOptics(truck.PlayerId, m); }
                finally { BaseController.FreeUpgrade = false; }
                return any;
            },
        };
    }

    static BossOffer CardsOffer(TruckEntity truck, int idx)
    {
        var tier = CardTiers[Mathf.Clamp(idx, 0, 5)];
        return new BossOffer
        {
            title = "Карты усиления",
            desc = "Урон и скорострельность\n(" + tier + ")",
            apply = () =>
            {
                var rng = new System.Random();
                truck.Stats.ApplyPick(Cards.Roll(rng, UpgradeType.Damage, tier));
                truck.Stats.ApplyPick(Cards.Roll(rng, UpgradeType.FireRate, tier));
                return true;
            },
        };
    }

    static BossOffer SupplyOffer(int idx)
    {
        int bio = Balance.Price(SupplyBio[Mathf.Clamp(idx, 0, 5)]);
        return new BossOffer
        {
            title = "Склад снабжения",
            desc = "+" + bio + " биомассы\nна склад базы",
            apply = () => { GameManager.Instance.baseController.Storage += bio; return true; },
        };
    }

    // Applies the chosen offer; a failed one (nothing left to upgrade) pays out supplies instead.
    public static void Apply(BossOffer offer, BossDef def)
    {
        bool ok = false;
        try { ok = offer.apply(); } catch (System.Exception e) { Debug.LogException(e); }
        var ui = GameManager.Instance.ui;
        if (!ok)
        {
            SupplyOffer((int)def.kind).apply();
            if (ui != null) ui.ShowToast("Всё улучшено: награда выдана складом снабжения", 4f);
        }
        else if (ui != null) ui.ShowToast("Награда получена: " + offer.title, 4f);
        GameManager.Instance.Save();
    }
}
