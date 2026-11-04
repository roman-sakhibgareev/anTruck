- 2026-10-28: hopper leap range x5 (`Role_Hopper` jumpMaxRange 24 -> 120, jumpSpeed 16 -> 80 so flight time stays ~1.5 s; arc height cap 7 -> 14 m). Leaps can still be shorter (the ant lands at the hull). Not compiled/tested.
- 2026-11-01: hopper bite stats = light soldier: HP 56 -> 25.2, bite 8 -> 5, vs structures 4 -> 2.5, bite interval 1.1 -> 1.2 s (`Role_Hopper.asset` + `AntAssetBuilder` spec).
- 2026-11-01: hopper leap damage 18 -> 6 (`Role_Hopper.asset` jumpDamage, `AntRole.jumpDamage` default too; still x evolution tier: 6 / 8.4 / 12 / 18).

- 2026-11-05: burrowers nerfed: telegraph 0.5 -> 1.5 s, pop damage 20 -> 12 (radius 5 -> 4 m), cooldown before the next dive 8 -> 20 s (starts when the rise ends). Values live in Prototype/AnthillSettings.asset.
- 2026-11-05: burrowers no longer deal pop damage (`burrowPopDamage` removed): surfacing is only a reveal (dirt burst + sound), then the normal bite.
