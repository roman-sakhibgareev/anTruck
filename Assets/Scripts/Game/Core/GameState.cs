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
    public int trailers;                    // gun trailers (TRAILERS.md): 0..2 small, 3 = one heavy (TruckTrailers.HeavyLayout); old saves: 0
    public string[] trailerWeapons;         // weapon TruckPart.id per trailer
    public float[] trailerHealth;           // health per trailer; null / 0 in old saves = full
    public int[] trailerArmor;              // armor tier per trailer (0..TruckTrailers.MaxArmor); null in old saves = 0
    public float[] trailerArmorHits;        // plate durability left per trailer (ARMOR_PLATES.md); null / negative = full
    public float armorHits = -1f;           // truck armor plate durability left, in hits (TruckArmor); negative = full (old saves)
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
    public string[] opticsKeys;             // weapon type key (WeaponOptics.Key): per-weapon optics Mk level ...
    public int[] opticsLevels;              // ... 0..3 (WEAPON_RANGES.md); null in old saves = none
    public RescueState rescue;
    public int skillsOwned;                 // bit mask of bought SkillType (TruckSkills); old saves: 0
    public float[] skillCooldowns = new float[0];// seconds left per SkillType
    public int repairLevel;                 // Repair skill level 1..4 (always available); 0 = old save = level 1
    public int engineIndex;                 // installed engine (EngineConfig.Engines), 0 = stock; old saves: 0
    public int[] engineStages;              // stages bought per engine (TruckEngine); null in old saves = none
    public int superCard;                   // level-25 super card taken: 0 none, 1 extra breath, 2 extra card pick per level-up, 3 bullets pierce +1 (SPECIAL_CARDS.md)
    public bool superOffered;               // the level-25 choice was shown already
    public bool super2Offered;              // level-55 reward claimed (also preserves legacy repeat choices)
    public int superMore, superPierce;      // extra picks of super cards 2 / 3 taken at level 55 (the level-25 pick is superCard)
    public bool slotDiscount;               // level-55 fourth card: slot machine spins cost 25% less
    public int MoreCards => (superCard == 2 ? 1 : 0) + superMore;
    public int ExtraPierce => (superCard == 3 ? 1 : 0) + superPierce;
    public int superBreath;                 // one-time extra survive-death charge of super card 1, used after the bought charges
    public int reviveCharges;               // purchased consumable survive-death charges; never refilled in the hangar
    public int supa55;                      // 0 none, 4 slot discount, 5 Last Convoy, 6 Scrap Armour, 7 False Convoy; old rewards stay intact
    public bool convoyEscaping, convoyUsed; // escape survives saving; one activation between successful hangar returns
    public UnityEngine.Vector3 convoyPosition;
    public UnityEngine.Quaternion convoyRotation;
    public float scrapShield;              // temporary outer protection; independent of purchased plates
    public float falseConvoyCooldown;      // game seconds, saved so loading cannot bypass the cooldown
    public ParkedTruck[] parkedTrucks;      // upgrades bought for the other trucks, kept while parked (WEAPON_PLATFORMS.md); null in old saves
}

// The truck-bound upgrades of a chassis the player is not driving: wheels, armor, body, tank, platform,
// trailers, engine. Equipment ("Оснащение"), skills, ammo and the weapons themselves go with the player.
[Serializable]
public class ParkedTruck
{
    public string chassis;                  // TruckSpecs id
    public string[] parts;                  // TruckPart.id of the truck-bound slots (TruckLoadout.TruckBoundSlots)
    public int mountSet;
    public int ownedMountSets = 1;
    public int trailers;                    // layout code, as TruckState.trailers
    public float[] trailerHealth;
    public int[] trailerArmor;
    public float[] trailerArmorHits;
    public float armorHits = -1f;
    public int engineIndex;
    public int[] engineStages;
    // Guns left on the truck (TruckPart ids per truck mount / per trailer; null = empty). Still owned: the garage
    // can move one to the current truck for free (TruckLoadout.TakeWeaponFromParked). Null in older saves.
    public string[] weapons;
    public string[] trailerWeapons;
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
    public int garageTier = 1;       // 1 = Mk1, 2 = Mk2 (x2 health, panel texture)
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
    // COMMAND_CENTER_NUKE.md: old saves lack these (building not built, no warheads, no cooldown).
    public bool commandCenter;
    public bool fieldUplink;         // strikes can be called away from the base (old saves: false)
    public bool mk2Research;         // Mk2 warheads researched (old saves: true when any Mk2 stock exists, see CommandCenter.Restore)
    public int nukeWarheads;
    public int iskanderWarheads;     // WarheadKind.Iskander stock (old saves: 0)
    public int clusterWarheads;      // WarheadKind.Cluster stock (old saves: 0)
    public float nukeCooldown;          // nuke reload left (old saves: the only reload)
    public float iskanderCooldown, clusterCooldown;
    public int[] mk2Warheads = new int[3];       // stock of NukeMk2 / IskanderMk2 / ClusterMk2 (old saves: none)
    public float[] mk2Cooldowns = new float[3];
    // MAP_INTEL.md: base radar tier (0 = not built; old saves lack it).
    public int radarTier;
    public float radarSurveyCooldown;   // tier 2 whole-map survey reload left (old saves: 0)
    // BASE_CAMERAS.md: security camera tier (0 = none; old saves lack it).
    public int cameraTier;
    // ROADMAP_2026_11 item 7: giga magnet (old saves: not built).
    public bool magnetBuilt;
    public float magnetCooldown;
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
    public int bossesKilled;                            // ant bosses killed (BOSSES.md); old saves: 0
    public int giantsKilled;                            // giants (hive monsters) killed: drives how fast hives lay them (GiantAnger); old saves: 0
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

