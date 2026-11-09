# UI style: Soviet 1970s-80s

**Status:** Style kit built (procedural placeholder art). Applied to every player-facing screen: pause, level-up, main menu, HUD, settings, save slots, confirm, death/defeat, garage (incl. the base window), minimap and big map with legend. Player UI size is a setting (default 80%); the top-right stats panel has three modes (hidden / compact / full). Elite markers (name, riveted bar, outlined affix icons) and the queen/anthill bars use the style too. Everything player-facing is now styled; only the debug menus stay plain. Debug menus (F1/F3, `TuningPanel`) stay plain and unscaled on purpose. **Layout rules** (type scale, alignment, fitting) and the `UiAudit` checker: section "UI rules" below; the existing screens are not migrated to them yet (audit 2026-11-03 findings in Known gaps).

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

## Help page (2026-10-10)
All key bindings live on the pause menu's Помощь page (`MenuUI.BuildHelp`). The always-on HUD line at the bottom was removed (it wrapped at 1280 wide). Contextual hints (`hintText`, e.g. "E — открыть гараж") stay on the HUD. **Rule:** any new key binding must be added to the Help page text (also in CLAUDE.md). Esc / Назад close it via `CloseTopScreen`. Pause plate grew 730 -> 820 for the seventh button.

## Typography (2026-10-10)
- Impact (`head: true`) for titles/numbers, **never bold**; Courier New **Bold** for body (`SovietUI.Body` / `Label(head:false)`). No `<b>` in game strings.
- Colours only from `SovietUI`: `Cream` (text), `Ink` (on paper/dials), `Amber` (highlight), `Danger` (bad), `Good` (pale sage, replaces neon green), `Muted`. Strings use `SovietUI.Rich.Hi/Bad/Ok/Mute/Small`. Ammo-type tints and map-legend dots keep their own colours on purpose.
- Applied to: HUD, death/defeat panels (now Soviet label + button), menus, gauges, garage text, minimap legend, group-intent labels.

## UI rules (2026-11-03) — read before adding or changing any player UI
Checked by `UiAudit` (F7, or F1 > Интерфейс). Run it on every screen you touch, at UI size 0.6 / 0.8 / 1.2 (the second F1 button, or `UiAudit.RunAllScales()` from eval), and leave no new findings.

**Building blocks**
- Text only through `SovietUI.Label` (Impact, titles/numbers) or `SovietUI.Body` (bold Courier, everything else). Never `UIFactory.Text`, `AddComponent<Text>` or another font in player UI (debug UI is exempt).
- Colours from the `SovietUI` palette / `Rich` helpers; behind text on metal use `SovietUI.Inset` (`InsetColor`, one alpha). Full-screen dimmer = `SovietUI.Dim`.
- **Scrolling lists always get a visible scrollbar** (dark groove + `SovietUI.Amber` handle, `ScrollRect.ScrollbarVisibility.AutoHide`), placed in a gap reserved beside the viewport so nothing is overlapped or pushed past the panel edge. Reference implementations: `CardsPanel`, `BestiaryScreen`, `BaseWindow`, `GarageView` (custom).
- Backgrounds: screen/dialog = `LargePanel`; tall side panel = `SidePanel`; small HUD plate = `Panel`/`Slab`; heading banner = `RedPlate`; gauges = `DashPlate`; list rows/buttons = `Button` (menus) or `FlatButton` (garage, dense lists).

**Sizes** — only `SovietUI.Size` steps (canvas px at 1920x1080, UI size 1.0):

| Step | px | Use |
|---|---|---|
| Hint | 16 | key hints, footnotes, map legend |
| Small | 18 | secondary lines, list-row details, inline `<size>` notes |
| Body | 20 | body text, descriptions, HUD info |
| Row | 24 | list rows, list buttons, setting names |
| Sub | 28 | sub-headings, menu buttons, card titles |
| Head | 34 | panel headings (red banner) |
| Title | 40 | screen titles |
| Big | 54 | big numbers (timer, gauges, streak letter) |
| Hero | 72 | game title, death/defeat headline |

Applies to `fontSize`, button sizes, best-fit min/max and `<size=N>` tags. Write `SovietUI.Size.Row`, not `24`. At UI size 0.6, Hint is ~10 screen px at 1080p: text that must stay readable is Body or larger.

**Alignment**
- Single-line labels in a plate: `MiddleLeft` (names), `MiddleRight` (values, prices, counts), `MiddleCenter` (buttons, titles, stamps).
- Multi-line text: `UpperLeft`; give the box room for its longest real string (the audit measures the actual text).
- Padding inside a plate: 12 px left/right, 6 px top/bottom (what `SovietUI.Button` uses). Don't set your own offsets per label.
- Vertical centring is done by `TextNudge` (added by `Label`). Don't hand-nudge positions to fix "text sits low": fix the nudge factor instead.

