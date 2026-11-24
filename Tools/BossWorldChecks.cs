using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Focused checks, run only after GameSmokeChecks.Preflight / Begin in a fresh isolated game.
public static class BossWorldChecks
{
    public static string Compile() => "Focused creature check helper compiled.";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static BossSystem System => BossSystem.Instance;
    static GameManager Game => GameManager.Instance;
    static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "BossWorldReview"));
    static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    static object Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, Private).Invoke(target, args);
    static void CheckRun()
    {
        Require(EditorApplication.isPlaying && !string.IsNullOrEmpty(SaveSystem.TestDirectory) && Game.IsStarted, "Requires an isolated fresh game.");
        DebugOptions.TestMode(true);
        Require(!AntManager.BossFreeze && !BossSystem.FightActive, "World was frozen for an arena.");
    }
    static void Tick()
    {
        typeof(BossSystem).GetField("checkTimer", Private).SetValue(System, 0f);
        Call(System, "TickWorld");
    }

    public static string UnlockAndPopulation()
    {
        CheckRun();
        Directory.CreateDirectory(Root);
        System.DebugClear();
        BossSystem.Disabled = false;
        var colonies = AnthillSystem.Instance.Colonies;
        int[] hills = colonies.Select(c => c.hills).ToArray();
        try
        {
            foreach (var colony in colonies) colony.hills = 2;
            Evolution.forcedTier = BossSystem.UnlockTier - 1;
            Call(System, "PopulateColonies", AnthillSystem.Instance);
            Require(System.Creatures.Count == 0 && !BossSystem.Unlocked, "Creatures appeared before the unlock tier.");
            Evolution.forcedTier = BossSystem.UnlockTier;
            Call(System, "PopulateColonies", AnthillSystem.Instance);
            int eligible = colonies.Count(c => BossActor.Flat(c.center - AnthillSystem.Instance.BaseCenter).magnitude >= BossSystem.StartingKeepOut);
            Require(System.Creatures.Count == Mathf.Min(BossSystem.WorldCap, eligible), "Colony cap/eligibility mismatch.");
            foreach (var state in System.Creatures)
            {
                var colony = colonies.Single(c => c.id == state.colonyId);
                Require(state.kind == (int)BossSystem.KindFor(colony.id), "Unstable species assignment.");
                Require(BossActor.Flat(colony.center - AnthillSystem.Instance.BaseCenter).magnitude >= BossSystem.StartingKeepOut, "Starting area creature.");
            }
            int count = System.Creatures.Count;
            Call(System, "PopulateColonies", AnthillSystem.Instance);
            Require(System.Creatures.Count == count, "Duplicate colony creature.");
            foreach (var actor in System.Actors) actor.enabled = false;
            return $"Pre-unlock gate passed; the unlock tier enabled {count} eligible developed colonies; keep-out, stable assignment, cap and duplicate checks passed.";
        }
        finally { for (int i = 0; i < colonies.Count; i++) colonies[i].hills = hills[i]; }
    }

    public static string PrepareRoster()
    {
        CheckRun();
        Evolution.forcedTier = 2;
        var states = Enumerable.Range(0, BossDefs.Count).Select(i => {
            Vector3 home = TestPolygon.Centre + new Vector3(320f + i * 90f, 0f, 100f);
            home.y = Game.ants.GroundHeight(home);
            return new ColonyBossSave { colonyId = 10001 + i, kind = i, tier = 2, home = home, position = home,
                health = BossSystem.WorldDef((BossKind)i, 2).coreHp * 0.71f };
        }).ToArray();
        System.Restore(new BossSave { colonyCreatures = states });
        Tick();
        foreach (var actor in System.Actors) actor.enabled = false;
        return $"Restored {System.Actors.Count} species together at blue for focused lifecycle checks.";
    }

    public static string DamageAndSave()
    {
        CheckRun();
        Require(System.Actors.Count == 6, "Roster missing.");
        foreach (var actor in System.Actors)
        {
            Require(actor.WorldCreature && !actor.ArenaActive && !actor.Immune, actor.def.kind + " requires an arena.");
            Require(Mathf.Approximately(actor.CoreMax, 1600f * Evolution.HpMult(2)), "HP depends on equipment.");
            Require(actor.def.escortBase == 0 && actor.def.pillars == 0 && actor.def.attacks.All(a => a.shape != AtkShape.Summon), "Unbudgeted escort or arena setup.");
            float hp = actor.CoreHp;
            actor.puppet.TakeDamage(10f, Game.localTruck.Id);
            Require(actor.CoreHp < hp, actor.def.kind + " could not take world damage.");
        }
        var first = System.Actors[0];
        var module = first.modules[0];
        Call(first, "DamageModule", module, module.max + 1f);
        Require(module.broken, "Module did not break.");
        // A genuine death must be retained too, rather than resurrected by the next population tick.
        var dead = System.Actors[5];
        dead.DebugKill();
        Require(dead.Dead && dead.WorldState.dead, "World death was not recorded.");
        var save = System.Capture();
        string json = JsonUtility.ToJson(save);
        File.WriteAllText(Path.Combine(Root, "world-save.json"), json);
        SessionState.SetString("BossWorldChecks.Save", json);
        System.Restore(JsonUtility.FromJson<BossSave>(json));
        return "All six take world damage; fixed HP, no free escorts/pillars/summons; injury, broken part and death captured. Run RestoreResult next.";
    }

    public static string RestoreResult()
    {
        CheckRun();
        Tick();
        var expected = JsonUtility.FromJson<BossSave>(SessionState.GetString("BossWorldChecks.Save", ""));
        Require(System.Creatures.Count == 6 && System.Actors.Count == 5, "Dead creature respawned or live creature lost.");
        foreach (var actor in System.Actors)
        {
            actor.enabled = false;
            var state = expected.colonyCreatures.Single(c => c.colonyId == actor.WorldState.colonyId);
            Require(Mathf.Abs(actor.CoreHp - state.health) < 0.01f, "Health healed on restore.");
            for (int i = 0; i < actor.modules.Count; i++)
                Require(Mathf.Abs(actor.modules[i].hp - state.moduleHealth[i]) < 0.01f, "Module health restored incorrectly.");
            Require(!actor.ArenaActive && !actor.Immune, "Restored creature needs an arena.");
        }
        return "JSON round-trip restored five living creatures with exact core/part HP; sixth remained dead; no arena/freeze.";
    }

    public static string RaidAndBroods()
    {
        CheckRun();
        var actor = System.Actors.First(a => a.def.kind == BossKind.Ironback);
        var hill = AnthillSystem.Instance.Anthills.First(h => !h.giants && !h.abomination && !h.IsRuins);
        actor.WorldState.colonyId = hill.colonyId;
        actor.puppet.position = hill.position;
        typeof(BossActor).GetField("target", Private).SetValue(actor, null);
        int soldiers = 60;
        var reserved = System.ReserveRaid(hill, ref soldiers);
        Require(reserved == actor && soldiers == 36, "Creature did not replace 24 soldiers.");
        var raid = AnthillSystem.Instance.DebugSpawnRaid(hill.position, soldiers, 6);
        System.JoinRaid(actor, raid);
        var muster = new RaidMuster(); muster.members.Add(raid);
        Require(BossSystem.RaidWeight(raid) == 24 && AnthillSystem.Committed(muster) == 66, "Wave budget grew or shrank.");
        int more = 60;
        Require(System.ReserveRaid(hill, ref more) == null && more == 60, "Multiple large raiders allowed.");
        raid.tactic = AntTactic.Retreat;
        Call(actor, "ResolveWorldRaid");
        Require(actor.WorldRaid == null && actor.WorldState.raidId == 0 && BossSystem.RaidWeight(raid) == 0, "Retreat did not release creature.");
        Vector3 before = actor.Pos;
        Vector3 step = (Vector3)Call(actor, "ConstrainWorldPosition", before + BossActor.Flat(actor.WorldHome - before).normalized);
        Require(Vector3.Distance(step, before) < 2f, "Returning creature teleported to its home leash.");
        int population = hill.Population, checkedAnts = 0, brood = 0, originalColony = hill.colonyId;
        try
        {
            foreach (BossKind kind in Enum.GetValues(typeof(BossKind)))
            {
                hill.colonyId = Enumerable.Range(1, 10000).First(id => BossSystem.KindFor(id) == kind);
                foreach (var guard in BossDefs.Guards(kind).Distinct())
                {
                    int found = 0;
                    for (int i = 0; i < 8; i++)
                    {
                        var ant = Game.ants.SpawnForGroup(TestPolygon.Centre + Vector3.right * 120f, hill, Vector3.zero, guard.role);
                        var expected = BossSystem.BroodFor(ant, hill);
                        Require(ant.guard == expected && ant.group == hill && !ant.escort, "Brood bypassed normal group ownership.");
                        if (ant.guard != null) { brood++; found++; }
                        Evolution.forcedTier = BossSystem.UnlockTier - 1;
                        Require(BossSystem.BroodFor(ant, hill) == null, "Brood available before the unlock tier.");
                        Evolution.forcedTier = 2;
                        Game.ants.Despawn(ant); checkedAnts++;
                    }
                    Require(found > 0, kind + " brood never materialized for " + guard.role);
                }
            }
        }
        finally { hill.colonyId = originalColony; }
        Require(hill.Population == population, "Broods added population.");
        return $"Raid cost conserved (36 soldiers + 6 workers + creature = 66); one-raider cap and retreat/home return passed; {checkedAnts} pooled group ants checked ({brood} matching broods), no added population.";
    }

    public static string WallsAndHud()
    {
        CheckRun();
        var actor = System.Actors.First(a => a.def.kind == BossKind.Ironback);
        var wall = BaseDefense.Instance.Structures.First(s => s.IsWall && !s.destroyed && !s.inactive && s.collider != null && s.collider.enabled);
        Vector3 outside = wall.center + wall.outward * (actor.def.collisionRadius + 12f);
        outside.y = Game.ants.GroundHeight(outside);
        actor.ConfigureWorld(actor.WorldState, outside);
        actor.puppet.position = outside;
        Physics.SyncTransforms();
        Vector3 inside = wall.center - wall.outward * 20f;
        Vector3 blocked = (Vector3)Call(actor, "ConstrainWorldPosition", inside);
        Require(Vector3.Dot(blocked - wall.center, wall.outward) > 0f, "World move/blink/burrow crossed an intact wall.");
        Require(wall.FlatDistance(blocked) >= actor.def.collisionRadius - 0.1f, "Creature overlaps intact wall.");
        var debug = UnityEngine.Object.FindAnyObjectByType<DebugOptions>();
        debug.antsIgnorePlayer = false;
        debug.TeleportTruck(TestPolygon.Centre, true);
        actor.puppet.position = TestPolygon.Centre + Vector3.forward * 40f;
        actor.ConfigureWorld(actor.WorldState, actor.Pos);
        typeof(BossActor).GetField("target", Private).SetValue(actor, Game.localTruck);
        Require(actor.CombatReady && actor.ShowHealthBar, "World health bar unavailable.");
        BossHud.Instance.Bind(actor);
        Call(BossHud.Instance, "Update");
        Directory.CreateDirectory(Root);
        UiAudit.RunAllScales();
        File.WriteAllText(Path.Combine(Root, "hud-audit.txt"), UiAudit.LastReport);
        SessionState.SetInt("BossWorldChecks.Frame", Time.frameCount);
        SessionState.SetFloat("BossWorldChecks.Time", Game.GameTime);
        actor.enabled = true;
        return "Intact-wall sweep/clearance passed; world encounter bar shown; three-scale HUD audit captured. Run LiveResult after several frames.";
    }

    public static string LiveResult()
    {
        CheckRun();
        Require(Time.frameCount > SessionState.GetInt("BossWorldChecks.Frame", Time.frameCount) + 5, "Frames did not advance.");
        Require(Game.GameTime > SessionState.GetFloat("BossWorldChecks.Time", float.MaxValue), "World simulation stopped during encounter.");
        Require(System.Actors.All(a => a == null || !a.ArenaActive), "Arena started.");
        System.DebugClear();
        Evolution.forcedTier = -1;
        SessionState.EraseString("BossWorldChecks.Save");
        return "Live encounter advanced frames and colony simulation without arena/world freeze; test creatures cleared.";
    }

    public static string HudOnly()
    {
        CheckRun();
        BossSystem.Disabled = false;
        Evolution.forcedTier = 2;
        var actor = System.DebugSpawn(0, 40f);
        actor.enabled = false;
        typeof(BossActor).GetField("target", Private).SetValue(actor, Game.localTruck);
        BossHud.Instance.Bind(actor);
        Call(BossHud.Instance, "Update");
        UiAudit.RunAllScales();
        Directory.CreateDirectory(Root);
        File.WriteAllText(Path.Combine(Root, "hud-audit.txt"), UiAudit.LastReport);
        Require(!UiAudit.LastReport.Contains("BossHudCanvas/"), "Creature HUD still has audit findings.");
        System.DebugClear();
        Evolution.forcedTier = -1;
        return "Creature bar passed UI audit at 0.6, 0.8 and 1.2 scale; no creature-HUD findings.";
    }

    public static string WaveHooks()
    {
        CheckRun();
        PrepareRoster();
        var system = AnthillSystem.Instance;
        var actor = System.Actors.First(a => a.def.kind == BossKind.Ironback);
        var hill = system.Anthills.First(h => !h.giants && !h.abomination && !h.IsRuins);
        actor.WorldState.colonyId = hill.colonyId;
        actor.puppet.position = hill.position;
        typeof(BossActor).GetField("target", Private).SetValue(actor, null);
        typeof(AnthillSystem).GetField("dirProvoked", Private).SetValue(system, true);
        typeof(AnthillSystem).GetField("dirBudget", Private).SetValue(system, 1000f);
        typeof(AnthillSystem).GetField("dirAttackers", Private).SetValue(system, 0);
        hill.raidMuster = null;
        hill.raidTarget = 66f;
        hill.counts[(int)AntRoleType.Soldier] = 500;
        hill.counts[(int)AntRoleType.Worker] = 500;
        Require((bool)Call(system, "TryMusterRaid", hill, 60, 6), "Muster hook refused contribution.");
        var muster = hill.raidMuster;
        Require(muster != null, "Contribution was not added to a muster.");
        var raid = muster.members.Single();
        Require(raid.Soldiers == 36 && raid.Workers == 6 && BossSystem.RaidWeight(raid) == 24, "Actual launch failed replacement.");
        Require(hill.Soldiers == 464 && hill.Workers == 494 && AnthillSystem.Committed(muster) == 66, "Launch deducted incorrect population.");
        Require(system.Attackers == 66, "Immediate director accounting ignored creature.");
        float withCreature = (float)Call(system, "Strength", raid);
        int link = actor.WorldState.raidId;
        actor.WorldState.raidId = 0;
        float without = (float)Call(system, "Strength", raid);
        actor.WorldState.raidId = link;
        Require(withCreature > without, "Tactical strength ignored creature.");
        var piece = (Raid)Call(system, "SplitRaid", raid);
        Require(piece != null && BossSystem.RaidWeight(piece) == 0 && BossSystem.RaidWeight(raid) == 24, "Split duplicated/lost creature.");
        Call(system, "MergeRaid", raid, piece);
        Require(actor.WorldRaid == piece && actor.WorldState.raidId == piece.id && BossSystem.RaidWeight(piece) == 24, "Merge lost creature carrier.");
        Require(piece.Population + BossSystem.RaidWeight(piece) == 66, "Merge changed wave budget.");
        System.DebugClear();
        Evolution.forcedTier = -1;
        return "Actual muster contribution replaced 24 soldiers, retained home population, counted 66 director/committed strength; tactical judgment includes creature; split and merge preserved one carrier and total budget.";
    }
}
