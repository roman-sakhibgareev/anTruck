# Truck vs Ants: feature reference (for the Godot rebuild)

Source: the Unity project's design docs (`Docs/Design/*.md`), memory notes and code headers, as of 2026-10-13.
**Every number below is the Unity value. Most are first guesses that were never balanced by play** ("untested" is noted where the docs say so). Port the structure first, tune later. Each section names the Unity design doc with the full reasoning and the decision tables.

## 0. The game in one paragraph
Top-down-ish third-person survival driving game. You drive a Soviet truck (GAZ/ZIL/Ural/KamAZ/KrAZ) with mounted guns across a 6400 m map overrun by giant ants. Ants live in anthills grouped into towns and advance as a front line toward your fortified base. You shoot ants for XP and biomass, level up by picking cards, bank biomass at the base to buy truck parts, guns, ammo and fuel in a 3D hangar garage, and defend the base. The colony gets stronger over time (evolution tiers, elites, hives with giants, a closing ring of hills). If the HQ is destroyed, the game is lost and the save slot is deleted. If your truck dies, you respawn at the base as a basic GAZ-AA and lose parts and ammo packs.

---

## 1. Truck and driving (`DRIVING.md`, `TIRES.md`, `FUEL.md`, `CARGO_CAPACITY.md`)
- **8 chassis**, small to big, unlocked by finding and towing hidden trucks home: GAZ-AA (start), GAZ-53, GAZ-66, ZIL-130, ZIL-131, Ural-4320, KamAZ-5320, KrAZ-255. Each has real factory numbers (curb mass, top speed 70-95 km/h, hp 40-240, 4-5 gears, fuel tank 40-340 L). Engine torque = real hp x an `ArcadePower` factor 2.2 (real trucks felt sluggish). 6-wheel trucks (Ural, KrAZ and similar) use an extra axle that shares the rear marks.
- **Drivetrain**: engine plus automatic gearbox (4-5 gears + reverse). Gear ratios come from "speed at redline in each gear". Rpm follows rear wheels (wheelspin flares revs); shifts cut torque for a short time; rev limiter; shift decisions use road-speed rpm, not wheel rpm. Pedals ramp (gas 0 to 100 % in 0.5 s). S while moving = brake, from standstill = reverse. **Space = handbrake**: locks the rear axle, drops rear side grip (drift), front brakes at half power.
- **Grip** per wheel = tuning x surface multiplier (road / dirt / grass / field) x Grip stat, eased over about 0.25 s. Soft ground adds rolling resistance. Surface comes from the terrain splat map (1 byte per cell). Rain multiplies grip by 0.78.
- **Anti spin-out layer**: steering lock is limited by grip (`atan(wheelbase * lateralG * g * grip / v^2)`, lateral G 1.8, never below 35 % of full lock); a stabiliser adds counter-yaw torque when body slip passes 12 degrees; yaw rate cap 3 rad/s. Traction control default 0.6.
- **Tyre tracks**: instanced flat quads every 0.6 m per wheel on soft ground, kept in 64 m cells, drawn within 170 m; slipping wheels leave darker, wider marks. Saved with the slot (gzip), cap 150 000 quads.
- **Tires = 5-tier ladder** (basic, reinforced, off-road, mud, chains). Each tier has `mastery` 0-1 (how much of the soft-ground penalty it removes), plus perks (slow-resist from acid or blocking, wet-grip keep, slide recovery) and costs (fuel up to +12 %, mass up to +45 kg/wheel, chains give -10 % road speed).
- **Fuel**: litres per chassis; burn = hp x 0.27 L/hp-h, sped up x20 so a stock tank lasts 9-12 min at full throttle. Empty tank cuts throttle (coast, brakes still work). Gauge with red reserve below 15 %. **Fuel station** in the base (8 s fill, free). Tank part = 3 tiers (x1.4, x1.9, x2.5 of stock tank), for every truck. Fuel weighs 0.75 kg/L (affects payload).
- **Cargo (biomass bed)**: base capacity 80, parts to 120 / 180 / 260. Cargo weighs the truck (10 kg per unit). Biomass must be carried to the base to bank it.
- **Payload physics**: every upgrade piece, fuel, ammo pack and cargo has mass; the sum raises the rigidbody mass, shifts the centre of mass and sags the suspension.
- **Camera**: orbit camera behind the truck, speed-based pull-back and FOV. Camera height clamped above terrain.

