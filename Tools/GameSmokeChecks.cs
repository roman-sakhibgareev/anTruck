using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;

// Run through Pipeline run_script, outside Assets: no game-code changes during Play Mode.
// Preflight -> Begin -> Drive -> Brake -> Combat -> CombatResult -> Purchase -> EndPlay -> Restore.
public static class GameSmokeChecks
{
    const string Key = "Codex.GameSmoke";
    static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "CodexGameSmoke"));
    static readonly string[] PrefKeys = { "save.lastSlot", "bestiary.roles", "bestiary.affix", "bestiary.tier", "bestiary.hills", "bestiary.hives", "bestiary.elite" };
    [Serializable] class Snapshot
    {
        public string savePath;
        public bool[] hasPrefs;
        public int[] prefValues;
        public int slot, frame;
        public bool runInBackground, logEnabled, keyboardEnabled;
        public int nextStart;
        public Vector3 driveStart;
    }
    static Snapshot Read() => JsonUtility.FromJson<Snapshot>(SessionState.GetString(Key, "")) ?? throw new InvalidOperationException("Run Preflight first.");
    static void Store(Snapshot s) => SessionState.SetString(Key, JsonUtility.ToJson(s));
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    static GameManager Game => GameManager.Instance ?? throw new InvalidOperationException("GameManager is missing.");
    static DebugOptions Debug => UnityEngine.Object.FindAnyObjectByType<DebugOptions>();

    public static string Preflight()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Preflight requires stopped Play Mode.");
        Require(!Directory.Exists(Root), "A test directory already exists; clean up the previous test first.");
        Require(string.IsNullOrEmpty(SaveSystem.TestDirectory), "Another isolated test owns save routing.");
        Directory.CreateDirectory(Root);
        var s = new Snapshot {
            savePath = Path.Combine(Root, "Saves"),
            hasPrefs = PrefKeys.Select(PlayerPrefs.HasKey).ToArray(),
            prefValues = PrefKeys.Select(k => PlayerPrefs.GetInt(k, 0)).ToArray(),
            runInBackground = Application.runInBackground,
            logEnabled = SessionLog.Enabled,
            keyboardEnabled = Keyboard.current != null && Keyboard.current.enabled,
            nextStart = (int)GameSession.NextStart
        };
        SaveSystem.SetTestDirectory(s.savePath);
        s.slot = 1;
        Store(s);
        File.WriteAllText(Path.Combine(Root, "snapshot.json"), JsonUtility.ToJson(s));
        GameSession.NextStart = GameSession.StartMode.Menu;
        SessionLog.Enabled = false;
        EditorUtility.audioMasterMute = true;
        Application.runInBackground = true;
        return $"Fresh test saves isolated under project Temp; player saves never loaded; {PrefKeys.Length} preferences captured; editor muted.";
    }

    public static string Begin()
    {
        Require(EditorApplication.isPlaying, "Begin requires Play Mode.");
        DebugOptions.TestMode(true);
        Application.runInBackground = true;
        if (Keyboard.current != null) InputSystem.DisableDevice(Keyboard.current);
        var s = Read();
        Require(SaveSystem.TestDirectory == s.savePath, "Save isolation was lost; refusing to start.");
        if (!Game.IsStarted) Game.NewGame(s.slot);
        DebugOptions.TestMode(true);
        SessionLog.Enabled = false;
        var debug = Debug;
        Require(debug != null, "DebugOptions is missing.");
        debug.noLevelUps = true;
        debug.invulnerable = true;
        debug.freezeTruck = false;
        debug.infiniteFuel = true;
        debug.manualOverride = true;
        debug.manualThrottle = 0f;
        debug.manualSteer = 0f;
        debug.manualBrake = true;
        debug.autopilot = false;
        if (Game.garage.IsOpen) Game.garage.Close();
        TestPolygon.Ensure();
        debug.TeleportTruck(TestPolygon.Centre, true);
        s.frame = Time.frameCount;
        Store(s);
        return $"Started slot {s.slot} on polygon; frame {s.frame}; mouse/keyboard isolated; audio {AudioListener.volume}.";
    }

    public static string MenuBegin()
    {
        Require(EditorApplication.isPlaying, "MenuBegin requires Play Mode.");
        DebugOptions.TestMode(true);
        Application.runInBackground = true;
        SessionLog.Enabled = false;
        if (Keyboard.current != null) InputSystem.DisableDevice(Keyboard.current);
        Require(!Game.IsStarted, "Lifecycle test unexpectedly started a saved game.");
        var s = Read();
        s.frame = Time.frameCount;
        Store(s);
        return "Muted menu-only lifecycle check started.";
    }

    public static string MenuResult()
    {
        Require(Time.frameCount > Read().frame + 5, "Menu frames did not advance.");
        Require(!Game.IsStarted, "Menu lifecycle check started a game.");
        return "Menu frames advancing; " + Renderers();
    }

    public static string Drive()
    {
        var s = Read();
        Require(Time.frameCount > s.frame + 5, "Player frames are not advancing.");
        Require(TestPolygon.Contains(Game.LocalTruck.transform.position), "Truck did not reach the polygon.");
        Require(!Game.IsPaused, "Game is paused.");
        s.driveStart = Game.LocalTruck.Body.position;
        s.frame = Time.frameCount;
        Store(s);
        Debug.manualBrake = false;
        Debug.manualThrottle = 1f;
        return "Throttle applied; sample movement after a few seconds.";
    }

    public static string Brake()
    {
        var s = Read();
        var body = Game.LocalTruck.Body;
        float distance = Vector3.Distance(body.position, s.driveStart);
        float speed = body.linearVelocity.magnitude * 3.6f;
        Debug.manualThrottle = 0f;
        Debug.manualBrake = true;
        Require(Time.frameCount > s.frame + 10, "Driving frames did not advance.");
        Require(distance > 0.5f && speed > 1f, $"Driving failed: {distance:F2} m, {speed:F2} km/h.");
        return $"Driving passed: {distance:F1} m, {speed:F1} km/h, {Time.frameCount - s.frame} frames.";
    }

    public static string Combat()
    {
        Debug.TeleportTruck(TestPolygon.Centre, true);
        Debug.antsIgnorePlayer = false;
        Debug.turretIgnoresAnts = false;
        TruckWeapons.ManualAim = false;
        var truck = Game.LocalTruck;
        Require(truck.Weapons.MountCount > 0, "Truck has no weapon mount.");
        var gun = truck.Loadout.GetWeapon(0);
        if (gun == null) {
            gun = truck.Loadout.catalog.ForSlot(PartSlot.Weapon).FirstOrDefault(p => p.weapon != null && truck.Weapons.FitProblem(0, p.weapon) == null);
            Require(gun != null, "No compatible weapon for combat test.");
            truck.Loadout.InstallWeapon(0, gun);
        }
        var ants = AntManager.Instance;
        var targets = new List<AntManager.Ant>();
        for (int i = 0; i < 3; i++) {
            var ant = ants.DebugSpawn(AntRoleType.Worker, truck.transform.position + truck.transform.forward * (18f + i * 3f));
            Require(ant != null, "Test ant did not spawn.");
            ant.health = 1f;
            targets.Add(ant);
        }
        AppDomain.CurrentDomain.SetData(Key + ".targets", targets);
        return $"Spawned {targets.Count} low-health workers for live weapon fire; gun {gun.id}.";
    }

    public static string CombatResult()
    {
        var targets = AppDomain.CurrentDomain.GetData(Key + ".targets") as List<AntManager.Ant>;
        Require(targets != null, "Run Combat first.");
        int killed = targets.Count(a => !a.alive);
        Require(killed > 0, "Weapons did not kill any test targets.");
        var ants = AntManager.Instance;
        var nearest = ants.FindNearest(Game.LocalTruck.transform.position, 100f);
        Require(nearest == null || (nearest.alive && !nearest.Hidden), "Nearest query returned an invalid target.");
        return $"Combat passed: {killed}/{targets.Count} targets killed; nearest-query result valid.";
    }

    public static string Purchase()
    {
        var game = Game;
        var truck = game.LocalTruck;
        Require(TestPolygon.Contains(truck.transform.position), "Garage test must stay on polygon.");
        game.garage.Open();
        Require(game.garage.IsOpen, "Garage did not open.");
        TruckPart target = null;
        foreach (var slot in new[] { PartSlot.Cargo, PartSlot.Wheels, PartSlot.Fuel, PartSlot.Armor }) {
            var tiers = truck.Loadout.catalog.ForSlot(slot);
            int next = tiers.IndexOf(truck.Loadout.CommittedPart(slot)) + 1;
            if (next < tiers.Count && tiers[next].price > 0) { target = tiers[next]; break; }
        }
        Require(target != null, "No remaining tier available for purchase test.");
        int player = game.LocalPlayer.id;
        int cost = WorldActions.PartCost(truck.Loadout, target);
        var before = truck.Loadout.CommittedPart(target.slot);
        game.baseController.Storage = 0;
        Require(!WorldActions.TryPurchasePart(player, target.id), "Insufficient-funds purchase succeeded.");
        Require(truck.Loadout.CommittedPart(target.slot) == before, "Failed purchase changed equipment.");
        game.baseController.Storage = cost + 100;
        Require(WorldActions.TryPurchasePart(player, target.id), "Funded purchase failed.");
        Require(game.baseController.Storage == 100, "Purchase deducted the wrong price.");
        Require(truck.Loadout.CommittedPart(target.slot) == target, "Purchased part not installed.");
        Require(!WorldActions.TryPurchasePart(player, target.id) && game.baseController.Storage == 100, "Duplicate purchase changed funds.");
        return $"Garage passed: {target.id}; refused insufficient funds, charged {cost}, installed part, refused duplicate.";
    }

    public static string EndPlay()
    {
        if (GameManager.Instance != null && Game.garage.IsOpen) Game.garage.Close();
        if (Debug != null) { Debug.manualOverride = false; Debug.manualThrottle = 0f; Debug.manualBrake = true; }
        SessionLog.Close();
        DebugOptions.TestMode(false);
        if (Read().keyboardEnabled && Keyboard.current != null) InputSystem.EnableDevice(Keyboard.current);
        return "Test controls released; stop Play Mode next, then Restore.";
    }

    public static string Restore()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Stop Play Mode before restoring saves.");
        var s = Read();
        Require(SaveSystem.TestDirectory == s.savePath, "Test save routing changed; refusing cleanup.");
        Require(Root.StartsWith(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp")) + Path.DirectorySeparatorChar), "Test directory must remain inside project Temp.");
        Require(Path.GetFullPath(s.savePath) == Path.Combine(Root, "Saves"), "Unexpected test-save path.");
        for (int i = 0; i < PrefKeys.Length; i++) {
            if (s.hasPrefs[i]) PlayerPrefs.SetInt(PrefKeys[i], s.prefValues[i]); else PlayerPrefs.DeleteKey(PrefKeys[i]);
        }
        PlayerPrefs.Save();
        for (int i = 0; i < PrefKeys.Length; i++)
            Require(PlayerPrefs.HasKey(PrefKeys[i]) == s.hasPrefs[i] && (!s.hasPrefs[i] || PlayerPrefs.GetInt(PrefKeys[i]) == s.prefValues[i]), "Preference restoration failed: " + PrefKeys[i]);
        SessionLog.Enabled = s.logEnabled;
        GameSession.NextStart = (GameSession.StartMode)s.nextStart;
        Application.runInBackground = s.runInBackground;
        EditorUtility.audioMasterMute = false;
        AppDomain.CurrentDomain.SetData(Key + ".targets", null);
        SaveSystem.SetTestDirectory(null);
        Directory.Delete(Root, true);
        SessionState.EraseString(Key);
        return $"Removed only agent-owned test saves; restored {PrefKeys.Length} preference keys; player saves untouched; editor unmuted.";
    }

    public static string Renderers()
    {
        return string.Join("; ", new[] { "PC_Renderer", "Mobile_Renderer" }.Select(name => {
            var data = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>("Assets/Settings/" + name + ".asset");
            Require(data != null, name + " missing.");
            Require(data.rendererFeatures.Count(f => f is Ps1PostFeature) == 1 && data.rendererFeatures.All(f => f != null), name + $" has {data.rendererFeatures.Count} entries, {data.rendererFeatures.Count(f => f == null)} missing, {data.rendererFeatures.Count(f => f is Ps1PostFeature)} PS1 features.");
            Require(data.rendererFeatures.Where(f => f is Ps1PostFeature).All(AssetDatabase.Contains), name + " feature is not persistent.");
            return name + ": one persistent PS1 feature, no missing entries";
        }));
    }

    public static string RepairRenderers() { Ps1PostFeatureSetup.RepairAll(); return Renderers(); }
}
