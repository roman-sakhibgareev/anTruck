# Level-up cards

**Status:** Built and compiled; level-up screen header colours and banner centring fixed and seen in Play Mode (2026-10-17); stats, panels and rolls checked in Play Mode via debug. Not play-tested for feel or balance. 21 card kinds in 3 categories, 5 rarity tiers with rolled values, a card viewer (C / pause menu / death screen).

## Where the code is
- `Assets/Scripts/Game/Cards/CardDefs.cs` — `CardCategory`, `CardTier`, `CardPick`, static `Cards` (category lists, tier odds/ranges/colours, rolling, titles, description text).
- `Assets/Scripts/Game/TruckStats.cs` — `UpgradeType` enum (kinds are only appended), `ApplyPick`, `Picks`, migration, per-kind sums and aggregates (`CritChance`, `DoubleShotChance`, `RegenPerSecond`, `DamageTakenMultiplier`, `TorqueCardMult`, …).
- `Assets/Scripts/Game/UpgradeSystem.cs` — `RollOffer`: 3 different kinds drawn from all 21 (any category mix), each rolled for tier and value.
- `Assets/Scripts/Game/UI/CardsPanel.cs` — viewer; `GameUI.cs` (level-up cards, death button), `MenuUI.cs` (pause button, Help page).
- Effects: `Weapons/WeaponController.cs` (crit, double shot), `CarController.cs` + `Truck/Drivetrain.cs` (torque, top speed, shift speed), `TruckHealth.cs` (regen, plating), `AntManager.cs` (ram), `Truck/TruckFuel.cs` (fuel efficiency).
- Save: `TruckState.cards` (`CardPick[]`) next to the old `cardLevels` (per-kind counts).

## Cards
| Category (colour) | Kinds |
|---|---|
| Firepower (red) | Range, Damage, FireRate, TurnSpeed, Accuracy, Double shot, Crit chance, Crit damage |
| Mobility (green) | Grip, Horsepower, Transmission, Max speed, Bio capacity, Bio magnet, XP magnet, Fuel efficiency |
| Defence (blue) | Max HP (old "Броня"), Regen, Plating (damage reduction), Ram, XP bonus |

Tiers (value range / drop chance): Common white 1–3 % / 80.5 %, Uncommon green 3–5 % / 12 %, Rare blue 5–10 % / 5 %, Epic violet 10–15 % / 2 %, Legendary gold 15–25 % / 0.5 %. Value is uniform in the range, rounded to 0.1 %. Verified on 100 000 rolls: 80.3 / 12.1 / 5.0 / 2.05 / 0.51 %.

