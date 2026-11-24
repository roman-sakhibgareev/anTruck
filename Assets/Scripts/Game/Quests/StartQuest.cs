using System;
using UnityEngine;

// Saved progress of the opening quest (SaveData.quest; null in old saves = no quest).
[Serializable]
public class StartQuestSave
{
    public int targetId;          // the anthill to destroy
    public Vector3 targetPos;
    public bool hillDone;
    public int capture;           // enemy raid squads wiped out
    public int gather;            // forager columns wiped out
    public int openingRaids;      // scripted base attacks already dispatched
    public float openingRaidAt;  // game time of the next scripted attack
    public bool completed;        // all three stages done
    public int paid;              // bit per stage (0 hill, 1 capture, 2 gather; 3 defend, 4 angry) whose reward was paid
    // Follow-up quests, both open once the opening quest is completed (old saves: start at 0).
    public int defend;            // "Учимся обороняться": raid squads wiped near the base
    public int hills;             // "Разозлить их": anthills destroyed
    public int queens;            // "Разозлить их": queens killed (sub-goal)
    // Later chain quests (ROADMAP_2026_11 items 14-18); each flag is set once and kept.
    public bool radar;            // "Будьте готовы": radar mk1 bought
    public bool walls;            // "Будьте готовы": a wall layer bought
    public bool hq;               // "Сделаем базу снова великой": the Штаб is built
    public bool warheadHave;      // "Ракетный удар": a warhead found / bought
    public bool warheadFired;     // "Ракетный удар": a warhead launched
    public bool killHills;        // "Добить их": no living anthill is left
    public bool killAnts;         // "Добить их": no ant is left (victory)
    public bool victoryShown;     // the victory screen was shown once
}

// The opening quest (Docs/Design/START_QUEST.md): at the start of every NEW game the player is told to
// destroy the anthill nearest to the base and to wipe out 2 raid squads and 2 forager columns. The hill is
// revealed on the map and marked. Static state like FogOfWar: GameManager begins / restores / captures it
// and feeds the events (AnthillDestroyed, GroupWiped); StartQuestHud draws it.
public static class StartQuest
{
    public const int CaptureGoal = 2;
    public const int GatherGoal = 2;
    // Full reward = what the three stages pay together, each a third at the player's level at that moment.
    public const int XpPerLevel = 15;   // x1.5 (was 10)
    public const int BioBase = 180;     // x1.5 (was 120)
    public const int BioPerLevel = 2;
    public const float RevealRadius = 380f;

    // Follow-ups (START_QUEST.md): defend = 10 raid squads wiped within DefendRadius of the base, angry = 3 hills.
    // Each pays once on completion: defend 1x, angry 1.5x the opening quest's full reward at the level then.
    public const int DefendGoal = 6;
    public const int HillsGoal = 3;
    public const int QueensGoal = 3;
    public const float DefendRadius = 350f;
    public const float AngryRewardMul = 1.5f;
    public const int StageDefend = 3, StageAngry = 4, StageRadar = 5, StageWalls = 6, StagePrepared = 7, StageHq = 8, StageHave = 9, StageFired = 10, StageKillHills = 11, StageKillAnts = 12;
    // Reward of each later stage as a share of the opening quest's full reward (Full* at the level at that moment).
    static float RewardShare(int stage) => stage switch
    {
        StageDefend => 1f, StageAngry => AngryRewardMul, StageRadar => 0.5f, StageWalls => 0.5f, StagePrepared => 1f,
        StageHq => 2f, StageHave => 0.5f, StageKillHills => 3f, StageKillAnts => 4f, _ => 2f,
    };

    static bool active;
    static StartQuestSave state = new StartQuestSave();
    static float completedAt = -1f;    // Time.unscaledTime of the completion in this session (HUD fade); not saved

