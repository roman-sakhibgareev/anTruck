# Secret sites (research facility + military base)

Status: built and play-tested 2026-11-04 (spawn, forest, eggs, brood, half-popped rule, hill claim). Buildings are placeholders (procedural `PoiBuilding`); real Blender models not made yet.

## Where the code is
- `Game/Map/Secret/SecretSites.cs` - placement, buildings, forest ring, eggs, keep-out, claim timer, save capture/restore.
- `Game/Map/Secret/SecretEgg.cs` - the egg (small/big/giga/mega), pops on truck touch or damage.
- `Game/Ants/AnthillSystem.SecretSites.cs` - `SpawnEggBrood`, `ClaimSecretSite`.
- Hooks: `GameManager` (Build after `PoiSystem.Build`, save/restore), `MapLayers.IsFreeGround` (keep-out), `ProjectileSystem` / `CommandCenter` (`SecretSites.Blast`), `AntGroups.eliteBrood`, `SaveData.secretPopped`, F1 group "Секретные объекты" (`DebugOptions.TeleportToSecret/PopSecretEggs`).

## Decisions
| Topic | Decision |
|---|---|
| Sites | 2: lab "Дубрава-7" (r 70), military base "Войсковая часть 4411" (r 80). Not in `PoiSystem.Sites`, so not on the map / radar. |
| Placement | Seeded random spot: >=2000 m from base, >=200 m from POIs/villages, flat (<=8 m over footprint), free ground. Fully runtime, no map rebake. |
| Hiding | Runtime conifer ring (<=900 trees, merged mesh) with a lane toward the base. |
| Eggs | Lab 26/9/4/1, base 34/12/6/2 (small/big/giga/mega). Brood: small 2-3 soldiers + 2 workers, big 4-6 + shield, giga a giant, mega a horror + 4 elites. All soldiers are elites with affixes (`eliteBrood`). |
| Ants | Blocked (radius + 70 m) while closed. Open when half the eggs are popped; 90 s later 2 L1 hills are founded in the site. |

## Known gaps
- `eliteBrood` is not saved (a brood alive during save reloads as normal ants).
- Only popped egg ids are saved; claimed hills persist as ordinary hills.
- Buildings are placeholders; the lab's underground complex is just an entrance.

## Implementation log
- 2026-11-04: first version. PickSpot spacing was too strict (420 m between taken points rejected everything); now 200 m.
