# Main menu and save system

**Autosave-slot fix (2026-11-15):** Implemented, compiled and programmatically play-tested in the Editor. New Game can replace an autosave after confirmation and keeps the explicitly selected slot. No standalone build was tested.

**Status (updated 2026-11-13):** 10 manual slots + 2 autosaves with names and version (see "Slots, autosaves, names" below); earlier: three save slots (slot screen for New / Load / Save, see Saving). The backdrop is now a three-zone scene (happy fields and village, infected village, horror hives); see the Backdrop section. Main menu (Продолжить / Новая игра / Настройки / Выйти из игры) over a living 3D backdrop, pause menu with Save and Quit, save file with header + rolling backup. Verified in the Editor (Play Mode); not built or tried in a standalone player.

## Where the code is

- `Assets/Scripts/Game/UI/MenuUI.cs`: main menu, New-game confirmation, pause menu, settings screen. Built from code with `UIFactory` (uGUI), no scene wiring needed.
- `Assets/Scripts/Game/UI/MenuBackdrop.cs`: the animated background (created by `MenuUI.ShowMainMenu`, destroyed by `HideMainMenu`).
- `Assets/Scripts/Game/Save/SaveSystem.cs`, `SaveData.cs`: file I/O, header (`savedAtUtc`, `level`), backup.
- `Tools/AutosaveSlotChecks.cs`: autosave selection/confirmation/start regression helper. Follow current [fresh agent-owned save isolation and cleanup rules](AGENT_WORKFLOW.md#workflow-rules); historical backup/player-save testing is superseded and must not be used.
- `Assets/Scripts/Game/GameManager.cs`: save/startup/quit/reload entry points. `GameManager.Persistence.cs` groups capture/apply/truck/world mappings; see [field ownership and restore phases](SAVE_OWNERSHIP.md).
- `Assets/Scripts/Game/GameSettings.cs`: `MasterVolume` (PlayerPrefs `audio.volume`), applied to `Sfx.MasterVolume` in `MenuUI.Awake`.
- Save files: `%USERPROFILE%/AppData/LocalLow/DefaultCompany/My project/save_slot1..3.json` (+ `.bak` each). Last used slot is in PlayerPrefs `save.lastSlot`.

## Backdrop

A diorama 4000 m above the map (the real world is never in view), seen by its own camera (`MenuCamera`, depth 100). While the menu is up the main camera is disabled and fog, ambient light and the sun are borrowed; `Hide()` restores all of it and destroys the diorama. It runs on unscaled time because the game is paused behind the menu.

- Foragers (2026-11-01): no pile/hole any more. Each worker enters off screen (left or right), walks to a random spot in view where a supply item lies (NewTrip), grabs it and carries it off screen on the other side, then a new errand after 3-10 s. 2-4 big ones up front (14-24 m from the camera), 8-12 smaller ones in the middle by the village (52-78 m); the giant still crosses the horizon. Older text: - Foreground: 3 workers (was 6; they looped in place and looked crowded). They enter from the right edge, grab loot at the pile, carry it to the hole, drop it and walk back off screen (phase 4), return after 4-9 s. The far column of 9 still loops. Original text: 6 workers (plus a second, smaller column of 9 working another pile ~60 m away) (the real `Ant_Worker` prefab and animator controller) walk between a supply pile and a hole: Grab → attach loot to `Carry_Socket` → Carry walk → Drop → loot shrinks into the hole. Same clip timings as `AntManager`'s forager carry.
- Zones, front to back (the view runs +Z, camera 6 m up, yaw ~22 deg so the scene sits right of the menu column):
  1. **Happy countryside** (z 0-140, left/centre): green ground, crop patches (wheat, sunflowers, corn, flowers), 7 houses with picket fences and yard props, apple/birch/oak trees. Warm sun, blue-grey sky gradient.
  2. **Infected village** (z 125-260, right): the `*_Infested` houses/barns at 2.1-2.6x, tilted, darkened, with dead trees, mounds, wrecked vehicles, bony spikes, raised blight patches on the ground and red point lights.
  3. **Horror hives** (z 700-830, three of them at 1.6-1.8x) and the giant ant, twice the earlier distance, in the haze.
  Props come from `Assets/Resources/MenuScenery.asset` (filled by **Tools > Truck Prototype > Build Menu Scenery**); the ground is one generated texture that turns grass to blight to dead earth with distance; the sky is a gradient quad that follows the camera (fog does not tint it).
- Far (old text): the three real abomination hive prefabs (`settings.Hive(i)`, intact state only, dark tint, dull red point light) in exponential fog, and one `GiantHorror` that walks across the horizon (scaled 3.2x), rears up now and then (Alert), leaves the view and comes back after a pause.

## Saving

- **Three slots** (`SaveSystem.SlotCount`). `SaveSystem.CurrentSlot` is where every autosave goes (enter base, garage purchases, death, quit): the slot last started, continued or saved to.
- Main menu: «Продолжить» opens the most recently saved slot (`LatestSlot`, by `savedAtUtc`); «Новая игра» and «Загрузить игру» open the slot screen. Pause menu: «Сохранить игру» (slot screen, save mode) and «Загрузить игру» (reloads the scene and continues from the slot).
- Slot screen: card per slot (level, time in game, date, «● текущий» marker) and a «Удалить» button. New game on an occupied slot, saving over another slot, loading from the pause menu and deleting all ask for confirmation. Deleting the running game's slot is refused with a toast (the next autosave would recreate it).
- Write goes to `save_slotN.json.tmp`, then `File.Replace` keeps the previous save as `.bak`. If the main file is unreadable or has the wrong version, the backup is used (`SaveSystem.TryLoad`).
- A lost game (HQ destroyed) deletes the current slot; «Новая игра» after defeat restarts in the same slot.
- An old single `save.json` (+ `.bak`) is moved to slot 1 on first access if slot 1 is unused.
- Save `Version` stays 3: the file format is unchanged, only the file names and the slot selection are new.

## Decisions and deviations

| Decision | Why |
|---|---|
| Backdrop is a runtime-built diorama, not a scene in the project | The scene is generated by `PrototypeSceneBuilder`; building at runtime needs no scene rebuild and no new assets, and reuses the ant/hive prefabs. |
| Separate camera and a borrowed sun/fog instead of a second scene | Same-scene is simpler for the single-scene game flow (`GameManager` reloads the scene on quit to menu). Cost: global render settings are changed while the menu is up. |
| Hives drawn at ~native size, 340–440 m away | The hive models are ~190 m wide at scale 1 (more than I assumed at first; my first attempt at 1.7–2.4x filled the screen). |
| Workers drawn at 1.8x | The menu is a close-up; at game size they were a few pixels tall. |
| Ants in the menu avoid each other with a position push (`Separate()`), not physics | They are animated puppets with colliders stripped; a pairwise push (min distance ~1.15 x (scale a + scale b)) is enough for 15 ants and costs nothing. Standing ants (grab/drop) give way less. |
| Camera raised to 3.4 m, pitch 7 deg | Lower, the near column hid the distant one. |
| Villages come from a `Resources` ScriptableObject, not scene wiring | The FBX props are not loadable by name at runtime and a scene rebuild would also rewrite terrain assets. The asset is created by an editor menu item and must be committed. |
| Infected village to the right of the happy one, not only behind it | Depth alone squeezed both onto the horizon line (camera 6 m high); lateral offset separates them on screen. |
| Blight patches raised 0.3 m with thick discs | Thin discs at 0.03 m z-fought with the ground at 150+ m. |
| FBX materials rebuilt on the ants' URP shader (`Recolor`) | Same colours as the originals, avoids shader surprises; also lets infected props be tinted. |
| Three slots, with «Продолжить» kept as a shortcut to the latest | Requested. Continue stays one click for the common case; Load/New go through the slot screen. |
| Pause-menu «Сохранить игру» opens the slot screen instead of quick-saving | Without it there was no way to write to a slot other than the current one. Autosaves still cover the current slot. |
| Picking a slot to save to makes it the current one | Otherwise autosaves would keep overwriting the old slot while the manual save sits in another. |
| Slot data is read from disk each time the screen opens | 3 files of ~130 KB; no cache to keep in sync. |
| «Выйти из игры» in the editor stops Play Mode | `Application.Quit` does nothing in the Editor. |
| Pause menu gets Save / Quit game but is otherwise unchanged | The user's complaint was that the main menu was just the pause-style overlay, not the pause menu itself. |

## Known gaps

- Scenery was tuned against 1280x720 captures with the camera at one pose; sway and the giant crossing were not reviewed. At the horizon the infected props are small: the zones read as colour bands more than as a clear village.
- The ground colour depends on distance only (one texture row per z); the infected side is faked with raised dark discs.
- Menu scene adds ~150 prop instances and 4 point lights while the menu is open; cost not measured.
- I recompiled once while Play Mode was running (editor reported `playing` after I thought it was stopped); the save files were checked afterwards and are untouched.
- Not tested in a standalone build (fullscreen toggle, `Application.Quit`, the menu camera on other render settings).
- The giant ant crossing the horizon was only seen partly in screenshots (a long wait between crossings); its Alert animation and the loop were not watched end to end.
- Fog/sun values were tuned by eye on a 1280x720 capture; no gamepad/keyboard navigation of the menu (mouse only, as before).
- Separation is O(n^2) over 15 ants and can still jam two ants head-on for a moment; not watched for long.
- Backdrop cost was not measured (about 20 animated meshes plus 3 large hive meshes, only while the menu is open).
- The menu is Russian-only like the rest of the UI.
- If the main scene has no directional light, the backdrop falls back to ambient light only.

- Slots were tested by logic (migration of the old save.json into slot 1, save/delete/latest, new game in slot 2, save to slot 3, autosave target) and by a screenshot of the New-game slot screen. Not clicked through with the mouse: the Save and Load modes, the confirm dialogs, and loading from the pause menu (scene reload) were not exercised in the UI.
- Deleting is permanent (no `.bak` kept). A slot whose game is running cannot be deleted from the menu.
- Slot cards have no thumbnail, name or rename.
- The old `save.json.bak-upgradevis` file in the save folder is a manual leftover and is ignored.

## Process notes

- After adding or renaming props, run **Tools > Truck Prototype > Build Menu Scenery** and commit `Assets/Resources/MenuScenery.asset`.
- No scene rebuild is needed.
- Never edit `.cs` files while Play Mode is running (I did once by mistake during tuning and stopped Play before recompiling).
- Left out of the commit on purpose: `Assets/Prototype/AnthillSettings.asset`, `AntAnimator.controller`, `MapTerrain.asset`, `.mcp.json`, `fromBlender/` (unrelated working-tree changes from before this task).

## Version label (2026-10-10)

Bottom-right of the main and pause menus: `v<Application.version> · <build date> · <git hash>` (`BuildInfo.Label`, `MenuUI.VersionLabel`). Files: `Assets/Scripts/Game/BuildInfo.cs`, `Assets/Editor/BuildStamp.cs` (`IPreprocessBuildWithReport` writes `Assets/Resources/BuildInfo.txt` before every player build). In the Editor, or if the file is missing, the tail reads `editor`. The version number is `bundleVersion` in Project Settings > Player (currently 0.1.2): bump it by hand when you send a new build.

- Decision: stamp by date + git hash, not a hand-kept build number, so a tester's screenshot identifies the exact commit. The hash is only meaningful if the build is made from a committed state.
- Known gap: not verified in a standalone build; the git call assumes `git` is on PATH (falls back to `nogit`). `Assets/Resources/BuildInfo.txt` is regenerated per build; add it to `.gitignore` if you do not want it in commits.

## Implementation log
- 2026-11-15: Enabled autosave cards in New mode (`MenuUI.RefreshSlots`); `GameManager.NewGame(int, GameDifficulty)` now starts directly in the confirmed slot instead of redirecting through `ManualTarget`. Confirmed cancellation preserves the autosave and acceptance writes a fresh level-1 manual save in the selected slot; frames advanced afterward. Load remains enabled and manual Save remains disabled for autosave cards. Slot UiAudit clean at 0.6/0.8/1.2; shared confirmation retains three existing font-step findings per scale (32px buttons, 26px detail tag); covered main-menu title also has an existing 84px finding. All 13 original save files and seven preference keys restored and hash-verified; Editor stopped and unmuted. No standalone build or physical mouse click tested.
- 2026-11-01: Esc now works in the main menu too (it was only handled once a game had started): `GameManager.Update` calls `CloseTopScreen` while `!IsStarted`. Not play-tested.
- 2026-11-01: foragers stopped with the body centre over the item and the item snapped into the jaws. Now `NewTrip` stops short by the carry socket's reach along the approach (minus 0.55 m: WalkTo's 0.4 m arrive radius + grab pose), and the item slides into the socket over 0.25 s. Measured during grabs: jaw within ±0.25 m of the item, sideways ~0; checked in a screenshot.
- 2026-11-01: menu foragers rework (see top) and the in-game foliage + crisp tile ground in the menu (FOLIAGE.md log). Pile, hole and dirt discs removed. Seen in screenshots; a full errand loop was not watched end to end. Correction to 2026-10-28: the ground bake showed no texture because the PS1 pass shrank it to 64 px (`Ps1WorldApplier.CapTexture`), not because of mips; now opted out via `Ps1WorldApplier.KeepFullSize`.
- 2026-10-28: the metal strip behind the main-menu buttons is transparent (`MenuUI.BuildMainMenu`, buttons themselves unchanged; first attempt wrongly made the buttons transparent, reverted). Backdrop ground: new `GroundNear` patch (x ±100, z -40..160) with the in-game `g_grass_mid` tile baked 1 texel = 1 tile pixel (`MakeNearGroundMaterial`, same grass/blight/dead gradient, detail fades over 35 m at the edge); the far flat plane uses the tile's mean colour and is sunk 0.15 m. First version (200 m x 660 m patch at 0.4 m/px) showed no visible texture, probably blurred by mips. Quest board plate (`StartQuestHud`) is transparent too. Not looked at in Play Mode / build; the 1024x1024 bake cost at menu start is unmeasured.

