using System;
using System.Collections.Generic;
using UnityEngine;

// JSON save file layout (JsonUtility: public fields, lists, no dictionaries).
[Serializable]
public class SaveData
{
    public int version = 1;
    public int seed;
    public float gameTime;
    public int storage;
    public TruckSave truck = new TruckSave();
    public HiveWorldSave world = new HiveWorldSave();
}

[Serializable]
public class TruckSave
{
    public int level = 1;
    public int xp;
    public int[] cardLevels = new int[0];   // index = UpgradeType
    public string[] parts = new string[0];  // TruckPart.id per slot
    public float health;
    public int cargo;
}

[Serializable]
public class HiveWorldSave
{
    public int nextHiveId;
    public int hivesBuilt;
    public int hivesDestroyed;
    public int expansionsCancelled;
    public float simTimer;
    public List<HiveSave> hives = new List<HiveSave>();
    public List<SquadSave> squads = new List<SquadSave>();
    public List<PackSave> packs = new List<PackSave>();
}

[Serializable]
public class HiveSave
{
    public int id;
    public Vector3 position;
    public int level;
    public int population;
    public float health;
    public float productionTimer;
    public float levelTimer;
    public float expansionTimer;
    public float packTimer;
}

[Serializable]
public class SquadSave
{
    public Vector3 position;
    public Vector3 target;
    public int population;
    public int parentId = -1;
    public bool building;
    public float buildTimer;
    public float health;
}

[Serializable]
public class PackSave
{
    public Vector3 position;
    public int population;
    public int destinationId = -1;
}
