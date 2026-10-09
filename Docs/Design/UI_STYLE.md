# UI style: Soviet 1970s-80s

**Status:** Style kit built (procedural placeholder art). Applied to the pause menu, level-up screen, main menu and the in-game HUD (bars, timer, stats panel, gauges, texts). Still plain: slot/settings/confirm screens, death/defeat panels, garage, minimap, world markers over queens/hills/elites (only the elite name font changed). Debug menus (F1/F3, `TuningPanel`) stay plain on purpose.

## Look
Olive-drab scuffed metal plates, yellowed poster paper with a red header band, Impact headings, Courier New typed body text, cream-on-olive text. Ant mess: droppings and acid stains on the buttons, chewed button corners, small ants wandering over the panels that scatter from the mouse cursor.

## Where the code is
All in `Assets/Scripts/Game/UI/`:
- `SovietUI.cs` — public API: `Panel`, `RedPlate`, `Slab`, `Label`, `Button`, `Card`, `Ants`, palette (`Cream`, `Ink`, `StampRed`, `Dim`), fonts (`HeadFont`, `BodyFont`).
- `SovietTextures.cs` — procedural sprites (metal, paper, droppings, ant), cached by key. This is the file to replace with hand-painted art: keep the same keys/sizes/9-slice borders or change `SovietUI`'s sprite properties.
- `CrawlingAnts.cs` — ants on a panel, unscaled time, flee the mouse; clicking an ant squashes it (splat + dripping goo for ~7 s, then fade); a new ant walks in 9 s later.
- `SovietButton.cs` — label sinks 3 px on press, optional hover swell (used by cards).
- `SovietTextures` also draws the HUD bar frame/fill, the dashboard `DialFace`, the needle hub, splat and drip sprites.
- Used in `DriveGauges` (dials, dash plate), `GameUI.Build` (bars, timer plate, info slab, labels), `MenuUI.BuildMainMenu` (side plate, title banner, buttons, ants) and in `MenuUI.BuildPauseMenu` / `PauseButton` / `RefreshManualPanel` and `GameUI.BuildLevelUpPanel` / `ShowLevelUp`.

## Decisions and deviations
| Choice | Why |
|---|---|
| Separate `SovietUI` helper next to `UIFactory`, not a restyle of `UIFactory.Button` | `UIFactory` is also used by the debug/tuning panels, which must stay plain. Other screens can migrate one by one by switching the call. |
| Textures generated in code at first use | No art tool in the loop yet; lets the whole kit be judged in-game now. Cost: a few ms on first menu build, textures are `HideAndDontSave`. |
| OS fonts (Impact, Courier New) instead of a shipped font | Avoids downloading/licensing a font right now; both have Cyrillic. Windows only; elsewhere falls back to the built-in font and the layout still works. A real stencil/typewriter TTF should replace them (needs the user to pick/provide one). |
| Legacy `Text` kept, not TextMeshPro | Whole project uses legacy `Text`; TMP is a separate migration. Dynamic OS font works with it. |
| Droppings/chewed corners chosen by a hash of the button name | The same button always looks the same; no saved state. ~25% of buttons come out clean. |
| Droppings anchored by fraction, ants wander in the panel's local rect | Resolution independent; the canvas scaler is 1920x1080 reference. |
| Ants run on `unscaledDeltaTime`, mouse read from `Mouse.current` | The menus are shown while `timeScale` is 0; avoids a dependency on EventSystem hover. |
| Level-up card shows title (red header), body (typed), a tilted red stamp `УР. n → n+1`, key hint `[1]` | Replaces one rich-text blob. `GameUI` now keeps `choiceTitles` / `choiceTexts` / `choiceStamps`. |

| Ants are click targets (raycast on), flee radius 80 px and boost x2.2 | Fleeing ants at x3.2 were impossible to catch; now they are fast but catchable. A click on an ant is consumed by the ant (the button under it does not fire). Popped ants respawn at an edge after 9 s so the panels never empty. |
| Goo drips are drawn under the puddle and fade from transparent at their top (`Drip` sprite, slice border top 8) | First version drew opaque drips on top of the splat, so the start of each drip was visibly pasted on. |
| Main-menu buttons use `fit=false` | The Continue label uses `<size>` tags, which best-fit text ignores. |
| Own textures for big surfaces (`sidepanel` 384x512, `dashplate` 504x268) | The generic 160 px panel stretched over a screen-tall plate made paint chips look like camouflage blobs. |
| HUD info text sits on a dark inset over the slab | Courier on the grainy stretched slab was unreadable. |
| Dial colours (needle, gear, status) switched to dark ink/red | Yellow/white on the cream dial face had no contrast. |

## Known gaps
- Only viewed in editor screenshots at 1280x720 (pause menu, and level-up with fake options). Not played through at full resolution, not mouse-tested: hover/press feel, click-through of cards, 1/2/3 keys after the restyle, ants fleeing the cursor.
- Level-up screenshot was taken with the main-menu canvas drawn over it (menu is sorted above the HUD), not in a real game session.
- Long card titles (e.g. "ПОВОРОТНЫЙ МЕХАНИЗМ") wrap to two small lines in the header; looked acceptable, not tuned.
- Metal still reads slightly mint/green; colours, chip/rust amounts and scratch alpha are first guesses.
- Ant popping tested via simulated click events (splat and drips seen in screenshots), not with a real mouse; hit area is the square 40 px ant rect. No dedicated squish sound (reuses `Sfx.Id.Squash`).
- HUD checked once in a loaded save (idle on the pad); not seen while driving, with a full cargo bar, status effects, the aim-mode line, toasts or the base-attack alert. Bars over queens/hills use the new style but were not seen in game.
- Help line at the bottom is small Courier and wraps to a second line at 1280 wide; the minimap (bottom right) still looks old next to the new HUD.
- Settings, slot screen and confirm dialog are reached from the pause menu and still look old: visibly inconsistent until migrated.
- Ant sprite is a simple 2-frame placeholder; `Docs/Blender/REQUESTS.md` row 3 asks for rendered replacements.
- "Menus get dirtier as the front line advances" is an idea only, not built.

## Process notes
- No scene rebuild needed: everything is created at runtime.
- Next slices: HUD (gauges/lamps), main menu, slot/settings/confirm, death/defeat, garage.

## Implementation log
- 2026-10-09 (2): HUD, gauges, main menu, ant popping. Tested with Play Mode screenshots (main menu, HUD from "Continue" on slot 1). Slot 1 save was backed up and restored byte-for-byte afterwards; its `.marks` file may have been touched.
- 2026-10-09: kit + pause menu + level-up cards. Verified compile and visuals via Play Mode screenshots (no console errors). The test did not start a game, to avoid overwriting save slot 1.
