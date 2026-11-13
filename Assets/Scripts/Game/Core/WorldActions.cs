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
    // 'tag' names the damage kind for the session log ("ram", "bite", "spike", "impact"; untagged = "other").
    public static bool ApplyDamage(int targetId, float amount, int sourceId, string tag = null)
    {
        var target = Find(targetId);
        if (target == null || !target.IsAlive || amount <= 0f) return false;
        if (target is TruckHealth) SessionLog.Hurt(tag, amount);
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
        if (truck == null || amount <= 0f) return;
        truck.Health.Heal(amount);
        // Trailers mend at the same pace (the same share of their max health).
        if (truck.Trailers != null && truck.Trailers.Count > 0 && truck.Health.Max > 0f) truck.Trailers.Repair(amount / truck.Health.Max);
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

    // ---------- Base rework (BASE_REWORK.md): every purchase is paid from the shared storage and saved ----------

    static BaseDefense DefenseFor(int playerId, out GameManager game)
    {
        game = GameManager.Instance;
        if (game == null || game.IsDefeated || game.baseController.defense == null || game.TruckOfPlayer(playerId) == null) return null;
        return game.baseController.defense;
    }

    // Puts a weapon part on one tower (price = the part's price, nothing refunded for the old gun).
    public static bool TrySetTowerGun(int playerId, int tower, string partId)
    {
        var defense = DefenseFor(playerId, out var game);
        var towers = defense != null ? defense.Towers : null;
        if (towers == null || tower < 0 || tower >= towers.Towers.Count) return false;
        var t = towers.Towers[tower];
        var part = towers.Weapons().Find(p => p.id == partId);
        if (part == null || t.part == part || t.structure.destroyed || TownSystem.LockReason(part) != null || !game.baseController.TrySpend(part.FullPrice)) return false;
        towers.SetGun(t, part);
        game.Save();
        return true;
    }

    // Loads a tower with one ammo kind: bought once per tower (AmmoInfo.Price), switching to an owned kind is free.
    public static bool TrySetTowerAmmo(int playerId, int tower, AmmoType ammo)
    {
        var defense = DefenseFor(playerId, out var game);
        var towers = defense != null ? defense.Towers : null;
        if (towers == null || tower < 0 || tower >= towers.Towers.Count) return false;
        var t = towers.Towers[tower];
        if (t.def == null || !t.def.Accepts(ammo) || t.ammo == ammo) return false;
        if (!t.Owns(ammo))
        {
            if (!game.baseController.TrySpend(AmmoInfo.TowerPrice(ammo))) return false;
            towers.GrantAmmo(t, ammo);
        }
        towers.SetAmmo(t, ammo);
        game.Save();
        return true;
    }

    // Next outer wall ring (1 or 2 extra layers).
    public static bool TryBuildWallLayer(int playerId)
    {
        var defense = DefenseFor(playerId, out var game);
        if (defense == null || defense.WallLayers >= BaseUpgrades.MaxLayers) return false;
        if (!game.baseController.TrySpend(BaseUpgrades.LayerPrice[defense.WallLayers])) return false;
        defense.SetWallLayers(defense.WallLayers + 1);
        game.Save();
        return true;
    }

    // Spikes (1), then spikes + barbed wire (2), on every standing wall ring.
    public static bool TryUpgradeThorns(int playerId)
    {
        var defense = DefenseFor(playerId, out var game);
        if (defense == null || defense.ThornTier >= BaseUpgrades.MaxThorns) return false;
        if (!game.baseController.TrySpend(BaseUpgrades.ThornPrice[defense.ThornTier])) return false;
        defense.SetThorns(defense.ThornTier + 1);
        game.Save();
        return true;
    }

    public static bool TrySetPaint(int playerId, int paint)
    {
        var defense = DefenseFor(playerId, out var game);
        if (defense == null || paint < 0 || paint >= BaseUpgrades.PaintCount || paint == defense.Paint) return false;
        if (!game.baseController.TrySpend(BaseUpgrades.Paints[paint].price)) return false;
        defense.SetPaint(paint);
        game.Save();
        return true;
    }

    public static bool TryUpgradeLamps(int playerId)
    {
        var defense = DefenseFor(playerId, out var game);
        if (defense == null || defense.LampTier >= BaseUpgrades.MaxLamps) return false;
        if (!game.baseController.TrySpend(BaseUpgrades.LampPrice[defense.LampTier])) return false;
        defense.SetLamps(defense.LampTier + 1);
        game.Save();
        return true;
    }

    // Lays the minefield the first time, later re-arms the mines that went off (per mine).
    public static bool TryLayMines(int playerId)
    {
        var defense = DefenseFor(playerId, out var game);
        var mines = defense != null ? defense.Mines : null;
        if (mines == null) return false;
        int price = mines.Laid ? mines.RearmCost : BaseUpgrades.MinefieldPrice;
        if (mines.Laid && mines.Missing == 0) return false;
        if (!game.baseController.TrySpend(price)) return false;
        mines.LayOrRearm();
        game.Save();
        return true;
    }

    // ---------- Radar (MAP_INTEL.md) ----------

    public static bool TryUpgradeRadar(int playerId)
    {
        var defense = DefenseFor(playerId, out var game);
        var radar = defense != null ? defense.Radar : null;
        if (radar == null || radar.Tier >= BaseUpgrades.MaxRadar) return false;
        if (!game.baseController.TrySpend(BaseUpgrades.RadarPrice[radar.Tier])) return false;
        radar.SetTier(radar.Tier + 1);
        game.Save();
        return true;
    }

    // ---------- Security cameras (BASE_CAMERAS.md) ----------

    public static bool TryUpgradeCameras(int playerId)
    {
        var defense = DefenseFor(playerId, out var game);
        var cams = defense != null ? defense.Cameras : null;
        if (cams == null || cams.Tier >= BaseUpgrades.MaxCameras) return false;
        if (!game.baseController.TrySpend(BaseUpgrades.CameraPrice[cams.Tier])) return false;
        cams.SetTier(cams.Tier + 1);
        game.Save();
        return true;
    }

    // ---------- Giga magnet (ROADMAP_2026_11 item 7) ----------

    public static bool TryBuildMagnet(int playerId)
    {
        var defense = DefenseFor(playerId, out var game);
        if (defense == null || GigaMagnet.Built || !game.baseController.TrySpend(GigaMagnet.Price)) return false;
        GigaMagnet.Build();
        game.Save();
        return true;
    }

    public static bool TryFireMagnet(int playerId) => DefenseFor(playerId, out _) != null && GigaMagnet.Fire();

    // ---------- Command center / mini-nuke (COMMAND_CENTER_NUKE.md) ----------

    public static bool TryBuildCommandCenter(int playerId)
    {
        var defense = DefenseFor(playerId, out var game);
        var cc = defense != null ? defense.Command : null;
        if (cc == null || cc.Built || !game.baseController.TrySpend(BaseUpgrades.CommandCenterPrice)) return false;
        cc.SetBuilt(true);
        game.Save();
        return true;
    }

    public static bool TryBuyFieldUplink(int playerId)
    {
        var defense = DefenseFor(playerId, out var game);
        var cc = defense != null ? defense.Command : null;
        if (cc == null || !cc.Built || cc.FieldUplink || !game.baseController.TrySpend(BaseUpgrades.FieldUplinkPrice)) return false;
        cc.SetFieldUplink(true);
        game.Save();
        return true;
    }

    public static bool TryResearchMk2(int playerId)
    {
        var defense = DefenseFor(playerId, out var game);
        var cc = defense != null ? defense.Command : null;
        if (cc == null || !cc.Built || cc.Mk2Researched || !game.baseController.TrySpend(BaseUpgrades.Mk2ResearchPrice)) return false;
        cc.SetMk2Researched(true);
        game.Save();
        return true;
    }

    public static bool TryBuyWarhead(int playerId, WarheadKind kind = WarheadKind.Nuke)
    {
        var defense = DefenseFor(playerId, out var game);
        var cc = defense != null ? defense.Command : null;
        if (cc == null || !cc.Built || (WarheadInfo.IsMk2(kind) && !cc.Mk2Researched) || cc.Stock(kind) >= WarheadInfo.MaxStock(kind) || !game.baseController.TrySpend(WarheadInfo.Price(kind))) return false;
        cc.AddWarhead(kind);
        game.Save();
        return true;
    }

    // Finishes the silo reload at once for bio (price falls with the time left).
    public static bool TryRushCooldown(int playerId, WarheadKind kind)
    {
        var defense = DefenseFor(playerId, out var game);
        var cc = defense != null ? defense.Command : null;
        if (cc == null || !cc.Built || cc.CooldownOf(kind) <= 0f) return false;
        int price = BaseUpgrades.RushPrice(kind, cc.CooldownOf(kind));
        if (!game.baseController.TrySpend(price)) return false;
        cc.FinishCooldown(kind);
        game.Save();
        return true;
    }

    // Launches the missile at a map point (warhead consumed, cooldown starts). Refusals toast the reason.
    public static bool TryLaunchNuke(int playerId, Vector3 target)
    {
        var defense = DefenseFor(playerId, out var game);
        var cc = defense != null ? defense.Command : null;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (cc == null || truck == null || !cc.TryLaunch(truck.Id, target)) return false;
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

    // Mk2 garage: x2 health and the panel texture.
    public static bool TryUpgradeGarage(int playerId)
    {
        var game = GameManager.Instance;
        var defense = game != null ? game.baseController.defense : null;
        if (defense == null || defense.GarageTier >= BaseDefense.MaxGarageTier || game.TruckOfPlayer(playerId) == null) return false;
        if (!game.baseController.TrySpend(defense.settings.garageMk2Price)) return false;
        defense.SetGarageTier(defense.GarageTier + 1);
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
        if (!game.baseController.TrySpend(AmmoInfo.Price(type, part))) return false;
        truck.Ammo.GrantSlot(part, type);
        game.Save();
        return true;
    }

    // Buys the next optics tier (Mk1..Mk3, WEAPON_RANGES.md) for the weapon type on a mount: WeaponOptics.Price, tiers in order.
    public static bool TryBuyOptics(int playerId, int mountIndex)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Health.IsDead) return false;
        var part = truck.Loadout.GetWeapon(mountIndex);
        if (part == null || part.weapon == null) return false;
        int next = WeaponOptics.Level(truck.State, part) + 1;
        if (next > WeaponOptics.Tiers) return false;
        if (!game.baseController.TrySpend(WeaponOptics.Price(part, next))) return false;
        WeaponOptics.SetLevel(truck.State, part, next);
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

    // Price of raising Repair from level 'owned' to 'target': the skipped levels are paid too.
    public static int RepairLevelsPrice(int owned, int target)
    {
        int sum = 0;
        for (int l = owned + 1; l <= target && l <= SkillInfo.RepairMaxLevel; l++) sum += SkillInfo.RepairPrice(l);
        return sum;
    }

    // Raises the always-available Repair skill (SKILLS.md, 1 -> 4) to 'target' (-1 = next level), paying every level on the way.
    public static bool TryUpgradeRepair(int playerId, int target = -1)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Skills == null || truck.Health.IsDead) return false;
        int owned = truck.Skills.RepairLevel;
        if (target < 0) target = owned + 1;
        if (target <= owned || target > SkillInfo.RepairMaxLevel || !game.baseController.TrySpend(RepairLevelsPrice(owned, target))) return false;
        truck.Skills.SetRepairLevel(target);
        game.Save();
        return true;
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

    // Buys stage index 'target' (0-based; -1 = the next one) of the installed engine. Stages below it that are not
    // owned yet come with it, so the price is the sum of all of them.
    public static bool TryBuyEngineStage(int playerId, int target = -1)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Engine == null || truck.Health.IsDead || truck.Loadout.Previewing) return false;
        int stage = truck.Engine.Stage;
        if (target < 0) target = stage;
        if (stage >= EngineConfig.StageCount || target < stage || target >= EngineConfig.StageCount) return false;
        if (!game.baseController.TrySpend(EngineStagesPrice(stage, target))) return false;
        truck.Engine.GrantStage(target - stage + 1);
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
        if (truck == null || truck.Chassis == null || truck.Health.IsDead || !(truck.InGarage || TestPolygon.Contains(truck.transform.position))) return false;
        if (!game.baseController.IsTruckUnlocked(chassisId) || truck.Chassis.Current == chassisId) return false;
        // The old truck keeps its guns (parked); the new one gets its own (TruckLoadout.RefitMounts).
        truck.Chassis.Select(chassisId);
        game.Save();
        return true;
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

    // Buys gun trailer index 'target' (-1 = the next one; max 2, the second hangs behind the first), with any
    // missing trailer in front of it. Stays until the truck dies. TRAILERS.md.
    public static bool TryBuyTrailer(int playerId, int target = -1)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Health.IsDead || truck.Trailers == null) return false;
        if (truck.Loadout.CommittedTrailerLayout == TruckTrailers.HeavyLayout) return false;   // two small OR one heavy
        int owned = truck.Loadout.CommittedTrailerCount;
        if (target < 0) target = owned;
        if (owned >= TruckTrailers.Max || target < owned || target >= TruckTrailers.Max || truck.Loadout.Previewing) return false;
        if (!game.baseController.TrySpend(TrailersPrice(owned, target))) return false;
        truck.Loadout.SetTrailerCount(target + 1);
        game.Save();
        return true;
    }

    // Buys the heavy tandem trailer (rocket artillery). Only without small trailers: the truck tows two small OR one heavy.
    public static bool TryBuyHeavyTrailer(int playerId)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Health.IsDead || truck.Trailers == null || truck.Loadout.Previewing) return false;
        if (truck.Loadout.CommittedTrailerLayout != 0) return false;
        if (!game.baseController.TrySpend(TruckTrailers.HeavyPrice)) return false;
        truck.Loadout.SetTrailerLayout(TruckTrailers.HeavyLayout);
        game.Save();
        return true;
    }

    // Next armor tier for trailer 'index' (TruckTrailers.ArmorPrice). TRAILERS.md.
    public static bool TryBuyTrailerArmor(int playerId, int index)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Health.IsDead || truck.Trailers == null || truck.Loadout.Previewing) return false;
        var tr = truck.Trailers;
        if (index < 0 || index >= tr.Count || tr.ArmorOf(index) >= TruckTrailers.MaxArmor) return false;
        int tier = tr.ArmorOf(index) + 1;
        if (!game.baseController.TrySpend(TruckTrailers.ArmorPrice(tr.KindOf(index), tier))) return false;
        tr.SetArmor(index, tier);
        game.Save();
        return true;
    }

    // Takes the last gun trailer (or the heavy one) off (no refund; its gun goes back to the stock). TRAILERS.md.
    public static bool TryRemoveTrailer(int playerId)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Health.IsDead || truck.Trailers == null) return false;
        int layout = truck.Loadout.CommittedTrailerLayout;
        if (layout <= 0 || truck.Loadout.Previewing) return false;
        truck.Loadout.SetTrailerLayout(layout == TruckTrailers.HeavyLayout ? 0 : layout - 1);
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
        => WeaponCost(loadout, part, mount, out fromStorage, out usesSingle, out _);

    // fromTruck: no spare in storage, but a parked truck carries one: free, it is taken off that truck (the name).
    public static int WeaponCost(TruckLoadout loadout, TruckPart part, int mount, out bool fromStorage, out bool usesSingle, out string fromTruck)
    {
        fromStorage = loadout.WeaponSpare(part) > 0;
        usesSingle = false;
        fromTruck = fromStorage ? null : loadout.ParkedTruckWith(part);
        if (fromStorage || fromTruck != null) return 0;
        int cost = part.price;
        var single = part.upgradeOf;
        if (single != null)
        {
            usesSingle = loadout.CommittedWeapon(mount) == single || loadout.WeaponSpare(single) > 0;
            if (!usesSingle) cost += single.FullPrice;
        }
        return cost;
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
            // Payload, mount class and room next to the other guns (WEAPON_PLATFORMS.md); trailers have their own payload.
            if (part.weapon != null && truck.Weapons.FitProblem(mountIndex, part.weapon) != null) return false;
            loadout.EnsureStock(); // what is on the mounts now is owned, so replacing it moves it to storage
            int cost = WeaponCost(loadout, part, mountIndex, out bool fromStorage, out bool usesSingle, out string fromTruck);
            // From another truck: the garage asked first (GarageView confirm); the gun leaves that truck, no stock change.
            // Advanced rocket weapons: a new copy only after their POI cache was found (TOWNS.md).
            if (fromTruck == null && cost > 0 && TownSystem.LockReason(part) != null) return false;
            if (fromTruck != null) { if (!loadout.TakeWeaponFromParked(part, out _)) return false; }
            else if (!game.baseController.TrySpend(cost)) return false;
            if (!fromStorage && fromTruck == null)
            {
                loadout.AddWeaponStock(part);
                if (usesSingle) loadout.AddWeaponStock(part.upgradeOf, -1);
            }
            loadout.InstallWeapon(mountIndex, part);
            game.Save();
            return true;
        }

        if (part.upgradeOf != null && loadout.GetWeapon(mountIndex) != part.upgradeOf) return false;
        if (!game.baseController.TrySpend(PartCost(loadout, part))) return false;
        var oldRevive = part.slot == PartSlot.Revive ? loadout.Get(PartSlot.Revive) : null;
        loadout.Install(part);
        // Second wind is consumable: the purchase grants its charges once, the hangar does not refill them.
        if (part.slot == PartSlot.Revive) truck.Health.GrantReviveCharges(part.reviveCharges - (oldRevive != null ? oldRevive.reviveCharges : 0));
        // New armor comes with a full set of plates (ARMOR_PLATES.md).
        if (part.slot == PartSlot.Armor && truck.Armor != null) truck.Armor.Refill();
        game.Save();
        return true;
    }

    // "Заменить плиты": new plates for the missing share of the installed armor (base repairs never mend them).
    public static bool TryRefitArmor(int playerId)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Health.IsDead || truck.Armor == null) return false;
        int cost = truck.Armor.RefitPrice;
        if (cost <= 0 || !game.baseController.TrySpend(cost)) return false;
        truck.Armor.Refill();
        game.Save();
        return true;
    }

    // Same for a trailer's armor.
    public static bool TryRefitTrailerArmor(int playerId, int index)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        if (truck == null || truck.Health.IsDead || truck.Trailers == null) return false;
        var tr = truck.Trailers;
        if (index < 0 || index >= tr.Count) return false;
        int cost = tr.ArmorRefitPrice(index);
        if (cost <= 0 || !game.baseController.TrySpend(cost)) return false;
        tr.RefillArmor(index);
        game.Save();
        return true;
    }
}