**Fitting** — every label in a fixed-size box picks one, on purpose:
- wraps, and the box is tall enough for the longest string at every UI size, or
- `SovietUI.Fit(text, minStep)`: shrinks down to one step (e.g. Row -> Small), never further.
- Groups of buttons/rows (a list, a menu column) share one size: `SovietUI.EqualizeLabels(labels)` after their text is set. Buttons that each best-fit on their own end up at different sizes.
- Rich `<size>` tags are ignored by best fit: a label with them must fit without shrinking.

**What the audit reports** (`persistentDataPath/ui_audit.txt`, console, red numbered boxes for 8 s)
`font` (not Head/Body), `size` (off the scale), `overflow` (ink outside its own rect; top/bottom 2 px, left/right 4 px slack), `outside panel` (ink outside the nearest plate/inset; scroll masks and full-screen dimmers skipped), `off-centre` (single-line middle-anchored text, threshold max(3 px, 12% of size); descenders count, so `дорога`-type words can false-alarm), `too small` (< 12 screen px), `shrunk` (best fit below 75% of its size), `uneven buttons` (sibling plate buttons rendering > 2 px apart).

## Stats panel (top right)
`GameSettings.StatsPanel` (PlayerPrefs `ui.stats`): 0 hidden, 1 compact (default: kills, clock and weather, weapon, range / damage / rate in three lines, 350x104 px), 2 full (the old 430x290 list with clock and headlight line). Key `I` cycles the modes (a toast names the mode); Settings has a row "Статистика". The ammo strip sits under the plate and moves up when it shrinks or hides (`GameUI.ApplyStatsLayout`).

## UI size setting
`GameSettings.UiScale` (PlayerPrefs `ui.scale`, 0.6-1.2, default 0.8, "Размер интерфейса" slider in Settings, snaps to 10%, stored on release). `UIFactory.Canvas` registers every non-debug canvas; `UIFactory.ApplyUiScale()` sets `referenceResolution = 1920x1080 / scale`, so changes apply live. `UIFactory.Canvas(..., debug: true)` opts out (TuningPanel). The small minimap registers via `UIFactory.RegisterScaler`; the full-screen map does not.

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
| UI scale default 0.8 and max 1.2 | The user found the first HUD too big. The settings screen layout is ~860 px tall, so at 1.2 (900 px canvas height) it still fits at 16:9; larger scales would overflow. |
| Scaling by canvas reference resolution, not per-element sizes | One place, applies live to every canvas incl. garage and world-marker canvas, no layout code touched. |
| Settings/slots/confirm reuse `SovietUI` with `LargePanel` (512x384) | Same stretched-texture reason as `SidePanel`. Slot cards and the Continue button use `fit=false` because their labels carry `<size>` tags. |
| Garage buttons became plate buttons (`SovietUI.FlatButton` now builds a plate with 0-1 small droppings); the floating hotspot tags are small plate buttons too (0-1 tiny dropping; `TagButton` removed) | Droppings on 58 px list rows hid the price tags. Selection tints (`Installed`, `Previewed`) were flat colours before; they are now multipliers on the khaki plate sprite, so the numbers are much brighter. |
| Death/defeat/base-window backdrops: `LargePanel` + red banner + dark `Inset` behind long text | Same language as the other menus; the death report is long and unreadable on grainy metal. Six ants walk on the death and defeat panels. |
| Map markers are white sprites with a black outline (tinted by `Image.color`), the base is a star on top of its footprint square, the truck is an arrow instead of dot + bar | Reads like an inked map on any terrain colour. The legend uses the very same sprites and colours, so they cannot drift apart. |
| Big map terrain tinted sepia and framed with `MapFrameSprite`; the minimap gets a "С" (north) on its frame | Paper-map look without new art. |
| Main-menu buttons use `fit=false` | The Continue label uses `<size>` tags, which best-fit text ignores. |
| Own textures for big surfaces (`sidepanel` 384x512, `dashplate` 504x268) | The generic 160 px panel stretched over a screen-tall plate made paint chips look like camouflage blobs. |
| HUD info text sits on a dark inset over the slab | Courier on the grainy stretched slab was unreadable. |
| Dial colours (needle, gear, status) switched to dark ink/red | Yellow/white on the cream dial face had no contrast. |
| Settings page: the five numeric rows (look / manual-fire sensitivity, zoom speed, volume, UI size) are sliders (`MenuUI.SliderRow`, ink track, amber fill, cream handle); Graphics page keeps `[-] value [+]` steppers (render scale, fog) | User asked for sliders. Graphics rows are small integer enums with word labels ("нет"), so left alone; `SliderRow` can take them later. Sensitivity/zoom snap to 0.25, volume 1%, UI size 10%. |
| UI-size slider writes the setting on pointer-up only (value text updates live) | `UiScale` rescales the canvas, i.e. the menu under the cursor, so live writes would make the handle jump away mid-drag. |