## 2. Weapons and combat (`WEAPON_FIRE_RATES.md`, `MANUAL_FIRE.md`, `AMMO_PACKS.md`, `PROJECTILE_MODELS.md`, `BULLET_IMPACTS.md`, `DAMAGE_NUMBERS.md`, `BLOOD.md`)
- **Mounts on the truck** hold turrets: shotgun (SPAS-12, 8 pellets, twin variant), heavy machine gun 12.7 (twin), 20 mm cannon (twin), 30 mm cannon (twin). Rates: HMG 10/s, shotgun 2.5/s, 20 mm 10/s, 30 mm 5/s; twins double it. Damage per hit was lowered so DPS stayed as tuned (HMG 3.6, shotgun 2.4 per pellet, 20 mm 6.25, 30 mm 12). Weapons have range, spread, turn speed, an elevation clamp, and fall-off.
- **Auto mode (default)**: each turret picks its own target (ants first, then hills).
- **Manual fire (T)**: turrets aim at the screen-centre crosshair and fire while LMB is held. Aim point = camera ray meets ground, snaps to an ant within 3 m or to an anthill dome. The camera changes to a closer aim view (pivot 2.4 m above the truck, own invert and sensitivity). **RMB toggles a scope** (FOV 22). Which mounts go manual is chosen per mount in the pause menu. Manual reach 700 m. Base towers are always auto.
- **Ammo packs**: standard ammo is infinite. Four special kinds, carried in up to **4 packs x 250 rounds** (the shared pool is per kind): **Explosive** (splash 2 m), **Piercing** (through 1 ant), **Poison** (stacking DoT, max 3 stacks, 3 dps per stack, 5 s), **Fire** (max 3 stacks, 6 dps per stack, 3 s). Each turret picks its kind (Tab selects the turret, Q cycles the kind). One round per trigger pull (a shotgun burst costs one). Falls back to standard when empty. Refilled free at the base; lost on death.
- **Projectiles**: simulated by a projectile system (segment tests, no physics bodies for ants). Models P01-P10 (pellet, HMG bullet, 20/30 mm shells, nose +Y). Bullets stop on scenery, base walls (friendly fire toggle: bullets damage your own base) and heaps.
- **Hit FX**: dust, dirt chips, sparks and mesh debris chunks by surface (ground, wall, metal, stone, dirt); bite impacts on walls and the truck; size scales with camera distance.
- **Damage numbers**: floating labels by kind (normal cream, crit red and bigger, poison green, fire orange, explosion yellow); merge per target within 0.15 s; max 60 live; option toggle.
- **Blood**: permanent splats in 3 m cells, merged into big stains, capped (12000), saved per slot.
- **Roadkill**: ramming ants kills them (Ram card scales it); ants can block you and slow you, see section 5.

## 3. Progression: XP, level-up cards, economy (`LEVEL_UP_CARDS.md`, `ORBS.md`)
- **Two drops from every kill**: XP orbs (blue) and biomass orbs (red, x2 multiplier). They fly toward the truck inside a magnet radius (8 m base), live 180 s. A full cargo bed ignores biomass orbs.
- **XP curve**: cost for level L = `round(2 + 0.7 * (L-1)^1.3)`, min 2. Each level-up pauses the game and offers **exactly 3 cards, one per category** (keys 1/2/3).
- **21 card kinds**: Firepower (red): Range, Damage, FireRate, TurnSpeed, Accuracy, DoubleShot, CritChance, CritDamage. Mobility (green): Grip, Horsepower, Transmission, MaxSpeed, BioCapacity, BioMagnet, XPMagnet, FuelEfficiency. Defence (blue): MaxHP, Regen, Plating, Ram, XPBonus.
- **5 tiers with rolled values**: Common 1-3 % (80.5 % chance), Uncommon 3-5 % (12 %), Rare 5-10 % (5 %), Epic 10-15 % (2 %), Legendary 15-25 % (0.5 %). Value uniform in range, rounded to 0.1 %. Percent cards add up; Accuracy, Plating and FuelEfficiency multiply (1 - v) with floors (damage taken x0.4, fuel x0.3); crit and double-shot capped at 100 %. Regen: first card unlocks 0.5 HP per 30 s, later cards add their %. Crit is rolled per projectile; double shot repeats the whole volley free.
- **Card viewer** (C key, pause menu, death screen) lists all picks.
- **Cards also add cosmetic pieces to the truck** (Isaac-style): upgrade kit of 28 `UP_*` models bolted onto sockets (roof, hood, bumpers...), popping in at thresholds 1/2/4; barrels grow with Damage. Pieces have mass (card text no longer shows it).
- **Biomass economy**: carry biomass to the base to bank it; spend in the garage. Base repair costs 0.02 per HP, rebuild factor 2.5.
- **Evolution**: global tier from total kills (0, 120, 450, 1100 kills): tiers normal / green / blue / red. HP multipliers 1 / 1.6 / 2.5 / 4, damage 1 / 1.4 / 2 / 3, models tinted. Anthills move up a tier when they lay their next ant.

