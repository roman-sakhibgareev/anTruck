using System.Collections.Generic;
using UnityEngine;

// Anything that can be damaged by id: trucks, ants, anthills and construction sites.
public interface IDamageable
{
    int Id { get; }
    bool IsAlive { get; }
    void TakeDamage(float amount, int sourceId);
    void Kill(int sourceId);
}

// The single entry point for state changes that matter to every player: damage, death,
// repair, purchases. Targets are addressed by entity id (see EntityIds), never by object
// reference, so later these calls can come from / be sent over the network unchanged.
public static class WorldActions
{
    static readonly Dictionary<int, IDamageable> targets = new Dictionary<int, IDamageable>();

    public static void Register(IDamageable target)
    {
        if (target.Id != 0) targets[target.Id] = target;
    }

    public static void Unregister(int id) => targets.Remove(id);

    public static void Clear() => targets.Clear();

    public static IDamageable Find(int id) => targets.TryGetValue(id, out var t) ? t : null;

    // Damage 'amount' to entity 'targetId', caused by entity 'sourceId' (0 = world).
    public static bool ApplyDamage(int targetId, float amount, int sourceId)
    {
        var target = Find(targetId);
        if (target == null || !target.IsAlive || amount <= 0f) return false;
        target.TakeDamage(amount, sourceId);
        return true;
    }

    public static bool Kill(int targetId, int sourceId)
    {
        var target = Find(targetId);
        if (target == null || !target.IsAlive) return false;
        target.Kill(sourceId);
        return true;
    }

    public static void Repair(int truckId, float amount)
    {
        var truck = TruckEntity.Find(truckId);
        if (truck != null && amount > 0f) truck.Health.Heal(amount);
    }

    // Pours fuel into a truck, returns the litres that fitted (refuelling in the hangar, BaseController.ServiceInHangar).
    public static float Refuel(int truckId, float litres)
    {
        var truck = TruckEntity.Find(truckId);
        return truck != null && truck.Fuel != null && litres > 0f ? truck.Fuel.Add(litres) : 0f;
    }

    // Base repairs from the garage ("База" tab), paid from the shared storage. Allowed with ants inside (only truck healing is blocked). rebuild: put destroyed ones back instead of fixing damaged ones.
    public static bool TryRepairBase(int playerId, StructureKind kind, bool rebuild)
    {
        var game = GameManager.Instance;
        var defense = game != null ? game.baseController.defense : null;
        if (defense == null || game.IsDefeated || game.TruckOfPlayer(playerId) == null) return false;
        int cost = rebuild ? defense.RebuildCost(kind, out int count) : defense.RepairCost(kind, out _, out count);
        if (count == 0 || !game.baseController.TrySpend(cost)) return false;
        if (rebuild) defense.Rebuild(kind);
        else defense.Repair(kind);
        game.Save();
        return true;
    }

    // Gun tier 2 for all four base towers (twin 12.7 mm). Needs all four standing.
    public static bool TryUpgradeTowers(int playerId)
    {
        var game = GameManager.Instance;
        var towers = game != null && game.baseController.defense != null ? game.baseController.defense.Towers : null;
        if (towers == null || towers.Tier >= towers.MaxTier || !towers.AllStanding || game.TruckOfPlayer(playerId) == null) return false;
        int price = towers.settings.towerTiers[towers.Tier].price;
        if (!game.baseController.TrySpend(price)) return false;
        towers.SetTier(towers.Tier + 1);
        game.Save();
        return true;
    }

    // Wall tier 2 for every perimeter segment and the gate (more health, reinforced look).
    public static bool TryUpgradeWalls(int playerId)
    {
        var game = GameManager.Instance;
        var defense = game != null ? game.baseController.defense : null;
        if (defense == null || defense.WallTier >= defense.MaxWallTier || game.TruckOfPlayer(playerId) == null) return false;
        int price = defense.WallTierDef(defense.WallTier + 1).price;
        if (!game.baseController.TrySpend(price)) return false;
        defense.SetWallTier(defense.WallTier + 1);
        game.Save();
        return true;
    }