## Known gaps
- First UiAudit run (2026-11-03, 2177x1225, main menu, HUD, pause, settings, graphics, help, garage weapon page, base window; all three UI sizes): ~1000 off-scale size findings (everything predates the scale), plus real layout bugs: HUD info text spills 6 px below its plate at the default 0.8; base-window card `Info` spills 4-5 px below at all sizes; Graphics hint 6 px below; start-quest reward 3-5 px below; garage hint 4 px below (and 30 px above at 1.2); settings camera-follow name 2 px below; garage left list buttons render at 17..21 px (uneven); main-menu title 84 (off-scale); at 0.6 a lot of HUD/garage text is 9.5-11.6 screen px (target-mode line, gauges units, skill names, garage option rows). Not yet fixed: that is the migration pass.
- Typography rework (2026-10-10): compiled, **not seen in game**. Bold Courier is wider, so fixed rects (HUD info plate, garage details, slot cards) may wrap. Centring: user reported text sitting low (timer, bars). Fixed with `TextNudge` (mesh effect lifting glyphs by 0.11 x size for Impact, 0.07 x size for Courier, added in `SovietUI.Label`); verified on timer, HP/cargo bars and menu buttons by zoomed screenshots. Plain `UIFactory.Text` labels (debug panels, flat garage backgrounds) are not nudged. `Elites.cs` glyph/name and death/defeat backgrounds untouched. Garage backgrounds still plain.
- Only viewed in editor screenshots at 1280x720 (pause menu, and level-up with fake options). Not played through at full resolution, not mouse-tested: hover/press feel, click-through of cards, 1/2/3 keys after the restyle, ants fleeing the cursor.
- Level-up screenshot was taken with the main-menu canvas drawn over it (menu is sorted above the HUD), not in a real game session.
- Long card titles (e.g. "ПОВОРОТНЫЙ МЕХАНИЗМ") wrap to two small lines in the header; looked acceptable, not tuned.
- Metal still reads slightly mint/green; colours, chip/rust amounts and scratch alpha are first guesses.
- Ant popping tested via simulated click events (splat and drips seen in screenshots), not with a real mouse; hit area is the square 40 px ant rect. No dedicated squish sound (reuses `Sfx.Id.Squash`).
- HUD checked once in a loaded save (idle on the pad); not seen while driving, with a full cargo bar, status effects, the aim-mode line, toasts or the base-attack alert. Bars over queens/hills use the new style but were not seen in game.
- Garage, base window, death/defeat, both maps and the compact stats panel were seen once in screenshots at 1280x720. Not exercised: garage preview/buy flow, the legend at other UI scales, the compact panel with the ammo strip showing. Small rings (queen target, construction sites) are thin on the minimap (ring stroke thickened afterwards, not re-checked).
- The minimap (bottom right) still looks old next to the new HUD.
- Help page (pause menu > Помощь) is hand-maintained text in `MenuUI.HelpDriving/HelpCombat/HelpInterface`, not generated from the input code; compiled only, layout (column fit at 1280x720 and larger UI scale) not seen in game.
- Settings, slot screen and confirm dialog were restyled and seen in screenshots (settings, load screen); not mouse-tested, the new-game/save modes and the confirm dialog were not looked at. Settings rows are tight (62 px pitch); the two-line camera-follow label nearly touches its neighbours.
- Garage canvases are scaled by the UI setting but their layouts were not checked at other scales; at 0.6 text is small, at 1.2 anything sized for 1080p may overflow.
- Ant sprite is a simple 2-frame placeholder; `Docs/Blender/REQUESTS.md` row 3 asks for rendered replacements.
- "Menus get dirtier as the front line advances" is an idea only, not built.

## Process notes
- No scene rebuild needed: everything is created at runtime.
- Next: hand-painted textures to replace the procedural ones; the 3D hotspot spheres in the garage are still plain yellow/green balls.

