# PS1 style conversion

**Status:** Stage 1 DONE (2026-10-16): shader, `Ps1Style`, converter exist and render in a test. Stages 2-5 pending. Orchestrated: each stage runs in its own session, one at a time (they share shaders/renderer files).

## Target look (from `Docs/style/ref-*.webp`)
Native-resolution, clean output - NOT a low-res/pixelated framebuffer. The PS1 feel comes from the content and shading:
- Chunky low-res textures (64-128 px) with nearest filtering, no mipmaps blur, no normal/PBR maps. Large visible texels on surfaces.
- Flat, faceted low-poly shapes; vertex colour / per-vertex lighting (Gouraud), no per-pixel lighting, no specular.
- Vertex snapping (wobble) in clip space and affine texture warping on large polys.
- Hard geometry edges, no AA on geometry (or very light), 15-bit colour banding + ordered dither.
- Short-range dark fog, saturated colour, crushed blacks, strong coloured light (red alarm scenes).
- Post: slight barrel distortion + edge vignette, mild chroma bleed, faint scanline/grain. Subtle; must not blur the image.
- Particles/fire: soft 2D sprites with dither, additive.

## Stages (each one session, <= ~40 min, no endless testing: one compile check + 1-2 screenshots max)
| # | Stage | Done when |
|---|---|---|
| 1 (DONE) | Core PS1 shader (URP, Shader Graph or HLSL): vertex snap, affine warp (toggle), vertex-lit, nearest texture, dither/colour quantize, fog. Material converter editor tool (swap Lit -> PS1 keeping base map/colour). Runtime `Ps1Style` settings class. | shader compiles, one test material renders in scene |
| 2 | Apply to world: truck, ants, hives, props, terrain, hangar/base via converter + runtime swap for runtime-created materials. Texture import postprocessor (downscale cap 128, point filter, no mips). | whole scene uses PS1 materials, screenshot |
| 3 | Lighting & atmosphere: vertex-light budget, fog tuning per day/night/weather, sky, shadows (blob or hard low-res), disable SSAO/bloom-heavy bits in PS1 mode. | screenshot day + night |
| 4 | Post-process: full-screen renderer feature (colour depth, dither, barrel distortion, chroma, grain). Keep native resolution. | screenshot |
| 5 | FX, UI, menu: particles/impacts/damage numbers/blood to PS1 sprites; check UI stays readable; Graphics page toggle "PS1 style" + intensity sliders; Help/doc updates, final doc, memory. | toggle works in menu |

## Where the code is
- `Assets/Shaders/Ps1/Ps1Lit.shader` - `Ps1/Lit`. Passes: ForwardLit (UniversalForward, drawn after the deferred pass), ShadowCaster, DepthOnly, DepthNormals. Material props: `_BaseMap/_BaseColor/_EmissionColor`, `_Cutoff` + keyword `_ALPHATEST_ON` (`_AlphaClip`), `_Surface/_SrcBlend/_DstBlend/_ZWrite` (blend), `_Cull`, `_Lit` (vertex-light amount), `_Snap` (per-material snap strength), `_TexelRes` (virtual texel grid, 0 = native), `_VertexColorMul`, keyword `_PS1_AFFINE` (noperspective UVs).
- Globals (set by `Ps1Style.Push()`): `_Ps1_Enabled`, `_Ps1_Snap` (grid xy, strength z), `_Ps1_Colour` (bits, dither), `_Ps1_Fog` (override, start, end), `_Ps1_FogColor`.
- `Assets/Scripts/Game/Ps1Style.cs` - static settings (`Enabled, SnapStrength, SnapGrid, ColorBits, DitherStrength, OverrideFog, FogStart/End/Color`), auto-created MonoBehaviour (RuntimeInitializeOnLoadMethod), pushes every frame. Helpers: `Ps1Style.Convert(Material, affine=false)`, `ConvertRenderer(Renderer)`, `ConvertHierarchy(GameObject)`, `IsPs1`, `SetTransparent`.
- `Assets/Scripts/Editor/Ps1MaterialConverter.cs` - menu Tools/PS1/Convert Selected Materials, Convert ALL Project Materials (asks to confirm), `ConvertFolder(path)` for CLI. Skips FBX-embedded and package materials. NOT run on the project yet.

## Decisions and deviations
| Decision | Why |
|---|---|
| Native resolution, no low-res RT | User: "not pixelated". Look comes from shader/texture/geometry. |
| Every effect behind `Ps1Style` toggle/intensity | Lets the user compare with the original look; default decided in stage 5. |
| Hand-written HLSL, forward pass only (no GBuffer pass) | Deferred renderer draws UniversalForward passes of such shaders after the deferred lighting; vertex lighting makes a GBuffer pass pointless. |
| Snap = screen grid 320x240 (virtual), applied in clip space | Visible wobble without touching framebuffer resolution. Tunable via `Ps1Style.SnapGrid`. |
| Affine is a per-material keyword (`noperspective`), default off | Affine on big ground polys looks broken; stage 2 enables it only on props/vehicles. |
| Dither + 5-bit quantise done in gamma space (LinearToSRGB) | Project is linear colour space; quantising linear values would band far too coarsely in darks. |
| Fog: per-vertex factor; uses scene fog unless `Ps1Style.OverrideFog` | DayNightCycle owns scene fog; stage 3 decides per-time-of-day tuning. |
| Texture sampling via inline `sampler_point_repeat` | Nearest filtering regardless of the texture import settings; stage 2 still downscales textures so texels are chunky. |

## Known gaps
- Additional lights: loop uses `_ADDITIONAL_LIGHTS(_VERTEX)` variants capped at 4; with the Deferred renderer the forward pass may receive 0 extra lights - not verified. Main light + SH ambient confirmed working. Main light has no shadow reception (PS1-style; stage 3 may add).
- Vertex lighting looked fairly flat/bright in the one test (daylight + ambient); stage 3 tunes light balance.
- Ants: not GPU-instanced via DrawMeshInstanced in code (only Blood/TyreTracks use it); shader has `multi_compile_instancing` and SRP-Batcher-compatible CBUFFER, but skinned/animated ant meshes and per-instance colour (MaterialPropertyBlock) not tested. Vertex snapping runs on the skinned result, fine in theory.
- Not tested: transparent variant visually, alpha clip, emission, build (shader variant stripping: keywords use multi_compile_local so they survive), Forward+/other platforms (`noperspective` needs D3D11/Vulkan/modern Metal).
- DepthNormals pass writes view-space-ish world normals only; SSAO result with PS1 objects unchecked. Shadow caster has no snapping so shadows are smooth-edged vs wobbling mesh.
- Only 1 test screenshot (cube/sphere/capsule, 160x90 snap grid, affine on): stair-stepped silhouette, nearest texels and affine warp visible; no console errors.

## Process notes
- Stage 2: call `Ps1Style.Convert/ConvertRenderer` for runtime-created and FBX-embedded materials (runtime creates instances, does not edit assets). Run the editor converter on project .mat files then.
- Test recipe: create primitives in edit mode via `unity command eval_file`, `Ps1Style.Push()` manually (the runtime component only exists in play mode), `capture_game_view`, destroy objects (scene was not saved).
- Pre-existing uncommitted changes (SampleScene.unity, PC_RPAsset.asset, ProjectSettings, DayNightCycle, etc.) are not ours; commit only own files.

## Implementation log
- 2026-10-16: plan written.
- 2026-10-16 stage 1: shader + Ps1Style + converter built, compiled clean, one test screenshot OK. Committed without running the converter.