    public static bool Active => active;
    public static bool Completed => active && state.completed;
    public static float CompletedAt => completedAt;
    public static bool HillDone => state.hillDone;
    public static int CaptureCount => state.capture;
    public static int GatherCount => state.gather;
    public static Vector3 TargetPosition => state.targetPos;
    public static int DefendCount => state.defend;
    public static int HillsCount => state.hills;
    public static int QueensCount => state.queens;
    public static bool DefendDone => state.defend >= DefendGoal;
    public static bool HillsDone => state.hills >= HillsGoal;
    public static bool QueensDone => state.queens >= QueensGoal;
    public static bool AngryDone => HillsDone && QueensDone;
    public static bool RadarDone => state.radar;
    public static bool WallsDone => state.walls;
    public static bool PreparedDone => state.radar && state.walls;
    public static bool HqDone => state.hq;
    public static bool HaveDone => state.warheadHave;
    public static bool FiredDone => state.warheadFired;
    // The chain after the opening quest runs in order: (defend + angry together) -> prepared -> hq -> rocket strike.
    public static bool AngryOpen => Completed;   // defend and angry are given together
    public static bool PreparedOpen => AngryOpen && DefendDone && AngryDone;
    public static bool HqOpen => PreparedOpen && PreparedDone;
    public static bool RocketOpen => HqOpen && HqDone;
    public static bool ChainDone => Completed && DefendDone && AngryDone && PreparedDone && HqDone && FiredDone;
    // Quest 5 "Добить их": after the rocket strike, destroy every anthill, then every ant that is left (victory).
    public static bool KillOpen => ChainDone;
    public static bool KillHillsDone => state.killHills;
    public static bool KillAntsDone => state.killAnts;
    public static bool AllDone => ChainDone && KillHillsDone && KillAntsDone;
    public static int HillsLeft => hillsLeft;
    public static int AntsLeft => antsLeft;
    static int hillsLeft, antsLeft;
    static Vector3 killTarget;
    static bool killTargetValid;
    // Follow-ups are open (the opening quest done) and at least one is unfinished.
    public static bool FollowUpsOpen => Completed && !AllDone;
    public static float FollowUpsDoneAt => followUpsDoneAt;
    static float followUpsDoneAt = -1f;

    // The map marker: shown until the hill is down.
    public static bool MarkerPosition(out Vector3 pos)
    {
        if (active && KillOpen && !state.killAnts && killTargetValid) { pos = killTarget; return true; }
        pos = state.targetPos;
        return active && !state.hillDone;
    }

    public static void Clear()
    {
        active = false;
        state = new StartQuestSave();
        completedAt = -1f;
        followUpsDoneAt = -1f;
        hillsLeft = antsLeft = 0;
        killTargetValid = false;
        var hs = AnthillSystem.Instance;
        if (hs != null) hs.Extermination = false;
    }

    // New game (after the ants and the fog were reset): pick the nearest living hill, reveal it.
    public static void Begin(AnthillSystem hills)
    {
        Clear();
        if (hills == null || !hills.Active) return;
        Anthill best = null;
        float bestDist = float.MaxValue;
        foreach (var h in hills.Anthills)
        {
            if (h.IsRuins || h.abomination) continue;
            float d = Flat(h.position, hills.BaseCenter);
            if (d < bestDist) { bestDist = d; best = h; }
        }
        if (best == null) return;
        active = true;
        state.targetId = best.id;
        state.targetPos = best.position;
        state.openingRaidAt = (GameManager.Instance != null ? GameManager.Instance.GameTime : 0f) + 60f;
        FogOfWar.RevealDisc(best.position, RevealRadius);
    }

    public static StartQuestSave Capture() => active ? state : null;

    public static void Restore(StartQuestSave saved, AnthillSystem hills)
    {
        Clear();
        if (saved == null) return;
        active = true;
        state = saved;
        if (saved.completed) saved.paid |= 7;   // placeholder
        Poll(hills);
        PayStages();
    }

    // The hill may have been removed (ruins gone) or fallen without the event reaching us (save/load).
    public static void Poll(AnthillSystem hills)
    {
        if (!active || state.hillDone || hills == null) return;
        foreach (var h in hills.Anthills)
            if (h.id == state.targetId)
            {
                if (h.IsRuins) { state.hillDone = true; Check(); }
                return;
            }
        state.hillDone = true;
        Check();
    }

    public static void OnHillDestroyed(Anthill hill)
    {
        if (!active) return;
        if (state.completed)
        {
            if (!AngryOpen || HillsDone) return;
            state.hills++;
            if (!HillsDone) Announce($"Задание «Разозлить их»: муравейники {state.hills}/{HillsGoal}");
            Check();
            return;
        }
        if (state.hillDone || hill.id != state.targetId) return;
        state.hillDone = true;
        Check();
    }

    // A queen died (any hill): counts for the "Разозлить их" sub-goal once that quest is open.
    public static void OnQueenKilled(AntGroup group)
    {
        if (!active || !AngryOpen || QueensDone) return;
        if (group is Anthill h && h.abomination) return;
        state.queens++;
        if (!QueensDone) Announce($"Задание «Разозлить их»: королевы {state.queens}/{QueensGoal}");
        Check();
    }

    // The rocket-strike launch hook (CommandCenter.TryLaunch).
    public static void OnWarheadLaunched()
    {
        if (!active || !RocketOpen || state.warheadFired) return;
        state.warheadFired = true;
        state.warheadHave = true;
        Check();
    }

