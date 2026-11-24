# Combat and endgame balance

**Status:** Implemented 2026-11-15; Editor compilation, isolated stat/asset checks, muted polygon skill checks and UI text comparisons passed. Long-run economy and combat feel remain unverified.

## Where the code is

- `Ants/Evolution.cs`, `GameManager.OnAntKilled`: separate XP and biomass evolution rewards.
- `Assets/Prototype/Ants/Role_*.asset`, `Editor/AntAssetBuilder.cs`: enemy payouts and creation defaults.
- `Skills/SkillInfo.cs`, `Skills/TruckSkills.cs`, `TruckStats.SkillDamageFactor`, `AntManager.UpdateStatus`: damage skills and scaling bleed.
- `Ants/AnthillSystem.Director.cs`, `TruckStats.ExpectedCritMultiplier`: rating of crit, reload and magazine cards; coax damage scaling.
- `Assets/Prototype/Weapons/*.asset`, `Assets/Prototype/Parts/weapon_howitzer*.asset`, `Editor/PrototypeSceneBuilder.cs`: consistent family damage/range and howitzer prices.
- `UpgradeSystem.Pool`: crit-damage cards require positive crit chance.
- `Tools/BalanceTuning.cs`: scoped asset migration and repeatable stat, asset and polygon checks.

## Decisions and deviations

| Decision | Reason |
|---|---|
| White remains the near-impossible endgame for a fully equipped truck: HP x9, damage x5.5, speed x1.65; thresholds unchanged | User clarified the intended difficulty. Low biomass per HP is not sufficient evidence to lower enemy stats. |
| Biomass evolution multiplier stays 1/1.1/1.2/1.25/1.3/1.5/1.8; XP becomes 1/1.1/1.25/1.5/1.8/2.4/3.2 | XP, levels and cards provide continued growth after the store is exhausted. Values are applied before existing reward rounding and global/XP-card bonuses. |
| Keep +0.7% damage/HP per level, XP curve, rarity odds, Luck/XP stacking and Regen unchanged | Preserve the existing build investment and luck-driven endgame. XP/Luck have no hard maximum; their percentage sums are additive. |
| Strong-enemy base XP/bio: Soldier 6/4, Leafcutter 6/4, Burrower 5/3, Shield 7/5, Brute 80/50, Titan 140/85, Horror 220/130 | Reduce the weak-ant farming advantage and correct Horror paying less than Titan. These are raw role values, before economy/evolution multipliers. |
| Thunder 100 -> 220 damage, 240 -> 90 s; Fire Nova 6 -> 36 DPS for 5 s, 150 -> 60 s; caltrops 8 -> 20 DPS and bleed 5 -> 8 DPS, 120 -> 60 s | Give bought damage skills useful impact and a practical casting frequency. Prices and control durations stay unchanged. |
| Damage skills multiply their existing damage-card/level factor by 1 + 0.01 x (level - 1); bleed uses the same caltrop factor | Sustained skill growth without enemy-max-HP damage or weapon-tier coupling. Level 100, no damage cards: factor 1.693 x 1.99 = 3.369. |
| Howitzer incremental prices: 122 mm 2500/2750/5750; 152 mm 4000/4400/9200 | Updated 2026-11-16: x2/x4 cumulative costs follow 2.1x/4.4x base, rounded to 25; ammo/optics follow root prices. |
| Barrel variants share the tuned root's damage, range, per-unit rate, pellets, falloff and reload | Updated 2026-11-16: total magazine and firing rate scale with FiringUnitCount; shared reloads give exact theoretical tier ratios. Weight, spread and turning penalties remain. See WEAPON_FIRE_RATES.md. |
| Crit damage enters both level-up and slot-machine pools only after crit chance is positive | Avoid a card with zero immediate effect on a new build. Saved cards still work. |
| Rating includes analytic crit expectation, magazine capacity and reload-speed cards; coax damage/crit scale like the live weapon | Make adaptive pressure and boss HP estimates reflect these investments. No pressure thresholds retuned. |

## Known gaps

- This is a first tuning pass, not proof of a balanced full run. Measure level cadence, net income and skill use through green/red/white progression.
- The Director still uses estimated crowd/handling factors. Boss HP still shares that estimate; a separate single-target boss metric is future work.
- Weapon output uses a shared-magazine reload cycle; practical accuracy, overkill and crowd damage still need combat measurements.
- Fire Nova uses the shared fire status: ammunition can add stacks/refresh it. This synergy needs longer play observation.
- UI audit retains existing layout findings (150 per selected damage-skill screen across scales in the comparison run). Replacing new text with the old descriptions/cooldown labels produced the same findings; this pass added none. Garage skill cooldown labels now show fractional minutes accurately.
- Regeneration's first card still unlocks a fixed base rate irrespective of rarity; subsequent cards retain their existing fivefold roll scaling. No Regen nerf.
- Existing saves retain earned XP, cards and current cooldowns; new rewards apply to future kills. No save version/IDs changed, and no refund/repricing of owned items.

## Process notes

Source/asset audit identified unreliable historical docs and test-heavy session logs. Use current assets as the tuning source. The previous assessment's recommendation to soften white enemies is superseded by the user's endgame intent. Apply assets with `BalanceTuning.Apply` rather than rebuilding the scene. Save only scoped assets and preserve unrelated changes.

Progression example with the current default XP curve/economy, no streak, all orbs collected: level 100 needs 1654 XP. A white regular soldier drops round(6 x 3.2 x 2) = 38 XP, then Experience applies x1.25 and the XP-card multiplier. That is about 35 kills with no XP cards or 18 kills with +100% XP. At level 200 the corresponding counts are 151 and 76. Passive weapon/HP growth remains additive +0.7 percentage points per level, so its relative benefit decreases as accumulated bonuses grow. Luck changes rarity chances, not guaranteed outcomes; milestone floors remain unchanged.

## Implementation log

- 2026-11-15: Implemented this pass; Editor compiled with no errors and incremental console check was clean. Verified seven role payouts, six prices, 87 gun definitions, unchanged white combat stats, level scaling, eight Monte Carlo crit distributions, conditional card pool, unchanged Regen/XP/Luck stacking and card/level JSON roundtrip.
- 2026-11-15: Muted/input-isolated polygon checks passed for live Thunder damage, Nova burn and scaling bleed; crit/reload/magazine cards raised Director DPS 22.5 -> 28.1 -> 31.1 -> 33.4. Frames advanced. All three changed skill screens matched their old-text UI-audit baselines at every scale. Stopped Play Mode, restored and SHA256-verified nine save-related files and seven preference keys, removed temporary backups, and restored input/audio. No release build or full survival playtest.
