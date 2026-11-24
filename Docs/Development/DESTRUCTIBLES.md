# New destroyable map prop

Code paths are relative to `Assets/Scripts/Game/` unless stated otherwise. Search the relevant symbol before editing.

- Scenery is baked by `Editor/Countryside*.cs`; add the prop name to `KindOf` (or a `DestructKind` + `MapDestructibles` tuning row, append-only), rebuild the scene. Runtime in `Game/Map/` (`Destr_*.asset` per chunk). See [DESTRUCTIBLE_PROPS](../Design/DESTRUCTIBLE_PROPS.md). New destroyable kinds: `DestructKind` row + `KindOf`; new weapon/rocket: set `WeaponDefinition.caliberMm` (0 = auto by id); shoved props use `LooseProp`. `Junk`/`Prop` kinds catch everything unlisted; skip list is in `KindOf`. Debris recipe per kind (`DebrisSystem.recipes`, dust in `puffs`) must get a row for a new `DestructKind`; ruins in `RuinBuilder`; smashed props saved in `SaveData.destroyedProps` ([DEBRIS_AND_RUINS](../Design/DEBRIS_AND_RUINS.md)).
