using System;
using System.Collections.Generic;
using UnityEngine;

// JSON save file layout (JsonUtility: public fields, lists, no dictionaries). The world and the
// base are shared; every player's truck and progress are stored under the player's id.
[Serializable]
public class SaveData
{
    public int version = 1;
    // Player-given save name (empty = default "Слот N") and the game build that wrote the file (empty in older saves).
    public string name;
    public string gameVersion;
    // Written by the automatic saves: shown in the same slot list, cannot be renamed.
    public bool auto;
    public int seed;
    public float gameTime;
    // Clock shift and forced weather (debug / scripted); -1 = weather follows the seed.
    public float clockOffsetHours;
    public int forcedWeather = -1;
    // Header for the main menu's Continue card (missing in older files: 0).
    public long savedAtUtc;
    public int level;
    // GameDifficulty as int; missing in older files: 0 = Standard.
    public int difficulty;
    public int nextEntityId;
    public BaseState playerBase = new BaseState();
    public List<PlayerState> players = new List<PlayerState>();
    public AntWorldSave world = new AntWorldSave();
    public WorldStats stats = new WorldStats();
    // Map fog of war: bit-packed explored grid, base64 (FogOfWar.Encode). Missing in older files.
    public string fog;
    // Map memory (MapIntel.Encode, MAP_INTEL.md): last-seen map objects, base64. Missing in older files.
    public string mapIntel;
    // Where each hidden truck stands in this game (HiddenTruckPlacer). Missing in older files: re-rolled from the seed.
    public HiddenTruckSave[] hiddenTrucks;
    // Opening quest (StartQuest). null = none: old saves never get it, only a new game does.
    public StartQuestSave quest;
    // Ant bosses defeated (BOSSES.md); null in old saves.
    public BossSave bosses;
    // Scenery objects the player smashed (packed cx<<48|cz<<32|index, MapDestructibles). null in older saves: nothing destroyed.
    public long[] destroyedProps;
    // Burnt-out trucks left where the player died (TruckWreck, TRUCK_WRECKS.md). null in older saves: none.
    public WreckSave[] wrecks;
    // Damaged buildings of the points of interest (PoiSystem, MAP_POI.md). null in older saves: all intact.
    public PoiBuildingSave[] poiBuildings;
    public int[] secretPopped;          // popped eggs of the secret sites: site * 1000 + egg id (null in old saves = none)
    // POI gameplay (TownSystem, TOWNS.md): owners, pumps, caches, outposts, survivors, perks, missions. null in older saves: fresh state.
    public TownSave towns;
}

[Serializable]
public class PoiBuildingSave
{
    public int site;            // index in AnthillSettings.pois
    public int index;           // building index in the site's plan
    public float hp;
    public bool[] inf;          // per-section ant infestation (null = clean)
    public float[] sec;         // per-section HP of long buildings (null / empty in older saves: hp is spread evenly)
}

[Serializable]
public class WreckSave
{
    public string modelId;      // chassis id (null = starting truck)
    public Vector3 position;
    public Quaternion rotation;
    public float hp;
    public int seed;            // look (dents, lost wheel)
}

[Serializable]
public class AntWorldSave
{
    public int anthillsBuilt;
    public int anthillsDestroyed;
    public int expansionsCancelled;
    public float simTimer;
    public bool graceSkipped;
    public float ringRadius;
    public float ringPatienceTimer;
    public float angerTime;      // ant rings (ANT_RINGS.md); 0 in old saves
    public int bandsVersion;     // 0 = save from before the bands
    // Ant Director (ANT_DIRECTOR.md): ants provoked (base assaults allowed), best truck rating seen,
    public bool directorProvoked;
    public float directorPeakRating;
    public int raidsLaunched;
    public List<AnthillSave> anthills = new List<AnthillSave>();
    public List<RaidSave> raids = new List<RaidSave>();
    public List<ExpeditionSave> expeditions = new List<ExpeditionSave>();
    public List<ForagerSave> foragers = new List<ForagerSave>();
    public List<ColonySave> colonies = new List<ColonySave>();
    public int suppliesDelivered;
}

[Serializable]
public class ExpeditionSave
{
    public int id;
    public Vector3 position;
    public Vector3 target;
    public int parentId;
    public int state;
    public float progress;
    public float stallTimer;
    public bool reinforcementSent;
    public int workers;
    public int soldiers;
    public float queenHealth;
    public float queenYaw;
    public int colonyId;
    public bool abomination;
}

[Serializable]
public class ForagerSave
{
    public int id;
    public Vector3 position;
    public Vector3 target;
    public int sourceId;
    public int state;
    public int workers;
    public int soldiers;
    public bool carrying;
    public float gatherTimer;
}

[Serializable]
public class RaidSave
{
    public bool stand;
    public bool eliteBrood;
    public bool openingQuestRaid;
    public bool retaliation;
    public float retaliationRange;
    public int id;
    public Vector3 position;
    public Vector3 waypoint;
    public int state;
    public int workers;
    public int soldiers;
    public int sourceId;
    public bool enraged;
    public bool hunter;
    public bool insideBase;
    public int siegeTarget = -1;
    public int destinationId;
}

[Serializable]
public class AnthillSave
{
    public int id;
    public Vector3 position;
    public int level;
    public int workers;
    public int soldiers;
    public int guardSoldiers;
    public bool hasQueen;
    public float queenHealth;
    public float queenYaw;
    public float ruinsTimer;
    public float productionTimer;
    public float health;
    public bool destroyed;
    public float levelProgress;
    public float queenProgress;
    public bool queenReady;
    public float forageTimer;
    public float totalSupplies;
    public float food;
    public bool foodSaved;             // false in saves from before the food store: start with settings.startFood
    public float workerAccumulator;
    public float expeditionTimer;
    public int tier;
    public int colonyId;
    public bool abomination;
    public int giantKind = -1;         // mega hive tier - 1; -1 in old saves = by position (HiveVariantAt)
    public float quiet;                // seconds undisturbed (mega evolution)
    public int moundMask;
    public float moundProgress;
    public float raidTarget;           // adaptive raid size (ADAPTIVE_RAIDS.md); 0 in old saves = base size
}

[Serializable]
public class ColonySave
{
    public int id;
    public Vector3 center;
    public bool solo;
}
