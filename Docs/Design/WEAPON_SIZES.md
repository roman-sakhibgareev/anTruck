# Weapon size groups (small / medium / big)

**Status:** built 2026-11-06; compiled, not play-tested.

## Where the code is
- `WeaponDefinition.Size` (enum `WeaponSize`), derived, nothing stored in assets. Names: `SizeName` (garage heading), `SizeAdjective` (fit message).
- Garage: `GarageView` weapon list is split into sections, header rows (`Option.header`) are not selectable. Single -> x2 -> x4 stay together, catalog order inside a section.
- Mount rules: `TruckPlatforms.MountMaxSize`, checked first in `TruckWeapons.FitProblem`; small trailer in `TruckTrailers.FitProblem`. The old weight limits still apply on top.

## Groups
| Group | Rule | Guns |
|---|---|---|
| Small | caliber < 20 mm | Maxim, DShK, KPVT, SPAS-12, minigun |
| Medium | 20-37 mm, RPG-7 | RPG-7, 72-K, ZU-23, ZK453, 61-K, AZP-23, 2A11, 20/30 mm cannons |
| Big | > 37 mm, rockets except the RPG-7, rotary guns | S-68, ship cannon, 80 mm, howitzers, rocket pods and artillery, Burya-6 |

All tiers of a gun share its group.

## Mount rules
| Mount | Takes |
|---|---|
| Main | any |
| Cab ring | small; medium on chassis with at least 6 t payload, up to 1.2 t per gun |
| Tail pintles | small (medium on trucks with 6 t payload or more, same threshold as the old weight limit) |
| Small trailer | small + medium, plus the Burya-6 (existing exception) |
| Heavy trailer | any (weight limit as before) |

## Decisions and deviations
| Choice | Why |
|---|---|
| Group derived from caliber, not stored | New guns sort themselves; boundaries live in one getter |
| Rockets and rotary guns forced Big | Caliber alone would put the 20 mm Burya in medium |
| Weight limits kept next to the size rule | Payload and mount weight caps are separate, unchanged mechanics |

## Known gaps
- Cab-ring medium weapons require at least 6 t payload (Ural-4320, KamAZ-5320, KrAZ-255, Killdozer); lighter chassis keep small weapons only. Total payload and cradle-clearance checks still apply.
- Not play-tested: garage headings with scrolling, fit messages, saved loadouts that now break a mount rule (a saved gun on a mount it no longer fits is dropped by the usual fit check on load).

## Implementation log
- 2026-11-06: first version.
- 2026-11-06: garage weapon list restyled: group headings with a mount hint, amber x2/x4 tier badges, row line shows volley damage (barrels x), rate, range, magazine; details start with a size/caliber/barrels line and compare damage per volley; "не по размеру" tag for guns too big for the mount. UiAudit not run yet.
- 2026-11-06: list order inside a group: guns by caliber, rotary gun, rockets; RPG-7 moved to medium.
