# Map intel: fog of war with memory, base radar, map icons and names

**Status:** built 2026-11-03, compiles, checked in Play Mode (slot 3, cleaned up): start map dark, live disc around truck/base, hill left behind stays as a dimmed last-seen icon, radar tier 2 sweep explores sector by sector, memory encode/restore round trip, legend, village/POI labels, radar placeholder at the base. Not tested: the garage "Штаб" radar card click-through, a real save/load across sessions, map mouse input (unchanged code).

Supersedes the fog part of [MAP_FOG_AND_ZOOM.md](MAP_FOG_AND_ZOOM.md) (zoom/pan unchanged).

## Behaviour
- **Start:** the whole map is unexplored (dark) on both the big map (M) and the corner minimap. Only what vision sources cover is revealed.
- **Vision sources (live):** truck 250 m (`FogOfWar.RevealRadius`, x survivor Scout perk), base 220 m, each of our outposts 170 m, base radar (450 / 800 m by tier). Covered cells are explored and *visible*.
- **Visible cells** show everything live: hills, ant towns, queens, sites, foragers, raids, POI state icons, single ants (dots).
- **Explored but not visible:** terrain is dimmed and static icons show the **last thing seen there**, faded towards grey. Raid icons and their assault glow are not remembered: they disappear when sight is lost, including stale raid snapshots from older saves. Other remembered objects retain their existing behaviour.
- **Unexplored:** black, nothing drawn.
- **Always drawn (ignore fog):** base, truck, our outposts (flag), survivors' flare, mission target rings, opening-quest marker, nuke target/missile, radar icon and rings.
- **Hint reveals** (quest hill, mission site, survivor flare: `FogOfWar.RevealDisc`) are visible for 2 s, so the memory gets a snapshot of what is there.
- **Radar (Factorio-like):** built in the garage "Штаб" tab (first card). Tier 1 "П-12": 600 bio, live 450 m, sweeps sectors up to 1.8 km, 6 s per sector. Tier 2 "П-18": 1125 bio, live 800 m, up to 3.6 km (whole map from the base), 3 s per sector. A sector = 8x8 cells (256 m). The sweep takes unexplored sectors nearest first, then the one scanned longest ago; the scanned sector is visible for 1.2 s (memory refresh). The big map shows the live ring, the faint reach ring, the sector being scanned and the dish icon (zoom >= 3). Prices go through `Balance.Price`.
- **Raid warning:** base raids gather at their hills (muster phase 0), then move out to stage around the base (phase 1), then storm. Tier 2 reports a raid while it is still **gathering** (anywhere within its 3.6 km reach); tier 1 only once it is **on the move** and within 1.8 km. A 6 s toast gives the size and the bearing/distance from the base ("РАДАР: собирается налёт, ~40 с северо-востока, 1,3 км" / "РАДАР: налёт идёт на базу! ..."), once per stage per raid (`RaidMuster.radarWarned`). Reported raids get a pulsing red ring + swarm icon on both maps (Always layer) until they storm. Giant / abomination raids do not muster and are not reported.
- **Names:** every POI (from `PoiSite.name`) is labelled once its centre is explored; plain villages get a fixed name (`MapNames`, by index in `AnthillSettings.villages`) and a small house icon; their labels show on the corner minimap and on the big map from zoom 2.4.
- **Icons:** procedural 64 px sprites with a black outline (`MapIcons`): mound (hill, tinted by level), ruins, hive (hexagon), queen (crown), site (dashed ring), swarm (foragers / raids), house, town, factory, sanatorium, НИИ, pump (drop), cache (crate), outpost (flag), flare, radar, star, dot. POIs use their kind icon tinted by owner (neutral / infested / cleared / razed). Legend rewritten (26 rows); "другие грузовики" removed (single player).

