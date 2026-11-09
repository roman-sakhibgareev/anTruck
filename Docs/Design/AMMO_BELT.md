# Ammo belt (replaces ammo packs and the Q selector)

**Status:** built, compiles, checked in Play Mode through debug calls (belt order, buying, limits, migration, death rule, DoT scale) and by capture (garage belt editor, HUD pips). Not played through with real ants; prices and balance are first guesses. Supersedes the pack/selector parts of `AMMO_PACKS.md` (kinds, numbers and the free piercing shot there still hold).

## What it does
- Every weapon mount has an **ammo belt of 4 slots** (`AmmoInfo.BeltSlots`). All slots start as **standard** (infinite, no effect).
- A special kind (explosive, piercing, poison, fire, electric, frozen) is **bought for a weapon type**: the player buys **belt slots** of that kind, 0..4 per kind, **`AmmoInfo.Price(kind)` per slot (fixed: the 1st and the 4th slot cost the same)**. A belt can hold up to as many slots of a kind as were bought for that weapon type.
- Mixing is free: after buying, the player picks per slot (click cycles through Standard and the bought kinds, right click goes back). 2 frozen + 2 fire = half the shots frozen, half fire. 1 special slot = 1 shot in 4.
- **Firing:** one belt slot per trigger pull, in order 1..4, then around. A shotgun's 8 pellets, both barrels of a twin and a double-shot volley are one pull, so they share one slot. Each mount has its own cursor (not saved; a fresh load starts at slot 1). The kind goes into `ProjectileSystem.Fire(..., ammo, ...)` unchanged, so the per-projectile field `ammo` is as before.
- **No rounds are counted any more.** A bought slot is infinite; no packs, no refill, no "out of ammo" fallback. The old 250-round packs are gone.
- **Refusals stay** (`WeaponDefinition.ammoBlockMask`, NEW_GUNS.md): heavy guns do not offer explosive / piercing in the garage and a stored refused kind fires as standard.
- Towers still fire standard only.
- HUD (top right, under the stats plate): per weapon that has a special slot, four pips in the kind's colour (grey = standard); the slot that fires next is the big one. Hidden while every belt is plain. No text, no tip line.
- Garage place **«Боеприпасы»**: belt editor at the top of the option panel (◄ ► switches the mount, four slot buttons, hover shows the kind in the details), below it the kinds the weapon accepts with price per slot and slots bought, buy button «Купить слот n/4 — X био» (a bought slot is put on the first plain slot of the belt right away; the kind stays selected so the next slot can be bought at once). Clicking a mount label on the truck while this place is open selects that mount's belt. 0.2x garage time does not affect it (UI only).
- The Q / Shift+Q / X keys no longer change ammo (Tab is still the target switch). Help page (`MenuUI.HelpCombat`) updated.

## Where the code is
- `Weapons/AmmoType.cs`: kinds, `AmmoInfo` (`BeltSlots`, `Price` = per slot, numbers, names).
- `Truck/TruckAmmo.cs`: ownership (`Key`, `OwnedSlots`, `Owns`, `GrantSlot`), belt (`Stored`, `Effective`, `CanSet`, `SetSlot`, `NextKind`, `CycleSlot`), firing (`Resolve`, `NextSlot`), migration (`MigrateIfNeeded`), death (`OnDeath`), card hooks (`DotDurationMultiplier`, `ExplosionRadiusMultiplier`), bed model look (`DisplayType`).
- `Core/GameState.cs` `TruckState`: `ammoBeltVersion`, `ammoBelt` (mount*4+slot), `ammoOwnKeys` / `ammoOwnPacked` (3 bits per kind). Old `ammoPackType/Rounds` are read once by the migration.
- `Core/WorldActions.cs`: `TryBuyAmmoSlot` (pays), `TrySetBeltSlot` (free). `GameManager`: `RestoreTruck` migrates, `OnTruckDied` calls `Ammo.OnDeath`.
- `Weapons/WeaponController.cs` `Fire`: unchanged call `truck.Ammo.Resolve(mountIndex, weapon)`.
- `UI/GarageView.cs` (belt panel, `BuyAmmoSlot`, `CycleBeltSlot`, hotspots), `GameUI.cs` `UpdateAmmo` (pips), `UI/MenuUI.cs` help text.
- `AntManager.ApplyStatus` / `UpdateStatus`: DoT scale (below). Debug: F1 «Патроны: все типы в ленты» (`DebugOptions.GiveAmmoBelts`), `DebugBeltShots`; overlay shows the belt per mount.

