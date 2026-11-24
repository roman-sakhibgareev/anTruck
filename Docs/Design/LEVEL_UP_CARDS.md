# Level-up cards

**Status:** Built and compiled; level-up screen header colours and banner centring fixed and seen in Play Mode (2026-10-17); stats, panels and rolls checked in Play Mode via debug. 2026-10-22 rebalance (tiers, XP curve, merged orb magnet, skill damage from "Калибр") checked in Play Mode via eval. Not play-tested for feel or balance. 21 card kinds (19 offered) in 3 categories, 5 rarity tiers with rolled values, a card viewer (C / pause menu / death screen).

## Where the code is
- `Assets/Scripts/Game/Cards/CardDefs.cs` — `CardCategory`, `CardTier`, `CardPick`, static `Cards` (category lists, tier odds/ranges/colours, rolling, titles, description text).
- `Assets/Scripts/Game/TruckStats.cs` — `UpgradeType` enum (kinds are only appended), `ApplyPick`, `Picks`, migration, per-kind sums and aggregates (`CritChance`, `DoubleShotChance`, `RegenPerSecond`, `DamageTakenMultiplier`, `TorqueCardMult`, …).
- `Assets/Scripts/Game/UpgradeSystem.cs` — `RollOffer`: 3 different kinds drawn from all 21 (any category mix), each rolled for tier and value.
- `Assets/Scripts/Game/UI/CardsPanel.cs` — viewer; `GameUI.cs` (level-up cards, death button), `MenuUI.cs` (pause button, Help page).
- Effects: `Weapons/WeaponController.cs` (crit, double shot), `CarController.cs` + `Truck/Drivetrain.cs` (torque, top speed, shift speed), `TruckHealth.cs` (regen, plating), `AntManager.cs` (ram), `Truck/TruckFuel.cs` (fuel efficiency).
- Magazine capacity and reloads: `Weapons/WeaponController.Magazines.cs` (`CapacityCycle`, independent barrel/pod magazines, stable HUD capacities, garage capacity-range preview).
- Save: `TruckState.cards` (`CardPick[]`) next to the old `cardLevels` (per-kind counts).

## Cards

Death preserves earned level, XP, ordinary card picks (including their exact rolled values), and super-card choices. Equipment and carried biomass still follow the normal truck-loss rules. New games reset progression. Unclaimed super-card choices are queued again on respawn; consumed one-use charges are not replenished.
| Category (colour) | Kinds |
|---|---|
| Firepower (red) | Range, Damage, FireRate, TurnSpeed, Accuracy, Double shot, Crit chance, Crit damage |
| Mobility (green) | Grip, Horsepower, Transmission, Max speed, ~~Bio capacity~~ (disabled), Orb magnet ("Магнит сфер", was Bio magnet + XP magnet), Fuel efficiency |
| Defence (blue) | Max HP (old "Броня"), Regen, Plating (damage reduction), Ram, XP bonus |

Tiers (since 2026-10-28; value range, real drop chance, odds). The bonus is uniform in the range, rounded to 0.1 %. Rolls are sequential, rarest first (Legendary 0.03 %, Epic 0.6 %, Rare 1.5 %, Uncommon 3 % of what is left; no hit = Common), so the real chances are slightly lower than the roll chances. Cards rolled at night add +4 points to the value. Slot machine odds derive from the same table.

| Tier | Bonus | Night (+4) | Roll chance | Real chance | 1 out of |
|---|---|---|---|---|---|
| Common (white) | 1-3 % | 5-7 % | rest | 94.94 % | 1.05 |
| Uncommon (green) | 3-6 % | 7-10 % | 3 % | 2.94 % | 34 |
| Rare (blue) | 6-10 % | 10-14 % | 1.5 % | 1.49 % | 67 |
| Epic (violet) | 10-14 % | 14-18 % | 0.6 % | 0.60 % | 167 |
| Legendary (gold) | 14-25 % | 18-29 % | 0.03 % | 0.03 % | 3333 |

