# UI

Code paths are relative to `Assets/Scripts/Game/` unless stated otherwise. Search the relevant symbol before editing.

- All UI is built in code (uGUI): `UIFactory` (canvases, layout), `SovietUI` (player-facing style; debug UI stays plain `UIFactory`).
- Before adding/changing player UI: rules in [UI_STYLE](../Design/UI_STYLE.md) "UI rules" (sizes only from `SovietUI.Size`, `Fit`/`EqualizeLabels`), then check the screen with `UiAudit` (F7; `UiAudit.RunAllScales()` from eval).
- `GameUI.Build` = HUD (also creates `CardsPanel` in `Awake`); `UI/MenuUI.cs` = menus, slots, settings, stats, Help (`BuildX` in `Awake`, `ShowX` to open); `UI/GarageUI.cs` + `GarageView.cs` = garage. Systems reach UI via `GameManager.Instance.ui/menu/garage` (e.g. `ui.ShowToast`). New screen: add `BuildX/ShowX` in `MenuUI` (no central screen registry found). Pause: `GameManager.SetPause(PauseReason, bool)`. Base window (`UI/BaseWindow*.cs`, BASE_UPGRADES_UI.md): add a page to `PageNames`/`GroupPages` + the page switch in `Rebuild`, card widgets in `BaseWindow.Cards.cs`, glyphs in `BaseIcons.cs`; «Заставы»/«Задания» = TownSystem. Garage ammo-only mode: `GarageUI.OpenAmmoShop` (outposts).


- Engine/passport presentation: `UI/GarageView.Engine.cs`; preview state and purchase flow remain in `GarageView.cs`.
