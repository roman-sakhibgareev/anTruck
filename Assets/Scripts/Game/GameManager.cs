using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[Flags]
public enum PauseReason { None = 0, LevelUp = 1, Menu = 2, Escape = 4 }

// Game flow: main menu → start (new or loaded) → play → truck death → new truck at the base.
// The world (hives, storage, game time) keeps going across truck deaths; everything on the
// truck (parts, cards, level, cargo) is lost. Autosaves on entering the base, after garage
// purchases, after death and on quit.
public class GameManager : MonoBehaviour
{
    // What the player lost with the truck, for the death screen.
    public class DeathReport
    {
        public int level;
        public List<string> cards = new List<string>();
        public List<string> parts = new List<string>();
        public int cargo;
        public int storage;
        public float lifetime;
        public int kills;
    }

    public static GameManager Instance { get; private set; }

    [Header("Truck")]
    public CarController truck;
    public TruckHealth truckHealth;
    public TruckStats truckStats;
    public TruckLoadout loadout;
    public TruckCargo cargo;
    public TruckWeapons weapons;
    public GameObject rangeIndicator;

    [Header("Systems")]
    public Experience experience;
    public UpgradeSystem upgrades;
    public BugManager bugs;
    public HiveSystem hives;
    public BiomassSystem biomass;
    public BaseController baseController;
    public EconomySettings economy;
    public HiveSettings hiveSettings;
    public GameUI ui;
    public MenuUI menu;
    public GarageUI garage;
    public CameraFollow cameraFollow;

    [Tooltip("Truck must be slower than this (m/s) to be put back on its wheels with F.")]
    public float maxFlipSpeed = 3f;
    [Tooltip("Game speeds cycled with F2 (for testing hive growth and expansion).")]
    public float[] timeSpeeds = { 1f, 5f, 10f };

    public int Kills { get; private set; }
    public bool IsStarted { get; private set; }
    public bool IsTruckDead => truckHealth.IsDead;
    public bool IsPaused => pause != PauseReason.None;
    public float TimeSpeed => timeSpeeds[speedIndex];
    // World time, persisted in saves.
    public float GameTime { get; private set; }
    public float TruckLifetime { get; private set; }

    Rigidbody truckBody;
    Renderer[] truckRenderers;
    PauseReason pause;
    int speedIndex;

    void Awake()
    {
        Instance = this;
        truckBody = truck.GetComponent<Rigidbody>();
        truckRenderers = truck.GetComponentsInChildren<Renderer>(true);
        SetPause(PauseReason.Menu, true);
    }

    void OnEnable()
    {
        bugs.BugKilled += OnBugKilled;
        truckHealth.Died += OnTruckDied;
        truckHealth.Damaged += OnTruckDamaged;
        baseController.Unloaded += OnUnloaded;
        if (hives != null) hives.StructureDestroyed += OnStructureDestroyed;
    }

    void OnDisable()
    {
        bugs.BugKilled -= OnBugKilled;
        truckHealth.Died -= OnTruckDied;
        truckHealth.Damaged -= OnTruckDamaged;
        baseController.Unloaded -= OnUnloaded;
        if (hives != null) hives.StructureDestroyed -= OnStructureDestroyed;
    }

    void Start()
    {
        var mode = GameSession.NextStart;
        GameSession.NextStart = GameSession.StartMode.Menu;
        if (mode == GameSession.StartMode.Continue && SaveSystem.Exists) StartGame(true);
        else if (mode == GameSession.StartMode.NewGame) NewGame();
        else menu.ShowMainMenu(SaveSystem.Exists);
    }

    void Update()
    {
        if (!IsStarted) return;
        GameTime += Time.deltaTime;
        if (!IsTruckDead) TruckLifetime += Time.deltaTime;

        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb.escapeKey.wasPressedThisFrame)
        {
            if (garage.IsOpen) garage.Close();
            else if (menu.SettingsOpen) menu.CloseSettings();
            else if ((pause & PauseReason.LevelUp) == 0) SetPause(PauseReason.Escape, (pause & PauseReason.Escape) == 0);
        }
        if (IsPaused) return;

