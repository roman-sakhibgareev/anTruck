using System;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

// Run only in the isolated GameSmokeChecks lifecycle.
public static class AntNavigationChecks
{
    static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    public static string Routes()
    {
        var b = BaseDefense.Instance;
        int routes = 0;
        for (int side = 0; side < 4; side++)
        {
            float x = b.FarHalfX + 12f, z = b.FarHalfZ + 12f;
            Vector3 from = b.Center + new Vector3(side < 2 ? x : -x, 0f, side % 2 == 0 ? z : -z);
            Vector3 to = b.Center - (from - b.Center);
            Vector3 p = from;
            for (int step = 0; step < 2000 && Vector3.Distance(p, to) > 0.5f; step++)
            {
                Require(b.Route(p, to, 1f, out Vector3 next), "Outside route was rejected.");
                Require(!b.CrossesWall(p, next), "Outside route crosses an intact wall.");
                Vector3 moved = Vector3.MoveTowards(p, next, 0.5f);
                Require(Vector3.Distance(p, moved) > 0.001f, "Corner waypoint stalled.");
                p = moved;
            }
            Require(Vector3.Distance(p, to) < 0.6f, "Outside route failed to converge.");
            var group = new Raid { position = from };
            var move = typeof(AnthillSystem).GetMethod("MoveTowards", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            bool arrived = false;
            for (int step = 0; step < 2000 && !arrived; step++)
            {
                Vector3 previous = group.position;
                arrived = (bool)move.Invoke(AnthillSystem.Instance, new object[] { group, to, 0.5f });
                Require(!b.CrossesWall(previous, group.position), "Group anchor crossed a wall.");
            }
            Vector3 remaining = group.position - to; remaining.y = 0f;
            Require(arrived && remaining.magnitude < 0.6f, "Group anchor stopped at a corner or failed to return.");
            routes++;
        }
        Require(!b.Route(b.Center + Vector3.forward * (b.FarHalfZ + 15f), b.Center, 1f, out _),
            "An intact perimeter allowed entry without a breach.");
        return $"Passed {routes} opposite-side perimeter routes, wall clearance, corner progress and unreachable inside target.";
    }

    public static string Decisions()
    {
        var truck = GameManager.Instance.LocalTruck;
        var am = Object.FindAnyObjectByType<AntManager>();
        var a = am.DebugSpawn(AntRoleType.Soldier, truck.transform.position + Vector3.forward * 15f);
        a.feral = true;
        a.giveUpUntil = Time.time + 100f;
        a.blockSlot = 0; a.blockTruck = truck;
        var method = typeof(AntManager).GetMethod("TryChase", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        object[] args = { a, truck, null };
        Require((bool)method.Invoke(am, args), "Stopped truck remained excluded by a chase cooldown.");
        Require(a.blockSlot == -1, "Stopped truck retained a distant interception slot.");
        var intent = args[2];
        Require(ReferenceEquals(intent.GetType().GetField("attack").GetValue(intent), truck), "Stationary chase lost its attack target.");
        return "Passed stationary target chase-cooldown override and interception release.";
    }

    public static async Task<string> LiveCorner()
    {
        var d = Object.FindAnyObjectByType<DebugOptions>();
        d.towersHoldFire = true; d.turretIgnoresAnts = true; d.invulnerable = true; d.baseInvincible = true;
        var b = BaseDefense.Instance;
        Vector3 corner = b.Center + new Vector3(b.FarHalfX, 0f, b.FarHalfZ);
        Vector3 target = corner + new Vector3(-20f, 0f, 12f);
        Vector3 start = corner + new Vector3(12f, 0f, -20f);
        d.TeleportTruck(target);
        var truck = GameManager.Instance.LocalTruck;
        var sys = AnthillSystem.Instance;
        var raid = sys.DebugSpawnRaid(start, 1, 1);
        raid.stand = true; raid.aggro = true; raid.targetTruckId = truck.Id;
        var am = Object.FindAnyObjectByType<AntManager>();
        var soldier = am.SpawnForGroup(start, raid, Vector3.zero, AntRoleType.Soldier);
        var worker = am.SpawnForGroup(start + Vector3.forward * 3f, raid, Vector3.zero, AntRoleType.Worker);
        soldier.health = soldier.maxHealth = worker.health = worker.maxHealth = 1e8f;
        int soldierBites = 0, workerBites = 0, frame = Time.frameCount;
        for (int i = 0; i < 250; i++)
        {
            await Task.Delay(100);
            if (soldier.biteTimer > 0f) soldierBites++;
            if (worker.biteTimer > 0f) workerBites++;
        }
        Require(Time.frameCount > frame + 10, "Game did not advance.");
        Require(soldier.alive && soldier.group == raid && worker.alive && worker.group == raid, "Observed ant was removed or reused.");
        Require(soldierBites > 0 && workerBites > 0, $"Corner pursuit failed: soldier={soldierBites}, worker={workerBites}; positions={soldier.position}, {worker.position}; aggro={raid.aggro}.");
        return $"Live corner passed: soldier bite samples={soldierBites}, worker={workerBites}; frames={Time.frameCount-frame}.";
    }
}
