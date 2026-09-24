using UnityEngine;

// Testing switches. Toggle them in the inspector or with the buttons in the F1 overlay.
// Gameplay code reads the static properties, which are all false when there's no instance.
public class DebugOptions : MonoBehaviour
{
    static DebugOptions instance;

    [Tooltip("XP still accumulates, but no upgrade choice pops up.")]
    public bool noLevelUps;
    [Tooltip("Bugs never aggro on the truck and don't bite.")]
    public bool bugsIgnorePlayer;
    public bool turretIgnoresBugs;
    public bool turretIgnoresHives;
    [Tooltip("Truck rigidbody becomes kinematic: it can't roll away (and can't drive).")]
    public bool freezeTruck;
    public bool invulnerable;

    public Rigidbody truckBody;

    [Header("Autopilot (drives the truck to a point, for tests)")]
    public bool autopilot;
    public Vector3 autopilotTarget;
    public float autopilotStopDistance = 3f;

    bool appliedFreeze;

    public static bool NoLevelUps => instance != null && instance.noLevelUps;
    public static bool BugsIgnorePlayer => instance != null && instance.bugsIgnorePlayer;
    public static bool TurretIgnoresBugs => instance != null && instance.turretIgnoresBugs;
    public static bool TurretIgnoresHives => instance != null && instance.turretIgnoresHives;
    public static bool Invulnerable => instance != null && instance.invulnerable;

    void Awake()
    {
        instance = this;
    }

    void Update()
    {
        // Apply only on toggle changes: the game itself also makes the truck kinematic (death).
        if (truckBody != null && appliedFreeze != freezeTruck)
        {
            appliedFreeze = freezeTruck;
            var game = GameManager.Instance;
            if (game == null || !game.IsTruckDead) truckBody.isKinematic = freezeTruck;
        }
    }

    public void DriveTo(Vector3 target)
    {
        autopilotTarget = target;
        autopilot = true;
    }

    // Throttle/steering for CarController while the autopilot is on.
    public static bool TryGetAutopilot(Transform truck, out float vertical, out float horizontal)
    {
        vertical = horizontal = 0f;
        if (instance == null || !instance.autopilot) return false;
        Vector3 local = truck.InverseTransformPoint(instance.autopilotTarget);
        local.y = 0f;
        float dist = local.magnitude;
        if (dist < instance.autopilotStopDistance)
        {
            instance.autopilot = false;
            return false;
        }
        float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
        bool reverse = Mathf.Abs(angle) > 120f && dist < 15f;
        horizontal = Mathf.Clamp(angle / 30f, -1f, 1f) * (reverse ? -1f : 1f);
        vertical = reverse ? -0.6f : dist > 15f ? 1f : 0.45f;
        return true;
    }

    public void TeleportTruck(Vector3 position)
    {
        if (truckBody == null) return;
        var bugs = BugManager.Instance;
        if (bugs != null) position.y = bugs.GroundHeight(position) + 1f;
        truckBody.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, truckBody.transform.eulerAngles.y, 0f));
        truckBody.position = truckBody.transform.position;
        truckBody.rotation = truckBody.transform.rotation;
        if (!truckBody.isKinematic)
        {
            truckBody.linearVelocity = Vector3.zero;
            truckBody.angularVelocity = Vector3.zero;
        }
    }

    // Puts the truck ~35 m from the nearest hive (outside its guard ring, inside aggro range).
    public void TeleportToNearestHive()
    {
        var hives = HiveSystem.Instance;
        if (hives == null || !hives.Active || truckBody == null) return;
        Vector3 from = truckBody.position;
        Hive nearest = null;
        float best = float.MaxValue;
        foreach (var h in hives.Hives)
        {
            float d = Vector3.Distance(from, h.position);
            if (d < best)
            {
                best = d;
                nearest = h;
            }
        }
        if (nearest == null) return;
        Vector3 dir = from - nearest.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
        TeleportTruck(nearest.position + dir.normalized * (nearest.radius + 30f));
    }

    public void TeleportToBase() => TeleportTruck(Vector3.zero);

    // Ring of full level-3 hives around the truck — for stress testing materialization.
    public void SpawnHivesAroundTruck(int count = 6, float distance = 60f)
    {
        var hives = HiveSystem.Instance;
        if (hives == null || !hives.Active || truckBody == null) return;
        int cap = hives.settings.GetLevel(hives.settings.MaxLevel).populationCap;
        for (int i = 0; i < count; i++)
        {
            float a = i * Mathf.PI * 2f / count;
            Vector3 pos = truckBody.position + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * distance;
            hives.DebugSpawnHive(pos, hives.settings.MaxLevel, cap);
        }
    }

    // ---------- Economy / truck ----------

    public void AddStorage(int amount)
    {
        var game = GameManager.Instance;
        if (game != null) game.baseController.Storage = Mathf.Max(0, game.baseController.Storage + amount);
    }

    public void AddCargo(int amount)
    {
        var game = GameManager.Instance;
        if (game == null) return;
        if (amount > 0) game.cargo.Add(amount);
        else game.cargo.Set(game.cargo.Amount + amount);
    }

    public void KillTruck()
    {
        var game = GameManager.Instance;
        if (game != null) game.truckHealth.Kill();
    }

    public void SaveNow()
    {
        var game = GameManager.Instance;
        if (game == null) return;
        game.Save();
        game.ui.ShowToast("Сохранено: " + SaveSystem.FilePath);
    }

    public void LoadNow()
    {
        var game = GameManager.Instance;
        if (game != null && SaveSystem.Exists) game.ReloadFromSave();
    }

    public void FillHives()
    {
        if (HiveSystem.Instance != null) HiveSystem.Instance.DebugFillHives();
    }

    public void ExpandNow()
    {
        if (HiveSystem.Instance != null) HiveSystem.Instance.DebugSetExpansionReady();
    }

    // One-line state dump, handy from the Editor console / CLI eval.
    public static string Report()
    {
        var bugs = BugManager.Instance;
        var hives = HiveSystem.Instance;
        var game = GameManager.Instance;
        string s = $"t={(game != null ? game.GameTime : 0f) / 60f:0.0}min x{Time.timeScale:0} fps={1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f):0}";
        if (game != null)
            s += $" started={game.IsStarted} hp={game.truckHealth.Current:0}/{game.truckHealth.Max:0} dead={game.IsTruckDead} lvl={game.experience.Level} kills={game.Kills} paused={game.IsPaused}"
               + $" cargo={game.cargo.Amount}/{game.cargo.Capacity} storage={game.baseController.Storage} inBase={game.baseController.TruckInside} gate={game.baseController.GateOpen:0.00}";
        if (bugs != null) s += $" onScene={bugs.AliveCount} feral={bugs.FeralCount}";
        if (hives != null && hives.Active)
        {
            int traveling = 0, building = 0;
            foreach (var sq in hives.Squads) { if (sq.building) building++; else traveling++; }
            s += $" hives={hives.Hives.Count} pop={hives.TotalPopulation} squads={traveling} sites={building} packs={hives.Packs.Count} built={hives.HivesBuilt} destroyed={hives.HivesDestroyed} cancelled={hives.ExpansionsCancelled}";
        }
        return s;
    }
}
