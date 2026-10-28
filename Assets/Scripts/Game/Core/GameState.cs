using System;

// Plain game-state data, kept apart from GameObjects and visuals. Logic components change it,
// UI only reads it, the save file stores it as is.

[Serializable]
public class PlayerState
{
    public int id;
    public string name;
    [NonSerialized] public bool isLocal;
    public TruckState truck = new TruckState();
}

// A player's truck and everything that is lost with it.
[Serializable]
public class TruckState
{
    public int truckId;
    public float health;
    public bool dead;
    public int cargo;
    public int level = 1;
    public int xp;
    public int[] cardLevels = new int[0];   // index = UpgradeType (count of picks per kind)
    public CardPick[] cards = new CardPick[0];// every picked card with its tier and rolled value
    public string[] parts = new string[0];  // TruckPart.id per PartSlot
    public string[] weapons = new string[0];// weapon TruckPart.id per mount point
    public int mountSet;                    // active TruckWeapons.mountSets index
    public int ownedMountSets = 1;          // bit mask of bought platforms (bit 0 = the starting one)
    public string[] weaponStockIds;         // owned weapon parts (installed + in storage), null in old saves
    public int[] weaponStockCounts;         // how many of each
    public int trailers;                    // gun trailers behind the truck (TRAILERS.md); old saves: 0
    public string[] trailerWeapons;         // weapon TruckPart.id per trailer
    public int kills;
    public float lifetime;
    public float fuel = -1f;                // litres in the tank; negative = not set yet (full)
    public string modelId;                  // TruckSpecs id of the chassis (empty = the starting truck)
    public int[] ammoPackType = new int[0]; // OLD ammo packs (before the belt, AMMO_BELT.md): read once by the migration, then cleared
    public int[] ammoPackRounds = new int[0];
    public int ammoBeltVersion;             // 0 = old save (migrate the packs), 1 = belts
    public int[] ammoBelt = new int[0];     // AmmoType per belt slot: mount * 4 + slot (see TruckAmmo)
    public string[] ammoOwnKeys;            // weapon type key (TruckAmmo.Key): belt slots bought for it ...
    public int[] ammoOwnPacked;             // ... 3 bits per AmmoType = how many belt slots of that kind may be used (0..4)
    public int skillsOwned;                 // bit mask of bought SkillType (TruckSkills); old saves: 0
    public float[] skillCooldowns = new float[0];// seconds left per SkillType
    public int repairLevel;                 // Repair skill level 1..4 (always available); 0 = old save = level 1
    public int engineIndex;                 // installed engine (EngineConfig.Engines), 0 = stock; old saves: 0
    public int[] engineStages;              // stages bought per engine (TruckEngine); null in old saves = none
    public int reviveCharges;               // survive-death charges left (GARAGE_EQUIPMENT.md), refilled in the hangar; old saves: 0
}

// The shared player base.
[Serializable]
public class BaseState
{
    public int storage;
    // BaseDefense structures (walls, gate, towers, HQ) in build order.
    public float[] structureHealth;
    public int towerLevel = 1;       // legacy (5 stat levels), only read from old saves
    // Base upgrades (BASE_UPGRADES.md). baseUpgradesVersion 0 = old save: tiers 1, old tower levels refunded.
    public int baseUpgradesVersion;
    public int towerTier = 1;        // legacy since baseUpgradesVersion 2 (per-tower guns below); read once to migrate
    public int wallTier = 1;
    // BASE_REWORK.md (baseUpgradesVersion 2): gun and single ammo per tower (index = tower), extra wall rings, spikes / wire, paint, lamps, mines.
    public string[] towerWeapon = new string[0];
    public int[] towerAmmo = new int[0];
    public int[] towerAmmoOwned = new int[0];     // bit per AmmoType already bought for that tower
    public int wallLayers;
    public int thornTier;
    public int paint;
    public int lampTier;
    public bool minesLaid;
    public bool[] mineAlive = new bool[0];
    // Truck models found on the map and towed to the base (TruckSpecs ids).
    public string[] unlockedTrucks = new string[0];
}

// Counters for the end-of-game screen.
[Serializable]
public class WorldStats
{
    public int antsKilled;
    public int queensKilled;
    public int evolutionKills;
    // Lifetime totals for the Stats screen (STATS_SCREEN.md). Old saves lack these fields: they start at zero.
    public int deaths;
    public int[] killsByRole = new int[AntRole.Count];   // index = AntRoleType
    public float distanceM;
    public long bioCollected;
    public long xpCollected;
    public int bestLevel;
    public float longestLife;                            // seconds the local truck lived at best
    public int bestStreak;                               // most kills in one streak (KILL_STREAKS.md); old saves: 0

    public int KillsOf(int role) => killsByRole != null && role >= 0 && role < killsByRole.Length ? killsByRole[role] : 0;

    public void AddKill(int role)
    {
        if (killsByRole == null || killsByRole.Length < AntRole.Count)
        {
            var grown = new int[AntRole.Count];
            if (killsByRole != null) System.Array.Copy(killsByRole, grown, killsByRole.Length);
            killsByRole = grown;
        }
        if (role >= 0 && role < killsByRole.Length) killsByRole[role]++;
    }
}
