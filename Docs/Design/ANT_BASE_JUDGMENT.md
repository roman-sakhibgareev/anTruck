# Ant base judgment

**Status:** Implemented; compilation and targeted muted Play Mode regression passed on 2026-11-15. Retreat recursion, normal reacquisition, base-lure rejection, and a live 20-ant raid were checked; balance and exhaustive siege behavior remain untested.
Raids sizing up the player's base: they break off a chase under the towers when too weak or bleeding, and storm the base when the truck dies/hides and they are strong enough.

## Why
Before: a chasing raid that lost its target (truck dead, hidden, out of the leash) dropped to `Roam` with a random waypoint (0.45 pull to the base). It never stormed (the siege check only covers roaming raids of >= `siegeMinSize` within `siegeRadius`), and while chasing it ran into tower range with no idea the towers were killing it.

## Where the code is
- `Ants/AnthillSystem.Tactics.cs`: `InTowerRange`, `BaseVerdict`, `ApplyBaseVerdict`, `BaseCall`; hooks in `UpdateTarget` (target lost near the base) and `Plan(Raid)` (chasing within tower range).
- `Ants/AntGroups.cs`: `Raid.judgeStart` (transient, not saved).
- `Ants/AnthillSettings.cs`, header "Tactics": `baseJudgeStrengthPerTower` (4), `baseJudgeLossFrac` (0.3).
- Regression helper outside Assets: `Tools/AntTacticsChecks.cs`; save/input/audio lifecycle and hash-verified restoration: `Tools/GameSmokeChecks.cs`.

## How it works
- Current outside-truck policy (2026-11-16): a truck outside the perimeter stays eligible for pursuit even inside tower range. Raid tower-strength judgment does not override an active chase of an outside truck. Entering the base still ends normal pursuit. This supersedes the outside base-lure rejection and chasing-in-tower-range descriptions below. A debug-sized raid retained aggro and ten ants had active bite timers in isolated Play Mode; anthill pursuit and return-home coverage is recorded in ANT_MOVEMENT.md.
- Tower range = `Towers.Stats.Range + formationRadius` from any live tower (same figure as the abstract tower fire).
- **Chasing in tower range** (checked every plan tick, 0.5 s): the raid notes its size when it enters the range. Verdict:
  - strong = giants/hunter, or no live towers, or `Strength + 0.5 x AlliedStrength >= liveTowers x baseJudgeStrengthPerTower`;
  - bleeding = lost >= `baseJudgeLossFrac` of the ants it had on entering range;
  - weak or bleeding -> break off (`StartRetreat`: join a refuge/soldier group; with none, walk away from the base for 15 s). Strong and not bleeding -> keep chasing.
- **Target lost within `siegeRadius` of the base**: strong and not bleeding and grace over -> `Siege` (storm); otherwise break off. Giants/hunters never break off (they stay in the old logic); enraged raids are skipped.
- Reuses `Strength`, `AlliedStrength`, `TryEscape`, `StartRetreat`; no new persisted state.
- `Disengage` only clears combat state. It must not acquire a target or call `Engage`: `Engage -> Plan -> ApplyBaseVerdict -> StartRetreat -> Disengage` would otherwise re-enter the same planner recursively. A retreating raid must also not immediately reacquire from the base-lure branch. Normal `UpdateTarget` ticks handle acquisition after retreat ends, with the existing sight, leash, and heading rules.
- Ranged retaliation (2026-11-16): damage from beyond `materializeRadius`, or from a shooter outside the hill's permitted chase area (including the base danger zone), sends at most one active soldier sortie per hill, drawn from its population while reserving half its guard count and capped at its normal soldier raid size. The raid moves abstractly until close enough to materialize, remembers the initial attacker distance plus hysteresis as its leash, and can answer fire from the base danger zone; normal tower strength/loss judgment still applies. Returning or retreating sorties prevent another launch until absorbed or destroyed. `RaidSave.retaliation` and `retaliationRange` persist its identity; reload drops the truck target as for other raids. Implementation requires focused compilation and isolated gameplay verification.

