# Breakable truck body parts

Status: DONE, play-tested on GAZ-AA only (2026-11-07). Other 7 chassis untested: use `TruckParts.Describe()` via eval to list the parts found.
Code: `Game/Truck/TruckParts.cs` (split, wear, break), `TruckDent.Hide/RestVertices/BodyFilters` (cuts triangles out of the dented mesh copy), `TruckLights.LampLost/ResetLost/HeadLost` (dead tail glow boxes, dead headlight beam, used in `DayNightCycle`), `TruckDamageFx.Shed` (placeholder scrap boxes skipped when real parts exist).

## How it works
- The `<Truck>_Body` / `<Truck>_Glass` FBX meshes are made of separate primitives. At the first hit the mesh is split into welded islands (vertices welded at 1 mm).
- Roles come from material and geometry, no per-truck data: Headlight/Taillight (T_Lens / T_Red triangles, housing merged in), Grille (front-most bars + shell merged), Bumper (wide chrome front/rear), Hood, Door, Fender, Mirror (+arm), Window (each glass island).
- A hit (`TruckDamage.Hit`, dmg >= 1) wears every part within 1 m: damage x falloff (1 -> 0.25). Hit points: lamps 3, mirror 4, window 6, grille 8, bumper/hood 16, door 18, fender 20.
- Windows crack at 60% hp (procedural crack overlay), shatter at 0 (shards). Other parts leave as a pooled debris piece (`GibPool.ThrowPiece`, truck speed inherited) and their triangles collapse in the body mesh.
- Repair (`TruckDamage.Repaired`, hangar) restores everything. Not saved, like dents.
- Hanging and detached panels retain the source UV0 and vertex colours, so textured paint survives a part breaking off. Cracked-glass overlays keep their own planar UVs.

## Decisions
| Decision | Why |
|---|---|
| Cut parts from the existing meshes at runtime | No Blender split needed; works on every chassis |
| Only meshes named `*_Body`/`*_Glass` | Weapons, tow gear, platforms also pass `TruckDent` but are not car parts |
| Marker lamps (T_Lamp) are not parts | Their glow overlays live in TruckLights and would float |

## Known gaps
- Role rules tuned on GAZ-AA only; cab-overs (KamAZ) have no hood, doors depend on the model having separate door islands (GAZ-AA has none).
- Cracked-glass overlay does not follow dents.
- Fenders include the running board (one island).
- Tuning: `TruckParts.reach`, `toughness`, `HitPoints`.

## Implementation log
- 2026-11-07: written and play-tested (front hits strip hood, grille, lamps, fender; windshield cracks; Repair restores).

- 2026-11-08: hood/door/fender/bumper now hang by a hinge edge (swinging spring, kicked by hits) after the first lethal hit and fly off on the second; a dropped hood also knocks off the grille and lamps in front of it (TruckParts.Hang/Drop/DetachFront). Compiles, not play-tested.
