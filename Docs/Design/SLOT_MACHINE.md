# Slot machine

**Status:** built and compiled; 2026-10-17 fix: no longer pink (PS1 materials) and moved inside the hangar (editor capture checked: coloured machine, E prompt shows). Opening, spinning and card grant checked once in the editor (2026-10-17). Not-enough-bio, Esc-close and E prompt were not exercised live. Odds/price unbalanced.

## What it does
A placeholder slot machine stands inside the hangar (left of the truck lane, near the door). Drive up slowly, press **E** (prompt in the HUD hint line), press **Enter / Space / the button** to spin for **50 biomass from the base storage** (`BaseController.Storage`, the same pool the garage spends). One random level-up card is granted to the truck immediately (`TruckStats.ApplyPick`, same path as the level-up panel). The reels (category / card / rarity) are cosmetic and stop one after another over ~2.4 s, then the result and its effect text are shown. Not enough bio: the info line turns red and says how much is missing; nothing is spent.

## Where the code is
- `Assets/Scripts/Game/Base/SlotMachine.cs`: component, primitives model, spin screen, input.
- `Assets/Scripts/Game/Cards/CardDefs.cs`: `Cards.RiggedChancePercent`, `Cards.RollTierRigged`.
- Hooks: `GameUI` (HUD hint `SlotMachine.Hint`), `CardsPanel.Close()` (calls `SlotMachine.CloseOpen()` so Esc closes the screen), `MenuUI.HelpDriving` (Help line).
- The machine creates itself at runtime (`[RuntimeInitializeOnLoadMethod]` next to the `BaseController`), child of the `Hangar` transform at hangar-local (-8.5, 0.08, 8), yaw 90 (faces the truck lane); falls back to the base root if no hangar. No scene rebuild needed.
- Tunables (inspector/code defaults): `price` 50, `rigDivisor` 2, `useRange` 5 m, `localPosition`, `localYaw`, `maxSpeed` 6 m/s.

## Odds
The kind is uniform over all 21 kinds (like a level-up offer slot). Tier is rolled like a level-up card (`Cards.RollTierRigged`): Legendary, Epic, Rare, Uncommon are rolled one after another, rarest first, each only if the previous roll failed; no hit = Common. Per-roll chances are Legendary 0.03%, Epic 0.6%, Rare 1.5%, Uncommon 3% (`Cards.TierChance`); the slot machine divides each of them by `rigDivisor` = 2. Luck multiplies the rolls by (1 + 2 x luck). Numbers below are the real chance per tier at Luck 0 (`Cards.RiggedChancePercent`), also shown on the machine screen.

| Tier | Level-up roll | Slot machine (/2) |
|---|---|---|
| Обычная (white) | 94.94% | **97.45%** (the rest) |
| Необычная | 2.94% | **1.48%** (~1 in 67) |
| Редкая | 1.49% | **0.75%** (~1 in 133) |
| Эпическая | 0.60% | **0.30%** (~1 in 333) |
| Легендарная | 0.03% | **0.015%** (~1 in 6700) |

Correction (2026-11-09): earlier versions of this doc listed the level-up odds as 80.5 / 12 / 5 / 2 / 0.5% and the slot odds as 93.5 / 4 / 1.67 / 0.67 / 0.17%. Those were the old level-up table; the level-up odds had since been lowered to the sequential rolls above, and the divisor was 3 until now.

## Decisions and deviations
| Choice | Why |
|---|---|
| Common is the remainder, rare tiers use the level-up sequential rolls divided by `rigDivisor` | Same mechanism as `RollTier`, so Luck and future tier changes carry over automatically. |
| Card is rolled and granted at spin start, reels are decoration | Closing the screen mid-spin or a crash cannot lose a paid card. |
| Spend from base storage, not truck cargo | Same currency as the garage ("bio" the player banks at base). |
| Self-bootstrapping component instead of a `PrototypeSceneBuilder` entry | Avoids rebuilding/committing the big, already-dirty `SampleScene.unity`. Cost: not visible in the scene hierarchy while editing. Move into the builder when the scene is next rebuilt anyway. |
| Own input (E, Enter, Space) read in `SlotMachine.Update`, not via `TruckActions.Interact` | Keeps `GameManager.ProcessActions` untouched (shared, dirty file). It skips the prompt while a hidden-truck hint, garage, or garage zone is active. |
| Pauses with `PauseReason.Cards` | Reuses the existing flag; C panel cannot open while paused so no clash. Esc closing goes through `CardsPanel.Close()`. |
| Reels show category / card name / rarity | One card = those three facts; keeps the "reels" feel without icons. |
| Pink fix: materials built as URP/Lit then `Ps1Style.Convert` (AntMound recipe), cached per colour | `CreatePrimitive` gives the built-in Standard default material, pink under URP in the editor and player. URP/Lit and Ps1/Lit are in `PlayerBuild.RuntimeShaders` (always included), so the player is safe. Not checked in a player build. |
| Moved into the hangar, E no longer blocked by `InGarage` | Inside the hangar E used to open the garage anywhere. `GameManager.ProcessActions` now skips `garage.Open()` while `SlotMachine.Hint` is set (truck within 5 m of the machine and slow), so E belongs to the machine only there; at the turntable E still opens the garage. One-line edit in a shared file. |
| Ordinary (non-rigged) kind selection | The brief rigged rarity only. |

