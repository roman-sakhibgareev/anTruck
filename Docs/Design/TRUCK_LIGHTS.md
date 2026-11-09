# Truck lights: headlights, brake lights, reverse lights

**Status:** done 2026-11-01, seen in Play Mode at night on the test polygon (GAZ-AA, KamAZ-5320, ZIL-130, Ural-4320): lenses glow, tail lamps dim with the headlights and bright while braking, white reverse lamps in reverse gear. Ground light pools of the brake/reverse lights not judged (the polygon slab barely shows lights).

## Where the code is
- `Assets/Scripts/Game/Truck/TruckLights.cs`: added by `TruckChassis.Select` in play (like `TruckSuspensionVisuals`). Rebuilds its lamp rig when the chassis model changes (one rig per model, kept).
- `Environment/DayNightCycle.cs` `UpdateHeadlights`: the two headlight spot lights now sit on `TruckLights.HeadlightPos` (lens centres of the current chassis, +0.15 m forward) instead of the fixed (+-0.9, 1.3, 2.8).

## How it works
- Lamps are found at runtime from the truck FBX materials (body mesh is Read/Write): `T_Lens` = headlight glass (front), `T_Red` = tail lamp boxes (rear; a front red marker on GAZ-66 is skipped by the front/rear test).
- Headlight lenses: per-submesh `MaterialPropertyBlock` `_EmissionColor` on the body renderer, brightness = `DayNightCycle.HeadlightFactor` (H mode / dusk / rain).
- Tail lamps: a glowing box (`TailLampGlow`, child of the body) over each red box, so the `T_Red` material is never changed. Emission 0.25 with headlights, 2.6 when braking (`CarController.Brake > 0.05` or handbrake).
- Reverse lamps (not modelled on any truck): a white box (`ReverseLamp`) inboard of each tail lamp, pushed back past the body/TowGear meshes at that spot (triangle-bounds test), lit while `CarController.Gear < 0`.
- Marker lamps (`T_Lamp`: side stacks, roof lamps, parking lamps) glow with the headlights (emission 1.6). The models have one lamp material, so the triangles are copied into two overlay meshes (`MarkerGlowAmber` / `MarkerGlowWhite`, 4 mm out along the face normal) and coloured per lamp (connected piece, vertices welded by position): amber if the lamp is > 0.8 m above the headlight centres (roof lamps) or > 0.18 m further out (fender / corner turn signals), else warm white (parking lamps). Result: KamAZ side stacks + roof amber, low bumper lamps white; ZIL-130/131 and KrAZ fender lamps amber; GAZ-53/66 and Ural white. The red submesh glows dim too, which lights front red markers (GAZ-66); the rear red boxes are under their overlay boxes.
- Gun trailers: `Trailer_RedLamp` (tail + red side markers) glows like the tail lamps, `Trailer_Amber` (rear turn signals, side markers) glows amber with the headlights, both per-submesh property blocks (trailer paint uses other slots). Reverse lamps: a white box inboard of each rear red lamp, past the amber turn signal (only lamps within 6 cm of the rearmost red point count, so side markers are ignored). Needs Read/Write on `TR_Gun_Trailer.fbx` / `TR_Heavy_Trailer.fbx` (turned on 2026-11-01).
- Night only (Night > 0.05), local truck: red point light at the tail while braking (3 / 7 m), white spot backwards while reversing (40 / 26 m). Off in daylight to save lights. The tail is the last trailer's `Hitch_Rear` marker (+0.15 m up, direction front hitch -> rear hitch) when a trailer is attached, else the truck's tail lamps; placed in world space every frame, so it follows the trailer's swing.
- Everything goes dark when the truck is dead.

## Decisions
| Decision | Why |
|---|---|
| Find lamps from materials, not per-truck numbers | 8 chassis, cab faces were just reworked; no new data to maintain |
| Overlay boxes for tail/reverse, MPB for lenses | lenses are round (box would look square); red boxes are simple boxes |
| Reverse lamps generated in code, no Blender request | tiny boxes, read fine at PS1 resolution |
| Tail dim 0.25 vs brake 2.6 | at 0.7 the emission already saturated and braking did not read |

## Known gaps
- Marker colour is a position rule, not the real lamp spec of each truck model.
- Other trucks (hidden trucks, wrecks, menu backdrop) have no lamp logic.
- Brake/reverse ground light balance not checked on real terrain.

## Implementation log
- 2026-11-01: first version (TruckLights.cs, headlight spots moved onto the lenses).
- 2026-11-01: marker lamps glow with the headlights; brake/reverse lights move to the last trailer's tail (`TruckTrailers.HitchOf/RearHitchOf`). Seen in Play Mode on KamAZ + 1 trailer.
- 2026-11-01: trailer reverse lamps + amber trailer markers (trailer FBX Read/Write on); marker lamps split amber/white per lamp. Seen in Play Mode on gun and heavy trailers, ZIL-130, KamAZ, GAZ-53, Ural, KrAZ.
- 2026-11-10: a torn-off rear lamp also kills the reverse lamp box of its side; the real brake / reverse lights halve with one lamp left and move to the working lamp (none left = dark). Headlight beams already died per side. Compiles; not play-tested.