## 4. The base, hangar and garage (`BASE_GATE.md`, `HANGAR_LIGHTING.md`, `FUEL.md`, memory notes)
- **Base**: 80 m square, walls (6 m high, 5 m segments, 3000 HP each, rubble when destroyed, shrink as damaged), a 10 m gate that opens for the truck (speed 10 m/s, trigger zone grows with truck speed, never closes on a truck), an **HQ** (8000 HP; if destroyed the run is lost), tower mounts, fuel station, hangar.
- **Base towers**: upgradable (levels with price and stat modifiers), 2500 HP, fire the tower weapon automatically; have abstract fire for far fights. Players can repair/rebuild walls and towers in the garage "База" window.
- **Hangar / 3D garage**: the truck spawns on a turntable inside a hangar (doors, roof, lamps). All upgrades are done in a 3D view with hotspots on the truck. **Click = preview, buy = pay.** Preview is never saved and never free. Slots: chassis, engine/armour/cargo parts, wheels (tire ladder), fuel tank, weapons per mount, ammo packs (a "Боеприпасы" place), upgrade parts. One purchase path for everything.
- **Hidden trucks and towing**: 7 hidden trucks, hidden under covers (hay, junk, shed, brush, camo net, tent) at 450-2700 m from the base, the biggest farthest. Drive within 12 m to reveal; press **E** within 8 m of the hitch to hook; the truck follows like an A-frame trailer; deliver it inside the base to unlock that chassis in the garage permanently.
- **Death**: truck resets to GAZ-AA at the hangar; parts and ammo packs are lost, XP/level and unlocked chassis stay.
- **Hangar lighting quirk**: the sun fades to 0 intensity while the camera or truck is inside the hall (the roof shadow shimmered).

## 5. The enemy: anthill system (the core simulation)
All ants live in an **abstract simulation** (groups as numbers) and are **materialized into real animated ants only near the player** (radius 280 m, cap 800). Elites persist on their group so driving in and out cannot re-roll them.

### 5.1 Anthills, towns, front line (`ANT_COLONIES` in `ENEMIES...md`, `BIG_MAP_AND_STARTING_TOWNS.md`, `ANT_ENCIRCLEMENT.md`, `RUINED_TOWNS_AND_MOUNDS.md`)
- **Anthill**: 4 levels (models L1-L4), HP, a queen, workers and soldiers (soldier cap 32/50/75/105 by level), lays ants over time, can be shot and destroyed (the dome is a damage target). Queens found new hills.
- **Towns**: up to 6 hills around a centre. **18 starting towns** (3 near the base 520-1100 m, rest spread by sector), 3-4 hills each, plus **24 scattered solo hills**. Max 220 hills.
- **Front line**: full towns send queens one `frontStep` (~300 m) closer to the base; towns in front "shield" towns behind (pure geometry). A town with 2 shields grows an **abomination hive** in its rear that lays **giant ants** (Brute, Titan, Horror; 22-35 m long; 3 hive variants).
- **Ring of siege**: a ring starts at 3000 m radius around the base, 16 compass sectors; hills covering 70 % of sectors for 60 s tighten it by 350 m (also tightens after 900 s regardless), down to 450 m. Young queens go to empty ring sectors. **Raid gate**: a hill may raid only if within `max(ring - band, 950) + reach` of the base, so ants surround first, then storm.
- **Ruined villages**: 74 generated villages double as ant ground. Forager columns loot them (x2 supplies, 240 s cooldown), and some towns (start towns and front towns) settle inside villages.
- **Dirt mounds**: each hill builds a ring of heap walls (5/8/11/14 slots by level) with workers at home; the slot facing your base is built first. Heaps collide with trucks, stop and absorb shots (260 HP x tier), get rebuilt when destroyed; a worn model shows below 50 %. Ants walk over them.
- **Raids**: hills launch raids (18/25/35/50 soldiers by level) at the base and trucks. **Hunters**: lone elites roaming the map (max 3/4/6/8 by tier). **Forager columns** carry loot with 1 escort per 2 workers. **Expeditions** (queen + 9 escorts) found new hills.

