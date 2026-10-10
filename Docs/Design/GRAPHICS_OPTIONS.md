# Graphics options

**Status:** built and compiled; applier values verified in Play Mode via eval, menu page checked by screenshot. Visual effect of each option in actual gameplay, FPS cost and swarm ghosting NOT yet tested.

## Where the code is
- `Assets/Scripts/Game/GameSettings.cs` - `gfx.*` PlayerPrefs (`GfxEnhanced`, `ShadowQuality`, `AntiAliasing`, `UpscalerStp`, `RenderScaleTenths`, `Ssao`, `Bloom`, `MotionBlur`, `Vignette`, `FogHalves`/`FogScale`). Setters call `GraphicsApplier.Apply()`.
- `Assets/Scripts/Game/GraphicsApplier.cs` - runtime bootstrap (`AfterSceneLoad`), re-applies every 2 s (cameras/Volumes appear later). Sets URP asset shadow distance/map/render scale/upscaler, camera AA, Volume overrides (Bloom/MotionBlur/Vignette), SSAO renderer feature. Captures the asset's original values and restores them on destroy so the editor asset stays unmodified.
- `Assets/Scripts/Game/Environment/DayNightCycle.cs` `ApplyFog` - weather fog density x `GameSettings.FogScale`.
- `Assets/Scripts/Game/UI/MenuUI.cs` - "Графика" button in Settings, `BuildGraphics` page (reuses `ToggleRow`/`StepperRow`).
- `Assets/Scripts/Game/Ants/DebugOverlay.cs` - F1 toggles: master, shadows, AA, STP, SSAO.

## Defaults
Every default reproduces the original look (shadows tier 0 = asset's 50 m / 2048, AA off, STP off, scale 100%, post-process on, fog x1). Master switch "Улучшенная графика" off forces the original look regardless of the other values.

## Decisions and deviations
| Decision | Why |
|---|---|
| Shadow tiers 50 / 100 / 150 m, map 2048 / 2048 / 4096 | Tier 0 keeps the asset value so nothing changes until the player opts in. 4 cascades already in the asset. |
| AA choices Off / SMAA / TAA (no MSAA) | PC renderer is Deferred; MSAA does not apply. |
| AA forced off while STP is on | STP does its own temporal AA. |
| Uses `urp.upscalingFilter` (obsolete with `ENABLE_UPSCALER_FRAMEWORK`) | Define is not set in this project, so the old API is the live one; warning suppressed. Revisit if that define is enabled (use `upscalerName` + `STPIUpscaler`). |
| SSAO toggled via `Resources.FindObjectsOfTypeAll<ScreenSpaceAmbientOcclusion>()` + `SetActive` | No public renderer-feature list; avoids a second renderer asset. |
| Volume overrides use `volume.profile` (runtime clone) | Shared `SampleSceneProfile.asset` is not edited. |
| Fog setting scales weather fog only (0 = none, x1 = original) | The scene's base fog is off; the only fog is DayNightCycle's weather/haze. |
| Earlier chat claim "add SSAO" corrected | SSAO was already on in `PC_Renderer.asset`; only a toggle was added. |
| Graphics on its own menu page | Settings plate was full. |

## Known gaps
- Not play-tested visually: shadow range at 150 m, TAA/STP ghosting on ant swarms and fast truck, motion vectors for GPU-instanced ants.
- FPS cost of High shadows / TAA / STP not measured (use `PerfTest`).
- Menu camera gets the same AA mode as the game camera (applied to all Game cameras).
- No Mobile-specific limits; Mobile asset untouched.
- Tooltips in the menu are one-line only; `ENABLE_UPSCALER_FRAMEWORK` path untested.

## Process notes
- No scene rebuild needed (everything is runtime). Preferences persist in PlayerPrefs.
- `Assets/Prototype/Ants/AntAnimator.controller` was already modified before this work and is deliberately not part of the commit.

## Implementation log
- 2026-10-10: settings, applier, fog scale, menu page, F1 toggles. Compiled clean. Eval test: tier 2 -> 150 m/4096, TAA applied to camera, SSAO/Bloom off, master off restores 50 m/2048, AA none, SSAO on; URP asset unchanged after exit.
