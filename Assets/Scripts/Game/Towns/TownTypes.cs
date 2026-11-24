using System;
using UnityEngine;

// Gameplay state of the map's points of interest (Docs/Design/TOWNS.md). PoiSystem owns the buildings,
// TownSystem owns what a POI means for the game: who holds it, its pump, cache, survivors and outpost.

// Append-only: saved as int.
public enum TownOwner { Neutral = 0, Infested = 1, Cleared = 2, Outpost = 3, Razed = 4 }

// Survivor perks (base bonuses), append-only: index into BaseState-independent TownSave.perks.
public enum TownPerk { TowerCrew = 0, Mechanic = 1, Quartermaster = 2, Scout = 3, FuelTechnician = 4 }

[Serializable]
public class TownSiteSave
{
    public int site;                // index in PoiSystem.Sites
    public int owner;               // TownOwner
    public float clearedAt = -1e9f; // game time the ants were driven out (resettle block)
    public float pumpReadyAt;       // game time the pump can be used again
    public float pumpLitres = -1f;  // litres left today (-1 = full)
    public bool pumpDestroyed;
    public bool cacheTaken;
    public bool recorderDelivered;
    public bool surveyDelivered;
    public bool rewarded;           // clearing reward paid for the current infestation
    public bool outpostLost;        // an outpost stood here and was overrun (rebuild is cheaper)
    public float outpostHp;
    public int outpostTier;         // towers bought (1-2)
    public long[] larvaeMore;       // popped larvae 64..255
    public long larvae;             // bitmask of the wild larvae already popped (TownSystem.Larvae)
}

[Serializable]
public class TownSave
{
    public TownSiteSave[] sites;
    public long[] villageLarvae;    // popped-larva masks of the plain villages (index in AnthillSettings.villages)
    public int[] legacyPerks;
    public int[] perks;             // TownPerk counts
    public string[] unlockedWeapons;// rocket caches found (unlock buying)
    public float survivorNextAt;    // game time of the next survivor signal
    public int survivorSite = -1;   // active signal (-1 = none)
    public float survivorEndsAt;
    public int survivorsAboard;     // survivors in the truck (0 = none)
    public int survivorPerk;
    public bool roadsideRescue;
    public int rescueShelter;
    public float rescueDeliveryDeadline;
    public int rescueRewardsUsed;
    public int lastRescueReward;        // perk the current group brings
    public TownMissionSave[] missions;
    public float missionsRefreshAt;
    public TownJournalSave[] journal;
}

[Serializable]
public class TownMissionSave
{
    public int kind;                // TownMissionKind
    public int site;
    public float expiresAt;
    public int rewardBio;
    public int rewardXp;
    public bool accepted;
    public bool done;
    public string blueprintId;
    public int progress;            // kind-specific
    [NonSerialized] public int stopSeconds;
    public bool hidden;             // not shown in the HUD tracker (journal toggle)
}

// A finished or failed accepted mission, kept for the journal.
[Serializable]
public class TownJournalSave
{
    public string title;
    public int result;              // 0 = done, 1 = failed
    public int rewardBio;
    public int rewardXp;
    public float at;                // game time
}

public enum TownMissionKind { Clear = 0, Rescue = 1, Recover = 2, Hold = 3, Raze = 4, Recorder = 5, Survey = 6 }
