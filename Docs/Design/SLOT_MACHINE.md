# Slot machine

**Status:** built and compiled; 2026-10-17 fix: no longer pink (PS1 materials) and moved inside the hangar (editor capture checked: coloured machine, E prompt shows). Opening, spinning and card grant checked once in the editor (2026-10-17). Not-enough-bio, Esc-close and E prompt were not exercised live. Odds/price unbalanced.

## What it does
A placeholder slot machine stands inside the hangar (left of the truck lane, near the door). Drive up slowly, press **E** (prompt in the HUD hint line), press **Enter / Space / the button** to spin for **50 biomass from the base storage** (`BaseController.Storage`, the same pool the garage spends). One random level-up card is granted to the truck immediately (`TruckStats.ApplyPick`, same path as the level-up panel). The reels (category / card / rarity) are cosmetic and stop one after another over ~2.4 s, then the result and its effect text are shown. Not enough bio: the info line turns red and says how much is missing; nothing is spent.

## Where the code is
- `Assets/Scripts/Game/Base/SlotMachine.cs`: component, primitives model, spin screen, input.
- `Assets/Scripts/Game/Cards/CardDefs.cs`: `Cards.RiggedChancePercent`, `Cards.RollTierRigged`.
- Hooks: `GameUI` (HUD hint `SlotMachine.Hint`), `CardsPanel.Close()` (calls `SlotMachine.CloseOpen()` so Esc closes the screen), `MenuUI.HelpDriving` (Help line).
- The machine creates itself at runtime (`[RuntimeInitializeOnLoadMethod]` next to the `BaseController`), child of the `Hangar` transform at hangar-local (-8.5, 0.08, 8), yaw 90 (faces the truck lane); falls back to the base root if no hangar. No scene rebuild needed.
- Tunables (inspector/code defaults): `price` 50, `rigDivisor` 3, `useRange` 5 m, `localPosition`, `localYaw`, `maxSpeed` 6 m/s.

## Odds
The kind is uniform over all 21 kinds (like a level-up offer slot). Tier: Common keeps its place as the "rest", every other tier has its level-up chance divided by 3.

| Tier | Level-up chance | Slot machine |
|---|---|---|
| Обычная (white) | 80.5% | **93.5%** (the rest) |
| Необычная | 12% | 4% |
| Редкая | 5% | 1.67% |
| Эпическая | 2% | 0.67% |
| Легендарная | 0.5% | 0.17% |

Checked with 200k rolls: 93.4 / 4.06 / 1.69 / 0.71 / 0.17 %. The same table is shown on the screen.

## Decisions and deviations
| Choice | Why |
|---|---|
| "White has the standard chance" read as "white absorbs what the others lose" | The raw standard 80.5% plus the divided rest sums to 87%, not 100. Common as the remainder is how `RollTier` already works; effective white chance is 93.5%. If 80.5% literally was meant, the rest would need renormalising (white ~92.5%): nearly identical. |
| Card is rolled and granted at spin start, reels are decoration | Closing the screen mid-spin or a crash cannot lose a paid card. |
| Spend from base storage, not truck cargo | Same currency as the garage ("bio" the player banks at base). |
| Self-bootstrapping component instead of a `PrototypeSceneBuilder` entry | Avoids rebuilding/committing the big, already-dirty `SampleScene.unity`. Cost: not visible in the scene hierarchy while editing. Move into the builder when the scene is next rebuilt anyway. |
| Own input (E, Enter, Space) read in `SlotMachine.Update`, not via `TruckActions.Interact` | Keeps `GameManager.ProcessActions` untouched (shared, dirty file). It skips the prompt while a hidden-truck hint, garage, or garage zone is active. |
| Pauses with `PauseReason.Cards` | Reuses the existing flag; C panel cannot open while paused so no clash. Esc closing goes through `CardsPanel.Close()`. |
| Reels show category / card name / rarity | One card = those three facts; keeps the "reels" feel without icons. |
| Pink fix: materials built as URP/Lit then `Ps1Style.Convert` (AntMound recipe), cached per colour | `CreatePrimitive` gives the built-in Standard default material, pink under URP in the editor and player. URP/Lit and Ps1/Lit are in `PlayerBuild.RuntimeShaders` (always included), so the player is safe. Not checked in a player build. |
| Moved into the hangar, E no longer blocked by `InGarage` | Inside the hangar E used to open the garage anywhere. `GameManager.ProcessActions` now skips `garage.Open()` while `SlotMachine.Hint` is set (truck within 5 m of the machine and slow), so E belongs to the machine only there; at the turntable E still opens the garage. One-line edit in a shared file. |
| Ordinary (non-rigged) kind selection | The brief rigged rarity only. |

## Known gaps
- Not-enough-bio message, Esc close (via `CardsPanel.Close`) and the in-world E prompt were not verified live; the spin screen and a granted card were (screenshots viewed).
- Price, odds and range are guesses; 50 bio per card at 93.5% Common may be too cheap or too dear next to level-up cards. Cards stack, so spamming is limited only by bio.
- Position was checked by eye in one editor capture only (clear of turntable r 5.5 at z -3, benches at x +-10.8, door lane |x|<6); a truck driving in at speed was not tested against its collider.
- Machine is boxes and a sphere; no sound beyond the UI click, no lever animation, no collider on parts other than base/body.
- No autosave right after a spin (the next base entry / quit saves).

## Process notes
- Blender request row 17 in `Docs/Blender/REQUESTS.md` (mirror row in `blenderAgentDirectory/REQUESTS_FROM_UNITY.md`, which is untracked and not committed).
- Play-testing with `NewGame` wipes a save slot; a test in slot 1 auto-saved on stop, the slot file was restored from a copy.

## Implementation log
- 2026-10-17: fix pass: PS1 materials (was pink), moved into the hangar, E conflict with garage resolved.
- 2026-10-17: first version (machine, spin screen, rigged odds, Help line, Blender request).