- 2026-10-17: **Far backdrop objects rendered black.** Cause (reproduced in the editor, before/after captures): `Ps1Atmosphere` (order 200) keeps running behind the menu and every frame sets the PS1 override fog (`Ps1Style.OverrideFog`, 8-150 m, dark in-game horizon colour, near-black at night) and the linear `RenderSettings` fog. The menu's own fog (`BorrowLighting`, exp 0.0022, colour 0.40/0.30/0.34) was overwritten, so everything past ~150 m (village, fields, hives at 700-830 m, the giant) fully fogged to the in-game near-black colour while the menu sky is purple. Fix: `MenuBackdrop.LateUpdate` (`[DefaultExecutionOrder(300)]`, after Ps1Atmosphere) re-applies the menu fog each frame while shown: `RenderSettings` exp fog, and for PS1 materials `Ps1Style.OverrideFog` with colour `FogColor`, start 20 m, end `MenuPs1FogEnd` = 1100 m (PS1 shader fog is linear only). After the menu closes, Ps1Atmosphere takes over again on the next frame. Result: village houses/trees visible, hives fade into the purple horizon.
  - Known gaps: not checked in a player build (code-only change, **the player needs a rebuild**; no shader change); only one hour of day checked (the in-game clock was at night, which is the worst case); the 1100 m end is eyeballed, hives/giant are fainter than the old exp 0.0022 curve would give; the ground still has no distance fog of its own (URP Lit ground with the exp fog, looked fine); the commit contains only this fix, other sessions' uncommitted edits in the same file were left out.