    // Takes the weapon off a mount (nothing is refunded).
    public static bool TryRemoveWeapon(int playerId, int mountIndex)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Health.IsDead || truck.Loadout.GetWeapon(mountIndex) == null) return false;
        truck.Loadout.InstallWeapon(mountIndex, null);
        game.Save();
        return true;
    }

    // Buys one more belt slot of 'type' for the weapon type on a mount (AMMO_BELT.md): AmmoInfo.Price(type) per slot,
    // the same for the 1st..4th. Only the right to use it is bought; putting it on a belt slot is TrySetBeltSlot.
    public static bool TryBuyAmmoSlot(int playerId, int mountIndex, AmmoType type)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Ammo == null || truck.Health.IsDead || type == AmmoType.Standard) return false;
        var part = truck.Loadout.GetWeapon(mountIndex);
        if (part == null || part.weapon == null || !part.weapon.Accepts(type)) return false;
        if (truck.Ammo.OwnedSlots(part, type) >= AmmoInfo.BeltSlots) return false;
        if (!game.baseController.TrySpend(AmmoInfo.Price(type))) return false;
        truck.Ammo.GrantSlot(part, type);
        game.Save();
        return true;
    }

    // Puts a kind on a belt slot of a mount (free; the kind must be bought for the weapon with a free slot left).
    public static bool TrySetBeltSlot(int playerId, int mountIndex, int slot, AmmoType type)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Ammo == null || truck.Health.IsDead) return false;
        if (!truck.Ammo.SetSlot(mountIndex, slot, type)) return false;
        game.Save();
        return true;
    }

    // Buys a truck skill (SKILLS.md) with base biomass. Once per skill; cards for it join the level-up pool.
    public static bool TryBuySkill(int playerId, SkillType skill)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Skills == null || truck.Health.IsDead || truck.Skills.Owns(skill)) return false;
        if (!game.baseController.TrySpend(SkillInfo.Price(skill))) return false;
        truck.Skills.Grant(skill);
        game.Save();
        return true;
    }

    // Engine upgrades (ENGINE_UPGRADES.md). Price of the next stage of the installed engine, 0 when all are bought.
    public static int EngineStagePrice(int stage) => stage >= 0 && stage < EngineConfig.StageCount ? EngineConfig.Stages[stage].price : 0;

    // Buys the next stage (1 -> 2 -> 3, in order) of the installed engine.
    public static bool TryBuyEngineStage(int playerId)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Engine == null || truck.Health.IsDead || truck.Loadout.Previewing) return false;
        int stage = truck.Engine.Stage;
        if (stage >= EngineConfig.StageCount || !game.baseController.TrySpend(EngineStagePrice(stage))) return false;
        truck.Engine.GrantStage();
        game.Save();
        return true;
    }

    // Swaps the engine for the next, stronger one; the stages of the old engine are gone, the new one starts at stage 0.
    public static bool TryBuyEngineSwap(int playerId)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Engine == null || truck.Health.IsDead || truck.Loadout.Previewing || !truck.Engine.HasNextEngine) return false;
        if (!game.baseController.TrySpend(EngineConfig.Engines[truck.Engine.EngineIndex + 1].swapPrice)) return false;
        truck.Engine.SwapToNext();
        game.Save();
        return true;
    }

    // Puts the truck on an unlocked chassis (a truck model towed to the base). Free, in the garage.
    public static bool TrySelectChassis(int playerId, string chassisId)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Chassis == null || truck.Health.IsDead || !truck.InGarage) return false;
        if (!game.baseController.IsTruckUnlocked(chassisId) || truck.Chassis.Current == chassisId) return false;
        truck.Chassis.Select(chassisId);
        // Guns too heavy for the new chassis go to storage (WeaponDefinition.minChassisMassKg).
        var spec = TruckSpecs.Get(chassisId);
        for (int m = 0; m < truck.Weapons.TruckMountCount; m++)
        {
            var on = truck.Loadout.GetWeapon(m);
            if (on != null && on.weapon != null && !on.weapon.FitsChassis(spec)) truck.Loadout.InstallWeapon(m, null);
        }
        game.Save();
        return true;
    }

    // Price of the next gun trailer (TruckTrailers.Prices), 0 when the train is full.
    public static int TrailerPrice(int owned) => owned >= 0 && owned < TruckTrailers.Max ? TruckTrailers.Prices[owned] : 0;

    // Buys the next gun trailer (max 2, the second hangs behind the first). Stays until the truck dies. TRAILERS.md.
    public static bool TryBuyTrailer(int playerId)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Health.IsDead || truck.Trailers == null) return false;
        int owned = truck.Loadout.CommittedTrailerCount;
        if (owned >= TruckTrailers.Max || truck.Loadout.Previewing) return false;
        if (!game.baseController.TrySpend(TrailerPrice(owned))) return false;
        truck.Loadout.SetTrailerCount(owned + 1);
        game.Save();
        return true;
    }

    // Buys (first time) or just switches to a platform of the truck: single platform / racks with more mounts.
    public static bool TryBuyMountSet(int playerId, int set)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Health.IsDead || set < 0 || set >= truck.Weapons.mountSets.Length) return false;
        var loadout = truck.Loadout;
        if (truck.Weapons.ActiveSet == set) return false;
        if (!loadout.OwnsMountSet(set) && !game.baseController.TrySpend(truck.Weapons.mountSets[set].price)) return false;
        loadout.SetMountSet(set);
        game.Save();
        return true;
    }

    // What putting weapon 'part' on 'mount' costs (see Docs/Design/GARAGE_WEAPONS.md): 0 when a spare
    // one is in storage; a twin whose single is not at hand also pays for that single.
    // usesSingle: the twin is built from a single that is on the mount / in storage (it is used up).
    public static int WeaponCost(TruckLoadout loadout, TruckPart part, int mount, out bool fromStorage, out bool usesSingle)
    {
        fromStorage = loadout.WeaponSpare(part) > 0;
        usesSingle = false;
        if (fromStorage) return 0;
        int cost = part.price;
        var single = part.upgradeOf;
        if (single != null)
        {
            usesSingle = loadout.CommittedWeapon(mount) == single || loadout.WeaponSpare(single) > 0;
            if (!usesSingle) cost += single.price;
        }
        return cost;
    }

    // Buys a garage part for the player's truck with biomass from the shared base storage.
    // Weapons go on 'mountIndex'. A weapon stays owned when taken off or replaced, so putting an
    // owned one back is free; buying a new copy raises the owned count.
    public static bool TryPurchasePart(int playerId, string partId, int mountIndex = 0)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        var part = truck != null ? truck.Loadout.catalog.Find(partId) : null;
        if (part == null || truck.Health.IsDead) return false;

        var loadout = truck.Loadout;
        bool installed = part.slot == PartSlot.Weapon ? loadout.GetWeapon(mountIndex) == part : loadout.Get(part.slot) == part;
        if (installed) return false;

        if (part.slot == PartSlot.Weapon)
        {
            if (mountIndex < 0 || mountIndex >= truck.Weapons.MountCount) return false;
            // The weight gate is about the truck chassis; a trailer carries its gun on its own axle.
            if (part.weapon != null && !truck.Weapons.IsTrailerMount(mountIndex) && !part.weapon.FitsChassis(TruckSpecs.Get(loadout.CommittedChassis))) return false;
            loadout.EnsureStock(); // what is on the mounts now is owned, so replacing it moves it to storage
            int cost = WeaponCost(loadout, part, mountIndex, out bool fromStorage, out bool usesSingle);
            if (!game.baseController.TrySpend(cost)) return false;
            if (!fromStorage)
            {
                loadout.AddWeaponStock(part);
                if (usesSingle) loadout.AddWeaponStock(part.upgradeOf, -1);
            }
            loadout.InstallWeapon(mountIndex, part);
            game.Save();
            return true;
        }

        if (part.upgradeOf != null && loadout.GetWeapon(mountIndex) != part.upgradeOf) return false;
        if (part.slot == PartSlot.Cargo && !part.isDefault) return false;   // no carry limit any more: cargo tiers are off sale
        if (!game.baseController.TrySpend(part.price)) return false;
        loadout.Install(part);
        game.Save();
        return true;
    }
}
