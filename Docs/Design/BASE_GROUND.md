# Base ground colour shifts

**Status:** fixed 2026-10-17 (shader change, seen in Play Mode at the base). It was NOT overlapping textures / z-fighting.

## The report
The ground at the player base "changes colours weirdly". Question: one solid texture, or several surfaces lying on top of each other?

## Findings
- Base ground is one surface: `Base/Pad` (80x80 m box, y 0..0.06, material `BasePad`, plain grey, no texture) lying on the terrain, which is exactly flat there (heights sampled on a 1 m grid under the pad: all 0.0004 m). Pad is 6 cm above the terrain; camera near/far 0.3/2200 with reversed-Z, no fighting visible.
- Other renderers at the base ground (listed in Play Mode): hangar floor (top y 0.09), fuel station apron (0.09) and island, turntable, `LampPool` quads (night lamp discs at y 0.07/0.21, `Sprites/Default`, off by day). All are thicker boxes / distinct heights, none coplanar with the pad. No ghost duplicates found.
- Real cause: the PS1 look quantises colour to 4 bits per channel **per channel**, in gamma space, with no dither, in `Ps1Lit.shader` (every lit surface) and again in `Ps1Post.shader`. The pad is a flat colour whose only variation is a smooth light gradient (sun angle, lamps, headlights, ambient) that is tinted (warm lamps, cool ambient). R, G and B cross their steps at different places, so one flat grey showed purple, red, olive and black bands/rings that move with time of day and with the truck. With Pixelation = Off (8 bits) the same view is smooth, which confirmed it. Captured at dawn, noon, dusk and night: the purple ring at night and the olive ellipse at dusk were this.

## Where the code is
- `Assets/Shaders/Ps1/Ps1Lit.shader` (end of `Frag`) and `Assets/Shaders/Ps1/Ps1Post.shader` (quantise step).

## Decisions and deviations
| Choice | Why |
|---|---|
| Quantise only the brightest channel and scale the other two with it (hue-preserving banding) instead of rounding R, G, B separately | Keeps the chunky PS1 brightness steps but removes the tint flips. The pad and every other tinted gradient stay one hue. |
| Same change in both Ps1Lit and Ps1Post | Post re-quantises after contrast/saturation; leaving it per-channel would bring the hue shifts back. |
| Pad, terrain, scene untouched | Nothing overlapped; no scene change needed. |
| Did not re-add dither | Removed on purpose earlier (dotted pattern). |

## Known gaps
- Whole-game look changes slightly: textures are no longer snapped per channel (colours of albedo texels can differ by up to one step from before). Not compared across all scenes; only the base yard at four times of day was captured.
- Low pixelation tiers (5 bits) should improve the same way; not captured.
- The sharp dark band behind the wall at dusk is the wall's hard sun shadow (by design), not a bug.
- Driving over terrain/roads with the new quantiser not captured.

## Process notes
- Shaders only; no recompile or scene rebuild. Save slot 1 was backed up and restored after the test (NewGame wipes it). Test hour overrides were in the Play Mode session only, Pixelation was set back to 2.

## Implementation log
- 2026-10-17: investigated (renderer list at the base, terrain flatness, hour captures, Pixelation 0 comparison), switched both quantisers to hue-preserving, re-captured 13:00 and 22:00 at the base.