## Decisions and deviations
| Choice | Why |
|---|---|
| ~~One card per category per offer~~ **replaced 2026-10-16** (see next row) | Original reading of "always 3 categories". |
| Offer = 3 different kinds drawn uniformly from all 21, no per-category slots (`UpgradeSystem.RollOffer`); tier/value rolled per card as before; category stays only as tag/colour on the card | User wants any mix (3 of one category, 2+1, 1+1+1). Uniform per kind means categories are weighted by size (8/8/5). Nothing is ever "maxed" (cards stack without limit), so no exclusion needed. Saves untouched: `CardPick`/`cardLevels` format unchanged. |
| `UpgradeType` extended by appending; `Health` reused as Max HP, `Speed` as Max speed | Saved `cardLevels` are indexed by this enum, and the truck-armour/engine visual pieces key on these levels. |
| New `TruckState.cards` with tier + value per pick; `cardLevels` kept as counts | Rolled values need per-pick storage; visuals/mass still use counts. |
| Old saves: missing picks are turned into Common picks at the old fixed percent (`Cards.LegacyValue`) | Loaded trucks keep their strength. Checked with `SetCardLevels`. |
| Percent cards add up (Σ); Accuracy, Plating, Fuel efficiency multiply (Π(1−v)); Plating floor ×0.4 damage taken, Fuel floor ×0.3 burn; double shot capped at 100 %, crit chance capped at 300 % (3 crit levels) | Stops stacking from reaching immunity / free fuel / certainty. Caps are untuned guesses. |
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
| 2026-10-22: `UpgradeType.BioCapacity` ("Ёмкость кузова") is in `Cards.Disabled`: never offered (level-up pool, slot machine), id and old picks kept | Cargo limit was removed (commit 601230d), the card did nothing. Remove it from `Disabled` to bring it back. |
| 2026-10-22: Bio magnet + XP magnet merged into one card `BioRadius` "Магнит сфер" (radius of bio and XP orbs). `XpRadius` removed from the Mobility list; `TruckStats.MigrateCards` rewrites old `XpRadius` picks/levels into `BioRadius` (same value) | Two near-identical cards. Radius formula lives in one place: `TruckStats.OrbPickupRadiusMultiplier` = cards (`1+Σ BioRadius`) × garage magnet (`OrbRadiusGarageMultiplier`, set by `TruckLoadout`), read by `BiomassSystem.FindCollector`. The XP-magnet truck pieces (antenna, dish) now show at orb-magnet levels 3 and 5. |
| 2026-10-22: skill damage follows the weapon damage card: caltrops, thunder and fire nova use `TruckStats.SkillDamageFactor` = 1 + Σ Damage (+ Σ of the old skill-damage card, so old picks still count). `CaltropsDamage/ThunderDamage/FireDamage` no longer offered (`SkillInfo.Cards`), ids kept, titles marked "(старая)" in descriptions | User request: one damage card for weapons and skills. Calibre text now says "(оружие и умения)". |
| 2026-10-22: Regen card text shows the real rate ("0,50 HP за 30 с → 0,63 HP за 30 с" on the offer, current rate in the viewer) via `Cards.RegenRate` / `TruckStats.RegenPerSecondWith` | User reported regen stuck at 0.5 HP/30 s whatever the rarity. Stacking already worked (`RegenPerSecond` = base × (1 + Σ − first roll)); both the offer and the viewer printed the hard-coded "0,5 HP за 30 с", and the gains are small (+25 % legendary = +0.125 HP/30 s), so it looked broken. Mechanics unchanged. |
| 2026-10-22: XP curve gaps 25 % shorter: `round(2 + 0.75·0.7·(L-1)^1.3)` via new field `Experience.gapScale = 0.75` (scales only the growing part, level 1 still needs 2) | The scene serializes `growth: 0.7`, so a new field with a code default avoids a scene edit. Costs old->new: L10 14->11, L20 34->26, L30 58->44, L50 ~112->85. |
| Level-up card header colour follows the category (`Cards.HeaderColor`: red / green / blue, darker than the body tint), drawn as a `Header` plate under the title text | The card sprite has a baked red header and the body tint multiplies the whole image, so headers stayed red. A plate over the baked header is the smallest fix (no new sprite per category); it loses the header's paper-noise texture. |
| Level-up banner uses two labels (heading top 58 %, hint bottom 42 %, each middle-centred) instead of one two-line label with a `<size>` tag | The single label sat off-centre (line box of the small second line plus `TextNudge`). Measured on a 1280x720 capture: gap above heading cap-line ≈ 33 px, below hint ≈ 38 px (zoomed 3x), roughly equal. |

