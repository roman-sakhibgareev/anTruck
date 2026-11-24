using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

// Run after GameSmokeChecks.Preflight / Begin; stop and restore with that helper afterward.
public static class AntTacticsChecks
{
    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static void Call(AnthillSystem system, string method, params object[] args)
    {
        var target = typeof(AnthillSystem).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
        Require(target != null, "Missing tactics method: " + method);
        target.Invoke(system, args);
    }

    static Raid RaidAt(AnthillSystem system, TruckEntity truck, Vector3 position)
    {
        var raid = new Raid {
            system = system, position = position, state = RaidState.Chase,
            aggro = true, engaged = true, engagePoint = position, engageStrength = 1,
            targetTruckId = truck.Id, lastHurt = Time.time
        };
        raid.counts[(int)AntRoleType.Worker] = 1;
        return raid;
    }

    static void Disengaged(AntGroup group, string context)
    {
        Require(!group.aggro && !group.engaged && group.targetTruckId == 0,
            context + ": disengagement reacquired a target.");
    }

    public static string Transitions()
    {
        Require(EditorApplication.isPlaying, "Play Mode required.");
        var game = GameManager.Instance;
        var system = game.anthills;
        var truck = game.LocalTruck;
        var debug = UnityEngine.Object.FindAnyObjectByType<DebugOptions>();
        Require(TestPolygon.Contains(truck.transform.position), "Start on the test polygon.");
        // Base danger uses XZ distance; the platform centre is directly above the base.
        debug.TeleportTruck(TestPolygon.Centre + new Vector3(300f, 0f, 300f), true);
        debug.antsIgnorePlayer = false;
        debug.turretIgnoresAnts = true;
        truck.Health.Heal(truck.Health.Max);
        Require(!truck.IgnoredByAnts && !system.Hunting(RaidAt(system, truck, truck.transform.position)),
            "A healthy, visible truck is required.");

        var raid = RaidAt(system, truck, truck.transform.position + Vector3.forward * 10f);
        raid.stand = true; // Keep the acquisition test independent of morale/refuge availability.
        Call(system, "Disengage", raid);
        Disengaged(raid, "Visible truck nearby");
        Require(raid.tactic == AntTactic.Idle, "Disengage did not clear the tactic.");
        Call(system, "UpdateTarget", raid);
        Require(raid.aggro && raid.engaged && raid.targetTruckId == truck.Id,
            "Normal target acquisition stopped working.");

        raid.tactic = AntTactic.Retreat;
        raid.retreatUntil = Time.time + 15f;
        for (int i = 0; i < 1000; i++) Call(system, "UpdateTarget", raid);
        Disengaged(raid, "Retreat across 1000 target updates");
        Require(raid.tactic == AntTactic.Retreat, "Visible truck cancelled retreat cooldown.");
        raid.retreatUntil = Time.time - 1f;
        Call(system, "UpdateTarget", raid);
        Require(raid.tactic == AntTactic.Idle && !raid.aggro, "Expired retreat did not finish cleanly.");
        Call(system, "UpdateTarget", raid);
        Require(raid.aggro && raid.engaged, "Raid did not reacquire after retreat expired.");

        var column = new Forager { system = system, position = raid.position,
            state = ForagerState.Out, aggro = true, engaged = true, targetTruckId = truck.Id };
        column.counts[(int)AntRoleType.Worker] = 1;
        Call(system, "StartRetreat", column);
        Disengaged(column, "Forager retreat");
        Require(column.tactic == AntTactic.Retreat && column.state == ForagerState.Return,
            "Forager did not return home.");

        var defense = BaseDefense.Instance;
        Require(defense != null && !defense.HeadquartersLost && defense.Towers != null,
            "A surviving base with towers is required for the recorded failure path.");
        var tower = defense.Towers.Towers.First(t => !t.structure.destroyed);
        var body = truck.Body;
        var savedPosition = body.position;
        var savedRotation = body.rotation;
        var savedVelocity = body.linearVelocity;
        var savedAngular = body.angularVelocity;
        try {
            // No frames advance here: exercise the real base verdict without moving world ants.
            body.position = defense.Center + Vector3.up * 2f;
            truck.transform.position = body.position;
            var weak = RaidAt(system, truck, tower.structure.center);
            weak.judgeStart = 1000000; // A heavily depleted raid must break off, regardless of allies.
            Call(system, "Engage", weak, weak.position);
            Disengaged(weak, "Engage -> Plan -> base verdict -> StartRetreat");
            Require(weak.tactic == AntTactic.Retreat && weak.state == RaidState.Roam,
                "Base judgment did not order retreat.");

            var lured = RaidAt(system, truck, tower.structure.center);
            Require(!system.InLeash(lured, truck.transform.position), "Inside-base truck did not end normal pursuit.");
            Call(system, "UpdateTarget", lured);
            Disengaged(lured, "Lost target in base kill zone");
            Require(lured.tactic == AntTactic.Retreat, "Lured raid did not retain retreat.");
        }
        finally {
            body.position = savedPosition;
            truck.transform.SetPositionAndRotation(savedPosition, savedRotation);
            body.rotation = savedRotation;
            body.linearVelocity = savedVelocity;
            body.angularVelocity = savedAngular;
        }
        return "Passed: clean disengagement, ordinary acquisition, 1000 retreat updates, cooldown expiry, forager return, base-judgment call chain, and base-lure rejection.";
    }

    public static async Task<string> LiveRaid()
    {
        var game = GameManager.Instance;
        var truck = game.LocalTruck;
        Require(EditorApplication.isPlaying && TestPolygon.Contains(truck.transform.position), "Play on polygon required.");
        var debug = UnityEngine.Object.FindAnyObjectByType<DebugOptions>();
        debug.antsIgnorePlayer = false;
        debug.turretIgnoresAnts = true;
        var position = truck.transform.position + Vector3.forward * 30f;
        var raid = game.anthills.DebugSpawnRaid(position, 16, 4);
        raid.position = new Vector3(position.x, TestPolygon.Centre.y, position.z);
        raid.waypoint = truck.transform.position;
        raid.stand = true;
        raid.lastHurt = Time.time; // Unambiguous sight; independent of travel heading.
        int firstFrame = Time.frameCount;
        await Task.Delay(1500);
        Require(Time.frameCount > firstFrame + 5, "Game frames stalled near raid.");
        Require(raid.aggro && raid.targetTruckId == truck.Id, "Live raid ignored the player.");
        var positions = raid.ants.Where(a => a.alive).ToDictionary(a => a, a => a.position);
        Require(positions.Count > 0, "Raid did not materialize near player.");
        int sampleFrame = Time.frameCount;
        await Task.Delay(3000);
        Require(Time.frameCount > sampleFrame + 10, "Frames stopped while fighting raid.");
        int moved = positions.Count(p => p.Key.alive && Vector3.Distance(p.Value, p.Key.position) > 1f);
        Require(moved > 0, "Materialized ants stood in place.");
        Require(raid.aggro && raid.targetTruckId == truck.Id, "Raid lost a valid nearby player.");
        return $"Live raid passed: {raid.Materialized} materialized ants; {moved}/{positions.Count} moved >1 m; {Time.frameCount - firstFrame} advancing frames; target retained. Stop Play Mode to remove test raid.";
    }
}
