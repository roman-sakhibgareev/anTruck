# Graphics options

**Status:** built and compiled; applier values verified in Play Mode via eval, menu page checked by screenshot; GPU cost measured once in the editor (see Measurements). Visual quality in gameplay and swarm ghosting NOT yet checked.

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

## Measurements (2026-10-10, editor Play Mode, RTX 4080 SUPER / i7-13700F, 1328x747 game view, 300 model ants, single 6 s run each)
`PerfTest.BeginGraphics()` (or `-gfxperf` in a player) runs each case with `GameSettings` set; results in `perf_gfx.txt`.

| Case | GPU ms | CPU main ms | tris |
|---|---|---|---|
| master OFF | 3.35 | 7.06 | 725k |
| shadows 0 (50 m) | 3.31 | 7.53 | 744k |
| shadows 1 (100 m) | 3.64 | 8.71 | 1038k |
| shadows 2 (150 m, 4k) | 4.70 | 9.01 | 1092k |
| SMAA | 3.61 | 8.20 | 732k |
| TAA | 4.09 | 8.18 | 793k |
| STP 100% | 3.11 | 8.19 | 765k |
| STP 70% | 4.00 | 8.21 | 678k |
| scale 70% no STP | 2.50 | 8.23 | 604k |
| shadows 2 + TAA | 5.22 | 9.92 | 1059k |
| shadows 2 + STP 70% | 5.29 | 10.25 | 1062k |

Reading: the frame is CPU-bound in the editor (fps 84-118), so compare GPU ms. Shadow tier 2 costs about +1.4 ms GPU and +350k tris (more shadow casters, mostly CPU: +2 ms main thread). TAA about +0.8 ms, SMAA about +0.3 ms. STP at 70% is not cheaper than native (about +0.7 ms vs 100%): on this GPU the upscaler pass costs more than the saved pixels; its value is on weak GPUs. Plain 70% scale is cheapest (-0.9 ms).

## Known gaps
- Not play-tested visually: shadow range at 150 m, TAA/STP ghosting on ant swarms and fast truck, motion vectors for GPU-instanced ants.
- Measurements are editor-only, one run per case, noisy (e.g. STP 100% below master OFF), fast GPU, small window. Re-measure on a weaker GPU and at 1080p/1440p before trusting the tier numbers.
- The standalone Development player run from a shell rendered a blank frame (0 tris, GPU 0.07 ms, ~600 fps), so those numbers were discarded; cause not found (window hidden or camera not active when launched headless-style). `-gfxperf` and `-perftest` need a visible, focused player window.
- Menu camera gets the same AA mode as the game camera (applied to all Game cameras).
- No Mobile-specific limits; Mobile asset untouched.
- Tooltips in the menu are one-line only; `ENABLE_UPSCALER_FRAMEWORK` path untested.

- Enemy view distance slider (x1..x10, default x4, untested in play): `GameSettings.AntViewRaw`; `AntManager.RefreshViewDistance` divides the last LOD (cull) screen-height threshold by it on all ant LODGroups. Not for hives/props. Cost: more ants drawn at range (CPU/GPU not measured). Fog may still hide far ants.
- Sliders (menu + F3 tuning panel) got an invisible full-row hit image so a click anywhere on the row jumps the handle (before only the thin track band and handle were clickable). Untested in play.

## Process notes
- No scene rebuild needed (everything is runtime). Preferences persist in PlayerPrefs.
- `Assets/Prototype/Ants/AntAnimator.controller` was already modified before this work and is deliberately not part of the commit.

## Implementation log
- 2026-10-10: settings, applier, fog scale, menu page, F1 toggles. Compiled clean. Eval test: tier 2 -> 150 m/4096, TAA applied to camera, SSAO/Bloom off, master off restores 50 m/2048, AA none, SSAO on; URP asset unchanged after exit.
- 2026-11-01: FPS limit row (30 / 60 / Без огр., `GameSettings.FpsLimit` pref `gfx.fps`, default unlimited; capped modes turn vSync off; applied in `GraphicsApplier.ApplyNow`). Every multi-choice row (shadows, grass, AA, fog, day view, stats panel, resolution) is now a stepped slider (`MenuUI.ChoiceSliderRow`, `ResolutionSlider` applies on release); on/off rows stay buttons. Checked by menu screenshot only.

## PS1 style
PS1 look is permanent (no toggle). It overrides render scale, upscaler, AA, SSAO, bloom, motion blur and vignette rows on this page (now ineffective). See PS1_STYLE.md.

## 2026-10-17 Pixelation option (replaces the dead "Масштаб рендера" row)
**Status:** built, compiled, checked in Play Mode at open ground (300,300) at all four levels.
**Why:** a player on v0.1.6 asked how to turn pixelation off. The old render-scale row did nothing (PS1 look forced `Ps1Style.PixelScale` = 0.5), so there was no control at all.
**What changed 0.1.4 -> 0.1.6 (audit):** render scale 0.5 and 64 px world texture cap did NOT change. Changed: 4x4 Bayer dither removed from `Ps1Lit`/`Ps1Post` (492524c) so the 4-bit colour quantise now shows as hard colour bands, which reads as more "posterised"; ground texels doubled (32 -> 16 per tile, 30154aa) so the ground is chunkier; vignette moved after the quantise (de58ad0). So the overall look is slightly more pixelated mostly because of the visible banding and bigger ground texels, not a lower resolution.
**Where the code is:** `GameSettings.Pixelation` (`gfx.pixel`, 0..3, default 2); tables `Ps1Style.PixelNames/PixelScales/PixelBits/PixelGroundRes`; `GraphicsApplier.ApplyNow` applies scale + `Ps1Style.ColorBits` + `Ps1WorldApplier.SetGround(res)` (rebuilds the terrain layer clones live); menu row "Пикселизация" in `MenuUI` Graphics page.
| Level | Render scale | Colour bits | Ground texels / 6 m tile |
|---|---|---|---|
| Выкл (0) | 1.0 | 8 | 64 |
| Низкая (1) | 0.75 | 5 | 32 |
| Средняя (2, default) | 0.5 | 4 | 16 |
| Высокая (3) | 0.35 | 4 | 8 |
| Decision | Why |
|---|---|
| Default = Средняя (the current 0.1.6 look) | Dither stays removed (user hated the dots); no way to get back the old look except lower levels. Low is the closest to the pre-banding feel. |
| `RenderScaleTenths` property kept | PerfTest still uses it; it is not shown in the menu any more. |
**Known gaps:** World (prop/vehicle) textures keep the 64 px cap at every level (not scaled by the option); sky pixel clouds and the menu backdrop ground are not affected; HUD/UI never pixelated. Level 0 still uses flat PS1 lighting and point-filtered 64 px textures, so it is "less pixelated", not a realistic look. Not seen in a built player; dusk/night not captured; no per-level performance numbers (lower scale should be cheaper).

- 2026-11-09: enemy draw distance slider extended to x13 (was x10).