### 5.2 Ant roles
Worker, Soldier, Queen, Hopper (leaps), Giants (Brute/Titan/Horror), Exploder, Leafcutter (thief), Burrower, Spitter, **Shield ant**. Special soldiers are rolled as an `AntVariant` when a group's ants materialize.
- **Exploder**: rushes the truck, bursts (splash, acid puddle). No XP for self-destruction.
- **Spitter**: keeps 15-48 m away, lobs arcing acid globs that slow and damage trucks.
- **Burrower**: tunnels invisibly and untargetable, surfaces about 9 m from the truck after a 1.5 s mound telegraph.
- **Leafcutter**: takes 60 % of your cargo, runs home, drops loot if killed.
- **Shield ant** (`SHIELD_ANT.md`): lives only in hills. When the hill is shot at, 1-2 s "sense" delay, then the ants form **one triangular wall (pyramid) of discs** between the hill and the shooter that follows the shooter around the hill at 1.3 m/s. The wall has one shared HP pool, takes 5 % of damage, stops projectiles that cross a disc (not splash), breaks with a 2.5 s stun. Quota per hill level 0/6/15/28. Raids may take 1-2 shield ants.

### 5.3 Elites (`ENEMIES_ELITES_AND_NEW_TYPES.md`)
- Soldier-class ants roll elite (1.5 % at tier 0 up to 12 % at tier 3, x2.5 in raids; hive giants always elite). **12 stackable affixes**, all icons shown as coloured discs with a Cyrillic letter over the head: Armored (-60 % bullets, -25 % explosions), Regenerating, Berserker (up to +80 % as HP drops), Splitter, Acid blood (pool slows trucks), Commander (aura +25 % speed/damage, flees from trucks), Exploder, Thief, Shielded (shell of 50 % HP), Burrower, Venom (DoT on the truck), Spiked (rammers take damage). Conflicts: Exploder vs Splitter/Commander/Thief; Thief vs Commander/Burrower; Burrower vs Commander. Elites get +50 % HP, +20 % size, a generated name, reward x(1+0.75 per affix). Live cap 20.

### 5.4 Ant AI behaviour (the "smart but territorial" rules)
- **Tactics** (`AnthillSystem.Tactics.cs`): ants see far, nearby groups help a group in a fight, nobody chases the truck across the map; weak or broken groups retreat to the nearest hill. Anthill hit by a sniper hunts within 300 m for 20 s.
- **Worker courage**: a group retreats only if a safe place (hill or friendly soldier group) is reachable before the truck catches it; otherwise it fights (workers count 0.6 strength).
- **Healing**: a hurt hill ant (under 60 % HP, no truck within 25 m) runs into the hill, hides, heals 8 %/s, emerges at 95 %. At hill HP under 30 % **last stand**: everyone inside comes out and fights.
- **Blocking**: of the ants chasing a truck, beyond the nearest 10 a share (35 %, max 24) runs to an arc ahead of the truck and stands in the way, slowing it (down to 45 % speed). Anti-abuse: blocking only if the truck is not much faster than the ant; futile chases give up for 12 s.
- **Base judgment**: raids chasing under the towers break off if too weak or bleeding more than 30 % (strength per tower 4), and **storm the base** when the target is lost and they are strong. Storming ants chase a truck within 60 m.
- **Movement**: travelling groups snake sideways (wavy march); charges are straight; charging ants **dodge** only when a truck weapon's aim line passes near them and they have the reflex.
- **Night**: sight x1.25, speed x1.15 for raids, no new forager columns at night, raids 30 % smaller but sooner, hunters x1.5, elite chance x1.3.
- **Encirclement/hill AI** details in `ANT_ENCIRCLEMENT.md`, `ANT_BASE_JUDGMENT.md`, `ANT_BLOCKING.md`.

