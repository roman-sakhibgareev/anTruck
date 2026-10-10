# Dirt mounds (ant walls) and village loot piles — brief for the Blender agent

Feature: `Docs/Design/RUINED_TOWNS_AND_MOUNDS.md`. Unity builds with placeholders already (squashed brown spheres), so nothing is blocked.

## 1. Mound heaps `W01_Mound_A/B/C` (+ `W01_Mound_Worn`)
Ants pile low dirt ridges in a ring around their hills. Each heap is one object, scaled non-uniformly in Unity per heap.
- **Unit model:** fits a 1 x 1 x 1 m box, **origin at the centre of the footprint on the ground** (heap sits on y = 0, nothing below it).
- **Axes (Unity, after import):** X = along the wall (length), Z = through the wall (thickness), Y = up (height). Unity scales it to about length 6-12 m, thickness 4.5 m, height 2-3.5 m, so the lumps must not look broken when stretched ~8x along X: build it as a long ridge with soft, rounded ends, not a ball.
- **Look:** packed soil of the anthill (same palette as `H01_Anthill_L1`, slightly lighter and drier), small pebbles, a few sticks and a dried leaf bits pressed in, tiny tunnel/grain marks. Low poly (< 400 tris), no transparency. The top should be rounded so a truck driving into it looks sensible.
- **Variants:** A plain ridge; B ridge with sticks/pebbles; C ridge with a small hollow or a leaf fragment on top. Unity picks one per slot.
- **`W01_Mound_Worn`** (optional): same ridge, half as high, cracked and crumbling (used when a heap is shot to under ~half health; until it exists Unity just squashes the model).
- **Collider:** none needed, Unity adds a box.
- Deliver as FBX in `blenderAgentDirectory/Props/Mounds/` with the usual naming; Unity assigns them to `AnthillSettings.moundModels` (array, any count).

## 2. Village loot pile `P_Loot_Pile` (optional)
Ants loot abandoned villages; a marker would show where. A small heap of village junk (a few crates / sacks / planks / a rolled carpet) that ant columns pick from, about 2 x 2 x 1 m, origin on the ground at the centre. Lower priority: Unity currently shows no marker, only the columns of ants.
