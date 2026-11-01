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
    public bool completed;        // all three stages done
    public int paid;              // bit per stage (0 hill, 1 capture, 2 gather; 3 defend, 4 angry) whose reward was paid
    // Follow-up quests, both open once the opening quest is completed (old saves: start at 0).
    public int defend;            // "Учимся обороняться": raid squads wiped near the base
    public int hills;             // "Разозлить их": anthills destroyed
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
    public const int DefendGoal = 10;
    public const int HillsGoal = 3;
    public const float DefendRadius = 350f;
    public const float AngryRewardMul = 1.5f;
    public const int StageDefend = 3, StageAngry = 4;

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
    public static bool DefendDone => state.defend >= DefendGoal;
    public static bool AngryDone => state.hills >= HillsGoal;
    // Follow-ups are open (the opening quest done) and at least one is unfinished.
    public static bool FollowUpsOpen => Completed && (!DefendDone || !AngryDone);
    public static float FollowUpsDoneAt => followUpsDoneAt;
    static float followUpsDoneAt = -1f;

    // The map marker: shown until the hill is down.
    public static bool MarkerPosition(out Vector3 pos)
    {
        pos = state.targetPos;
        return active && !state.hillDone;
    }

    public static void Clear()
    {
        active = false;
        state = new StartQuestSave();
        completedAt = -1f;
        followUpsDoneAt = -1f;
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
            if (AngryDone) return;
            state.hills++;
            if (!AngryDone) Announce($"Задание «Разозлить их»: муравейники {state.hills}/{HillsGoal}");
            Check();
            return;
        }
        if (state.hillDone || hill.id != state.targetId) return;
        state.hillDone = true;
        Check();
    }

    public static void OnGroupWiped(AntGroup group)
    {
        if (!active) return;
        if (state.completed)
        {
            if (DefendDone || !(group is Raid r2) || r2.hunter || group.system == null) return;
            if (Flat(group.position, group.system.BaseCenter) > DefendRadius) return;
            state.defend++;
            if (!DefendDone) Announce($"Задание «Учимся обороняться»: отряды у базы {state.defend}/{DefendGoal}");
            Check();
            return;
        }
        if (group is Raid r && !r.hunter && state.capture < CaptureGoal)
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
            if (DefendDone && AngryDone && followUpsDoneAt < 0f) followUpsDoneAt = Time.unscaledTime;
            return;
        }
        if (!state.hillDone || state.capture < CaptureGoal || state.gather < GatherGoal) return;
        state.completed = true;
        completedAt = Time.unscaledTime;
        if (gm != null && gm.ui != null) gm.ui.ShowToast("Задание выполнено! Новые задания: «Учимся обороняться», «Разозлить их»");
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
    public static int DefendXp => FullXp;
    public static int DefendBio => FullBio;
    public static int AngryXp => Mathf.RoundToInt(FullXp * AngryRewardMul);
    public static int AngryBio => Mathf.RoundToInt(FullBio * AngryRewardMul);

    static bool StageDone(int stage) => stage switch
    {
        0 => state.hillDone,
        1 => state.capture >= CaptureGoal,
        2 => state.gather >= GatherGoal,
        StageDefend => DefendDone,
        _ => AngryDone,
    };
    public static bool StagePaid(int stage) => (state.paid & (1 << stage)) != 0;

    // Pays every finished stage that has not been paid yet (level read now). Called after each change.
    static void PayStages()
    {
        var gm = GameManager.Instance;
        if (gm == null) return;
        for (int stage = 0; stage < 5; stage++)
        {
            if (!StageDone(stage) || StagePaid(stage)) continue;
            state.paid |= 1 << stage;
            int xp = stage == StageDefend ? DefendXp : stage == StageAngry ? AngryXp : StageXp;
            int bio = stage == StageDefend ? DefendBio : stage == StageAngry ? AngryBio : StageBio;
            if (gm.baseController != null) gm.baseController.Storage += bio;
            if (gm.localTruck != null && gm.localTruck.Experience != null) gm.localTruck.Experience.Add(xp);   // may level up
            string what = stage == StageDefend ? "«Учимся обороняться» выполнено" : stage == StageAngry ? "«Разозлить их» выполнено" : "этап выполнен";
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
        else if (step == 4 && state.completed) state.hills = Mathf.Min(HillsGoal, state.hills + 1);
        Check();
    }

    public static string Report() => active
        ? $"hill {(state.hillDone ? "done" : "open")} id={state.targetId} capture {state.capture}/{CaptureGoal} gather {state.gather}/{GatherGoal} completed={state.completed} defend {state.defend}/{DefendGoal} hills {state.hills}/{HillsGoal}"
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
