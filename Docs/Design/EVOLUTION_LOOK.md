# Evolution look (striped ants)

Status: implemented, not yet compiled/verified in the editor.

Evolved ants keep their natural colour and get zebra/tiger stripes in the evolution colour (green, blue, red, tier 4+ black). Code: `Evolution.StripeColor/StripeCoverage`, `AntManager` (`SetStripes`, `TierBlock`, `ApplyTint`, `MakeElite`), `Shaders/Ps1/Ps1Lit.shader` (`_StripeColor` rgb + a = coverage, `_StripeParam` x = frequency, y = phase). Stripes are bands along object z wobbled by x/y; coverage grows with tier; 4 phase variants per tier picked by ant hash (shared MaterialPropertyBlocks, no per-ant allocation).

Known gaps: anthill dome still uses the old full tint (`AnthillView`); exploder/leaf/burrower/spitter role blocks have no stripes.

Visual application (`ApplyTint`, `SetFlash`, `RoleStripeBlock`) is in `Assets/Scripts/Game/AntManager.Animation.cs`; stripe definitions, material caches and elite setup remain in AntManager.cs. See [animation contract](ANT_ANIMATION_FIX.md#development-contract).

## Implementation log
- Stripes replace the full evolution tint on ants (shader + blocks).
- 2026-10-28: stripes switched off (`StripeCoverage` returns 0) after a report that evolved ants "glow and lose the pixel texture"; old formula kept in a comment. Not play-tested.
- 2026-11-07: stripes back on (user: evolved ants should be green / blue / red / black, they looked plain white-ish): coverage 0.38 / 0.46 / 0.55 / 0.55 for tiers 1-4, and the shader paint now keeps the texture luminance (`stripe colour * (0.3 + luma * 1.2)`, 85% blend) instead of a flat 90% colour, which is what read as a glow. Not play-tested; tune `StripeCoverage` / the paint line in `Ps1Lit.shader` if too strong.
- 2026-11-07: evolved exploders / leafcutters / burrowers / spitters get their tier stripes too: `AntManager.RoleStripeBlock` caches a role-colour + stripe block per (role, tier, variant). Not play-tested.

- 2026-11-08: tier blocks no longer override _BaseColor (was white), so the ant keeps its own skin colour under the stripes.

- 2026-11-16: Moved unchanged tint/flash/role-stripe application methods into AntManager.Animation.cs; cache fields remain in AntManager.cs. Structural compile passed; no new visual verification.
