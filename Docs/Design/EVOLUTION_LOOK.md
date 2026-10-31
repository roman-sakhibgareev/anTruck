# Evolution look (striped ants)

Status: implemented, not yet compiled/verified in the editor.

Evolved ants keep their natural colour and get zebra/tiger stripes in the evolution colour (green, blue, red, tier 4+ black). Code: `Evolution.StripeColor/StripeCoverage`, `AntManager` (`SetStripes`, `TierBlock`, `ApplyTint`, `MakeElite`), `Shaders/Ps1/Ps1Lit.shader` (`_StripeColor` rgb + a = coverage, `_StripeParam` x = frequency, y = phase). Stripes are bands along object z wobbled by x/y; coverage grows with tier; 4 phase variants per tier picked by ant hash (shared MaterialPropertyBlocks, no per-ant allocation).

Known gaps: anthill dome still uses the old full tint (`AnthillView`); exploder/leaf/burrower/spitter role blocks have no stripes.

## Implementation log
- Stripes replace the full evolution tint on ants (shader + blocks).
- 2026-10-28: stripes switched off (`StripeCoverage` returns 0) after a report that evolved ants "glow and lose the pixel texture"; old formula kept in a comment. Not play-tested.