## Spin screen animation, skip, history
- Reels scroll (new word drops in from the top inside a clipped window), stop one after another with a bounce; the result box pops and flashes in the tier colour; Rare and above also shake the plate (harder per tier).
- One button/key cycle: Enter / Space / button = roll, again while spinning = skip (all reels stop, result shown), again = roll. The button label shows "Пропустить" during a spin.
- A side panel lists the last 20 rolled cards (newest first, tier-coloured), kept for the session only (static list, not saved). An entry is added when the spin is paid, the panel refreshes when the result shows.
- Not play-tested yet; run `UiAudit` (F7) on the screen (plate shifted left by 170 to make room for the history panel).

## Pity bonus and roll statistics
- Every 3 rolls in a row that give only Common add `pityStep` (0.25) to a multiplier on all four rarity rolls (x1.25 after 3, x1.5 after 6, ...; each roll still capped at 95%). Any non-Common drop resets it to x1. `Cards.RollTierRigged/RiggedChancePercent` take a `boost` argument for this.
- The machine screen shows the current (boosted) odds, plus a line "Бонус удачи: xN к шансам редких (без редких: n, рост через k)". Refreshed when the result shows, so it never spoils a roll.
- The history board has a summary on top: total rolls and, per rarity, count and actual share.
- Pity streak, totals and history live in statics for the session only: not saved, reset on restart (a known gap).

## Known gaps
- Not-enough-bio message, Esc close (via `CardsPanel.Close`) and the in-world E prompt were not verified live; the spin screen and a granted card were (screenshots viewed).
- Price, odds and range are guesses; 50 bio per card at 97.5% Common may be too cheap or too dear next to level-up cards. Cards stack, so spamming is limited only by bio.
- Position was checked by eye in one editor capture only (clear of turntable r 5.5 at z -3, benches at x +-10.8, door lane |x|<6); a truck driving in at speed was not tested against its collider.
- Machine is boxes and a sphere; no sound beyond the UI click, no lever animation, no collider on parts other than base/body.
- No autosave right after a spin (the next base entry / quit saves).

## Process notes
- Blender request row 17 in `Docs/Blender/REQUESTS.md` (mirror row in `blenderAgentDirectory/REQUESTS_FROM_UNITY.md`, which is untracked and not committed).
- Play-testing with `NewGame` wipes a save slot; a test in slot 1 auto-saved on stop, the slot file was restored from a copy.

## Implementation log
- 2026-10-17: fix pass: PS1 materials (was pink), moved into the hangar, E conflict with garage resolved.
- 2026-10-17: first version (machine, spin screen, rigged odds, Help line, Blender request).
- 2026-11-09: spin animations (scrolling reels, bounce, tier flash, shake), skip on second press, history of 20; slot divisor 3 -> 2; odds table corrected to the sequential-roll numbers.
- 2026-11-09: card name in the result is cream (was amber, read like Legendary); odds line shows 3 decimals; history rows carry the rolled stat value ("+7.4%", sign from the description) and the list has more side padding (240 wide in the 320 board).
- 2026-11-09: pity bonus (x+0.25 per 3 misses), live odds + bonus line, roll totals per rarity in the history board. Not play-tested.
- 2026-11-09: spin price rises +1 bio per spin made this session (`price = basePrice + totalRolls`, first spin 50, spin 100 = 149, no cap). Session-only like the pity counter (resets on restart); daily/saved reset undecided. Not play-tested.