- 2026-10-17: truck skill cards (11 kinds, offered only after the skill is bought) are added to the pool, see `Docs/Design/SKILLS.md`; they are not in the three category lists above.

### Card pool and the damage-bonus question (2026-10-17)
**Yes, a general damage-bonus card exists:** `UpgradeType.Damage`, titled **"Калибр"**, text "+p% к урону", Firepower, summed like other % cards and applied to every truck weapon's damage (`TruckStats.Damage` → `WeaponController`). No new card was needed; the title is just not the literal word "урон" (a rename is possible, left alone). Another session is extending it to special-ammo damage over time; not touched here.

| Category (header colour) | Always in pool | Skill cards (only after the skill is bought) |
|---|---|---|
| Firepower (red) | Дальнобойность (+% radius), Калибр (+% damage, weapons and skills), Скорострельность, Поворотный механизм, Точность (−% spread), Двойной выстрел, Шанс крита, Урон крита | Шипы: перезарядка/длительность, Гром: перезарядка/радиус, Огонь: перезарядка/радиус/длительность (skill damage cards removed 2026-10-22) |
| Mobility (green) | Сцепление, Лошадиные силы, Трансмиссия, Макс. скорость, Магнит сфер (was Биомагнит + Магнит опыта), Экономия топлива; Ёмкость кузова disabled | Нитро: перезарядка/длительность |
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
- Caltrops bleed DoT (`AntManager` bleed tick, `SkillInfo.BleedDps`) is not scaled by the damage card; only the caltrops contact damage, thunder and fire nova are. Ammo DoT already uses `ShooterDamageScale`.
- Auto-repair balance feel after the 2026-11-16 fixed-HP rebalance is not play-tested.

## Process notes
- No scene rebuild needed (UI is built at runtime). Reset cards via F1 → "Сбросить карточки"; the F1 menu has a tier selector for added cards.
- The test run used `NewGame()` and overwrote save slot 1 (see the work summary).

## Implementation log
- 2026-11-15: More Choice adds the fourth level-55 option (25% cheaper slot-machine spins); choosing it preserves the level-25 reward and claims level 55. Other players see the three new cards.
- 2026-11-15: Replaced new level-55 special offers with Last Convoy / Scrap Armour / False Convoy; level 25 unchanged. Separate pending flags handle crossing both milestones together; unclaimed offers survive loading. Legacy repeated More Choice now has a visible fifth option and key 5. See SUPA_CARDS_55.md.
- 2026-10-09: replaced flat +50% test bonuses with a common-tier table (2–5 %).
- 2026-10-10: XP bonus card, faster XP curve, card mass removed.
- 2026-10-11: XP curve changed to a power curve (see decisions); not compiled/play-tested.
- 2026-10-10: categories, 5 tiers with rolled values, one offer per category, 11 new kinds, viewer panel, death-screen list, debug tier selector; this doc rewritten.
- 2026-10-16: offer no longer one-per-category (`RollOffer`, free draw of 3 distinct kinds); removed `Roll(category)`.
- 2026-10-17: stamp wording "УЖЕ: n" -> "НА ГРУЗОВИКЕ: n" (`GameUI.ShowLevelUp`, `SovietUI.Card`); compiled, not seen on screen.
- 2026-10-17: category-coloured card headers, banner re-laid out as two centred labels, pool/damage-card answer added to this doc.
- 2026-10-17: ammo cards `BlastRadius` (Радиус взрыва) and `DotDuration` (Яд и огонь: длительность), Firepower, offered only when explosive / poison-or-fire slots are bought for some weapon; see AMMO_BELT.md.

- 2026-10-18: global XP gain x1.25 (`Experience.globalXpGainMultiplier`, applied in `Experience.Add`, the single entry point: orbs, start quest reward). Multiplies together with the XP-bonus card; level thresholds (`XpToNext`) unchanged. Debug "level up" also goes through `Add`, so it may overshoot by a fraction. Not play-tested.
- 2026-10-22: tiers 3-6/6-10/10-15/15-20/20-30 % at 69.8/20/8/2/0.2 %; XP gaps x0.75 (`Experience.gapScale`); Bio capacity disabled (`Cards.Disabled`); bio+XP magnet merged into "Магнит сфер" with save migration; skill damage from "Калибр", skill damage cards out of the pool; regen text shows the real rate. Compiled; checked in Play Mode on the test polygon via eval (odds, ranges, pool, migration, regen 0.50 -> 0.65 HP/30 s after 3 cards, thunder 110 with +10 % Калибр, XP costs). Not play-tested for feel.
- 2026-10-22: card-driven truck/gun attachments (`TruckUpgradeVisuals.Catalog` pieces) switched off via `CardPiecesEnabled = false`; models/catalog stay, nothing was saved for them so old saves load clean. Barrel growth and muzzle-flash growth with Damage are also off (`BarrelGrowthEnabled = false`); muzzles stay at the stock barrel tip.