## Decisions and deviations
| Choice | Why |
|---|---|
| ~~One card per category per offer~~ **replaced 2026-10-16** (see next row) | Original reading of "always 3 categories". |
| Offer = 3 different kinds drawn uniformly from all 21, no per-category slots (`UpgradeSystem.RollOffer`); tier/value rolled per card as before; category stays only as tag/colour on the card | User wants any mix (3 of one category, 2+1, 1+1+1). Uniform per kind means categories are weighted by size (8/8/5). Nothing is ever "maxed" (cards stack without limit), so no exclusion needed. Saves untouched: `CardPick`/`cardLevels` format unchanged. |
| `UpgradeType` extended by appending; `Health` reused as Max HP, `Speed` as Max speed | Saved `cardLevels` are indexed by this enum, and the truck-armour/engine visual pieces key on these levels. |
| New `TruckState.cards` with tier + value per pick; `cardLevels` kept as counts | Rolled values need per-pick storage; visuals/mass still use counts. |
| Old saves: missing picks are turned into Common picks at the old fixed percent (`Cards.LegacyValue`) | Loaded trucks keep their strength. Checked with `SetCardLevels`. |
| Percent cards add up (Σ); Accuracy, Plating, Fuel efficiency multiply (Π(1−v)); Plating floor ×0.4 damage taken, Fuel floor ×0.3 burn; double shot / crit chance capped at 100 % | Stops stacking from reaching immunity / free fuel / certainty. Caps are untuned guesses. |
| Max speed card no longer scales the whole `Speed` stat. Horsepower = torque only; Max speed = gearing top + speed cap (so it also adds torque, as the old Speed card did); Transmission = shorter shift time | The three cards are separate in the request. `Drivetrain.Step` got optional `torqueScale` / `shiftScale`. |
| Regen: first card unlocks 0.5 HP / 30 s, later cards add their % to that rate (the first card's roll is not counted) | Literal reading, confirmed by the user. Very weak until high tiers: 20 Epic regen cards ≈ ×3.7. |
| Crit rolled per projectile (each shotgun pellet separately), base crit ×1.5, "Crit damage" multiplies that (1.5 × (1+Σ)) | Smoother results for pellets. |
| Double shot repeats the whole volley, free (no extra ammo) | Simple; ammo packs would otherwise drain twice. |
| Crit / double shot only for truck weapons, not base towers | Cards belong to the truck. |
| Extra cards added on request: Plating, Ram, Fuel efficiency | Defence had only Max HP + Regen. |
| The viewer is its own canvas (sort 20), C pauses the game (`PauseReason.Cards`); death screen opens it read-only from a snapshot taken before the truck is reset | Must draw above the pause menu; the truck is already reset when the death screen shows. |
| Level-up card stamp now says "НА ГРУЗОВИКЕ: n" (owned of this kind; was "УЖЕ: n", originally "УР. a → b") | Levels no longer map to one fixed value; user asked for clearer wording (2026-10-17). The stamp label is best-fit (18-30 pt, 300 px wide) so the longer text fits. |
| Card pieces no longer add truck mass (`TruckUpgradeVisuals.CardsAddMass = false`); the "+N кг" line is gone from card text | User: the mass debuff is bad. Pieces stay cosmetic; the flag restores the old behaviour. `MassAtLevel` is left in as unused helper. |
| New card `UpgradeType.XpGain` "Бонус к опыту" (Defence = the survival category), `+p% к получаемому опыту`, summed like other % cards, applied in `Experience.Add` with a carried fractional remainder | Small rolls (1-3 %) would otherwise round to nothing on 1-XP kills. |
| XP curve 5+4(L-1) -> 3+2(L-1) -> `round(2 + 0.7·(L-1)^1.3)` (min 2; fields `baseXp/growth/exponent`, scene values changed too) | Levelling felt too slow; user wanted faster first 20-30 levels. Costs old->new: L5 11->6, L10 21->14, L20 41->34, L30 61->58, L50 101->112; ~20 % fewer XP to reach L30, crossover ~L35. Untuned. |
| Level-up card header colour follows the category (`Cards.HeaderColor`: red / green / blue, darker than the body tint), drawn as a `Header` plate under the title text | The card sprite has a baked red header and the body tint multiplies the whole image, so headers stayed red. A plate over the baked header is the smallest fix (no new sprite per category); it loses the header's paper-noise texture. |
| Level-up banner uses two labels (heading top 58 %, hint bottom 42 %, each middle-centred) instead of one two-line label with a `<size>` tag | The single label sat off-centre (line box of the small second line plus `TextNudge`). Measured on a 1280x720 capture: gap above heading cap-line ≈ 33 px, below hint ≈ 38 px (zoomed 3x), roughly equal. |

- 2026-10-17: truck skill cards (11 kinds, offered only after the skill is bought) are added to the pool, see `Docs/Design/SKILLS.md`; they are not in the three category lists above.

### Card pool and the damage-bonus question (2026-10-17)
**Yes, a general damage-bonus card exists:** `UpgradeType.Damage`, titled **"Калибр"**, text "+p% к урону", Firepower, summed like other % cards and applied to every truck weapon's damage (`TruckStats.Damage` → `WeaponController`). No new card was needed; the title is just not the literal word "урон" (a rename is possible, left alone). Another session is extending it to special-ammo damage over time; not touched here.

| Category (header colour) | Always in pool | Skill cards (only after the skill is bought) |
|---|---|---|
| Firepower (red) | Дальнобойность (+% radius), Калибр (+% damage), Скорострельность, Поворотный механизм, Точность (−% spread), Двойной выстрел, Шанс крита, Урон крита | Шипы: перезарядка/урон/длительность, Гром: перезарядка/урон/радиус, Огонь: перезарядка/урон/радиус/длительность |
| Mobility (green) | Сцепление, Лошадиные силы, Трансмиссия, Макс. скорость, Ёмкость кузова, Биомагнит, Магнит опыта, Экономия топлива | Нитро: перезарядка/длительность |
| Defence (blue) | Прочность корпуса, Авторемонт, Бронеплиты, Таран, Бонус к опыту | Лёд: перезарядка/радиус/длительность |

## Known gaps
- New offer roll: simulated 20 000 offers of the same draw (21 kinds, 3 without replacement) in the Editor: 9.6 % all one category, 66.5 % 2+1, 23.9 % 1+1+1, 0 duplicates. `RollOffer` itself and the UI were not exercised in Play Mode; the offer UI already had no per-category logic. Defence (5 kinds) shows up less often than the others; no category balancing.
- XP bonus card, new XP curve and the mass removal compile but were not play-tested.
- Balance is untuned (especially Legendary 25 % stacking, Plating, Horsepower/Max speed interplay).
- No crit feedback (no number/colour/sound); crits are invisible except in kill speed.
- The garage stat view and `DebugOverlay` text for max speed read the `Speed` stat; only the HUD stats panel shows `TopSpeed` with cards.
- Max speed cards also raise the engine-torque curve (power²), so they accelerate too.
- The tier line on the level-up cards is small (20 px); the "■" markers in the viewer render as dashes in the Courier font.
- Not done: save/load round trip of new picks was not run (JsonUtility handles `[Serializable]` struct arrays, checked only in memory).
- No Blender assets: the new cards have no truck visuals.
- Card ideas not built: pierce chance, explosion radius, ammo-pack capacity, bio-drop bonus, thorns, overheal/shield, revive once, magnet pull speed, headlight range.

- Banner/header checked only at 1280x720 (UI scale 1) and with Common cards; other window sizes/UI scales and the skill-card (Fire/Thunder/Frost) headers were not looked at, but they use the same category lookup.
- Header plate is a flat colour; the baked red header's grain is hidden under it.

## Process notes
- No scene rebuild needed (UI is built at runtime). Reset cards via F1 → "Сбросить карточки"; the F1 menu has a tier selector for added cards.
- The test run used `NewGame()` and overwrote save slot 1 (see the work summary).

## Implementation log
- 2026-10-09: replaced flat +50% test bonuses with a common-tier table (2–5 %).
- 2026-10-10: XP bonus card, faster XP curve, card mass removed.
- 2026-10-11: XP curve changed to a power curve (see decisions); not compiled/play-tested.
- 2026-10-10: categories, 5 tiers with rolled values, one offer per category, 11 new kinds, viewer panel, death-screen list, debug tier selector; this doc rewritten.
- 2026-10-16: offer no longer one-per-category (`RollOffer`, free draw of 3 distinct kinds); removed `Roll(category)`.
- 2026-10-17: stamp wording "УЖЕ: n" -> "НА ГРУЗОВИКЕ: n" (`GameUI.ShowLevelUp`, `SovietUI.Card`); compiled, not seen on screen.
- 2026-10-17: category-coloured card headers, banner re-laid out as two centred labels, pool/damage-card answer added to this doc.
- 2026-10-17: ammo cards `BlastRadius` (Радиус взрыва) and `DotDuration` (Яд и огонь: длительность), Firepower, offered only when explosive / poison-or-fire slots are bought for some weapon; see AMMO_BELT.md.

- 2026-10-18: global XP gain x1.25 (`Experience.globalXpGainMultiplier`, applied in `Experience.Add`, the single entry point: orbs, start quest reward). Multiplies together with the XP-bonus card; level thresholds (`XpToNext`) unchanged. Debug "level up" also goes through `Add`, so it may overshoot by a fraction. Not play-tested.
