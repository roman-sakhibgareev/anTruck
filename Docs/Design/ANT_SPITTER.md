# Acid spitter (AntRoleType.Spitter)

**Status:** acid glob made dodgeable (partial lead, spread, ground marker). Compiles; smoke-tested in Play Mode only (launch, burst, puddle, no exceptions). Not tuned by play with live spitters.

## Cause
The glob was already a real ballistic projectile (`AcidShots`, Elites.cs), not a homing/instant hit, and it never steered after launch. But it was aimed with a **full** lead (two-pass time-of-flight prediction `aim + velocity * t`) and no spread, so a truck holding course or speed was hit nearly every time, with no cue where it would land. That felt like a homing missile. (The Venom elite affix is only a bite poison, `ApplyVenom`; it does not spit.)

## Fix
- `AcidShots.Launch`: lead = `target.Velocity * t * spitLead` (new setting, default 0.35), then a random landing offset of up to `spitSpread` m (default 2.5). Min flight time 0.7 s (was 0.5).
- Ground marker: an orange disc at the landing spot, sized to the burst radius (`spitRadius`), pulsing until the glob lands; the glob itself pulses in size.
- Unchanged: wind-up 0.4 s with the Attack clip (`spitWindup`), speed 24 m/s, damage only if a truck is within `spitRadius` of the burst (or the glob touches a hull in flight), puddle afterwards.

## Where the code is
`Assets/Scripts/Game/Ants/Elites.cs` (`AcidShots`), `AnthillSettings.cs` (`spitLead`, `spitSpread`), `AntManager.cs` (`SpitterBehaviour`, `Spit`, unchanged).

## Tuning numbers
spitSpeed 20 (was 24), spitLead 0.35, spitSpread 3.5 (was 2.5), spitRadius 3, windup 0.9 (was 0.4), interval 2.8, range 48, flee 15.
Example: truck at 20 m/s, spitter 40 m away: flight ~1.7 s, shot lands ~12 m ahead of where the truck was at launch, while the truck has moved ~34 m, so a straight run is missed by ~20 m. A truck standing still or crawling (< ~4 m/s) is hit. A truck that drives toward the spitter can still run into the glob mid-flight (hull check), by design.

## Round 2 (2026-10-17): walls and sniper feel
- **Through walls (cause):** the spit never consulted `BaseDefense.LineBlocked`, so globs lobbed over the walls and the splash/hull check hit the truck inside the base.
- **Fix:** `SpitterBehaviour` starts no wind-up while the mouth-to-truck line is blocked (the ant walks closer at half speed instead); `AcidShots.Launch` refuses a blocked line; in flight a glob bursts at the wall segment it crosses; splash damage is skipped if a wall lies between burst and truck. Open gates do not block (LineBlocked already ignores them).
- **Less sniper:** wind-up 0.4 -> 0.9 s with the Attack clip plus a low squelch sound at wind-up start; speed 24 -> 20 m/s (longer flight); spread 2.5 -> 3.5 m. Values are written into `AnthillSettings.asset` too (the asset keeps old serialized values).
- **Round 3 (2026-11-01):** still leaked: `LineBlocked` is height-aware, so a glob arcing above a wall top passed, and acid puddles against a wall hurt trucks across it. All spitter wall checks now use the flat `BaseDefense.CrossesWall` (see BASE_WALLS.md log), puddle damage included. Compiled, not play-tested.
- Tested: at the base `LineBlocked` is true from all four sides to the truck, and `Launch` from outside spawns nothing. Not tested: in-flight wall burst, open-gate case, feel of the new numbers at the polygon with live spitters.

## Known gaps
- Balance not played with live spitters (the test session was on the menu with no ants); lead 0.35 may make them too harmless against fast trucks, raise `spitLead` toward 0.6 if so. Existing `AnthillSettings` assets pick up the new defaults (new fields).
- The marker uses the shared cube material (not an emissive shader) and was not viewed; it may be dim in daylight.
- Truck turning/reversing after launch was not simulated numerically.

## Implementation log
- 2026-10-17: partial lead + spread + landing marker; doc created.

- 2026-11-12: spit marker, splash and acid/toxic puddles (AcidShots/AcidPools in Elites.cs) now use pooled terrain-conforming GroundDecals (blobby edge, pulse via property block). High tier: closing inner ring, splash fan + mist, bubbling puddle with steam. Not play-tested.