## 6. World and environment (`BIG_MAP...`, `MAP_VARIETY_PROPS.md`, `DAY_NIGHT_WEATHER.md`)
- **Map**: 6400 m square generated at build time: terrain, ~74 villages on a jittered grid (trunk roads, branch roads, dirt tracks, dead ends, ~32 wild trails with camps/logging sites at their ends), fields, 66 variety props (ponds, streams, animals, military sites, junk dumps, landmarks, billboards), houses (some "infested" variants). Scenery is baked into chunk meshes with simple box colliders.
- **Day-night**: 20 real minutes per day, start 09:00; one directional light is sun by day and a blue moon by night; procedural sky; dusk lasts about 17:00-19:00. **Weather** per 240 s slot from (seed, slot): Clear/Cloudy/Rain/Storm/Fog, fading over 25 s; rain particles, lightning, synthesised rain and thunder. Wet grip x0.78. **H** cycles headlights Auto/On/Off. Time derived from saved `GameTime`, so no extra save data.
- **Hidden**: ant AI also reacts to night (see 5.4).

## 7. UI and menus (`UI_STYLE.md`, `MAIN_MENU_AND_SAVES.md`, `GRAPHICS_OPTIONS.md`, `DISPLAY_MODE.md`)
- **Soviet 1970s-80s look**: olive-drab scuffed metal plates, yellowed paper with red header bands, Impact headings, bold Courier body text, cream on olive text. Small ants crawl over panels, flee the cursor, and can be squashed (splat + drips). Everything is built from code with procedural textures. UI size slider (60-120 %, default 80).
- **HUD**: HP and cargo bars, level/XP, timer plate, dial gauges (tachometer, speedometer, fuel), ammo strip, stats panel with three modes (**I** cycles), toasts, elite icons and name bars over ants, queen/hill bars, minimap with legend and big map (sepia tinted, base as a star, truck as arrow). No raid/hive alerts by design.
- **Main menu**: Continue / New game / Load / Settings / Quit over a **live 3D backdrop** (happy village, infected village, horror hives, a giant ant on the horizon, workers carrying loot to a hole).
- **Saves**: 3 slots (`save_slotN.json` + `.bak`, atomic write), slot cards with level/time/date, autosave on entering the base, purchases, death, quit; losing the HQ deletes the slot. Tyre tracks and blood saved alongside.
- **Settings**: volume, mouse sensitivity (separate for orbit and aim cameras), vertical invert, UI size, resolution/fullscreen (borderless native by default), Graphics page (shadows 50/100/150 m, SMAA/TAA/STP upscaler, render scale, SSAO, bloom, motion blur, vignette, fog scale, damage numbers).
- **Help page** in the pause menu holds all key bindings (rule: update it with every new binding).

## 8. Key bindings (Unity)
WASD drive, Space handbrake, mouse orbit, wheel zoom, **T** manual fire, **RMB** scope (manual), **Q/Tab** ammo kind / turret, **1/2/3** level-up cards, **C** card viewer, **E** interact (garage, hook hidden truck), **I** stats panel mode, **H** headlights, **M** map, **F** (fire/other), **Esc** pause. Debug: **F1** overlay (spawn elites, time, weather, ant reports), **F3** driving tuning sliders.

## 9. Debug and test tooling worth porting
F1 debug overlay (infinite ammo/fuel/health, spawn elites/raids/shield walls, set time/weather, group-intent labels, reports), F3 drive-tuning sliders with import/export, a flat test polygon at y=600, scripted pedals, quick start flag.

## 10. What was never finished (so don't expect a reference)
Alates (flying), army-ant swarm event, rival colony, supply-line starvation, ant eyes glow at night, pierce/explosion-radius cards, torch/headlight range cards. Most balance (ring speed, raid sizes, burn rates, card odds, shield wall damage) was **never play-tested**; treat all numbers as starting values.

## 11. Suggested port order
1. Truck driving (drivetrain, surfaces, tires) + camera. 2. Weapons, projectile system, ants as simple materialized actors + abstract groups. 3. Hills, towns, orbs, XP, cards. 4. Base, garage, biomass bank, save slots. 5. Day-night, weather, fuel. 6. Elites/affixes, special ants, shield wall. 7. Front line, ring, hives, mounds, villages. 8. Hidden trucks and chassis unlocks. 9. UI polish, menu backdrop.