## Where the code is
- `Ants/FogOfWar.cs`: explored bits (saved) + `visible` grid; `BeginVision` / `Stamp` / `StampCells` / `EndVision`, `Visible` / `VisibleRaw` / `VisibleIndex`, `CellOf`, hint pulses (`StampPulses`).
- `Ants/MapIntel.cs`: per-frame `Tick` (driven by `MinimapUI.LateUpdate`, frame-guarded): vision rebuild every 0.25 s (unscaled), gather live snaps, memory update, ant dots, shared fog texture (`FogSprite`), place names; `Encode` / `Restore` / `Reset`.
- `Ants/MapIcons.cs`: `MapIcon` enum (saved as a byte, **append only**) and sprite builder; `Ring(px)` picks a hairline ring for big rings.
- `Ants/MapNames.cs`: village names.
- `Ants/MinimapUI.cs`: draws memory / always / ants / radar / names; legend; fog image on both maps.
- `Base/BaseRadar.cs`: tier, placeholder model (base-local (-24, 0, 46)), sweep, `StampVision`, `CurrentScan`, `DebugCycle`, raid alerts (`CheckRaids` every 1 s over `AnthillSystem.Musters`, `Alerts` list). `Base/BaseUpgrades.cs`: radar numbers. `Core/WorldActions.TryUpgradeRadar`. `UI/BaseWindow.RadarCard`. `Base/BaseDefense` creates/resets/saves it.
- `Towns/TownSystem.cs`: `Mark.icon` is now `MapIcon`; `KindIcon`, owner colours public.
- Save: `SaveData.mapIntel` (base64 binary, version byte 1, ~30 bytes per known object, capped at 6000), `BaseState.radarTier`.
- Debug: F1 "Радар: ур. N (след.)" cycles the tier; "Открыть всю карту" draws the live state (memory untouched).

## Decisions and deviations
| Decision | Why |
|---|---|
| Memory per object, keyed by its fog cell, replaced wholesale for visible cells | Simple and exact: no per-entity ids needed; moving groups vanish when they leave sight. |
| Memory saved (not rebuilt on load) | "Last thing you saw" must survive a reload. Old saves have no field: on the first frame the explored part is filled from the live state (one-time approximation). |
| Corner minimap now also has fog and memory | Consistent with the big map; truck sight raised 200 -> 250 m so most of the 700 m minimap around the truck is live. |
| Single ants: only in visible cells, not remembered | Too many; groups (swarm icons) carry the remembered info. Big map shows dots from zoom 2.5. |
| Radar in the "Штаб" tab, not a new tab | Tab bar already holds 9 tabs. |
| Radar sweep not saved | Restarts after a load; only the tier matters. |
| Vision timer uses unscaled time | Keeps the map right while paused (level-up cards, teleports). |
| Outpost: flag replaces the POI icon | Overlapping icons were unreadable at map scale. |

## Known gaps
- Fog cells are 32 m: blocky edges at high zoom.
- Ant towns' rings and village houses are static/remembered only through the hill memory; a village does not show "infested" by itself.
- Radar has no spot in the top-down base view (`BaseView`) and no Blender model (request #43).
- Raid marker corrections (2026-11-16) compiled and passed 10 focused data checks; not play-tested. Loaded markers use a living ant nearest the formation centre, otherwise the simulated group position. Radar marks each surviving member group separately with its actual population; the warning toast still describes the overall muster. The existing global ant materialization cap still applies.
- Label overlap at mid zoom in dense areas is not resolved.

## Process notes
- Tested in slot 3; slot 3 files deleted afterwards, slot 1 byte-identical to the backup.
- Level-up pause during tests froze the old scaled vision timer: switched to unscaled.

## Implementation log
- 2026-11-03: live/explored/memory model, radar 2 tiers, icon set, names, legend; MAP_FOG_AND_ZOOM fog behaviour superseded.
- 2026-11-03: radar raid early warning (tier 2 at gathering, tier 1 when moving), toasts + map marker; `GameUI.ShowToast` got an optional duration. Checked in Play Mode with an injected muster (slot 3, cleaned up); not seen with a real director-driven raid yet.
- 2026-11-04: the swarm icon (foragers / raids) is one dot instead of three (size still shows headcount).
- 2026-11-09: map wheel zoom keeps the point under the cursor fixed (`MinimapUI.ZoomAt`).
- 2026-11-09: legend rework: ant-town outlines removed from the map and key; giant hives and giant raids split by class A/B/C (hive kind 0/1/2): colour green/amber/pink, size 16/22/28 px, icons Hive / HiveB (centre dot) / HiveC (solid, small hole); MapIcon HiveB=23, HiveC=24 appended. Not compiled or play-tested.
- 2026-11-11: radar tier 2 survey: L reveals the whole map live for 10 s (memory snapshot), 300 s reload (`BaseRadar.TrySurvey`, saved as `BaseState.radarSurveyCooldown`). Not compiled or play-tested.
