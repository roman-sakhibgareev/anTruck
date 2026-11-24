# Level-55 supa cards

**Status:** Implemented and compiled 2026-11-15. Focused Play Mode checks passed on fresh isolated runs: offers, shield, decoy trigger/limits/expiry, escape loss/preservation, actual save/load, failed escape, hangar return and upright driving. New offer passed the card-screen audit at 0.6/0.8/1.2; balance and human play-testing remain open.

## Where the code is

- `Assets/Scripts/Game/UpgradeSystem.cs`: level 25 keeps ids 1/2/3; level 55 offers ids 5/6/7, plus id 4 (25% cheaper slot-machine spins) when More Choice is owned. Separate queues handle crossing both milestones in one XP grant. Unclaimed choices are queued on load.
- `Truck/TruckSupaCards.cs`: scrap resource, visible panels, damage trigger, decoy lifetime/cooldown/target cap.
- `GameManager.SupaCards.cs`: Last Convoy launch, permanent loadout loss, hangar recovery, temporary covering guns.
- `AntManager.SupaCards.cs`: per-ant intent override. `AntManager.cs` retains physical contact but suppresses distracted ants' bites.
- `Truck/SupaCardModels.cs`: emergency chassis facts, runtime variant, authored Resources models and procedural fallbacks.
- `TruckHealth.cs`: scrap absorption before purchased armour; emergency health and launch protection.
- `Core/GameState.cs`: appended save fields; normal save version remains 3.
- `GameUI.cs`: taller special cards; legacy five-option support. `UI/MenuUI.cs`: selection keys 1–5.
- Models: `Assets/Resources/SupaCards/{EmergencyBuggy,Decoy,ScrapPanel}.fbx`; generator `Docs/Blender/scripts/supa_cards.py`.

## Decisions and deviations

| Decision | Rule |
|---|---|
| Level 25 unchanged; level 55 replaces repeated cards and retains the conditional slot discount | Last Convoy / Scrap Armour / False Convoy are always offered; More Choice adds the fourth option, 25% cheaper slot-machine spins. Picking it preserves More Choice and claims level 55 (`supa55 = 4`, `slotDiscount = true`). Existing saves retain already-earned rewards. |
| Last Convoy follows Second Breath | A real death after all bought and super breaths are spent launches the emergency vehicle. One launch between successful hangar returns. |
| Loss is real | Installed weapons, trailers, parts, ammo ownership/equipment/skills/engines are reset through normal death handling. Existing normal-death rules for stored weapons and parked loadouts remain. The old truck cannot be retrieved through chassis parking. |
| Escape preserves progression | Exact level, XP, selected ordinary cards, super-card state and carried biomass survive the launch. If the emergency vehicle dies, normal death resets its equipment, cargo, level, XP and cards. |
| Emergency restrictions | Small 900 kg vehicle, 65 km/h factory top speed, 60 HP, two-second ejection shield and concealment from ant targeting; ballistic ejection toward a random clear landing point 8?16 m away, no weapons, skills or pickups. No boarding other trucks or shopping during escape. Gates and flipping remain available. |
| Covering fire | Detached copies of the lost mounted guns fire automatically for 12 seconds from the wreck, with a stat snapshot. No permanent gun ownership is granted. |
| Hangar return | Replaces the emergency vehicle with the normal starter truck and default loadout, preserves progression, rearms the card. Base unloading can bank biomass before the hangar. |
| Escape cannot be skipped by loading | Emergency position and rotation are saved; normal runs keep their existing base-spawn-on-load behaviour. Temporary covering fire is not recreated on load. |
| Scrap is an outer shield | 10% max-HP capacity, absorbs raw incoming damage before purchased plates/cards. It restores neither HP nor plate durability; at most six visible scrap panels. Follows the player across chassis switches. |
| Scavenging, not extra drops | A fresh scenery `Break` grants scrap to the closest eligible truck within 8 m, once. Vehicle = 4% max HP; house/shed = 2%; barrel/gate/pole = 0.5%; fence/junk = 0.25%. Other kinds, including bushes, trees and rocks, give none. Save restoration never grants scrap. |
| False Convoy is passive | The first nonlethal sourced hit automatically deploys the decoy when ready. No cooldown is spent if no eligible ant is nearby. |
| Fixed ceiling on distraction | Nearest 12 eligible ordinary ants within 24 m pursue the decoy for 6 seconds. Cooldown 90 game seconds. Elites, bosses, guards, giants, queens, hidden/inside/jumping ants and dummies are excluded. No conversion, damage, healing or invulnerability. |
| Save compatibility | `supa55`, escape flags/pose, `scrapShield`, `falseConvoyCooldown` are appended with safe empty defaults. Cooldown survives reload; active decoys do not. |

## Known gaps

- Balance numbers are initial prototype values, not a completed balance pass. In particular, 60 HP may be harsh against late enemies and scenery-based protection depends on available props.
- Covering guns use the normal weapon controllers with fixed stats; their firing begins with a fresh magazine and standard ammunition. Existing magazines/ammo effects are not copied.
- No new always-on HUD indicators; scrap is shown through panels, escape/decoy through their models and toasts.
- Models are deliberately simple low-poly assets. Emergency wheels are built and animated by Unity.
- The card-screen audit found no issues on the new level-up cards after layout fixes; unrelated pre-existing HUD findings remain. The automated checks do not establish late-game balance or every chassis/scenery combination.
- Unrelated scenery `BuildHeightGrid` index errors were observed during an earlier test; that system was not changed beyond the single fresh-break scrap notification.

## Process notes

An initial test incorrectly used a backed-up player save. It was stopped, and the original set of ten save files was restored with matching SHA-256 hashes. The user explicitly prohibited this workflow. `AGENTS.md` now requires fresh agent-owned runs; `SaveSystem.SetTestDirectory` and `Tools/GameSmokeChecks.cs` route Editor-only tests into project Temp without reading or borrowing player saves. Do not repeat the earlier procedure.

## Implementation log

- 2026-11-15: Restored id 4 as the conditional fourth level-55 option for More Choice owners. Compiled and passed focused checks on a fresh isolated run: three/four offers, unchanged level 25, correct level-55 labels, selection preserves More Choice and claims the reward, 25% price reduction and state serialization. Four-card UI audit passed at 0.6/0.8/1.2. Stopped Play Mode and removed test-owned data; no player saves used.
- 2026-11-15: Added the new level-55 offer, persistent resources, emergency-vehicle flow, finite decoy targets, visible scrap panels, Blender models, legacy five-option compatibility and Russian changelog entry. Compiled and passed focused checks on fresh isolated saves. Actual isolated save/load retained escape pose/progress; failed escape reset progress normally. Corrected wheel pivots and upright, obstacle-aware ejection; emergency vehicle travelled 9.7 horizontal metres in 2.5 seconds and stayed upright. New-card text audit passed at all three required scales; visually checked the offer and buggy, removed overlapping auto-pick toggles from special offers. Stopped Play Mode, restored preferences/audio/input, removed agent-owned test saves. No balance playthrough or build performed.
