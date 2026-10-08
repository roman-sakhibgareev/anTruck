# Design: elite ants, new enemy types, front-line polish

Status (2026-10-08): steps 1-4 are IMPLEMENTED (3 = thief + burrower, 4 = acid spitter). Acid spitter: role `Spitter` (worker model tinted lime, 40 HP, from tier 1, 3-7% of soldiers). An aggressive spitter closes in to 48 m, backs off when the truck is within 15 m, and between those stands and spits every ~2.8 s (0.4 s wind-up with the Attack clip). The glob (`AcidShots` in Elites.cs) is lobbed on an arc at where the truck will be (speed 24 m/s, gravity 16), bursts on the ground or a hull: 14 damage within 3 m, slow, and a 4 s puddle (AcidPools, half the acid damage). Burrower and thief: Burrower: affix Землерой and the Burrower enemy (role `Burrower`, soldier model tinted brown, from tier 1, 3-8% of soldiers). An aggressive burrower 20-100 m from its truck (or a hurt one up close) sinks, tunnels hidden at 9 m/s (dust trail, not in the hit grid, not targetable, takes no damage), a mound heaves beside the truck for 1.5 s, then it comes up (20 damage to a truck on the spot) and fights; it may dive again after 8 s. Never rolls with Thief or Commander. Spawn variants are now one `AntVariant` enum (AnthillSystem.RollVariant) instead of booleans. Thief: Thief: affix Вор and the Leafcutter enemy (role `Leafcutter`, soldier model tinted green and 15% bigger, takes x0.5 damage, from tier 1). At the bite they take a share of the truck cargo (thief 40%, leafcutter 60%, max 30, `TruckCargo.Take`), carry a loot model in the jaws and run to the nearest anthill (the loot feeds it as supplies), or away from the trucks if none; killed with the loot, the biomass drops as pickups. Thief never rolls with Exploder or Commander. Burrower is still open. Steps 1 and 2 below. Step 2 added the affixes Commander (aura x1.25 speed/damage within 45 m, runs from trucks), Exploder (runs at the truck, fuse flashes, bursts: 60 dmg in 7 m), Shielded (shell = 50% of max HP, blue bar), Venom (bite = damage over time, ЯД status on the HUD) and the Exploding ant enemy (role `Exploder`, worker model tinted orange, from tier 1; its burst leaves a small acid puddle, counts as nobody's kill, no reward). Exploder never rolls with Splitter or Commander. Step 1 summary follows. Original status: step 1 of section 5 was IMPLEMENTED (elite core + 6 affixes: Armored, Regenerating, Berserker, Splitter, Acid blood, Spiked; icons; random hunters; debug tools). Everything else is still a draft.
Implementation notes: code in `Assets/Scripts/Game/Ants/Elites.cs`, `AnthillSystem.Elites.cs`, hooks in `AntManager.cs`; tuning in `AnthillSettings` ("Elites", "Affixes", "Elite hunters" headers). Armored reduces damage x0.4 from bullets and x0.75 from explosions. Elites are stored on the group when despawned and come back unchanged (AntGroup.StoreAnt / TakeStored). F1 menu has "+ элита ..." and "+ охотник" buttons, `DebugOptions.EliteReport()` lists them.
Builds on: ant towns / front line / abomination hives (`AnthillSystem.Colonies.cs`), ant tactics (`AnthillSystem.Tactics.cs`), limbs and hurt/dying states (`AntManager`).

Decisions already made with the user:
- Affixes stack, and as many icons as possible are shown.
- Elites respawn randomly everywhere on the map.
- Reward is XP + biomass for now (no mutagen/chitin system yet).
- All the extra enemy ideas below are wanted.
- No alert/warning UI for hives or raids.
- "Shield" (towns covering towns) stays pure geometry: you drive through the front to reach the rear. No extra mechanic.

---

## 1. Elite ants

### 1.1 What becomes elite
- Soldiers, hoppers, giants, spitters, alates, burrowers. Never workers, never queens.
- Elites are made when a group's ants materialize (`AnthillSystem.SpawnAnt`) or when a loose "hunter" spawns (1.4), not as separate groups. A group's counts stay plain numbers; an elite is a flag on the materialized `Ant`.
- Chance per spawned soldier-class ant, growing with game time and evolution tier:

| Time / tier | Chance | Affixes |
|---|---|---|
| start, tier 0 | 1.5% | 1 |
| tier 1 | 4% | 1–2 |
| tier 2 | 8% | 1–3 |
| tier 3 | 12% | 2–4 |

- Hive giants are always elite (1–2 affixes minimum).
- Elites are more likely in front-line towns and in raids (x2), so danger rises as the front approaches.
- Tunable: `AnthillSettings` "Elites" header (chances per tier, max affixes, caps).
- Hard cap on live elites near the player (e.g. 12), so a big fight is never all elites.

### 1.2 Persistence rule (important)
A group's ants are despawned when the player leaves and respawned from counts. An elite must not re-roll each time, or farming by driving in and out would give new elites forever. Rule: when an elite despawns it is stored on its group as `AntGroup.elites` (list of affix sets); materialization spawns stored elites first, then rolls new ones only for fresh ants. Killing an elite removes it from the list.

### 1.3 Affixes (stackable)

Each affix has: an icon, a visual (tint/glow/prop), a stat or behaviour change, and a rule for how it combines.

| # | Affix | Effect | Notes / interactions |
|---|---|---|---|
| 1 | Armored | -60% damage from bullets, -25% from explosions | Cannons/explosives win here |
| 2 | Regenerating | heals 3% max HP/s, stops for 3 s after being hit | |
| 3 | Berserker | speed and damage up to +80% as HP drops | Stacks with Regenerating into a nasty loop |
| 4 | Splitter | on death spawns 3–4 small ants (workers' stats) | |
| 5 | Acid blood | on death leaves a pool (8 s) that damages and slows trucks | |
| 6 | Commander | ants within 40 m get +25% speed/damage; it keeps behind them | Kill it first. Tactics: flees when the truck gets close |
| 7 | Exploder | bursts on reaching a truck: splash damage | Overlaps with the Exploding ant enemy type (3.1) |
| 8 | Thief | steals cargo from the truck and runs home; drops it on death | New: needs a cargo-steal hook on `TruckEntity` |
| 9 | Shielded | outer shell must be broken first (HP pool = 50% of max) | Shell cracks and falls off visibly |
| 10 | Burrower | dives underground between attacks, pops up near the truck | Shares the dive code with the Burrower enemy (3.4) |
| 11 | Venom | bite applies a damage-over-time effect to the truck | |
| 12 | Spiked | rammers and anything in melee take damage | Counters roadkill; the player must shoot it |

Combination rules:
- Stat modifiers multiply (Armored + Shielded = very tanky; that's the point).
- Contradicting pairs are never rolled together: Exploder + Splitter, Burrower + Thief.
- The affix count shown and the stat budget grow together, so 4-affix elites are rare and threatening.
- Elites get a base +50% HP, +20% size, and a name ("Brute Sharptooth") from a short generated list.

### 1.4 Random "hunters"
Besides elites inside groups, an elite can spawn alone anywhere on the map (outside the player's view, away from the base) and wanders. Rules:
- At most N hunters alive (N = 2 early, 6 late).
- They roam like a raid leg (reuse `NextWaypoint`), attack a truck they meet, and give up beyond the usual leash.
- Respawn timer per slot (e.g. 90–180 s), so the map never feels empty or cleared.
- They carry 2+ affixes, so they feel like mini-bosses.

### 1.5 Presentation
- Every elite shows a row of affix icons over its head (all icons, no limit; wrap into 2 rows past 4). Icons use the same billboard pass as the hill/queen bars in `GameUI`.
- Tint/glow by dominant affix; a coloured ring on the minimap for elites in view.
- Hit feedback: armour sparks, shield cracking, regen green pulse, berserker red steam.
- Death: big XP/biomass pop (reuse existing pickup effect), plus affix-specific death (acid pool, split ants).

### 1.6 Reward
- XP and biomass scale with the number of affixes: x(1 + 0.75 per affix) of the base ant's reward.
- No new resource for now.

### 1.7 Implementation outline
- `EliteAffix` flags enum + static table (icon, tint, stat mods).
- `AntManager.Ant`: `affixes` (flags), `eliteName`, `shellHp`, a few timers.
- Damage pipeline in `AntManager.Damage` applies armour / shield / spiked; `Kill` runs on-death affixes.
- Behaviour affixes go through `AntManager` intent code (Thief/Burrower/Commander) and `AnthillSystem.Tactics` (Commander aura counts toward group strength).
- Debug: F1 buttons "+ elite near truck", "+ elite with affix X" (a step per affix), and `DebugOptions.EliteReport()`.

---

## 2. Making the front line mean something (no alerts)

- Supply lines: an ambushed forager column delivers nothing. Hills with no deliveries for a while slow laying and stop raising young queens. A starved front stalls, so hunting columns becomes a playstyle. Needs: a per-hill "last delivery" time and a production multiplier.
- The front pulls back: when a front town is wiped out, nearby towns delay their next expedition (timer) and send one revenge raid at the truck's last position.
- Cleared towns stay clear for a while: no expedition may found a town within `colonySpacing` of a recently destroyed one for ~10 min, so the player can actually push the line back.
- Infestation spread (later, art-dependent): the ground and villages near towns look infested, using the existing infested prop variants.

---

## 3. New enemy types

Each type is a new `AntRoleType` (own `AntRole` asset, model, clips) except where noted. They join groups as a share of soldiers, like the hopper (`HopperShare`) and can roll elite affixes.

### 3.1 Exploding ant ("Exploder")
- Rushes a truck and bursts on contact (splash damage + acid puddle that slows). Real-world hook: Colobopsis explodens.
- Share of soldiers, from tier 1. Dies to any hit; low HP, high speed; screams before bursting (telegraph).

### 3.2 Acid spitter
- Ranged: lobs arcing acid globs from 25–45 m, damaging and slowing the truck; stays behind the soldiers.
- Needs: a projectile hit-test against trucks (reuse the truck weapon projectile code in reverse) and a "keep distance" intent.
- Tactics: counts as a support unit; flees when a truck gets within 15 m.

### 3.3 Winged alates
- Flying swarm (small, fast, weak) that crosses walls and flies over terrain; groups of 6–10 from front towns.
- Needs: a flying locomotion mode in `AntManager` (ground-snap off, hover height) and anti-air-capable towers/weapons.
- Probably also a nuptial-flight event: a hive releases a swarm when a young queen is born.

### 3.4 Burrower
- Moves underground (dust trail, untargetable), pops up under walls or beside the truck, then fights normally and dives again when hurt.
- Needs: `underground` state with a surfacing telegraph (ground bulges 1.5 s earlier) and a dive/emerge clip.

### 3.5 Leafcutter thief
- Heavily armoured carrier that steals cargo or biomass from the truck, runs for the nearest hill, and drops the loot if killed. Same steal hook as the Thief affix.

### 3.6 Army-ant swarm (rare event)
- Nomadic carpet of hundreds of weak ants moving across the map in a line, consuming everything: it wipes ant groups too, not only the player's stuff. A rare event, signalled by a rising sound (no UI alert).
- It can be steered by the player into front towns, giving a use for kiting.

### 3.7 Slave-maker raiders and the rival colony
- A second species (different colour/model set) that fights the main colony. Raids between colonies happen on their own; the player can take advantage of this or get caught in the middle.
- Largest item here: needs species ownership on `AntGroup`, faction-aware targeting in `Tactics`, and a second ant model set from Blender. Plan as its own milestone.

---

## 4. Polish

- Telegraphs for the big attacks: hopper landing shadow, giant stomp wind-up, Exploder scream.
- Heavier giant feedback: armour chunks fall off, limp after losing legs, heavy corpse that stays on the map.
- Full-map legend for the town rings, and arrows for raid directions (map only, not an alert popup).
- Measure performance before adding more enemy types: the 90-hill test dropped to about 30 fps at x20 speed. Need numbers at 1x with many elites in view.

---

## 5. Suggested order

1. Elite system core (flags, 6 cheap affixes: Armored, Regenerating, Berserker, Splitter, Acid blood, Spiked), icons, random hunters, debug tools. No new art needed.
2. Remaining affixes (Commander, Exploder, Shielded, Venom) and the Exploding ant enemy.
3. Thief affix and Leafcutter thief (needs the cargo-steal hook), Burrower affix and Burrower enemy (shared dive code).
4. Acid spitter (needs a projectile hit-test against trucks).
5. Supply-line starvation and front pull-back (front-line meaning).
6. Alates (needs flying locomotion).
7. Army-ant swarm event.
8. Rival colony (own milestone, needs new Blender models).

## 6. Open questions

- How many elites alive at once before it stops being fun? The doc suggests a cap of 12 near the player; to tune by playing.
- Should some affixes (Thief, Burrower) be limited to certain ant types so they stay readable?
- Do giants share the full affix pool, or only the big-body ones (Armored, Regenerating, Berserker, Shielded, Spiked, Commander)?
- Icon style: simple glyphs in a coloured disc, or full art? Needs a decision before the UI work starts.
