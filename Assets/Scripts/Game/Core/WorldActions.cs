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

    // Buys a garage part for the player's truck with biomass from the shared base storage.
    // Weapons go on 'mountIndex' (only mount 0 is open in the garage for now).
    public static bool TryPurchasePart(int playerId, string partId, int mountIndex = 0)
    {
        var game = GameManager.Instance;
        var truck = game != null ? game.TruckOfPlayer(playerId) : null;
        var part = truck != null ? truck.Loadout.catalog.Find(partId) : null;
        if (part == null || truck.Health.IsDead) return false;

        var loadout = truck.Loadout;
        bool installed = part.slot == PartSlot.Weapon ? loadout.GetWeapon(mountIndex) == part : loadout.Get(part.slot) == part;
        if (installed || !game.baseController.TrySpend(part.price)) return false;

        if (part.slot == PartSlot.Weapon) loadout.InstallWeapon(mountIndex, part);
        else loadout.Install(part);
        game.Save();
        return true;
    }
}