        if (IsTruckDead)
        {
            if (kb.enterKey.wasPressedThisFrame || kb.rKey.wasPressedThisFrame) RespawnTruck();
            return;
        }
        if (kb.fKey.wasPressedThisFrame) FlipTruck();
        if (kb.f2Key.wasPressedThisFrame)
        {
            speedIndex = (speedIndex + 1) % timeSpeeds.Length;
            ApplyTimeScale();
        }
    }

    void OnApplicationQuit()
    {
        Save();
    }

    // ---------- Pause ----------

    public void SetPause(PauseReason reason, bool on)
    {
        if (on) pause |= reason;
        else pause &= ~reason;
        ApplyTimeScale();
        if (menu != null) menu.SetPauseMenuVisible((pause & PauseReason.Escape) != 0);
    }

    void ApplyTimeScale() => Time.timeScale = IsPaused ? 0f : TimeSpeed;

    // ---------- Starting / saving ----------

    public void NewGame()
    {
        SaveSystem.Delete();
        StartGame(false);
    }

    public void ContinueGame() => StartGame(true);

    void StartGame(bool load)
    {
        IsStarted = true;
        menu.HideMainMenu();

        if (load && SaveSystem.TryLoad(out SaveData data))
        {
            ApplySave(data);
        }
        else
        {
            int seed = hiveSettings.useFixedSeed ? hiveSettings.seed : UnityEngine.Random.Range(1, int.MaxValue);
            GameTime = 0f;
            baseController.Storage = 0;
            hives.Initialize(seed);
            ResetTruck();
            Save();
        }
        bugs.BeginLegacySpawn();
        PlaceTruckAtBase();
        SetTruckActive(true);
        SetPause(PauseReason.Menu, false);
    }

    public void Save()
    {
        if (!IsStarted) return;
        SaveSystem.Save(CreateSaveData());
    }

    SaveData CreateSaveData()
    {
        var data = new SaveData
        {
            seed = hives.Seed,
            gameTime = GameTime,
            storage = baseController.Storage,
            world = hives.CaptureState(),
        };
        data.truck.level = experience.Level;
        data.truck.xp = experience.Xp;
        data.truck.cardLevels = truckStats.CardLevels;
        data.truck.parts = loadout.PartIds();
        // A dead truck is saved as the fresh one that will replace it.
        data.truck.health = IsTruckDead ? truckStats.MaxHealth : truckHealth.Current;
        data.truck.cargo = cargo.Amount;
        return data;
    }

    void ApplySave(SaveData data)
    {
        GameTime = data.gameTime;
        baseController.Storage = data.storage;
        hives.RestoreState(data.world, data.seed);

        loadout.Restore(data.truck.parts);
        truckStats.SetCardLevels(data.truck.cardLevels);
        experience.Restore(data.truck.level, data.truck.xp);
        truckHealth.Restore(data.truck.health);
        cargo.Set(data.truck.cargo);
    }

    public void QuitToMenu()
    {
        Save();
        GameSession.NextStart = GameSession.StartMode.Menu;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    // Debug: reload the scene and continue from the save file.
    public void ReloadFromSave()
    {
        GameSession.NextStart = GameSession.StartMode.Continue;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    // ---------- Truck life cycle ----------

    void OnTruckDied()
    {
        var report = new DeathReport
        {
            level = experience.Level,
            cargo = cargo.Amount,
            lifetime = TruckLifetime,
            kills = Kills,
        };
        foreach (UpgradeType type in Enum.GetValues(typeof(UpgradeType)))
        {
            int lvl = truckStats.GetLevel(type);
            if (lvl > 0) report.cards.Add($"{UpgradeSystem.Title(type)} x{lvl}");
        }
        foreach (PartSlot slot in Enum.GetValues(typeof(PartSlot)))
        {
            var part = loadout.Get(slot);
            if (part != null && !part.isDefault) report.parts.Add(part.displayName);
        }

        garage.Close();
        upgrades.ResetPending();
        StructureViews.Burst(truck.transform.position + Vector3.up, 2.5f, truckRenderers[0].sharedMaterial, 25);
        SetTruckActive(false);

        // Everything on the truck is gone right away, so quitting on the death screen is safe.
        ResetTruck();
        report.storage = baseController.Storage;
        Save();
        ui.ShowDeath(report);
    }

    public void RespawnTruck()
    {
        if (!IsTruckDead) return;
        truckHealth.Revive();
        Kills = 0;
        TruckLifetime = 0f;
        PlaceTruckAtBase();
        SetTruckActive(true);
        ui.HideDeath();
    }

    // Fresh truck state (the truck may still be dead; Revive happens on respawn).
    void ResetTruck()
    {
        truckStats.SetCardLevels(null);
        loadout.ResetToDefaults();
        experience.ResetProgress();
        cargo.Set(0);
        if (!IsTruckDead) truckHealth.Revive();
    }

    void SetTruckActive(bool active)
    {
        // Weapon models are rebuilt on every install, so collect the renderers each time.
        truckRenderers = truck.GetComponentsInChildren<Renderer>(true);
        foreach (var r in truckRenderers) r.enabled = active;
        truckBody.isKinematic = !active;
        truck.inputEnabled = active;
        weapons.SetFiring(active);
        if (active) weapons.ResetAim();
        if (rangeIndicator != null) rangeIndicator.SetActive(active);
    }

    public void PlaceTruckAtBase()
    {
        Vector3 pos = baseController.SpawnPosition;
        Quaternion rot = baseController.SpawnRotation;
        truck.transform.SetPositionAndRotation(pos, rot);
        truckBody.position = pos;
        truckBody.rotation = rot;
        if (!truckBody.isKinematic)
        {
            truckBody.linearVelocity = Vector3.zero;
            truckBody.angularVelocity = Vector3.zero;
        }
    }

    public void SetDrivingEnabled(bool enabled)
    {
        truck.inputEnabled = enabled && !IsTruckDead;
    }

    // Puts a stuck/overturned truck back upright, keeping its heading.
    void FlipTruck()
    {
        if (truckBody.isKinematic || truckBody.linearVelocity.magnitude > maxFlipSpeed) return;
        Vector3 forward = Vector3.ProjectOnPlane(truck.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(truck.transform.up, Vector3.up);
        truckBody.position = truck.transform.position + Vector3.up * 1.5f;
        truckBody.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
        truckBody.linearVelocity = Vector3.zero;
        truckBody.angularVelocity = Vector3.zero;
    }

    // ---------- Events ----------

    void OnBugKilled(BugManager.Bug bug)
    {
        Kills++;
        experience.Add(bugs.xpPerBug);
        biomass.Drop(bug.position, economy.biomassPerBug);
    }

    void OnStructureDestroyed(BugGroup structure, int xp)
    {
        experience.Add(xp);
        biomass.Drop(structure.position, structure is Hive ? economy.biomassPerHive : economy.biomassPerSite);
    }

    void OnTruckDamaged(float amount)
    {
        if (cameraFollow != null) cameraFollow.Shake(Mathf.Clamp(amount / 10f, 0.2f, 1f));
    }

    void OnUnloaded(int amount)
    {
        if (amount > 0) ui.ShowToast($"+{amount} биомассы на склад");
        Save();
    }
}
