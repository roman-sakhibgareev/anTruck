using UnityEngine;

// Quote rules only. WorldActions owns spending, installation and saving.
public static class GaragePricing
{
    // Price of raising Repair from level 'owned' to 'target': the skipped levels are paid too.
    public static int RepairLevelsPrice(int owned, int target)
    {
        int sum = 0;
        for (int l = owned + 1; l <= target && l <= SkillInfo.RepairMaxLevel; l++) sum += SkillInfo.RepairPrice(l);
        return sum;
    }

    // Engine upgrades (ENGINE_UPGRADES.md). Price of the next stage of the installed engine, 0 when all are bought.
    public static int EngineStagePrice(int stage) => stage >= 0 && stage < EngineConfig.StageCount ? EngineConfig.Stages[stage].price : 0;

    // Price of reaching stage index 'target' (0-based) from 'owned' stages: the skipped lower stages are paid too.
    public static int EngineStagesPrice(int owned, int target)
    {
        int sum = 0;
        for (int s = Mathf.Max(0, owned); s <= target && s < EngineConfig.StageCount; s++) sum += EngineConfig.Stages[s].price;
        return sum;
    }

    // Price of the next gun trailer (TruckTrailers.Prices), 0 when the train is full.
    public static int TrailerPrice(int owned) => owned >= 0 && owned < TruckTrailers.Max ? TruckTrailers.Prices[owned] : 0;

    // Price of owning trailer index 'target' (0-based) from 'owned': the trailers in front of it are paid too.
    public static int TrailersPrice(int owned, int target)
    {
        int sum = 0;
        for (int i = Mathf.Max(0, owned); i <= target && i < TruckTrailers.Max; i++) sum += TruckTrailers.Prices[i];
        return sum;
    }

    // An upgrade consumes the highest available ancestor on this mount or in storage.
    // Skipped tiers are paid too; usesSingle also covers an x2 consumed by an x4 upgrade.
    public static int WeaponCost(TruckLoadout loadout, TruckPart part, int mount, out bool fromStorage, out bool usesSingle)
        => WeaponCost(loadout, part, mount, out fromStorage, out usesSingle, out _);

    // fromTruck: no spare in storage, but a parked truck carries one: free, it is taken off that truck (the name).
    public static int WeaponCost(TruckLoadout loadout, TruckPart part, int mount, out bool fromStorage, out bool usesSingle, out string fromTruck)
    {
        fromStorage = loadout.WeaponSpare(part) > 0;
        usesSingle = false;
        fromTruck = fromStorage ? null : loadout.ParkedTruckWith(part);
        if (fromStorage || fromTruck != null) return 0;
        var ancestor = WeaponUpgradeBase(loadout, part, mount);
        usesSingle = ancestor != null;
        return part.FullPrice - (ancestor != null ? ancestor.FullPrice : 0);
    }

    internal static TruckPart WeaponUpgradeBase(TruckLoadout loadout, TruckPart part, int mount)
    {
        var ancestor = part.upgradeOf;
        for (int i = 0; i < 4 && ancestor != null; i++, ancestor = ancestor.upgradeOf)
            if (loadout.CommittedWeapon(mount) == ancestor || loadout.WeaponSpare(ancestor) > 0)
                return ancestor;
        return null;
    }

    // What a tiered (non-weapon) part costs: buying above the installed tier also pays every skipped tier
    // between them (catalog order = tier order). A lower tier just costs its own price.
    public static int PartCost(TruckLoadout loadout, TruckPart part)
    {
        if (part == null) return 0;
        var tiers = loadout.catalog.ForSlot(part.slot);
        int target = tiers.IndexOf(part);
        int owned = tiers.IndexOf(loadout.CommittedPart(part.slot));
        if (target <= owned || target < 0) return part.price;
        int sum = 0;
        for (int i = Mathf.Max(0, owned + 1); i <= target; i++) sum += tiers[i].price;
        return sum;
    }

    // Number of tiers bought along with 'part' below it (0 when it is the next tier or lower).
    public static int SkippedTiers(TruckLoadout loadout, TruckPart part)
    {
        var tiers = loadout.catalog.ForSlot(part.slot);
        return Mathf.Max(0, tiers.IndexOf(part) - Mathf.Max(0, tiers.IndexOf(loadout.CommittedPart(part.slot))) - 1);
    }

}
