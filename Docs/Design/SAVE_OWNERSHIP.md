# Save ownership and restore order

**Status:** Save orchestration grouped on 2026-11-16; exact source/schema checks and compilation passed. Save format/version unchanged. No file save/load, Play Mode, or player-save access.

## Where the code is

- `Assets/Scripts/Game/GameManager.Persistence.cs`: CaptureBase, CreateSaveData, ApplySave, RestoreTruck and RestoreSavedWorld. Capture and restore mappings are kept together for navigation; each subsystem still owns its state representation.
- `GameManager.cs`: Save/SaveToSlot, startup branch selection and ordering, new-game initialization, hidden-truck arrangement, quit/reload behavior.
- `Save/SaveData.cs` and `Core/GameState.cs`: serialized schema; `Save/SaveSystem.cs`: file I/O, compatibility checks, slots/header/name/backup policy. All remain unchanged.

## Top-level SaveData ownership

| Fields | Capture / writer | Restore / reader |
|---|---|---|
| `version` | CreateSaveData and SaveSystem.Save use SaveSystem.Version (still 3) | SaveSystem compatibility check |
| `name`, `gameVersion`, `savedAtUtc` | SaveSystem name/header/write policy | Slot UI/header readers; not applied as gameplay state |
| `auto` | GameManager.Save chooses slot/flag | SaveSystem slot policy and UI |
| `level` | CreateSaveData reads local truck experience for header | Slot header; truck progression is restored from player truck state |
| `seed`, `gameTime`, `difficulty`, `nextEntityId` | CreateSaveData reads lifecycle values/entity counter | ApplySave restores/sanitizes before subsystem/player restore |
| `clockOffsetHours`, `forcedWeather` | DayNightCycle/WeatherSystem state | ApplySave restores clock and forced-weather state, then snaps weather |
| `playerBase` | CaptureBase calls Defense.Capture on base state | ApplySave sets base state, then Defense.Restore |
| `players` | CreateSaveData snapshots TruckState via JsonUtility and retains existing dead-truck handling; escaping convoy pose updated first | ApplySave selects local player and calls RestoreTruck; loadout/chassis/legacy-optics/ammo restore order is unchanged |
| `stats` | Current world stats | ApplySave; null keeps existing new-WorldStats fallback |
| `world` | AnthillSystem.CaptureState | AnthillSystem.RestoreState with saved seed |
| `bosses` | BossSystem.Capture when present | BossSystem.Restore at its existing ApplySave position |
| `fog`, `mapIntel` | FogOfWar/MapIntel.Encode | Corresponding Restore methods in ApplySave |
| `quest` | StartQuest.Capture | StartQuest.Restore with anthills |
| `destroyedProps` | MapDestructibles.CaptureDestroyed | RestoreSavedWorld calls ResetWorld |
| `wrecks` | TruckWreck.Capture | RestoreSavedWorld calls ResetWorld with the already restored local chassis |
| `poiBuildings` | PoiSystem.Capture | RestoreSavedWorld calls ResetWorld |
| `secretPopped` | SecretSites.CapturePopped | RestoreSavedWorld retains null-to-empty fallback before ResetWorld |
| `towns` | TownSystem.Capture when present | RestoreSavedWorld calls towns.Begin |
| `hiddenTrucks` | HiddenTruckSystem.CaptureSpots when present | StartGame retains savedSpots before ApplySave; Arrange(savedSpots) stays later in startup |

## Restore ordering contract

1. StartGame selects a successfully loaded snapshot and retains hidden-truck spots.
2. ApplySave restores global/environment state, IDs, bosses/base/world/intel/quest, then players/local truck in its original order.
3. RestoreSavedWorld runs immediately after ApplySave: destroyed props, wrecks, POI damage, secret sites, then towns. It needs the restored truck chassis.
4. Existing startup continues: seed runtime systems, place/activate the truck and apply escaping-convoy pose/firing policy. Hidden-truck arrangement remains after those steps; new-game-only saves remain in their original branches.

RestoreTruck still snapshots loadout fields before chassis selection can synchronize them, retains the legacy-optics refund and armor-hit preservation, and performs cards/health/ammo restoration in the original order. Do not move these calls merely to make capture/restore visually symmetric.

## Decisions and deviations

| Decision | Reason |
|---|---|
| Use a GameManager partial | Orchestration intentionally depends on lifecycle state and ordered subsystem calls; moving it into a nominally independent service would hide or multiply those dependencies. |
| Pair mappings without changing schema | Keep existing IDs, field defaults, JSON names, version, migration logic and compatibility behavior. |
| Keep late world restore as a separate phase | Wreck restoration depends on the restored chassis; startup/hidden-truck sequencing is significant. |

## Focused check and maintenance

When adding a saved field, update this ownership row and the owning feature contract: who captures it, who restores it, old-save default, and required restore phase. Capture and restore need not share identical code shape. Nested feature fields stay documented in their feature docs and [save recipes](../Development/SAVING.md).

For this structural move, exact reconstruction verifies the original main source after expanding RestoreSavedWorld and reinserting moved methods; moved capture/restore bodies are unchanged. Byte hashes verify SaveData, GameState, SaveSystem and original GameManager meta identity are unchanged. Verify every current top-level field appears in the ownership table, compile, and query new console errors.

Behavioral save/migration changes require fresh agent-owned state under project Temp and the [current isolation/cleanup rules](AGENT_WORKFLOW.md#workflow-rules). Historical backup/player-slot test recipes are superseded. Never use player saves, even with backups.

## Known gaps

This is an ownership/navigation improvement, not automatic field registration or a full compatibility audit. Startup still spans subsystem APIs. No file round-trip or live capture/restore was executed; exact source preservation and compilation do not establish runtime save correctness.

## Implementation log

- 2026-11-16: Grouped 119 unchanged capture/restore lines and the original five-statement late world phase in GameManager.Persistence.cs. Source/schema/version/meta checks and focused compile/console checks passed; no save files or Play Mode accessed.
