using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[Flags]
public enum PauseReason { None = 0, LevelUp = 1, Menu = 2, Escape = 4, Defeat = 8, Cards = 16, Victory = 32 }

// Game flow: main menu → start (new or loaded) → play → truck death → new truck at the base.
// The world (anthills, base storage, game time) is shared and keeps going across truck deaths;
// everything on a truck (parts, cards, level, cargo) is lost with it. Players are a list
// (one local player for now, no networking); each owns a truck. Trucks act through their
// TruckCommands / TruckActions, kills reward the truck that made them. Autosaves on entering
// the base, after garage purchases, after death, every 5 minutes of play and on quit.
public class GameManager : MonoBehaviour
{
    // What the player lost with the truck, for the death screen.
    public class DeathReport
    {
        public int level;
        public CardPick[] cards = new CardPick[0];
        public List<string> parts = new List<string>();
        public List<string> weaponsLost = new List<string>();
        public List<string> weaponsKept = new List<string>();
        public int cargo;
        public int storage;
        public float lifetime;
        public int kills;
    }

    public static GameManager Instance { get; private set; }

    [Header("Local player's truck")]
    public TruckEntity localTruck;
    public GameObject rangeIndicator;

    [Header("Systems")]
    public UpgradeSystem upgrades;
    public AntManager ants;
    public AnthillSystem anthills;
    public BiomassSystem biomass;
    public BaseController baseController;
    public EconomySettings economy;
    public AnthillSettings anthillSettings;
    public GameUI ui;
    public MenuUI menu;
    public GarageUI garage;
    public CameraFollow cameraFollow;
    public HiddenTruckSystem hiddenTrucks;

    [Tooltip("Truck must be slower than this (m/s) to be put back on its wheels with F.")]
    public float maxFlipSpeed = 3f;
    [Tooltip("Game speeds cycled with F2 (for testing anthill growth and expansion).")]
    // Not serialized: a stale scene copy of this array hid the x20/x40 steps.
    [System.NonSerialized] public float[] timeSpeeds = { 1f, 5f, 10f, 20f, 40f };
    public string localPlayerName = "Игрок 1";

    readonly List<PlayerState> players = new List<PlayerState>();
    public IReadOnlyList<PlayerState> Players => players;
    public PlayerState LocalPlayer { get; private set; }
    public TruckEntity LocalTruck => localTruck;

    public bool IsStarted { get; private set; }
    public bool IsTruckDead => localTruck.Health.IsDead;
    public int Kills => localTruck.State.kills;
    // The HQ was destroyed: the game is over.
    public bool IsDefeated { get; private set; }
    public WorldStats Stats { get; private set; } = new WorldStats();
    public KillStreak Streak { get; } = new KillStreak();
    BaseDefense Defense => baseController.defense;
    public float TruckLifetime => localTruck.State.lifetime;
    public bool IsPaused => pause != PauseReason.None;
    public PauseReason PauseReasons => pause;
    public bool PauseMenuOpen => (pause & PauseReason.Escape) != 0;   // the Esc pause menu (music pauses with it)
    // F4 cycles slow motion (x1, x2, x5, x10 slower); it multiplies the F2 speed.
    static readonly float[] slowFactors = { 1f, 0.5f, 0.2f, 0.1f };
    int slowIndex;
    // Key 0 (every build): game speed x2 on / off. Multiplies the debug speeds too.
    public bool FastForward { get; private set; }
    public float TimeSpeed => timeSpeeds[speedIndex] * slowFactors[slowIndex] * (FastForward ? 2f : 1f);
    // World time, persisted in saves.
    public float GameTime { get; private set; }
    public int Seed { get; private set; }

    PauseReason pause;
    int speedIndex;
    readonly HashSet<TruckEntity> subscribed = new HashSet<TruckEntity>();

    void Awake()
    {
        Instance = this;
        if (GetComponent<BossSystem>() == null) gameObject.AddComponent<BossSystem>();
        SetPause(PauseReason.Menu, true);
        // Points of interest (MAP_POI.md): built before the ants pick hill sites, so their colliders keep hills out.
        PoiSystem.Build(anthillSettings);
        SecretSites.Build(anthillSettings);   // hidden research facility and military base (SECRET_SITES.md)
        towns = TownSystem.Create(this);   // what the POIs mean for the game (TOWNS.md)
    }

    public TownSystem towns { get; private set; }

    void OnEnable()
    {
        if (baseController.defense != null) baseController.defense.HeadquartersDestroyed += OnBaseLost;
        ants.AntKilled += OnAntKilled;
        ants.GroupWiped += OnGroupWiped;
        Evolution.TierChanged += OnEvolved;
        baseController.Unloaded += OnUnloaded;
        if (anthills != null)
        {
            anthills.QueenKilled += OnQueenKilled;
            anthills.AnthillDestroyed += OnAnthillDestroyed;
            anthills.AbominationBuilt += OnAbominationBuilt;
        }
    }