## Implementation log
- 2026-10-10 (8): settings sliders (`MenuUI.SliderRow`, `sliderSyncs` refresh the handles in `RefreshSettings`). Compiled with no compile errors (console shows unrelated particle NullReferenceExceptions from the running editor). **Not seen**: opening Settings by reflection and capturing the game view showed the plain world (menu canvas not visible), so layout (name label vs slider vs value text overlap for "Чувствительность (ручной огонь)"), dragging, and the release-apply of UI size are untested.
- 2026-10-10 (7): garage floating tags are plate buttons (selected = green tint, others plain khaki). Seen in a garage screenshot; tags still overlap each other from the top view (existing behaviour, tags of mounts/packs sit close together).
- 2026-10-10 (6): elite markers over enemies (`EliteMarkers` in `Elites.cs`): HUD `SovietUI.Bar` frame, amber Impact name, shell strip inside the track, black outline on the affix discs (glyph font unchanged: it carries symbols). Queen/anthill bars already used `SovietUI.Bar`. Top-right stats plate: background 50% transparent (plate colour alpha 0.5, dark inset 0.38), text shadowed, full-mode plate 345 px tall because the clock/weather/headlight lines (added by the day-night feature) touched the bottom edge. Seen with elites spawned in view (4 workers, random affixes); queen/hill bars not seen. Test spawns: `DebugOptions.SpawnElite` placed ants off-screen from this camera, so I raycast screen points and used `AntManager.DebugSpawnElite`.
- 2026-10-10 (5): garage + base window, death/defeat, minimap/big map with legend, compact/hide stats panel (key I, setting). Seen in screenshots after "Continue" on slot 1 (restored afterwards); the first `cont` eval returned a 400 (5 s main-thread timeout while loading) but the game started anyway.
- 2026-10-09 (3): UI scale setting (default 80%), settings/slots/confirm restyled. Seen: main menu, settings, load screen, HUD at 80% and 60% (live change). Slot 1 save backed up/restored again; `ui.scale` PlayerPrefs reset to 0.8 after the test.
- 2026-10-09 (2): HUD, gauges, main menu, ant popping. Tested with Play Mode screenshots (main menu, HUD from "Continue" on slot 1). Slot 1 save was backed up and restored byte-for-byte afterwards; its `.marks` file may have been touched.
- 2026-10-09: kit + pause menu + level-up cards. Verified compile and visuals via Play Mode screenshots (no console errors). The test did not start a game, to avoid overwriting save slot 1.
- 2026-10-10: typography pass (palette, Rich helpers, bold Courier body, no `<b>`/hex in GameUI, MenuUI, DriveGauges, Garage*, Minimap legend). Compiled only. Seen in screenshots: main menu, settings, HUD (fine, centred); also seen: slot screen, level-up cards, death panel (forced via reflection; fine, title since moved to its own Impact label on death and defeat panels, not re-screenshotted; `Good` made greener). Garage seen after `SovietUI.FlatButton` (typed font on its flat buttons): consistent. Defeat panel seen: fine (Impact title, typed body, plate button; gap between title and text is a bit large). The named size scale was deliberately not built (sizes stay ints). Vertical overflow is `Overflow` (Truncate hid second lines).
- 2026-10-10 (2): garage buttons on typed font (`SovietUI.FlatButton`); HQ bar in the HUD is hidden while the HQ is at full health (user request: player does not need it all the time). Seen in screenshots.
- 2026-10-10 (3): text was visibly low in its plates (I had wrongly called it centred from full-size screenshots). Added `TextNudge`; checked with zoomed crops.
- 2026-10-10 (4): gear and speed numbers moved below the needle hub (-40/-36) and shrunk (52/44) so the needle no longer covers them; unit/surface/rpm lines moved down. Seen in a zoomed screenshot at idle only, not while driving.
- 2026-10-10 (6): Help page in the pause menu, HUD tips line removed, pause plate re-spaced. Compiled/visuals not yet checked.
- 2026-11-03: UI rules + `UiAudit` (F7 / F1 > Интерфейс; `Game/UI/UiAudit.cs`), `SovietUI.Size` scale, `Fit`, `EqualizeLabels`, `InsetColor`; `UIFactory.ApplyUiScale(float)` / `IsPlayerCanvas`. Fixed: `TextNudge` treated `fontSizeUsedForBestFit` as canvas units, but Unity reports it in screen px (measured: 20 at scale 0.907 -> 18), so best-fit labels were lifted by the wrong amount (x scale factor). The audit generates its own glyphs (the Text's cached ones are stale for a frame after a scale change; first run reported fake 86 px spills). Run on the screens listed in Known gaps; no screen migrated yet.
- 2026-11-04: dev teleport: F7 over the open big map moves the truck to the cursor point (`MinimapUI.TeleportTo`, DevMode only; UiAudit skips F7 while the big map is open).

- 2026-11-08: tried Segoe UI, user preferred Impact/Courier: reverted. Fonts stay as above.
- 2026-11-09: scrollbar rule added; BaseWindow (base upgrades list) was the one ScrollRect without a visible bar: bar added on the right, viewport and sticky row narrowed by 26 px to make room. Not viewed in the editor.
