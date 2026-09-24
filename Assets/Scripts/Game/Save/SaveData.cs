using System;
using System.Collections.Generic;
using UnityEngine;

// JSON save file layout (JsonUtility: public fields, lists, no dictionaries). The world and the
// base are shared; every player's truck and progress are stored under the player's id.
[Serializable]
public class SaveData
{
    public int version = 1;
    public int seed;
    public float gameTime;
    public int nextEntityId;
    public BaseState playerBase = new BaseState();
    public List<PlayerState> players = new List<PlayerState>();
    public HiveWorldSave world = new HiveWorldSave();
}

[Serializable]
public class HiveWorldSave
{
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
    public int id;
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
    public int id;
    public Vector3 position;
    public int population;
    public int destinationId = -1;
}
