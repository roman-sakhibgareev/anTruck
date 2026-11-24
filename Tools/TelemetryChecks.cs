using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Run after GameSmokeChecks.Begin, then EndPlay -> stop -> Restore. Only this helper's files are deleted.
public static class TelemetryChecks
{
    const string Key = "Codex.TelemetryChecks.Paths";
    static void Require(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    static MethodInfo Method(Type t, string name) => t.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
    public static string Run()
    {
        var game = GameManager.Instance; var truck = game.LocalTruck; var ants = AntManager.Instance;
        Require(EditorApplication.isPlaying && DebugOptions.MuteAll && DebugOptions.BlockMouse && TestPolygon.Contains(truck.transform.position), "Run isolated polygon setup first.");
        SessionLog.Close(); SessionLog.Enabled = true;
        SessionLog.Event("escape", "value", "quote\" slash\\ newline\n tab\t control" + (char)1);
        string first = SessionLog.Path;
        SessionState.SetString(Key, first);
        SessionLog.Tick(truck); SessionLog.Tick(truck);
        // Exercise the actual offer/choice hooks via Experience -> UpgradeSystem, including multi-level queues.
        var debug = UnityEngine.Object.FindAnyObjectByType<DebugOptions>();
        debug.noLevelUps = false;
        truck.Experience.Add(truck.Experience.XpToNext);
        var upgrades = UnityEngine.Object.FindAnyObjectByType<UpgradeSystem>();
        var showing = typeof(UpgradeSystem).GetField("showing", BindingFlags.Instance | BindingFlags.NonPublic);
        for (int i = 0; i < 100 && (bool)showing.GetValue(upgrades); i++) Method(typeof(UpgradeSystem), "Choose").Invoke(upgrades, new object[] { 0 });
        Require(!(bool)showing.GetValue(upgrades), "Unresolved card choices.");
        debug.noLevelUps = true;
        SessionLog.Tick(truck);
        // A thousand damage applications must produce one aggregate, never a thousand log events.
        var target = ants.DebugSpawn(AntRoleType.Soldier, truck.transform.position + Vector3.forward * 5f);
        Require(target != null, "Missing target.");
        try
        {
            target.maxHealth = target.health = 100000f; target.shellHp = 0f;
            using (SessionLog.Source("weapon", "telemetry-test"))
                for (int i = 0; i < 1000; i++) ants.Damage(target, 1f, truck.Id);
            Method(typeof(AntManager), "RebuildGrid").Invoke(ants, null);
            // Verify the actual projectile loop establishes the source (no manual telemetry scope).
            var weapon = ScriptableObject.CreateInstance<WeaponDefinition>();
            try
            {
                weapon.id = "projectile-test"; weapon.projectileSpeed = 100f;
                float hp = target.health;
                ProjectileSystem.Instance.Fire(weapon, truck.Id, target.AimPoint - Vector3.forward * 3f, Vector3.forward, 2f, 10f);
                for (int i = 0; i < 3; i++) Method(typeof(ProjectileSystem), "UpdateProjectiles").Invoke(ProjectileSystem.Instance, new object[] { 0.1f });
                Require(target.health < hp, "Real projectile failed to hit.");
            }
            finally { UnityEngine.Object.DestroyImmediate(weapon); }
            game.baseController.Storage += SkillInfo.Price(SkillType.Thunder);
            truck.State.skillsOwned &= ~(1 << (int)SkillType.Thunder);
            Require(WorldActions.TryBuySkill(truck.PlayerId, SkillType.Thunder), "Actual skill purchase failed.");
            truck.Skills.SetCooldown(SkillType.Thunder, 0f);
            Require(truck.Skills.Activate(SkillType.Thunder), "Thunder cast failed.");
            truck.Skills.Grant(SkillType.FireNova); truck.Skills.SetCooldown(SkillType.FireNova, 0f);
            Require(truck.Skills.Activate(SkillType.FireNova), "Fire nova cast failed.");
            target.poisonStacks = 0; target.bleedUntil = 0f; target.dotTick = 0f;
            Method(typeof(AntManager), "UpdateStatus").Invoke(ants, new object[] { target, 0.01f });
            target.fireStacks = 0; target.health = 10f;
            using (SessionLog.Source("weapon", "overkill-test")) ants.Damage(target, 110f / Difficulty.PlayerDamage(truck.Id), truck.Id);
        }
        finally { if (target.alive) { target.suicide = true; target.Kill(0); } }
        // Pending hurt and combat must survive Close; a new file must not inherit them.
        game.baseController.Storage += 1;
        Require(game.baseController.TrySpend(1, item: "telemetry-item"), "Purchase was not logged.");
        SessionLog.Hurt("bite", 17f);
        SessionLog.Close();
        string text = File.ReadAllText(first);
        Require(text.Contains("telemetry-test") && text.Contains("card_offer") && text.Contains("card_choice") && text.Contains("skill_cast") && text.Contains("projectile-test") && text.Contains("TryBuySkill") && text.Contains("telemetry-item"), "Missing actual gameplay hooks.");
        Require(text.Split(new[] { "telemetry-test" }, StringSplitOptions.None).Length == 2, "Per-hit logging leaked.");
        Require(text.Contains("\"overkill\":100") && text.Contains("\"hp\":10"), "Effective damage/overkill incorrect.");
        Require(text.Contains("\"bite\":17") && text.Contains("\"e\":\"end\""), "Close dropped pending data.");
        Require(text.Split(new[] { "\"e\":\"build\"" }, StringSplitOptions.None).Length == 3, "Build snapshots were duplicated or change was lost.");
        SessionLog.Event("second"); string second = SessionLog.Path;
        SessionState.SetString(Key, first + "\n" + second);
        SessionLog.Close(); SessionLog.Enabled = false;
        Require(first != second && !File.ReadAllText(second).Contains("telemetry-test") && !File.ReadAllText(second).Contains("\"e\":\"hurt\""), "Session collision/state leak.");
        return "Passed live offer/pick/XP, deduplicated builds, 1000-hit aggregation, skill casts/DoT, capped HP/overkill, close flush and session isolation. Logs: " + first + " | " + second;
    }
    public static string Cleanup()
    {
        SessionLog.Close(); SessionLog.Enabled = false;
        var files = SessionState.GetString(Key, "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string file in files)
        {
            string path = Path.GetFullPath(file);
            string root = Path.GetFullPath(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "SessionLogs")) + Path.DirectorySeparatorChar;
            string fallback = Path.GetFullPath(Path.Combine(Application.persistentDataPath, "sessions")) + Path.DirectorySeparatorChar;
            Require(path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || path.StartsWith(fallback, StringComparison.OrdinalIgnoreCase), "Unexpected log path.");
            if (File.Exists(path)) File.Delete(path);
        }
        SessionState.EraseString(Key);
        return "Removed " + files.Length + " telemetry test logs.";
    }
}