- 2026-10-28: slower levelling. `Experience.XpToNext` = old curve x (2 + 0.06 x (level-1)) (x2 at level 1, ~x3.7 at level 30); constants in code, not serialized, so old scenes pick them up. New card `Luck` (`UpgradeType.Luck`, appended; Defence list; value 3-30% like the others): every tier above Common is x(1 + 2 x luck) likelier (`Cards.LuckFactor`, non-Common total capped at 95%), applied to level-up offers (`UpgradeSystem.RollOffer`) and the slot machine (`RollTierRigged`). Not yet checked in Play Mode.

- 2026-10-28: tier odds are now sequential rolls, rarest first: Legendary 0.2%, Epic 1.5%, Rare 5%, Uncommon 10%, else Common (real odds 0.2 / 1.5 / 4.96 / 9.8 / 83.5%; was 0.2 / 2 / 8 / 20 / 69.8). Luck and the slot machine divisor scale each roll (cap 95%). Cards rolled at night (`NightMods.Factor > 0.5`) get +4 percentage points on their value (`Cards.NightBonus`, added after the tier range roll). Slot machine odds display includes Luck.

- 2026-10-28: night cards are marked: `CardPick.night` (saved; false for old saves), set in `Cards.Roll` via `Cards.IsNightRoll`. Level-up panel: blue-tinted paper, frame always on (pale blue for Common), "НОЧНАЯ ·" prefix in the label. Cards panel: a blue "+" after the tier square. The slot machine result text is not marked. Not yet checked in Play Mode.

- 2026-10-28: tiers retuned to 1-3/3-6/6-10/10-14/14-25 % with roll chances Legendary 0.03 %, Epic 0.6 %, Rare 1.5 %, Uncommon 3 % (real 0.03 / 0.60 / 1.49 / 2.94 / 94.94 %). Correction: the previous entry's real odds (4.96 / 9.8 / 83.5 %) were wrong; the old sequential rolls really gave 0.2 / 1.50 / 4.92 / 9.34 / 84.05 %. Not compiled/play-tested.- 2026-10-28: DoubleShot card removed from the Firepower pool (enum id kept for old saves, now inert); volley loop and TruckStats.DoubleShotChance removed.
- 2026-10-28: night card bonus +4 -> +2 points (Cards.NightBonus). Hopper attack leaps scatter (HopperAimError 0.1 of range). Ants chasing a moving truck keep running speed inside 2x reach (was walk, so fast ants trailed behind and never bit).