    void OnDisable()
    {
        if (baseController.defense != null) baseController.defense.HeadquartersDestroyed -= OnBaseLost;
        ants.AntKilled -= OnAntKilled;
        ants.GroupWiped -= OnGroupWiped;
        Evolution.TierChanged -= OnEvolved;
        baseController.Unloaded -= OnUnloaded;
        if (anthills != null)
        {
            anthills.QueenKilled -= OnQueenKilled;
            anthills.AnthillDestroyed -= OnAnthillDestroyed;
        }
    }

    void Start()
    {
        Watch(localTruck);
        var mode = GameSession.NextStart;
        GameSession.NextStart = GameSession.StartMode.Menu;
        // Debug quick start (Tools > Truck Prototype > Quick start, or -quickstart / -quickcontinue): no menu.
        if (mode == GameSession.StartMode.Menu) mode = DebugQuickStart();
        if (mode == GameSession.StartMode.Continue && SaveSystem.Exists) StartGame(true);
        else if (mode == GameSession.StartMode.NewGame) NewGame();
        else menu.ShowMainMenu(SaveSystem.AnyExists, SaveSystem.IncompatibleSave);
    }

    static GameSession.StartMode DebugQuickStart()
    {
        foreach (var arg in System.Environment.GetCommandLineArgs())
        {
            if (arg == "-quickstart") return GameSession.StartMode.NewGame;
            if (arg == "-quickcontinue") return GameSession.StartMode.Continue;
        }
#if UNITY_EDITOR
        int pref = UnityEditor.EditorPrefs.GetInt("TruckPrototype.QuickStart", 0);
        if (pref == 1) return GameSession.StartMode.NewGame;
        if (pref == 2) return GameSession.StartMode.Continue;
#endif
        return GameSession.StartMode.Menu;
    }

    // Death / damage events of a truck (players' trucks and debug dummies).
    public void Watch(TruckEntity truck)
    {
        if (truck == null || !subscribed.Add(truck)) return;
        truck.Health.Died += () => OnTruckDied(truck);
        truck.Health.Damaged += (amount, source) => OnTruckDamaged(truck, amount);
        truck.Removed += t => subscribed.Remove(t);
        if (truck.Experience != null && truck.PlayerId != 0) truck.Experience.LeveledUp += () => Sfx.Play2D(Sfx.Id.LevelUp);
    }

    float questTickAt;

    void Update()
    {
        // Safety net: the garage slow-down never outlives the garage (death, defeat, any close path).
        if (garage != null && garage.IsOpen && (IsDefeated || (IsStarted && IsTruckDead))) garage.Close();
        float wanted = WantedTimeScale();
        if (!Mathf.Approximately(Time.timeScale, wanted)) Time.timeScale = wanted;
        if (IsStarted && Time.unscaledTime >= questTickAt)
        {
            questTickAt = Time.unscaledTime + 1f;
            StartQuest.Tick(Defense);
        }
        if (!IsStarted)
        {
            // Main menu: Esc closes the topmost sub-screen (slots, settings, help, stats, confirm).
            var mkb = Keyboard.current;
            if (mkb != null && mkb.escapeKey.wasPressedThisFrame && menu != null) menu.CloseTopScreen();
            return;
        }
        float dt = Time.deltaTime;
        // A boss fight stops the clock: time of day (derived from GameTime) and every GameTime timer pause until it ends.
        if (!AntManager.BossFreeze) GameTime += dt;
        Streak.Tick(dt);
        foreach (var truck in TruckEntity.All)
            if (truck.PlayerId != 0 && truck.IsAlive) truck.State.lifetime += dt;
        TrackDistance();
        TickAutosave();
        TickUnloadSave();
        TickSessionSnap();

        // Menu keys are the local client's UI, not truck input.
        var kb = Keyboard.current;
        if (IsDefeated) return;
        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            if (MinimapUI.BigMapOpen) MinimapUI.CloseRequested = true;
            else if (CardsPanel.Instance != null && CardsPanel.Instance.Close()) { }
            else if (JournalPanel.Instance != null && JournalPanel.Instance.Close()) { }
            else if (garage.IsOpen) garage.Back();
            else if (BaseCameras.Active) BaseCameras.Stop();
            else if (menu.CloseTopScreen()) { }
            else if ((pause & PauseReason.LevelUp) == 0) SetPause(PauseReason.Escape, (pause & PauseReason.Escape) == 0);
        }
        if (IsPaused) return;