    // About once a second (GameManager): the quests that follow what the player owns, not an event.
    public static void Tick(BaseDefense defense)
    {
        if (!active) return;
        var hills = AnthillSystem.Instance;
        var game = GameManager.Instance;
        if (!state.completed && state.openingRaids < CaptureGoal && game != null && !game.IsPaused
            && game.GameTime >= state.openingRaidAt && hills != null && hills.Active)
        {
            hills.LaunchOpeningRaid(state.targetId, state.targetPos);
            state.openingRaids++;
            state.openingRaidAt = game.GameTime + 90f;
        }
        if (!state.completed || defense == null) return;
        bool changed = false;
        if (KillOpen) changed |= TickKill();
        if (PreparedOpen)
        {
            if (!state.radar && defense.Radar != null && defense.Radar.Tier >= 1) { state.radar = true; changed = true; }
            if (!state.walls && defense.WallLayers >= 1) { state.walls = true; changed = true; }
        }
        if (HqOpen && !state.hq && defense.Command != null && defense.Command.Built) { state.hq = true; changed = true; }
        if (RocketOpen && !state.warheadHave && defense.Command != null && defense.Command.Warheads > 0) { state.warheadHave = true; changed = true; }
        if (changed) Check();
    }

    // Quest 5: switches the colony's renewal off, counts what is left, marks the nearest target on the map.
    static bool TickKill()
    {
        var hs = AnthillSystem.Instance;
        if (hs == null || !hs.Active) return false;
        hs.Extermination = !state.killAnts;
        if (state.killAnts) { killTargetValid = false; return false; }
        var gm = GameManager.Instance;
        Vector3 from = gm != null && gm.localTruck != null ? gm.localTruck.transform.position : hs.BaseCenter;
        bool changed = false;
        hillsLeft = hs.LiveHillCount;
        if (!state.killHills)
        {
            if (hillsLeft == 0) { state.killHills = true; changed = true; Announce("Задание «Добить их»: все муравейники уничтожены! Осталось выследить уцелевших"); }
            else killTargetValid = hs.NearestLiveHill(from, out killTarget);
        }
        if (state.killHills)
        {
            antsLeft = hs.AntsLeft;
            if (antsLeft == 0) { state.killAnts = true; changed = true; killTargetValid = false; }
            else killTargetValid = hs.NearestAnts(from, out killTarget);
        }
        if (killTargetValid) FogOfWar.RevealDisc(killTarget, 60f);
        return changed;
    }

    public static void OnGroupWiped(AntGroup group)
    {
        if (!active) return;
        if (state.completed)
        {
            if (DefendDone || !(group is Raid r2) || !r2.IsRaidSquad || group.system == null) return;
            if (Flat(group.position, group.system.BaseCenter) > DefendRadius) return;
            state.defend++;
            if (!DefendDone) Announce($"Задание «Учимся обороняться»: отряды у базы {state.defend}/{DefendGoal}");
            Check();
            return;
        }
        if (group is Raid r && r.IsRaidSquad && state.capture < CaptureGoal)
        {
            state.capture++;
            if (state.capture < CaptureGoal) Announce($"Задание: отряды захвата {state.capture}/{CaptureGoal}");
        }
        else if (group is Forager && state.gather < GatherGoal)
        {
            state.gather++;
            if (state.gather < GatherGoal) Announce($"Задание: отряды сборщиков {state.gather}/{GatherGoal}");
        }
        else return;
        Check();
    }

    static void Announce(string text)
    {
        var gm = GameManager.Instance;
        if (gm != null && gm.ui != null) gm.ui.ShowToast(text);
    }

    static void Check()
    {
        PayStages();
        var gm = GameManager.Instance;
        if (state.completed)
        {
            if (AllDone && followUpsDoneAt < 0f) followUpsDoneAt = Time.unscaledTime;
            if (state.killAnts && !state.victoryShown)
            {
                state.victoryShown = true;
                if (gm != null) gm.ShowVictory();
            }
            return;
        }
        if (!state.hillDone || state.capture < CaptureGoal || state.gather < GatherGoal) return;
        state.completed = true;
        completedAt = Time.unscaledTime;
        if (gm != null && gm.ui != null) gm.ui.ShowToast("Задание выполнено! Новое задание: «Учимся обороняться»");
    }

    public static int Level
    {
        get
        {
            var gm = GameManager.Instance;
            return gm != null && gm.localTruck != null && gm.localTruck.Experience != null ? gm.localTruck.Experience.Level : 1;
        }
    }

    // One stage's payout at the current level: a third of XP = 10 x level, bio = 120 + 5 x level.
    public static int StageXp => Mathf.Max(1, Mathf.RoundToInt(XpPerLevel * Level / 3f));
    public static int StageBio => Mathf.RoundToInt((BioBase + BioPerLevel * Level) / 3f);
    public static int FullXp => XpPerLevel * Level;
    public static int FullBio => BioBase + BioPerLevel * Level;