## Slots, autosaves, names (2026-11-13)

- Manual slots 1..10 (`save_slotN.json`), autosaves 11/12 (`save_auto1/2.json`); `SaveSystem.ManualSlots/AutoSlots/TotalSlots`, `IsAuto`. Old 3-slot saves stay in 1..3, no migration.
- Timed (5 min), base-entry, quit and menu autosaves call `GameManager.Save()` -> `SaveSystem.NextAutoSlot()` (empty/older one), so a manual slot is only written by the pause-menu Save and by the first save of a new game. `ManualTarget()` = slot used for New game / Save when the running slot is an autosave.
- Defeat deletes the run's manual slot and every autosave with the same seed (`DeleteRunAutosaves`). Known limit: both autosaves are shared by all games.
- Names: `SaveData.name` (empty = default "Слот N" / "Автосохранение N"); "Имя" button -> `MenuUI` rename dialog (`InputField`, 24 chars, Enter = OK, empty = default); `SaveSystem.Rename` rewrites the file keeping `.marks`. Saving over a slot keeps its name. `MenuUI.Typing` blocks C/L/M hotkeys while the field is open.
- Version: `SaveData.gameVersion = Application.version`, shown on each card ("v?" for saves without it). `SaveSystem.Version` (layout) unchanged: fields are additive.
- Slot screen: plate sized from the canvas (cap 1400x900), scroll list (RectMask2D + ScrollRect + amber scrollbar), pinned footer (difficulty in New mode + Back), auto-scroll to the newest/current slot. UiAudit clean on the new screens.
- 2026-11-13 (rework 2): ONE list of 10 slots (`SaveSystem.TotalSlots`); autosaves are normal slots flagged `SaveData.auto` (ids 11/12 and `save_auto*.json` are gone; old ones are ignored). `NextAutoSlot(out asAuto)`: fewer than 2 autos -> first empty slot, else the older auto; no free slot -> the running game's own slot as a normal save. Autosave rows read «Автосохранение», have no pencil; cards are clickable in Load and, since the 2026-11-15 fix, New mode (with overwrite confirmation), but remain reserved in Save mode. `IsAuto(slot)` reads the cached header.
- 2026-11-13 (rework 1, superseded): autosaves were rows 11/12 at the end of the list. Rows are one card with pencil/trash icons. Each row = one card with two square icon buttons on its right edge: pencil (`BaseIcon.Pencil`, renames in place via one `InputField` that moves into the row; Enter/click-away applies, Esc cancels, empty = default name) and trash (`BaseIcon.Trash`, delete with confirm). The rename modal was removed; `MenuUI.Typing` is now the static `editing` flag.
- Tested in the editor (1 scale of play + UiAudit all scales): rotation 11/12, rename/reset, name kept on re-save, defeat cleanup. Not tested: other window resolutions in a standalone player, typing with a real keyboard (programmatic text only).