## Decisions and deviations
| Decision | Why |
|---|---|
| Ownership per **weapon type** (`TruckAmmo.Key`: a twin uses its single's id), not per mount or per installed copy | The spec says "per weapon / caliber"; two SPAS share what was bought, a twin keeps what the single had, moving a gun to another mount keeps it |
| The thing bought is a **slot licence**: kind K, n of 4, price `AmmoInfo.Price(K)` each, no separate unlock fee | Matches "price is fixed per slot, same for all slots; 2 frozen slots = 2 slot prices". Prices = the old per-pack prices (explosive 40, electric 40, poison 35, fire 35, piercing 25, frozen 20). A belt of 4 fire slots costs 140 |
| The licence caps slots **per belt**, not across mounts | Two SPAS can each carry the one bought fire slot. Simple, no pool bookkeeping; generous for multi-gun trucks |
| Rounds are **not counted** (bought slot = infinite) | The spec makes the belt the limiter; counting 250-round packs on top would need a per-weapon pool and a refill rule. The pack refill / fallback / toasts were removed with it. If a limit is wanted later, add a per-kind pool in `TruckAmmo.Resolve` |
| Belt is stored per **mount index**, ownership per type; a stored kind the current gun refuses/has not bought **fires as standard but is kept** (`Effective` vs `Stored`) | Swapping weapons in the garage must not wipe belts mid-restore (mounts are filled one by one during load) and the preview installs weapons temporarily |
| Garage buy puts the new slot on the first plain slot | Fewer clicks; any slot can be changed after (free) |
| Bed ammo-pack models stay, but only as a look: one model per special kind in use (up to 4); the "ammo" payload weight stays per model | Keeps the Blender models in use; no hotspot/preview any more (`Place.Ammo` hotspots removed) |
| `infiniteAmmo` debug flag kept as an obsolete field | `DebugPresets` still serialises it |
| Death: installed guns are lost; bought slots survive **only for weapon types still owned in storage** (single or its twin), belts reset to standard | Follows GARAGE_WEAPONS.md: ammo belongs to the gun type, lost with the last copy. The default 12.7 mm is re-owned for free after death but its slots are gone if it was the installed copy |
| Migration: each old pack kind becomes bought slots (one per pack, max 4) for the weapons on the mounts that accept it, belts filled in pack order; nothing refunded | Keeps what the player had. Per-mount old selection (`PlayerPrefs ammo.mountN`) is ignored |
| DoT scale (see below) | Item 6 of the request |

## Damage over time and the damage multiplier
- `AntManager.ApplyStatus` now takes the shooter's damage factor **when the stack is applied**: `truck.Stats.AmmoDamageFactor` = 1 + Damage cards + level bonus (the same for every gun; part modifiers no longer count, 2026-11-08). Stored per ant as `poisonScale` / `fireScale` (the highest applied while the effect lasts; reset when it wears off). `UpdateStatus` multiplies the poison/fire DPS by it. Fire nova (another session) already used `fireScale`; ammo raises the same field.
- The difficulty bonus ("very easy" +20%) was already applied to every tick because `Damage()` multiplies by `Difficulty.PlayerDamage(dotSource)`; the electric arc damage and bleed also go through `Damage()`. Bleed from the skill stays unscaled by cards (separate).
- Crit is not part of the factor (crits are rolled per projectile).
- Checked by eval: +100% damage modifier -> `poisonScale` 2.0, `fireScale` 2.0 (base 1.0).

## Level-up cards (2026-10-17)
- `UpgradeType.BlastRadius` "Радиус взрыва" (+p% к радиусу взрыва фугасных патронов) and `UpgradeType.DotDuration` "Яд и огонь: длительность" (+p% ко времени действия яда и огня патронов), Firepower category, normal tiers; appended to the enum (saves safe), listed in `Cards.SkillFirepower` so the C viewer and `CategoryOf` find them.
- Conditional in `UpgradeSystem.Pool`: Blast only if explosive slots are bought for any weapon type (`TruckAmmo.OwnsAny`; there is no "explosive by default" weapon), DoT only if poison or fire is bought. Not rolled otherwise; picked cards stay if the ammo is later lost on death.
- Wiring: `TruckAmmo.ExplosionRadiusMultiplier = 1 + CardSum(BlastRadius)` read in `ProjectileSystem.Fire` (explosive ammo splash only, weapon's own splash unchanged); `DotDurationMultiplier = 1 + CardSum(DotDuration)` read in `AntManager.ApplyStatus` for poison/fire seconds (frost slow is NOT scaled; fire nova and skill bleed keep their own skill cards).
- Checked on the test polygon: pool without/with explosive and poison bought, +10% blast -> splash 2.2 (base 2), +20% DoT -> poison 6 s (base 5). Not seen in a real level-up offer.

## Hooks for the next cards (now used)
- `TruckAmmo.Owns(part, kind)`, `OwnsOnMount(mount, kind)`, `InUse(kind)` (kind is on an effective belt).
- `TruckAmmo.DotDurationMultiplier` (read by `ApplyStatus` for poison/fire/frost seconds) and `ExplosionRadiusMultiplier` (wired in `ProjectileSystem.Fire`).

## Known gaps
- **Not balanced.** Prices per slot, infinite rounds and DoT scaling were not tuned; 4 slots of any kind give 100% special shots for 80-160 bio.
- Not tested with real combat or with twins/several mounts/trailer mounts in the garage UI (only mount 0 by capture; belts are stored for 8 mounts).
- Garage click-by-mouse path was exercised through reflection calls of the same methods (`Select`, `Preview`, `Buy`, `CycleBeltSlot`), not with a real pointer; right click uses `Mouse.rightButton` over the slot rect, untested.
- Slot name of the longest kind ("Замораживающие") is tight in a belt button (font 15).
- Belt cursor is not saved: after loading, every belt starts at slot 1.
- Migration was tested by faking an old state in memory and a JSON round trip of `TruckState`, not with a real old save file.
- Weapons on a mount that is removed by a platform change keep their stored belt in the state (harmless).
- `AmmoVfx` (other session) threw a NullReferenceException once at line 166 while I forced shots through reflection with the truck at the base; not touched, probably a test artefact, tell that session.

## Process notes
- No scene rebuild is needed. New `TruckState` fields are optional in old saves.
- `AmmoPackVisuals`, `PropModelPostprocessor` and the Blender request #9 are unchanged (the models are still used, see AMMO_PACKS.md).
- Shared files with other sessions' uncommitted edits (`AntManager.cs`, `GameUI.cs`, `MenuUI.cs`, `DebugOverlay.cs`) were committed hunk by hunk: only the belt changes.

## Implementation log
- 2026-10-17: belt built end to end (data, firing, garage editor, HUD, Help, migration, death rule, DoT scale), doc written. Tests: 8 shots with belt [frozen, fire, std, std] gave Frozen,Fire,Standard,Standard x2; [frozen, fire, frozen, std] on real projectiles via `WeaponController.Fire`; buying/limit/refusal checks; migration and death rule; garage and HUD captures.
- 2026-10-17: all special-ammo slot prices x4 (single source `AmmoInfo.Price`, per belt slot; there is no separate unlock fee and no pack price any more). Old -> new: explosive 40 -> 160, piercing 25 -> 100, poison 35 -> 140, fire 35 -> 140, electric 40 -> 160, frozen 20 -> 80. A full belt of one kind: 4 x price (640 for explosive/electric). Standard stays free. The numbers quoted in the decisions table above are the old values. Checked by reading `AmmoInfo.Price` in the Editor (no Play Mode needed).
- 2026-11-04: anthills burn. Fire ammo (hit or shell blast), the fire nova skill and burning ground ignite a hill (AnthillSystem.Burn.cs): 25 damage/s for 8 s after the last ignition (AmmoInfo.HillBurnDps/HillBurnSeconds), flames and smoke over the dome. Not saved. Compiled offline, not play-tested; numbers are a first guess.

- 2026-11-04: burning hills now burn like ants: each ignition adds a stack (max 3), 6 dps per stack, 3 s refreshed (was flat 25 dps for 8 s). `AmmoInfo.HillBurnDps` removed.
- 2026-11-08: poison/fire base DPS 3/6 -> 2/4 per stack (1.5x lower; also lowers Fire Nova and burning hills, which use `FireDps`). DoT factor is now `AmmoDamageFactor` (Damage cards + level bonus), not the mount-0 weapon ratio. Compiled offline, not play-tested; the director's rating uses these constants, so re-check it.
- 2026-11-08: ammo rework. Explosive (plain guns): full bullet damage to the target + a burst of 20% of it (x0.35 more per shotgun pellet) in 2 m; guns with their own splash unchanged; hills still take the full hit. Electric: the hit ant takes the round as ELECTRIC damage (blue number), then a real chain jumps to the nearest unhit ant (3 jumps, radius 5 m), each jump 50% of the previous (was: 3 arcs of 50% from the first target only, nothing on a lone target). Poison/fire DoT per stack = flat base (2 / 4 dps) + a share of the applying hit's damage per second (`AmmoInfo.PoisonWeaponShare` 0.12, `FireWeaponShare` 0.25; hit = base weapon damage + all bonuses, after falloff; max of the stacks kept). Max 3 stacks caps it, so a big caliber cannot run away. A first try (level-only scaling, `DotDamageFactor`) was dropped the same day. First DoT tick lands on the next frame for both (the code path was already identical; fire only looked faster because of its flames). Frozen: ice-shard burst + frost motes while slowed (`AmmoVfx.Chill`). Director ratings updated. Planned cards in SPECIAL_CARDS.md. Compiled offline, not play-tested; The two shares are first guesses.
- 2026-11-09: belt slot price = kind base (explosive 140, electric 140, poison 120, fire 120, piercing 80, frozen 60) + 20% of the weapon's x1 variant price (`TruckPart.Root`; x2/x4 cost the same ammo): `AmmoInfo.Price(kind, weaponPart)`. Electric: SPAS-12 (115) 163, KPVT (345) 209, 61-K (1000) 340 (x2/x4 same). Tower ammo uses the flat base. Not play-tested.
- 2026-11-09: the free Maxim counts as a 115 gun (SPAS-12 price, `AmmoInfo.StockGunPrice`) for slot prices: electric 163. Its shop price is still 0.