    // Follow-up rewards at the current level.
    public static int XpOf(int stage) => Mathf.Max(1, Mathf.RoundToInt(FullXp * RewardShare(stage)));
    public static int BioOf(int stage) => Mathf.RoundToInt(FullBio * RewardShare(stage));
    public static int DefendXp => XpOf(StageDefend);
    public static int DefendBio => BioOf(StageDefend);
    public static int AngryXp => XpOf(StageAngry);
    public static int AngryBio => BioOf(StageAngry);

    static bool StageDone(int stage) => stage switch
    {
        0 => state.hillDone,
        1 => state.capture >= CaptureGoal,
        2 => state.gather >= GatherGoal,
        StageDefend => DefendDone,
        StageAngry => AngryDone,
        StageRadar => state.radar,
        StageWalls => state.walls,
        StagePrepared => PreparedDone,
        StageHq => state.hq,
        StageHave => state.warheadHave,
        StageFired => state.warheadFired,
        StageKillHills => state.killHills,
        _ => state.killAnts,
    };

    static string StageName(int stage) => stage switch
    {
        StageDefend => "«Учимся обороняться» выполнено",
        StageAngry => "«Разозлить их» выполнено",
        StageRadar => "радар установлен",
        StageWalls => "стены усилены",
        StagePrepared => "«Будьте готовы» выполнено",
        StageHq => "«Сделаем базу снова великой» выполнено",
        StageHave => "боеголовка есть",
        StageFired => "«Ракетный удар» выполнен",
        StageKillHills => "все муравейники уничтожены",
        StageKillAnts => "«Добить их» выполнено — победа",
        _ => "этап выполнен",
    };
    public static bool StagePaid(int stage) => (state.paid & (1 << stage)) != 0;

    // Pays every finished stage that has not been paid yet (level read now). Called after each change.
    static void PayStages()
    {
        var gm = GameManager.Instance;
        if (gm == null) return;
        for (int stage = 0; stage <= StageKillAnts; stage++)
        {
            if (!StageDone(stage) || StagePaid(stage)) continue;
            state.paid |= 1 << stage;
            int xp = stage >= StageDefend ? XpOf(stage) : StageXp;
            int bio = stage >= StageDefend ? BioOf(stage) : StageBio;
            if (gm.baseController != null) gm.baseController.Storage += bio;
            if (gm.localTruck != null && gm.localTruck.Experience != null) gm.localTruck.Experience.Add(xp);   // may level up
            string what = StageName(stage);
            if (gm.ui != null) gm.ui.ShowToast($"Задание: {what}. +{xp} опыта, +{bio} био на склад");
            Sfx.Play2D(Sfx.Id.LevelUp);   // saved by the next autosave
        }
    }

    // Debug helper (DebugOptions / eval): finish one objective (0 hill, 1 capture squad, 2 forager column).
    public static void DebugAdvance(int step)
    {
        if (!active) return;
        if (step == 0) state.hillDone = true;
        else if (step == 1) state.capture = Mathf.Min(CaptureGoal, state.capture + 1);
        else if (step == 2) state.gather = Mathf.Min(GatherGoal, state.gather + 1);
        else if (step == 3 && state.completed) state.defend = Mathf.Min(DefendGoal, state.defend + 1);
        else if (step == 4 && state.completed) { state.hills = Mathf.Min(HillsGoal, state.hills + 1); state.queens = Mathf.Min(QueensGoal, state.queens + 1); }
        else if (step == 6 && state.completed) { state.defend = DefendGoal; state.hills = HillsGoal; state.queens = QueensGoal; state.radar = state.walls = state.hq = state.warheadHave = state.warheadFired = true; }
        else if (step == 5 && state.completed) { state.defend = DefendGoal; state.hills = HillsGoal; state.queens = QueensGoal; }
        Check();
    }

    public static string Report() => active
        ? $"hill {(state.hillDone ? "done" : "open")} id={state.targetId} capture {state.capture}/{CaptureGoal} gather {state.gather}/{GatherGoal} completed={state.completed} defend {state.defend}/{DefendGoal} hills {state.hills}/{HillsGoal} queens {state.queens}/{QueensGoal} radar {state.radar} walls {state.walls} hq {state.hq} warhead {state.warheadHave}/{state.warheadFired} kill {state.killHills}/{state.killAnts} left {hillsLeft}/{antsLeft}"
        : "no quest";

    static float Flat(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    static readonly string[] Dative = { "северу", "северо-востоку", "востоку", "юго-востоку", "югу", "юго-западу", "западу", "северо-западу" };

    // "северо-востоку" for the quest text ("к ..."); north is +Z (the map's С).
    public static string DirectionFromBase(Vector3 basePos, Vector3 to)
    {
        float angle = Mathf.Atan2(to.x - basePos.x, to.z - basePos.z) * Mathf.Rad2Deg;
        int i = Mathf.RoundToInt(((angle % 360f) + 360f) % 360f / 45f) % 8;
        return Dative[i];
    }
}