## Decisions and deviations
| Decision | Why |
|---|---|
| Strength per live tower (4) instead of simulating tower dps | Cheap, readable, tunable; `AbstractTowerFire` numbers could be used later for a truer estimate. |
| Bleeding check uses ants at entering range, not the fight start | Morale (`moraleBreak`, 55%) is for the whole fight; this one is specifically about tower losses, so it uses a lower bar (30%). |
| Storm only when the target is lost, not while chasing | A raid chasing a living truck still follows the truck; storming applies when the truck is dead/hidden, as asked. |
| Giants/hunters never break off | Matches the existing "giants don't run" rule. |
| No refuge -> walk 15 s away from base | Otherwise a weak raid with no refuge would fall to `Roam` and drift right back (base bias). |

| Storming ants (all roles, not only soldiers) chase a truck that is outside the walls within `AntManager.siegeFocusRadius` (60 m) | Player standing near the besieged base was ignored by workers and by soldiers beyond 20 m. Stateless check in `GroupIntent`; leaving the radius or entering the base returns them to `SiegeIntent`. The old 20 m soldier rule stays as fallback. |

## Known gaps
- Siege focus (60 m) untested; ants may flip between truck and wall at the radius edge; the radius is a guess.
- Retreat transitions have targeted Play Mode coverage; strength-per-tower and loss share still need balance testing.
- Grace period: a strong raid with a lost target stays (no storm) rather than leaving, then roams as before.
- The loss check only runs for raids in `Chase` with a living truck (plan tick); a raid already `Retreat`ing is not re-judged.
- Only raids judge the base; anthill defenders, foragers and expeditions behave as before.

## Process notes
- No scene rebuild and no Blender assets. New settings fields get the C# defaults only on a freshly created `AnthillSettings` asset; set the two values in the inspector if the existing asset shows 0 (see unity-cli-recipes note on serialized defaults).

## Implementation log
- 2026-11-15: Removed synchronous target reacquisition from `Disengage` and the base-lure retreat branch. A retained `StackOverflowException` trace repeated the retreat/engage/plan cycle roughly 9,000 times. Compilation passed; muted regression passed clean disengagement, normal acquisition, 1,000 retreat updates, cooldown expiry, forager return, the actual base-verdict call chain, and base-lure rejection. A live 20-ant raid retained the truck and all 20 ants moved over 1 m while 340 frames advanced. No new console errors. Original save files/prefs restored; SHA256 hashes and file set verified, Play Mode stopped and input/audio restored. This does not establish that every reported spinning/targeting scenario is resolved.
- 2026-10-10: storming ants focus a nearby outside truck (`siegeFocusRadius`, AntManager.GroupIntent); not compiled/tested.
- 2026-10-10: built verdict + hooks + settings; console shows no errors; not play-tested.

## Update 2026-10-17: new base layout
The base is now a 64 x 128 m rectangle with two gates, the HQ building is gone and the hangar (28 x 38 m, drive-through) is the ants' objective. The verdict only counts live towers (now up to six, so `live * baseJudgeStrengthPerTower` is higher and raids break off a bit sooner than with four); "HQ lost" means the garage lost. Inside the walls soldiers go for the garage unless a tower is within 30 m; the abstract siege splits soldier bites half tower / half garage. See [BASE_LAYOUT.md](BASE_LAYOUT.md). Older text above that says "HQ", "square" or "24x30 hangar" is superseded.

## Regression procedure

With the shared Editor stopped and available, run `GameSmokeChecks.Preflight`, enter Play Mode and immediately run `GameSmokeChecks.Begin`. Run `AntTacticsChecks.Transitions`, then `AntTacticsChecks.LiveRaid` through Pipeline `run_script` with `--project-path "F:/unity/My project"`. The first helper moves to the polygon's far corner because the base danger zone uses XZ distance and projects onto the platform centre. It temporarily positions the truck at a live tower synchronously for the base verdict checks, restoring its pose before frames resume. The live test spawns 16 soldiers and four workers on the polygon; `stand` prevents morale retreats so target acquisition/movement are tested independently of balance. Always run `GameSmokeChecks.EndPlay`, stop Play Mode, and run `GameSmokeChecks.Restore`, including after a failed assertion. Restore verifies save hashes/file names and preference keys before removing the backup. Check the incremental console cursor for new errors. No standalone build was run.