        for (int i = TruckEntity.All.Count - 1; i >= 0; i--)
        {
            var truck = TruckEntity.All[i];
            ProcessActions(truck, truck.ConsumeActions());
        }
        if (kb != null && !IsPaused && (kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame))
        {
            FastForward = !FastForward;
            ApplyTimeScale();
            ui.ShowToast(FastForward ? "Скорость игры x2" : "Скорость игры x1");
        }
        if (kb != null && DevMode.Enabled && kb.f2Key.wasPressedThisFrame)
        {
            speedIndex = (speedIndex + 1) % timeSpeeds.Length;
            ApplyTimeScale();
        }
        if (kb != null && DevMode.Enabled && kb.f4Key.wasPressedThisFrame)
        {
            slowIndex = (slowIndex + 1) % slowFactors.Length;
            ApplyTimeScale();
        }
    }

    void ProcessActions(TruckEntity truck, TruckActions actions)
    {
        if (actions == TruckActions.None) return;
        if ((actions & TruckActions.Respawn) != 0 && truck.Health.IsDead) RespawnTruck(truck);
        if (!truck.IsAlive) return;
        if ((actions & TruckActions.Flip) != 0) FlipTruck(truck);
        if ((actions & TruckActions.Board) != 0 && truck == localTruck && hiddenTrucks != null) hiddenTrucks.HandleBoard(truck);   // wild trucks: Q climbs in (HIDDEN_TRUCKS.md)
        if ((actions & TruckActions.Interact) != 0 && truck == localTruck)
        {
            if (SecretVehicle.TryBoard(this, truck)) { }   // secret finds: climb in (SECRET_VEHICLES.md)
            else if (hiddenTrucks != null && hiddenTrucks.HandleInteract(truck)) { }
            else if (garage.IsOpen) garage.Close();
            else if (towns != null && towns.HandleInteract(truck)) { }   // POI pumps, caches, outposts (TOWNS.md)
            else if ((truck.InGarage || TestPolygon.Contains(truck.transform.position)) && string.IsNullOrEmpty(SlotMachine.Hint)) garage.Open();
            else if (baseController.hangar != null && baseController.hangar.TryManualOpen(truck)) { }
            else baseController.TryOpenGate(truck);
        }
    }

    // Timed autosave so a crash or power cut out in the field loses minutes, not the whole trip since the last base visit.
    // Same rules as the save on quit (the truck reloads at the base with what it carried). Real playing seconds only.
    const float AutosaveInterval = 300f;
    float autosaveTimer = AutosaveInterval;

    void TickAutosave()
    {
        if (IsPaused || IsDefeated || IsTruckDead || (garage != null && garage.IsOpen)) return;
        autosaveTimer -= Time.unscaledDeltaTime;
        if (autosaveTimer > 0f) return;
        autosaveTimer = AutosaveInterval;
        Save();
    }

    // Distance from the base centre, flat (SessionLog).
    public float DistToBase(Vector3 p)
    {
        if (anthills == null) return 0f;
        Vector3 d = p - anthills.BaseCenter;
        d.y = 0f;
        return d.magnitude;
    }

    float nextSnap;

    // Every SessionLog.SnapInterval s of game time: where the truck is and how the director sees the game.
    void TickSessionSnap()
    {
        if (GameTime < nextSnap) return;
        nextSnap = GameTime + SessionLog.SnapInterval;
        var tr = localTruck;
        if (tr == null || !tr.IsAlive || anthills == null) return;
        SessionLog.Event("snap", SessionLog.At(tr.transform.position,
            "spd", tr.Speed, "hp", tr.Health.Current, "level", tr.Experience != null ? tr.Experience.Level : 0,
            "cargo", tr.Cargo != null ? tr.Cargo.Amount : 0, "fuel", tr.Fuel != null ? tr.Fuel.Amount : 0f,
            "dps", AnthillSystem.TruckDps(tr), "press", anthills.Pressure, "stress", anthills.Stress, "dom", anthills.Dominance,
            "rating", anthills.TruckRating, "att", anthills.Attackers, "budget", anthills.AttackBudget, "relax", anthills.Relaxing,
            "hills", anthills.Anthills.Count, "ants", ants != null ? ants.AliveCount : 0, "camp", anthills.Camping,
            "kills", Stats.antsKilled, "bioTot", Stats.bioCollected, "xpTot", Stats.xpCollected));
        anthills.LogDirector();
    }

    void OnApplicationQuit()
    {
        SessionLog.Close();
        Save();
    }

    public TruckEntity TruckOfPlayer(int playerId)
    {
        foreach (var t in TruckEntity.All)
            if (t.PlayerId == playerId && playerId != 0) return t;
        return null;
    }

    // ---------- Pause ----------

    public void SetPause(PauseReason reason, bool on)
    {
        if (on) pause |= reason;
        else pause &= ~reason;
        ApplyTimeScale();
        if (menu != null) menu.SetPauseMenuVisible((pause & PauseReason.Escape) != 0);
    }

    // While the garage is open the world runs at this fraction of its speed: 0 = paused (user's wish, was 0.2 slow-mo).
    // The garage camera and UI run on unscaled time.
    public const float GarageTimeFactor = 0f;

    float WantedTimeScale()
    {
        if (IsPaused) return 0f;
        return TimeSpeed * (garage != null && garage.IsOpen ? GarageTimeFactor : 1f);
    }

    void ApplyTimeScale() => Time.timeScale = WantedTimeScale();

    // ---------- Starting / saving ----------

    // Starts a fresh game in the current slot (after a defeat) or in the chosen one.
    public void NewGame()
    {
        SaveSystem.CurrentSlot = SaveSystem.ManualTarget();
        SaveSystem.Delete();
        StartGame(false);
    }

    public void NewGame(int slot, GameDifficulty difficulty = GameDifficulty.Standard)
    {
        SaveSystem.CurrentSlot = slot;
        Difficulty.Current = difficulty;
        TargetModes.Current = TargetMode.Closest;
        if (IsStarted)
        {
            // A running game (death screen, pause menu) is not reset in place: fresh scene, like after a defeat.
            SaveSystem.Delete();
            GameSession.NextStart = GameSession.StartMode.NewGame;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            return;
        }
        NewGame();
    }

    public void ContinueGame(int slot)
    {
        if (!SaveSystem.SlotExists(slot)) return;
        SaveSystem.CurrentSlot = slot;
        StartGame(true);
    }

    // Main menu "Продолжить": the slot saved last.
    public void ContinueLatest()
    {
        int slot = SaveSystem.LatestSlot();
        if (slot != 0) ContinueGame(slot);
    }

    // Pause menu "Загрузить": reloads the scene and continues from that slot.
    public void LoadSlot(int slot)
    {
        if (!SaveSystem.SlotExists(slot)) return;
        SaveSystem.CurrentSlot = slot;
        ReloadFromSave();
    }

    void StartGame(bool load)
    {
        SessionLog.Close();   // a new run (or a load) gets its own file
        IsStarted = true;
        Streak.Reset();
        menu.HideMainMenu();
        EntityIds.Reset();

        bool loaded = false;
        HiddenTruckSave[] savedSpots = null;
        if (load && SaveSystem.TryLoad(out SaveData data))
        {
            loaded = true;
            savedSpots = data.hiddenTrucks;
            ApplySave(data);
            MapDestructibles.ResetWorld(data.destroyedProps);
            TruckWreck.ResetWorld(data.wrecks, localTruck.Chassis);
            PoiSystem.ResetWorld(data.poiBuildings);
            SecretSites.ResetWorld(data.secretPopped ?? new int[0]);
            towns.Begin(data.towns);
        }
        else
        {
            DebugPresets.ResetToDefaults();
            FogOfWar.Reset();
            MapIntel.Reset();
            MapDestructibles.ResetWorld(null);
            TruckWreck.ResetWorld(null, null);
            PoiSystem.ResetWorld(null);
            SecretSites.ResetWorld(null);
            Seed = anthillSettings.useFixedSeed ? anthillSettings.seed : new System.Random().Next(1, int.MaxValue);
            GameTime = 0f;
            baseController.SetState(new BaseState());
            Defense.ResetAll();
            Stats = new WorldStats();
            localTruck.SetState(new TruckState());
            localTruck.SetId(EntityIds.Next());
            LocalPlayer = new PlayerState { id = EntityIds.Next(), name = localPlayerName, isLocal = true, truck = localTruck.State };
            players.Clear();
            players.Add(LocalPlayer);
            localTruck.PlayerId = LocalPlayer.id;
            towns.Begin(null);   // before the ants pick town sites (BlocksSettle)
            anthills.Initialize(Seed);
            StartQuest.Begin(anthills);   // opening quest, new games only
            ResetTruck(localTruck);
            localTruck.Health.Revive();
            Save(true);
        }
        ants.SetSeed(Seed);
        biomass.SetSeed(Seed);
        upgrades.SetSeed(Seed);
        PlaceTruckAtBase(localTruck);
        SetTruckActive(localTruck, true);
        if (hiddenTrucks != null) hiddenTrucks.Arrange(savedSpots);
        if (!loaded && hiddenTrucks != null) Save(true);   // the first save above ran before the spots were rolled
        if (cameraFollow != null) cameraFollow.target = localTruck.transform;
        Evolution.Sync();
        Blood.Clear();
        TyreTracks.Clear();
        if (loaded) WorldMarks.Read(SaveSystem.CurrentSlot);
        SetPause(PauseReason.Menu, false);
    }

    BaseState CaptureBase()
    {
        Defense.Capture(baseController.State);
        return baseController.State;
    }

    // Automatic saves (timer, quit, base entry...) take the first free slots in the list (two at most, then the older one is rewritten).
    // toCurrentSlot = true writes the current manual slot instead (the first save of a new game, debug).
    public bool Save(bool toCurrentSlot = false)
    {
        // A lost game is not saved (its file was deleted at the defeat).
        if (!IsStarted || IsDefeated) return false;
        // A garage preview is never saved: put the bought loadout back first.
        if (garage != null) garage.CancelPreview();
        bool asAuto = false;
        int slot = toCurrentSlot ? SaveSystem.ManualTarget() : SaveSystem.NextAutoSlot(out asAuto);
        var data = CreateSaveData();
        data.auto = asAuto;
        return SaveSystem.Save(slot, data);
    }

    // The pause menu's slot picker: that slot becomes the current one (new games and debug saves go there).
    public void SaveToSlot(int slot)
    {
        int previous = SaveSystem.CurrentSlot;
        SaveSystem.CurrentSlot = slot;
        bool ok = Save(true);
        if (!ok) SaveSystem.CurrentSlot = previous;
        ui.ShowToast(ok ? $"Игра сохранена: {SaveSystem.DisplayName(slot, SaveSystem.TryGetInfo(slot, out var i) ? i.name : null)}" : "<color=#ff8080>Не удалось сохранить игру</color>");
    }

    // Main menu / pause menu "Выйти из игры": saves first (OnApplicationQuit saves too).
    public void QuitGame()
    {
        Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    SaveData CreateSaveData()
    {
        var data = new SaveData
        {
            version = SaveSystem.Version,
            seed = Seed,
            gameTime = GameTime,
            clockOffsetHours = DayNightCycle.Instance != null ? DayNightCycle.Instance.debugOffsetHours : 0f,
            forcedWeather = WeatherSystem.Instance != null && WeatherSystem.Instance.forced.HasValue ? (int)WeatherSystem.Instance.forced.Value : -1,
            level = localTruck.Experience != null ? localTruck.Experience.Level : 1,
            difficulty = (int)Difficulty.Current,
            nextEntityId = EntityIds.Peek,
            playerBase = CaptureBase(),
            bosses = BossSystem.Instance != null ? BossSystem.Instance.Capture() : null,
            stats = Stats,
            world = anthills.CaptureState(),
            fog = FogOfWar.Encode(),
            mapIntel = MapIntel.Encode(),
            quest = StartQuest.Capture(),
            destroyedProps = MapDestructibles.CaptureDestroyed(),
            wrecks = TruckWreck.Capture(),
            poiBuildings = PoiSystem.Capture(),
            secretPopped = SecretSites.CapturePopped(),
            towns = towns != null ? towns.Capture() : null,
            hiddenTrucks = hiddenTrucks != null ? hiddenTrucks.CaptureSpots() : null,
        };
        foreach (var p in players)
        {
            // A dead truck is saved as the fresh one that will replace it.
            var truck = TruckOfPlayer(p.id);
            var copy = JsonUtility.FromJson<TruckState>(JsonUtility.ToJson(p.truck));
            if (copy.dead && truck != null)
            {
                copy.dead = false;
                copy.health = truck.Stats.MaxHealth;
            }
            data.players.Add(new PlayerState { id = p.id, name = p.name, truck = copy });
        }
        return data;
    }

    void ApplySave(SaveData data)
    {
        TargetModes.Current = TargetMode.Closest;
        Seed = data.seed;
        Difficulty.Current = Difficulty.Sanitize(data.difficulty);
        GameTime = data.gameTime;
        if (DayNightCycle.Instance != null) DayNightCycle.Instance.debugOffsetHours = data.clockOffsetHours;
        if (WeatherSystem.Instance != null)
        {
            WeatherSystem.Instance.forced = data.forcedWeather >= 0 ? (WeatherType)data.forcedWeather : (WeatherType?)null;
            WeatherSystem.Instance.Snap();
        }
        EntityIds.Restore(data.nextEntityId);
        if (BossSystem.Instance != null) BossSystem.Instance.Restore(data.bosses);
        baseController.SetState(data.playerBase);
        Defense.Restore(baseController.State);
        Stats = data.stats ?? new WorldStats();
        anthills.RestoreState(data.world, data.seed);
        FogOfWar.Restore(data.fog);
        MapIntel.Restore(data.mapIntel);
        StartQuest.Restore(data.quest, anthills);

        players.Clear();
        players.AddRange(data.players);
        if (players.Count == 0) players.Add(new PlayerState { id = EntityIds.Next(), name = localPlayerName });
        // Single local player for now: the first saved player is this client.
        LocalPlayer = players[0];
        LocalPlayer.isLocal = true;
        localTruck.PlayerId = LocalPlayer.id;
        RestoreTruck(localTruck, LocalPlayer.truck);
    }

    void RestoreTruck(TruckEntity truck, TruckState state)
    {
        truck.SetId(state.truckId != 0 ? state.truckId : EntityIds.Next());
        truck.SetState(state);
        // Selecting the chassis refits the mounts and syncs the (still empty, right after a scene
        // load) loadout into the state: take what was saved first.
        var parts = state.parts;
        // Old global Optics slot (before per-weapon optics): refund the bought tier into the base storage and drop it.
        int opticsAt = (int)PartSlot.Optics;
        if (parts != null && opticsAt < parts.Length && !string.IsNullOrEmpty(parts[opticsAt]))
        {
            int refund = WeaponOptics.LegacyRefund(parts[opticsAt]);
            if (refund > 0) baseController.Storage += refund;
            parts[opticsAt] = null;
        }
        var weaponIds = state.weapons;
        int mountSet = state.mountSet, ownedSets = state.ownedMountSets;
        var stockIds = state.weaponStockIds;
        var stockCounts = state.weaponStockCounts;
        int trailerCount = state.trailers;
        var trailerIds = state.trailerWeapons;
        var trailerHealth = state.trailerHealth;
        var trailerArmor = state.trailerArmor;
        var trailerArmorHits = state.trailerArmorHits;
        float armorHits = state.armorHits;   // a chassis switch below would unpark another value
        if (truck.Chassis != null) truck.Loadout.SelectChassisForRestore(truck.Chassis, state.modelId);   // keeps the parked trucks as saved
        truck.Loadout.Restore(parts, weaponIds, mountSet, ownedSets, stockIds, stockCounts, trailerCount, trailerIds, trailerHealth, trailerArmor, trailerArmorHits);
        state.armorHits = armorHits;
        truck.Stats.RefreshCards();
        truck.Health.Restore(state.health);
        if (truck.Ammo != null) truck.Ammo.MigrateIfNeeded();   // old ammo packs -> belts (AMMO_BELT.md)
    }

    public void QuitToMenu()
    {
        Save();
        GameSession.NextStart = GameSession.StartMode.Menu;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    // Reload the scene and continue from the current slot (debug button, pause-menu load).
    public void ReloadFromSave()
    {
        GameSession.NextStart = GameSession.StartMode.Continue;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    // ---------- Truck life cycle ----------

    // Distance the living local truck has driven; jumps (respawn, flip, load) are not counted.
    Vector3 lastTruckPos;
    bool hasLastTruckPos;
    void TrackDistance()
    {
        if (localTruck == null || !localTruck.IsAlive) { hasLastTruckPos = false; return; }
        Vector3 p = localTruck.transform.position;
        if (hasLastTruckPos)
        {
            float d = Vector3.Distance(p, lastTruckPos);
            if (d < 60f) Stats.distanceM += d;
        }
        lastTruckPos = p;
        hasLastTruckPos = true;
        if (localTruck.Experience != null && localTruck.Experience.Level > Stats.bestLevel) Stats.bestLevel = localTruck.Experience.Level;
    }

    void OnTruckDied(TruckEntity truck)
    {
        if (truck == localTruck) SessionLog.Event("death", SessionLog.At(truck.transform.position));
        Sfx.Play(Sfx.Id.TruckDeath, truck.transform.position);
        StructureViews.Burst(truck.transform.position + Vector3.up, 2.5f, FirstMaterial(truck), 25);
        // A burnt copy stays where it died (TRUCK_WRECKS.md); built before the truck's renderers are hidden.
        TruckWreck.SpawnFrom(truck);

        // A truck nobody drives (debug dummy) just disappears.
        if (truck.PlayerId == 0)
        {
            Destroy(truck.gameObject);
            return;
        }

        bool local = truck == localTruck;
        if (local) Streak.Reset();
        Stats.deaths++;
        Stats.longestLife = Mathf.Max(Stats.longestLife, truck.State.lifetime);
        Stats.bestLevel = Mathf.Max(Stats.bestLevel, truck.Experience.Level);
        var report = new DeathReport
        {
            level = truck.Experience.Level,
            cargo = truck.Cargo.Amount,
            lifetime = truck.State.lifetime,
            kills = truck.State.kills,
            cards = truck.Stats.Picks,
        };
        foreach (PartSlot slot in Enum.GetValues(typeof(PartSlot)))
        {
            var part = truck.Loadout.Get(slot);
            if (part != null && !part.isDefault && slot != PartSlot.Weapon) report.parts.Add(part.displayName);
        }

        if (local)
        {
            garage.Close();
            upgrades.ResetPending();
        }
        SetTruckActive(truck, false);

        // Everything on the truck is gone right away, so quitting on the death screen is safe.
        // Installed weapons go with it; weapons in storage stay owned (GARAGE_WEAPONS.md).
        truck.Loadout.LoseInstalledWeapons(report.weaponsLost, report.weaponsKept);
        if (truck.Ammo != null) truck.Ammo.OnDeath();   // bought belt slots stay only for weapon types still in storage
        WeaponOptics.OnDeath(truck.State, truck.Loadout);
        ResetTruck(truck);
        report.storage = baseController.Storage;
        Save();
        if (local) ui.ShowDeath(report);
    }

    static Material FirstMaterial(TruckEntity truck)
    {
        var r = truck.GetComponentInChildren<Renderer>();
        return r != null ? r.sharedMaterial : null;
    }

    public void RespawnTruck() => RespawnTruck(localTruck);

    public void RespawnTruck(TruckEntity truck)
    {
        if (!truck.Health.IsDead) return;
        TargetModes.Current = TargetMode.Closest;
        truck.Health.Revive();
        truck.ClearStatus();
        truck.State.kills = 0;
        truck.State.lifetime = 0f;
        PlaceTruckAtBase(truck);
        SetTruckActive(truck, true);
        if (truck == localTruck) ui.HideDeath();
    }

    // Fresh truck state (the truck may still be dead; Revive happens on respawn).
    void ResetTruck(TruckEntity truck)
    {
        truck.Stats.SetCardLevels(null);
        if (truck.Chassis != null) truck.Chassis.Select(null);
        truck.State.parkedTrucks = null;   // the other trucks' upgrades are lost too (WEAPON_PLATFORMS.md)
        truck.Loadout.ResetToDefaults();
        truck.Experience.ResetProgress();
        truck.Cargo.Set(0);
        if (truck.Fuel != null) truck.Fuel.Fill();
        if (truck.Ammo != null) truck.Ammo.Clear();
        if (truck.Skills != null) truck.Skills.Clear();
        if (truck.Engine != null) truck.Engine.Clear();
        truck.ClearStatus();
        if (!truck.Health.IsDead) truck.Health.Revive();
    }

    void SetTruckActive(TruckEntity truck, bool active)
    {
        // Weapon models are rebuilt on every install, so collect the renderers each time.
        foreach (var r in truck.GetComponentsInChildren<Renderer>(true)) r.enabled = active && r.GetComponent<KeepHidden>() == null;
        truck.Body.isKinematic = !active;
        truck.Car.inputEnabled = active;
        truck.Weapons.SetFiring(active);
        if (active) truck.Weapons.ResetAim();
        if (truck == localTruck && rangeIndicator != null) rangeIndicator.SetActive(active);
    }

    public void PlaceTruckAtBase(TruckEntity truck)
    {
        Vector3 pos = baseController.SpawnPosition;
        Quaternion rot = baseController.SpawnRotation;
        var body = truck.Body;
        truck.transform.SetPositionAndRotation(pos, rot);
        body.position = pos;
        body.rotation = rot;
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
    }

    // Garage view: the local truck stands still while it is open.
    public void SetDrivingEnabled(bool enabled)
    {
        localTruck.Car.inputEnabled = enabled && !IsTruckDead;
        ApplyTimeScale();   // the garage opening / closing changes the world speed
    }

    // Puts a stuck/overturned truck back upright, keeping its heading.
    void FlipTruck(TruckEntity truck)
    {
        var body = truck.Body;
        if (body.isKinematic || body.linearVelocity.magnitude > maxFlipSpeed) return;
        Vector3 forward = Vector3.ProjectOnPlane(truck.transform.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.ProjectOnPlane(truck.transform.up, Vector3.up);
        body.position = truck.transform.position + Vector3.up * 1.5f;
        body.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
    }

    // ---------- Events ----------

    // XP and the kill count go to the truck that made the kill.
    void OnAntKilled(AntManager.Ant ant, int killerId)
    {
        // An ant that burst on a truck is nobody's kill.
        if (ant.suicide) return;
        Stats.antsKilled++;
        if (ant.role.IsGiant) Stats.giantsKilled++;
        Stats.AddKill(ant.role.type == AntRoleType.Light ? (int)AntRoleType.Light : (int)ant.Role);   // light soldiers have their own row on the Stats screen
        Evolution.RegisterKill(ant.Role);
        if (ant.Role == AntRoleType.Queen) Stats.queensKilled++;
        var killer = TruckEntity.Find(killerId);
        if (killer != null && killer.Experience != null && killer.PlayerId != 0)
            killer.State.kills++;
        // Kill streak: only kills by the local truck (guns, ramming); towers have no killer truck and do not count.
        float xpBonus = 1f;
        if (killer != null && killer == localTruck)
        {
            Streak.RegisterKill();
            if (Streak.Count > Stats.bestStreak) Stats.bestStreak = Streak.Count;
            xpBonus = Streak.XpMultiplier;
        }
        // Elites pay more for every affix.
        float reward = 1f;
        if (ant.affixes != EliteAffix.None)
            reward += (anthills != null ? anthills.settings.eliteRewardPerAffix : 0.75f) * Elites.Count(ant.affixes);
        reward *= Evolution.RewardMult(ant.tier);   // green x1.1, blue x1.2, red x1.3, black x1.5
        // One bio orb (kill reward + any loot the thief carried) and one XP orb per ant.
        int bioDrop = Mathf.RoundToInt(ant.role.biomass * reward * biomass.economy.biomassDropMultiplier) + Mathf.Max(0, ant.stolen);
        int xpDrop = Mathf.RoundToInt(ant.role.xp * reward * xpBonus * biomass.economy.xpDropMultiplier);
        bool wasManual = BiomassSystem.ManualDrops;
        if (ant.manualLoot) BiomassSystem.ManualDrops = true;
        SessionLog.DropSource = "kill";
        biomass.Drop(ant.position, bioDrop);
        SessionLog.DropSource = "kill";
        biomass.DropXp(ant.position, xpDrop);
        BiomassSystem.ManualDrops = wasManual;
        SessionLog.Event("kill", SessionLog.At(ant.position, "role", ant.Role.ToString(), "tier", ant.tier, "elite", ant.affixes != EliteAffix.None,
            "killer", killerId, "mine", killer != null && killer == localTruck, "bio", bioDrop, "xp", xpDrop));
    }

    // XP and biomass for the queen come with her death (AntKilled); here only the message.
    // The HQ is gone: game over. The save is deleted — "Новая игра" starts fresh.
    void OnBaseLost()
    {
        if (IsDefeated) return;
        IsDefeated = true;
        garage.Close();
        SaveSystem.Delete();
        SaveSystem.DeleteRunAutosaves(Seed);
        SetPause(PauseReason.Defeat, true);
        var t = TimeSpan.FromSeconds(GameTime);
        ui.ShowDefeat($"Продержались: {(int)t.TotalHours:0}:{t.Minutes:00}:{t.Seconds:00}\n" +
                      $"Убито муравьёв: {Stats.antsKilled}   королев: {Stats.queensKilled}\n" +
                      $"Разрушено муравейников: {anthills.AnthillsDestroyed}   сорвано экспедиций: {anthills.ExpansionsCancelled}\n" +
                      $"Муравейников на карте: {anthills.Anthills.Count}   рейдов вышло: {anthills.RaidsLaunched}");
    }

    // "Kill them" quest done: the colony is wiped out. The game is saved first; the player may keep playing.
    public void ShowVictory()
    {
        if (IsDefeated) return;
        Save();
        SetPause(PauseReason.Victory, true);
        var t = TimeSpan.FromSeconds(GameTime);
        ui.ShowVictory($"Время: {(int)t.TotalHours:0}:{t.Minutes:00}:{t.Seconds:00}\n" +
                       $"Убито муравьёв: {Stats.antsKilled}   королев: {Stats.queensKilled}\n" +
                       $"Разрушено муравейников: {anthills.AnthillsDestroyed}");
    }

    public void ContinueAfterVictory() => SetPause(PauseReason.Victory, false);

    // After a defeat: fresh world in a fresh scene.
    public void RestartAfterDefeat()
    {
        SaveSystem.Delete();
        SaveSystem.DeleteRunAutosaves(Seed);
        GameSession.NextStart = GameSession.StartMode.NewGame;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    void OnQueenKilled(AntGroup group, int killerId)
    {
        StartQuest.OnQueenKilled(group);
        if (group is Anthill h) ui.ShowToast(h.IsRuins ? "Королева убита" : "Королева убита — муравейник больше не растёт");
    }

    void OnEvolved(int tier)
    {
        if (!IsStarted) return;
        ui.ShowToast($"Муравьи эволюционировали: {Evolution.Name(tier)}!");
        Sfx.Play2D(Sfx.Id.Evolve);
    }

    void OnAbominationBuilt(Anthill hive)
    {
        if (!IsStarted) return;
        ui.ShowToast("В тылу муравьёв выросла мерзость — оттуда пойдут гиганты!");
        Sfx.Play2D(Sfx.Id.Evolve);
    }

    void OnGroupWiped(AntGroup group, int killerId) => StartQuest.OnGroupWiped(group);

    void OnAnthillDestroyed(Anthill hill, int killerId)
    {
        StartQuest.OnHillDestroyed(hill);
        ui.ShowToast(hill.abomination ? "Мерзость уничтожена!" : "Муравейник разрушен!");
        Sfx.Play(Sfx.Id.AnthillDestroyed, hill.position);
        // Loot: bio + XP scaled by the hill level (the queen inside dies without her own drop), thrown around the ruins.
        float mul = (hill.abomination ? 3f : 1f) * Mathf.Max(1, hill.level);
        SessionLog.Event("hill", SessionLog.At(hill.position, "level", hill.level, "abomination", hill.abomination, "killer", killerId));
        int orbs = 4;
        for (int i = 0; i < orbs; i++)
        {
            float ang = (i + UnityEngine.Random.value * 0.6f) / orbs * Mathf.PI * 2f;
            Vector3 at = hill.position + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (hill.radius * UnityEngine.Random.Range(0.35f, 0.7f));
            // Orbs rest on top of the ruins mesh, not on the terrain under it.
            at.y = RuinsTopY(hill, at);
            SessionLog.DropSource = "hill";
            biomass.Drop(at, Mathf.RoundToInt(3f * mul * biomass.economy.biomassDropMultiplier), false, true);
            SessionLog.DropSource = "hill";
            biomass.DropXp(at, Mathf.RoundToInt(2f * mul * biomass.economy.xpDropMultiplier), true);
        }
    }

    static float RuinsTopY(Anthill hill, Vector3 at)
    {
        float y = AntManager.Instance != null ? AntManager.Instance.GroundHeight(at) : at.y;
        Physics.SyncTransforms();
        var hits = Physics.RaycastAll(at + Vector3.up * 40f, Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore);
        foreach (var h in hits)
            if (hill.view != null && h.collider.transform.IsChildOf(hill.view.transform)) y = Mathf.Max(y, h.point.y);
        return y + 0.4f;
    }

    void OnTruckDamaged(TruckEntity truck, float amount)
    {
        Sfx.Play(Sfx.Id.TruckHit, truck.transform.position, Mathf.Clamp(amount / 12f, 0.35f, 1f));
        if (truck == localTruck && cameraFollow != null) cameraFollow.Shake(Mathf.Clamp(amount / 10f, 0.2f, 1f));
    }

    float lastUnloadSave = -10f;

    void OnUnloaded(TruckEntity truck, int amount)
    {
        if (truck == localTruck && amount > 0)
        {
            SessionLog.Event("unload", "amount", amount);
            ui.ShowToast($"+{amount} биомассы на склад");
            Sfx.Play2D(Sfx.Id.Unload);
        }
        // The save (fog, map intel, world, JSON) is a visible hitch: do not write it on the arrival frame, and only once
        // per burst of unloads (orbs picked up inside the base arrive one by one).
        if (unloadSaveAt < 0f) unloadSaveAt = Time.unscaledTime + UnloadSaveDelay;
    }

    const float UnloadSaveDelay = 6f;
    float unloadSaveAt = -1f;

    void TickUnloadSave()
    {
        if (unloadSaveAt < 0f || Time.unscaledTime < unloadSaveAt) return;
        unloadSaveAt = -1f;
        lastUnloadSave = Time.unscaledTime;
        Save();
    }
}