- 2026-10-11: Settings gets a resolution row, see DISPLAY_MODE.md.
- 2026-10-10: version/build label on main and pause menus (`BuildInfo`, `BuildStamp`, `MenuUI.VersionLabel`).

- 2026-10-09: three save slots: `SaveSystem` per-slot paths, `CurrentSlot`, legacy migration; `GameManager.NewGame(slot)/ContinueGame(slot)/ContinueLatest/LoadSlot/SaveToSlot` (`ManualSave` removed); `MenuUI` slot screen, generic confirm dialog, Esc closes the top sub-screen (`CloseTopScreen`), pause menu gets Load. Debug F1 save toast shows the slot.
- 2026-10-09: near workers reduced to 3 and made to leave the screen between deliveries (`Worker.leaves`, `NearExit`). Checked in screenshots; the walk-off itself was not watched end to end.
- 2026-10-08 (later): workers walked through each other. Cause: my lane offset edit never applied (string did not match, lane was always 0) and there was no separation at all. Fixed both; added the distant small column.
- 2026-10-08: Replaced the dark-overlay main menu with a left-column menu over the live backdrop; added Quit game, New-game confirmation, Continue info card, volume and fullscreen settings; save header, `.bak` fallback, atomic replace, manual save.
- 2026-11-13: 10 slots + 2 autosaves, names, version on cards, scrollable slot screen (see section above).

- 2026-11-15: Truck death no longer calls Save; GameManager.Save rejects writes while the local truck is dead, including death-screen quit/application quit. Pre-death autosaves remain loadable; normal saving resumes after respawn. HQ defeat cleanup is unchanged. Implemented and compiled on 2026-11-15 with no new console errors; not play-tested.
