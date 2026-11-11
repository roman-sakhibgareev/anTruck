# Destructible map props

Status: DONE and tested in Play Mode (2026-10-28). Every scenery prop except the skip list (see KindOf) breaks: fences, trees, barrels, crates, rocks, poles, haystacks, houses/barns, sheds, vehicles, bushes, gates, junk and street furniture. Houses and sheds leave ruins. They break by truck momentum, bullets (caliber-scaled) and blasts. Rocks, barrels, crates and vehicles can also be shoved as loose bodies. Part of truck damage phase 5 ([TRUCK_DAMAGE.md](TRUCK_DAMAGE.md)).

## Where the code is
- `Editor/CountrysideBuilder.cs` (+ `CountrysideProps.cs`): `RecBegin/RecEnd` and `Place()` record per-object index ranges and an oriented footprint box (`halfX`, `halfZ`, `yaw`) while baking; `AttachDestructibles` writes `Scenery/Destr_cx_cz.asset` per chunk and adds `DestructibleChunk`. `KindOf(name)` maps prop names to `DestructKind` (infested props map to the kind of their clean twin; `Infest_*` ground decals are skipped).
- `Game/Map/ChunkDestructibleData.cs` (ScriptableObject), `Game/Map/DestructibleChunk.cs` (Hurt/Break/Detach, debris, mesh rebuild, loose-body spawn), `Game/Map/MapDestructibles.cs` (registry, `DestructKind`, tuning table, `Shot`, `Blast`, `Ram`, `SweepSoft`, loose cap), `Game/Map/LooseProp.cs` (owns the cloned mesh of a shoved object).
- Hooks: `TruckDamage.RamScenery` + a 0.15 s `SweepSoft` pass in `FixedUpdate`; `ProjectileSystem` (scenery hit -> `Shot`, `Explode` -> `Blast`); `WeaponDefinition.CaliberMm`.

## Approach and decisions
| Decision | Why |
|---|---|
| Triangle ranges zeroed at runtime, not split objects | keeps 400 baked chunk meshes (few draw calls); ~50k objects as GameObjects would kill the CPU-bound frame |
| Records in per-chunk ScriptableObjects, not scene YAML | scene stays small |
| Meshes cloned on first change; originals untouched | asset files stay intact; reload restores everything |
| Rebuild batched: max 2 chunks per LateUpdate | spreads the collider cook cost |
| Ram uses momentum = truck mass x approach speed (`-dot(preVelocity, normal)`) | heavy trucks break houses, a 1.8 t GAZ at 14 m/s does not |
| Below `breakMomentum` and above `pushMomentum` (rock, barrel, crate, vehicle) the object is cut out and recreated as a Rigidbody (`LooseProp`); truck keeps `m_t/(m_t+m_loose)` of its speed | "move stones a little" |
| Loose body = object's own triangles + BoxCollider (bounds x 0.92); max 24, oldest destroyed | cheap, no convex cooking |
| Bush and Gate have no collider: swept by the truck hull every 0.15 s, plus blasts | they never blocked the truck |
| Weapon damage: `PropDamage = (cal/10)^2 * 10`; armor factor = ratio^2 below 1 (ratio = cal/armorMm), 0 below 0.25; blasts use max(0.5, factor) x power (Explosive 4, else 1.5) | bigger caliber = easier; RPG/rockets only need `caliberMm` set |
| Caliber by weapon id in `WeaponDefinition.CaliberMm` (minigun 7.62, hmg127 12.7, cannon20/30, gun50/80, howitzers 122/152...); serialized `caliberMm` overrides (0 = auto) | no data migration for existing weapon assets |
| Footprint is an oriented box, not a circle | houses can be targeted precisely |
| Debris reuses `GibPool.ThrowPiece` + `ImpactFx.Hit` + Sfx; only near the camera, capped | pooled |
| `OnCollisionStay` also ram-checks | all solids of a chunk are ONE MeshCollider, so Enter fires once per chunk |

Tuning (hp / armorMm / push / break momentum): Fence 25/5/-/8000; Tree 150/20/-/40000; Barrel 35/5/3000/12000; Crate 30/5/3000/12000; Rock 1200/50/15000/160000; Pole 90/12/-/30000; Haystack 40/3/-/8000; House 1500/25/-/130000; Shed 250/10/-/35000; Vehicle 300/12/8000/90000; Bush 10/3/-/3000 (soft); Gate 40/5/-/6000 (soft); ConcreteWall 300/12/-/55000; DirtMound 400/8/-/45000.

Hits to break (armor-scaled): 7.62 mm house 2781, shed 75, vehicle 129, rock >3000, tree 178; 12.7 mm house 361; 20 mm house 59; 30 mm house 17; 50 mm house 6; 80 mm house 3; 152 mm everything 1.

Counts at build: 49874 objects (fence 12782, tree 18875, barrel 125, crate 113, rock 1381, pole 3, haystack 759, house 1088, shed 458, vehicle 604, bush 13053, gate 633).

