using UnityEngine;

public partial class GameManager
{
    BaseState CaptureBase()
    {
        Defense.Capture(baseController.State);
        return baseController.State;
    }

    SaveData CreateSaveData()
    {
        foreach (var player in players)
        {
            var escaping = TruckEntity.Find(player.truck.truckId);
            if (escaping == null || !player.truck.convoyEscaping) continue;
            player.truck.convoyPosition = escaping.transform.position;
            player.truck.convoyRotation = escaping.transform.rotation;
        }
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

    // Called after ApplySave restores the local truck; keep this startup phase in place.
    void RestoreSavedWorld(SaveData data)
    {
        MapDestructibles.ResetWorld(data.destroyedProps);
        TruckWreck.ResetWorld(data.wrecks, localTruck.Chassis);
        PoiSystem.ResetWorld(data.poiBuildings);
        SecretSites.ResetWorld(data.secretPopped ?? new int[0]);
        towns.Begin(data.towns);
    }
}