- 2026-10-28: new Firepower card "Быстрая перезарядка" (UpgradeType.ReloadSpeed, +% reload speed, same tier ranges as the others); reload time = weapon.reloadTime / TruckStats.ReloadSpeed.
- 2026-10-30: new Firepower card "Ёмкость боекомплекта" (UpgradeType.AmmoCapacity, +% magazine size, standard tier ranges). Every truck weapon has a magazine (`WeaponDefinition.magazine`: minigun 300, HMG 100, 20 mm 80, howitzers 5-8, RPG/ATGM 1-2...; only base tower guns have 0); offered while one is installed (`TruckWeapons.HasMagazineWeapon`, listed in `Cards.SkillFirepower`). Originally rounded base x TruckStats.MagazineFactor; superseded by fractional per-magazine carry on 2026-11-15 below. Rocket weapons: extra rounds fire from the already-empty tubes. Correction: the first version of this entry (and the card text) said only rocket weapons have magazines; wrong. Compiled, not play-tested.
- 2026-10-30: auto-pick by category. Three toggles on the level-up panel ("автовыбор · <category>", one per Firepower/Mobility/Defence) stored as a bit mask in PlayerPrefs `cards.autoPick` (`GameSettings.CardAutoPickMask`). For each pending level, `UpgradeSystem.ShowNext` rolls the offer; if a card of an enabled category is offered, it applies it at once (`AutoPickIndex`: highest tier, then night, then value) with a toast, and only opens the panel when nothing matches. Turning a toggle on while the panel is open picks right away. Compiled, not play-tested.
- 2026-11-01: "Таран" (Ram) card no longer offered (`Cards.Disabled`), replaced by the garage dozer (DOZER.md); old picks still count.
- 2026-11-04: 3 crit levels. Crit chance Σ is capped at 300 %: 0-100 % rolls x1.5; above 100 % every hit crits x1.5 and the extra fraction rolls x2; above 200 % every hit crits x2 and the extra rolls x2.5. "Crit damage" cards still multiply the level base. `TruckStats.RollCrit`, used by `WeaponController`. Compiled offline only, not play-tested.
- 2026-11-04: "Трансмиссия" (shift speed) card no longer offered (`Cards.Disabled`); old picks still count.
- 2026-11-04: Regen (repair on the go) rebalanced: base 1% max HP per 20 s (was 0.5 HP per 30 s flat), card rolls count x5 (Common +5-15% of base, Legendary +70-125%). Compiled offline, not play-tested; director not retuned.
- 2026-11-07: the max-speed card (`UpgradeType.Speed`) is no longer offered (added to `Cards.Disabled`: not in level-up offers or the slot machine); cards already owned still count.
- 2026-11-08: card rebrand. Big headline number + caption (`GameUI.CardBody`); bottom line shows the *current* total ("Сейчас: +X% / Взято: n"), no more "НА ГРУЗОВИКЕ/СТАНЕТ" projection; stamp is plain dark text, no red/rotation. Crit chance card text is just "+X% к шансу крита" (no x2/x2.5 explanation). Compiled only, not seen in game.
- 2026-11-09: UiAudit pass: card body/key/stamp/banner/auto-pick sizes snapped to SovietUI.Size steps; open: card titles best-fit unevenness and one long title at UI size 0.6.

- 2026-11-12: Guaranteed tier floor by level (15 uncommon, 30 rare, 50 epic, 100 legendary) in UpgradeSystem.GuaranteedTier; new card PlateDurability (armor plate hits, needs armor upgrade).
- 2026-11-12: the tier floor is a one-time guarantee: the first offer after reaching level 15/30/50/100 gets that tier (`UpgradeSystem.TakeMilestoneFloor`), later offers roll normally. Was wrongly applied to every offer from that level on.

- 2026-11-15: Crit-damage cards require positive crit chance in the shared offer pool. Rarity odds, Luck/XP stacking and Regen preserved; damage skills gain extra level scaling. See ENDGAME_BALANCE.md.
- 2026-11-15: AmmoCapacity now scales each original barrel/pod magazine independently. Floor the exact capacity on each refill and carry the fraction to later refills (RPG +50% alternates 1/2, +150% alternates 2/3; S-13 +63% averages 8.15 per pod). Gun barrels now use the same independent magazine/reload path as pods. No change to stored card values or save schema; magazine carry is transient like loaded ammo and resets when a controller is rebuilt. Current magazines keep their capacity until refilled. Garage shows the possible range per barrel/pod; HUD shows actual rolled capacity. Compiled; focused preview-scene checks passed for averages, per-pod independence, query stability, manual reloads, card changes and reinitialization; isolated muted Play Mode confirmed S-13 x4 = 4x8 initially and range 8-9 x4. UiAudit at 0.6/0.8/1.2: garage 110 findings before/after (no additions), HUD 88 existing findings. Sustained firing/balance feel remains unverified.

- 2026-11-16: Auto-repair now heals a fixed 2 HP per 20 s on trucks and each surviving trailer; maximum HP no longer multiplies healing. The first card unlocks this rate and subsequent rolls retain x5 scaling. Offers/viewer show absolute HP. Saved picks and ids are unchanged. This supersedes the 2026-11-04 percentage rate and the prior endgame pass's Regen-preservation decision; balance feel remains unverified.

- Verification 2026-11-16: Editor compilation passed. Fresh isolated muted Play Mode verified 0.1 to 0.225 HP/s stacking, independence from +200% max HP and actual flat healing. Offer/viewer UiAudit at all scales added no findings (82/130 existing findings). Balance feel remains unverified.