## Known gaps
- Ruins are procedural low-poly meshes (`RuinBuilder`, no colliders), not the `House_Ruined` model; capped at 300. See [DEBRIS_AND_RUINS.md](DEBRIS_AND_RUINS.md).
- Not destroyable on purpose: ground decals/water/roads/asphalt, ant ground patches and holes, docks/footbridges, hidden-truck covers, tow gear, static livestock.
- Smashed props are saved (`SaveData.destroyedProps`); shoved loose bodies are not.
- No tree-fall animation (accepted), debris is now per-kind pooled chunks (DEBRIS_AND_RUINS.md).
- Bushes and gates have no collider, so bullets pass through; only blasts and the truck sweep break them.
- Loose bodies are boxy, a loose rock can pop up ~0.5 m when it settles, and the cap is 24.
- Collider rebuild is synchronous per chunk (max 2 per frame).
- The 1.4 GB chunk assets in `Assets/Prototype/Scenery` stay uncommitted (see memory `big-map-and-start-towns`); scene must be rebuilt (Tools/Truck Prototype/Build Scene) to get them.
- Real driven ram of a house with a heavy truck was verified through `Ram` calls, not a full driven run.

## Implementation log
- 2026-10-28: built; first scene build showed "No script asset" warnings because `ChunkDestructibleData` shared a file with `DestructibleChunk` (moved to its own file). Verified render tris and collider shrink; barrel, rock (explosion) and crate (bullet damage) break; console clean.
- 2026-10-28: round 2: momentum ramming, loose shoved props, houses/sheds/vehicles/bushes/gates, caliber-based `Shot`/`Blast`, oriented footprints. Verified: rock shove (1 loose body, truck keeps 35%), GAZ-AA (1840 kg, 14 m/s) does not break a house while an 11 t truck does, 7.62 mm needs 2781 hits on a house, 80 mm explosive blast destroys one, bush sweep breaks bushes, console clean.
- 2026-10-28: round 3: `KindOf` is now default-destroyable with a skip list; new kinds Junk (12, shoveable) and Prop (13); bullets test collider-less props via `SegmentHit` (footprint boxes) and the truck sweep covers every record without a collider (`DestructibleChunk.Soft`); armor/hp lowered for tree, pole, shed, vehicle, house (7.62 mm: tree 30 hits, pole 12, shed 35, car 48, junk 14, prop 7); `RuinBuilder` rubble for House/Shed. Counts now 55746 objects. Verified: soft prop hit by segment and broken in 7 hits, house break spawns a ruin, console clean.
- 2026-10-28: debris/ruins/saved destroyed state added (DEBRIS_AND_RUINS.md); `GibPool` no longer used for props.
- 2026-10-31: truck contact at >= 30 km/h along the normal smashes any non-rock prop with footprint <= 6 m and height <= 2.5 m (`MapDestructibles.Ram`). Builder fix: `SolidPost` colliders (lamps, signs, km posts, scarecrows, dead trees) now join the prop's destruction record; before, breaking the prop left an invisible collider. Takes effect after the next Build Scene. Untested.
- 2026-11-01: invisible tree trunks fixed: `Tree_Maple_Autumn` (CountrysideVariety wild undergrowth) added its trunk with a raw `Prism` instead of `SolidPost`, so 64 maples left a 5 m trunk collider after breaking. Scene rebuilt; editor audit (records vs Solid mesh) now shows all 272 `Place`-made trees owning their trunk. Still ~350 orphan collider cells inside other props' footprints (fence 123, house 86, bush 47, shed 26...), not checked yet: may be neighbouring non-destructible colliders or more leaks of the same kind.
- 2026-11-01: invisible obstacles fixed. `Tree_Walnut.fbx` (re-export 783e0c2) has root scale x100 with the mesh in cm; `CountrysideProps.Bake` used `worldToLocalMatrix`, which cancelled that scale, so every walnut baked 7 cm tall but kept its full 5 m trunk collider. Bake now drops only root position/rotation, not scale. After a scene rebuild, all 28,989 tree records have a real height.
- 2026-11-03: correction: the old note "AntMound owns infested props' health" was wrong; infested houses/cars/barns/bus stops/tractors had no record at all and could not be broken (7456 orphan collider triangles over the map). Now `KindOf` gives `*_Infested` props the kind of their clean twin, `Infest_Mound*` and `Mound` props are DirtMound (new kind 15), `Infest_Twig_Pile` is Bush. Concrete fences/barriers/low stone walls/culvert pipes were Rock (50 mm armour, 1200 hp: practically unbreakable, e.g. the factory fence in Chunk_14_10) and are now ConcreteWall (new kind 14). Old baked Rock records with a thin long footprint are read as ConcreteWall (`DestructibleChunk.Kind`) so it works before a rebuild. After rebuild: 0 orphan collider triangles. Tested: concrete wall breaks in 129 7.62 mm hits or 19 12.7 mm hits.
- 2026-11-09: houses/barns/sheds floated on slopes (the prop was anchored at the ground height under its origin, the downhill side hung in the air; fromUser/88.png). `CountrysideProps.Place` now anchors House/Shed kinds on the lowest ground of a 3x3 footprint sample (at most 2.5 m below the centre), the uphill side sinks into the slope. Needs a scene rebuild (Build Scene) to show.

- 2026-11-12: Small kinds (fence, barrel, crate, haystack, bush, gate, junk, prop, pole) need 1.5x less hp/momentum (Ease); SmashSpeed 30->20 km/h. Barrels near (-225.8, 604) not individually inspected.

- 2026-11-12: ants climbing props stood on the full-height footprint box (floating over pitched roofs, cabins, rocks). `DestructibleChunk.SurfaceTop` now uses a lazily built per-object height grid (<=32x32 cells) rasterised from the object render triangles; uncovered cells give no lift. POI buildings (`PoiBuilding.TopAt`, box colliders) still use boxes. Not play-tested.
