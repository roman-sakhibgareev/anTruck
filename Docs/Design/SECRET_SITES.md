# Secret sites (research facility + military base)

Status: built and play-tested 2026-11-04 (spawn, forest, eggs, brood, half-popped rule, hill claim). Polish pass same day: real tree/prop/larva models, fence + gate, Blender hero pieces. Barracks/labs are still procedural `PoiBuilding`.

## Where the code is
- `Game/Map/Secret/SecretSites.cs` - placement, buildings, forest ring, eggs, keep-out, claim timer, save capture/restore.
- `Game/Map/Secret/SecretEgg.cs` - the egg (small/big/giga/mega), pops on truck touch or damage.
- `Game/Ants/AnthillSystem.SecretSites.cs` - `SpawnEggBrood`, `ClaimSecretSite`.
- Hooks: `GameManager` (Build after `PoiSystem.Build`, save/restore), `MapLayers.IsFreeGround` (keep-out), `ProjectileSystem` / `CommandCenter` (`SecretSites.Blast`), `AntGroups.eliteBrood`, `SaveData.secretPopped`, F1 group "Секретные объекты" (`DebugOptions.TeleportToSecret/PopSecretEggs`).

- `Game/Map/Secret/SecretKit.cs` + `Editor/SecretKitBuilder.cs` (menu Tools/Build Secret Kit) - `Resources/Secret/SecretKit.asset` keeps references to the FBX props (Assets/Models is not loaded at runtime). Rebuild it after adding a name to `SecretKit.Names`.
- Blender: `Base/scripts/secret_sites.py` -> `Assets/Models/Base/SecretSites/SX_Kit.fbx` (SX_LabEntrance, SX_DishSite, SX_CamoShelter, SX_Flagpole).

## Decisions
| Topic | Decision |
|---|---|
| Sites | 2: lab "Дубрава-7" (r 70), military base "Войсковая часть 4411" (r 80). Not in `PoiSystem.Sites`, so not on the map / radar. |
| Placement | Seeded random spot: >=2000 m from base, >=200 m from POIs/villages, flat (<=8 m over footprint), free ground. Fully runtime, no map rebake. |
| Hiding | Not a ring: the site sits in a wood of the map's own species mix (lab = pine wood, base = mixed oak/birch), thinning over ~190 m in noisy copses and glades, no cleared lane (a thinner approach only). Every tree is destructible (`SecretWall`, kind Tree). Sites avoid wheat/sunflower fields. A uniform conifer ring with a lane was dropped 2026-11-04: it screamed 'secret here'. |
| Perimeter | Solid opaque wall ring, 4.6 m (lab, pale) / 5.2 m (base, olive), posts + cap + barbed wire. The entrance is OPEN: two pillars with a lintel and the gate leaves swung back inside. Every panel, pillar and leaf is a `SecretWall` (destructible by shots, blasts and a fast truck, DebrisSystem concrete burst; not saved, restored on load). Checkpoint: hedgehog/barrier slalom, sandbags, lamps, props (vans, tanks, crates, tents, mast...). |
| Eggs | A04_Larva mesh on a slime pad, tinted per kind. The prefab's skin has no bones (does not draw), so it is shown as a plain bind-pose mesh and wriggled by scale/rotation. Small x1.5, big x2.6, giga x4.6, mega x8.2. |
| Paint | New `PoiStyle.Military` (olive) and `Clinical` (white/teal); barracks and HQ got gable roofs. |
| Eggs | Lab 26/9/4/1, base 34/12/6/2 (small/big/giga/mega). Brood: small 2-3 soldiers + 2 workers, big 4-6 + shield, giga a giant, mega a horror + 4 elites. All soldiers are elites with affixes (`eliteBrood`). |
| Ants | Blocked (radius + 70 m) while closed. Open when half the eggs are popped; 90 s later 2 L1 hills are founded in the site. |

## Known gaps
- `RaidSave.eliteBrood` and `stand` preserve secret egg and wild larva brood identities across reload. `Raid.IsRaidSquad` excludes these hatchlings, hunters and enraged remnants from raid quest counters; a squad returning to an anthill still counts. Unlike groups do not merge. Old snapshots without these fields retain their previous ordinary-ant interpretation.
- Only popped egg ids are saved; claimed hills persist as ordinary hills.
- Barracks, labs, garages are procedural boxes; real models still wanted (REQUESTS row 50).
- The larva FBX should get bones in the prefab (or a static variant) if it is ever animated.

## Implementation log
- 2026-11-04: first version. PickSpot spacing was too strict (420 m between taken points rejected everything); now 200 m.
- 2026-11-04 polish: real forest, fence/gate/props, larva eggs, military/clinical paint, SX_Kit hero pieces.
- 2026-11-04: Killdozer parked at the lab, BMP-2 under the base's camo net (kit entries, static box colliders).
- 2026-11-04: walls rebuilt as tall solid destructible panels (the kit fence models were low and see-through); open gate.
- 2026-11-04: forest redone to blend with the map (see Hiding).
- 2026-11-05: Killdozer and BMP-2 are drivable finds now (E to climb in), see `SECRET_VEHICLES.md`.
- 2026-11-05: layouts rebuilt with logic (SecretSites.Layout/LabYard/BaseYard): axis-aligned rows facing a clear main road gate -> parade ground -> HQ/entrance, props placed by `Put`/`Row` with footprint checks (eggs avoid them), no random scatter. Fence/building break sounds use `Sfx.Hit`, not splash/explosion banks (they read as ants dying or exploding); PoiBuilding collapse likewise. Not play-tested: check prop clearance and that the road is drivable.
- 2026-11-06: every solid yard prop (tanks, crates, vans, tents, barriers, hedgehogs, sandbags, masts, transformers) and the lab entrance / dish / flagpole are destructible `SecretWall`s (`SecretSites.Smashable`, kind + hp by model name); only the drivable Killdozer / BMP-2, lamps, camo nets and campfire/stumps stay as before (no collider). Compiles offline; not play-tested.
- 2026-11-09: sites pinned near user-chosen anchors (`SecretSites.Anchors`): Дубрава-7 (-2550,-750), Часть 4411 (2300,2700); the flattest free meadow within 350 m is used instead of a random map-wide search. Not play-tested.
- 2026-11-10: every larva (secret-site eggs too) pops on any damage or truck touch; egg HP removed from the damage rule (`SecretEgg.Hurt`). Compiles offline; not play-tested.
