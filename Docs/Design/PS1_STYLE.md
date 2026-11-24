# PS1 style conversion

> **2026-11-16 runtime preparation removal (supersedes older runtime-applier descriptions below):** recurring truck renderer scans and the automatic terrain-layer sweep are removed. Terrain tiles/remaps are prepared on assets in the Editor and by the terrain builder. Runtime texture resizing/readback and pooled-material conversion APIs are removed. Imported models retain their baked UV/material appearance; procedural objects still initialize their materials at creation, including object-space mapping for moving parts. The existing tile shader, fog and lighting remain. Verified 2026-11-16: compilation passed; five baked terrain layers retain their texture/tiling/tints, procedural truck materials retain texture/color/object-space mapping, and already-moving materials are reused. No Play Mode, visual comparison, or FPS profiling was performed.

> **2026-11-15 renderer lifecycle fix:** `Ps1PostFeature` is now a persistent subasset of the PC/mobile renderers, installed by `Editor/Ps1PostFeatureSetup.cs`. Runtime injection was removed because it left missing feature references in the assets after reload. Two Play/Stop cycles, gameplay smoke checks, and a script reload passed. See `RENDERER_FEATURE_LIFECYCLE.md`; older stage-4 injection notes below are historical.

> **2026-10-27 REVISION (wins over everything below): Godot-port tile look.** Pixelation, colour quantisation and the `Ps1/Post` pass are gone (render scale 1, `Ps1Style.PostIntensity = 0`, Pixelation menu row and `GameSettings.Pixelation` removed). `Ps1/Lit` (name kept) now maps a small point-sampled tile in WORLD space by the dominant face-normal axis x material colour x chunky world grunge, flat face lighting, per-pixel fog. Tiles: `Assets/Resources/Style/{siding,ground,paint,dirt,chitin}.png` (+ `g_*` baked ground tiles for terrain layers). Tile / tiling per material is picked by name in `Ps1Style.PickTile`; materials with a real texture keep mesh UVs (`_WorldMap = 0`). `Ps1WorldApplier` restyles tile-less materials and swaps terrain layers to the `g_*` tiles (6.25 m per tile). Fog/sky/shadows (`Ps1Atmosphere`) and night vision untouched. Known gaps: tile choice is a name heuristic (some props may show the wrong tile, e.g. mounds as planks in the menu), glass is opaque, palette approximated, night/weather/trucks not yet reviewed in game.

**Status:** PS1 is THE look (2026-10-16 revision): always on, no Graphics-page switch, no wobble (vertex snap and affine UVs removed), 3D rendered at `Ps1Style.PixelScale` (0.5) of the screen with point upscaling, flat face-lit shading, 4-bit colour. Built in 5 stages, then reworked after user feedback (see the Revision section). Per-stage plan text below is historical; where it conflicts, the Revision wins.

## Target look (from `Docs/style/ref-*.webp`)
**(Superseded: the user wants visible chunky pixels, so the 3D image is now rendered at half resolution and point-upscaled; still no wobble/warping.)** Original plan: native-resolution, clean output. The PS1 feel comes from the content and shading:
- Chunky low-res textures (64-128 px) with nearest filtering, no mipmaps blur, no normal/PBR maps. Large visible texels on surfaces.
- Flat, faceted low-poly shapes; vertex colour / per-vertex lighting (Gouraud), no per-pixel lighting, no specular.
- ~~Vertex snapping (wobble) and affine texture warping~~ REMOVED (user: no wobble, no artifacts).
- Hard geometry edges, no AA on geometry (or very light), 15-bit colour banding + ordered dither.
- Short-range dark fog, saturated colour, crushed blacks, strong coloured light (red alarm scenes).
- Post: light vignette only (barrel, chroma, grain, scanline are 0 now). Must not blur the image.
- Particles/fire: soft 2D sprites with dither, additive.

## Stages (each one session, <= ~40 min, no endless testing: one compile check + 1-2 screenshots max)
| # | Stage | Done when |
|---|---|---|
| 1 (DONE) | Core PS1 shader (URP, Shader Graph or HLSL): vertex snap, affine warp (toggle), vertex-lit, nearest texture, dither/colour quantize, fog. Material converter editor tool (swap Lit -> PS1 keeping base map/colour). Runtime `Ps1Style` settings class. | shader compiles, one test material renders in scene |
| 2 (DONE) | Apply to world: truck, ants, hives, props, terrain, hangar/base via converter + runtime swap for runtime-created materials. Texture import postprocessor (downscale cap 128, point filter, no mips). | whole scene uses PS1 materials, screenshot |
| 3 (DONE) | Lighting & atmosphere: vertex-light budget, fog tuning per day/night/weather, sky, shadows (blob or hard low-res), disable SSAO/bloom-heavy bits in PS1 mode. | screenshot day + night |
| 4 (DONE) | Post-process: full-screen renderer feature (colour depth, dither, barrel distortion, chroma, grain). Keep native resolution. | screenshot |
| 5 (DONE) | FX, UI, menu: particles/impacts/damage numbers/blood to PS1 sprites; check UI stays readable; Graphics page toggle "PS1 style" + intensity sliders; Help/doc updates, final doc, memory. | toggle works in menu |

## Where the code is
- `Assets/Shaders/Ps1/Ps1Lit.shader` - `Ps1/Lit`. Passes: ForwardLit (UniversalForward, drawn after the deferred pass), ShadowCaster, DepthOnly, DepthNormals. Material props: `_BaseMap/_BaseColor/_EmissionColor`, `_Cutoff` + keyword `_ALPHATEST_ON` (`_AlphaClip`), `_Surface/_SrcBlend/_DstBlend/_ZWrite` (blend), `_Cull`, `_Lit` (vertex-light amount), `_Snap` (per-material snap strength), `_TexelRes` (virtual texel grid, 0 = native), `_VertexColorMul`, keyword `_PS1_AFFINE` (noperspective UVs).
- Globals (set by `Ps1Style.Push()`): `_Ps1_Enabled`, `_Ps1_Snap` (grid xy, strength z), `_Ps1_Colour` (bits, dither), `_Ps1_Fog` (override, start, end), `_Ps1_FogColor`.
- `Assets/Scripts/Game/Ps1Style.cs` - static settings (`Enabled, SnapStrength, SnapGrid, ColorBits, DitherStrength, OverrideFog, FogStart/End/Color`), auto-created MonoBehaviour (RuntimeInitializeOnLoadMethod), pushes every frame. Helpers: `Ps1Style.Convert(Material, affine=false)`, `ConvertRenderer(Renderer)`, `ConvertHierarchy(GameObject)`, `IsPs1`, `SetTransparent`.
- `Assets/Scripts/Editor/Ps1MaterialConverter.cs` - menu Tools/PS1/Convert Selected Materials, Convert ALL Project Materials (asks to confirm), `ConvertFolder(path)` for CLI. Skips FBX-embedded and package materials. Run on the project in stage 2 (193 .mat under Assets/Prototype).
- `Assets/Scripts/Game/Ps1WorldApplier.cs` (stage 2) - auto-created; sweeps new Mesh/SkinnedMesh renderers every `SweepInterval` (1 s), swaps Lit materials for cached PS1 copies (`Ps1WorldApplier.SweepNow()` to force), affine on only if bounds extents < `AffineMaxExtent` (8 m). Keeps originals; `Ps1Style.Enabled=false` restores them (and terrain settings), `true` re-applies. Terrain: layer diffuse textures -> point filter, `heightmapPixelError` >= 8.
- `Assets/Scripts/Editor/Ps1TextureImporter.cs` (stage 2) - postprocessor + menu Tools/PS1/Reimport World Textures: max 128, Point, no mips, for textures under Assets/Models, Prototype/Ants|Scenery|Materials, Resources/Debris|Orbs; skips non-Default types, names with normal/lightmap, /ui/.
- `Ps1Style.Convert` now converts only URP Lit / Simple Lit / Baked Lit / Standard (was: any URP shader).

- **Stage 3:** `Assets/Scripts/Game/Ps1Atmosphere.cs` (auto-created, order 200 so it runs after DayNightCycle): reads `DayNightCycle.Night/Hour` + `WeatherSystem.Cloud/Rain/Fog`; every frame while `Ps1Style.Enabled` sets `Ps1Style.OverrideFog` (+ linear `RenderSettings.fog` same range/colour so terrain fades too), banded sky material (`Assets/Shaders/Ps1/Ps1Sky.shader`, `Ps1/Sky`, top/horizon colours, 6 bands; horizon == fog colour), hard 1024 shadows (URP asset res + sun Soft->Hard), SSAO features off, bloom intensity x0.35. Everything restored on `Ps1Style.Enabled=false`. Public: `Ps1Atmosphere.Active/HorizonColor`, tuning statics (FogEndDay/Night/Storm/Thick, ShadowRes, BloomScale, Fog/Sky/Shadows/Post toggles).
- Shader light grade: globals `_Ps1_Light` (main gain, ambient gain, saturation, crush exponent), `_Ps1_Light2.x` (ambient floor); `Ps1Style.MainGain/AmbientGain/LightSaturation/DarkCrush/AmbientFloor` (1.35/0.7/1.4/1.15/0.05). Main lambert goes through smoothstep for contrast.
- `GraphicsApplier.cs`: 3 one-line guards (`!Ps1Atmosphere.Active`) so its 2 s re-apply does not undo shadow res / SSAO / bloom.active in PS1 mode.

- **Stage 4:** `Assets/Scripts/Game/Ps1PostFeature.cs` (ScriptableRendererFeature, Render Graph `RecordRenderGraph` + `AddBlitPass`, event AfterRenderingPostProcessing) + `Assets/Shaders/Ps1/Ps1Post.shader` (`Ps1/Post`). The feature is injected at runtime (`RuntimeInitializeOnLoadMethod`) by reflection into `m_RendererDataList[*].m_RendererFeatures` of the active URP asset, so PC_RPAsset/PC_Renderer are untouched (URP 17.6). Settings in `Ps1Style`: `PostIntensity` (0..1; pass skipped at 0 or `Enabled=false`), `PostBarrel .06, PostVignette .45, PostChroma .012, PostGrain .04, PostContrast 1.08, PostSaturation 1.12`; colour bits/dither reuse `ColorBits/DitherStrength`. Globals `_Ps1_Post`, `_Ps1_Post2`.

- **Stage 5:** `GameSettings.Ps1On` (`gfx.ps1`, default true) and `GameSettings.Ps1Strength` (`gfx.ps1.strength`, 0..10, default 10) - PlayerPrefs, read every frame by `Ps1Style.Update` into `Ps1Style.Enabled` / `Ps1Style.Level` (0..1). Level multiplies snap strength, dither and post intensity. UI: `MenuUI.BuildGraphics` two new rows (plate 960 high). FX textures: `ImpactFx.MakeSoftTexture` (12 px, point, 4 alpha steps), `Blood.MakeSplat` (24 px, point, no mips), `TyreTracks.MakeTexture` (point, no mips).

## Revision 2026-10-16 (user feedback: PS1 is the only look, chunkier, simpler, not wavy)
- **Removed:** vertex snap + `_Snap`, affine (`_PS1_AFFINE`, `_Ps1_Snap`, `_Ps1_Affine`, `AffineMaxExtent`), the `Стиль PS1` toggle and strength slider (MenuUI, `GameSettings.Ps1On/Ps1Strength`; old prefs `gfx.ps1*` are just ignored), `Ps1Style.Enabled` is now `const true`, `Level` gone, the WorldApplier original-material restore path and terrain restore.
- **Pixels:** `Ps1Style.PixelScale` (const, 0.5). `GraphicsApplier.ApplyNow` sets `urp.renderScale = PixelScale` and `upscalingFilter = Point` every 2 s (AA off, STP/render-scale/AA/SSAO/bloom/blur/vignette settings ignored). Screen Space Overlay UI is not part of the scaled image, so HUD/menus stay crisp (verified). The post shader runs at the low resolution with point sampling, so its Bayer dither is chunky too. Change the constant (0.4 = chunkier, 0.67 = finer) and recompile.
- **Colour:** `ColorBits` 5 -> 4, dither kept. Post: barrel 0, chroma 0, grain/scanline 0, vignette 0.3 (barrel zoom now 1.0 when barrel is 0 so no edge crop).
- **Simpler:** lighting moved to the fragment shader and uses the face normal (`ddx/ddy` of world position, oriented by the smooth normal) = flat faceted shading on all PS1 materials. Bloom off, SSAO off, motion blur off, URP vignette off, no AA. Textures max 64 px (was 128; point, no mips), `QualitySettings.lodBias` <= 0.5, terrain detail (grass) distance <= 40 m and density x0.5.

## How to tune
All in `Ps1Style` (code, or a debug eval): `PixelScale` (const, the main pixel-size knob), `ColorBits` (5 = PS1), `DitherStrength`, `MainGain/AmbientGain/LightSaturation/DarkCrush/AmbientFloor` (light grade), `PostBarrel/PostVignette/PostChroma/PostGrain/PostContrast/PostSaturation`, `PostIntensity`. Fog/sky/shadows: `Ps1Atmosphere` statics. There is no player-side switch any more.

## Decisions and deviations
| Decision | Why |
|---|---|
| ~~Native resolution, no low-res RT~~ | REVERSED 2026-10-16: user now wants visible pixels. Done with URP renderScale + Point upscaling, not a custom RT. |
| Every effect behind `Ps1Style` toggle/intensity | Lets the user compare with the original look; default decided in stage 5. |
| Hand-written HLSL, forward pass only (no GBuffer pass) | Deferred renderer draws UniversalForward passes of such shaders after the deferred lighting; vertex lighting makes a GBuffer pass pointless. |
| Snap = screen grid 320x240 (virtual), applied in clip space | Visible wobble without touching framebuffer resolution. Tunable via `Ps1Style.SnapGrid`. |
| Affine is a per-material keyword (`noperspective`), default off | Affine on big ground polys looks broken; stage 2 enables it only on props/vehicles. |
| Dither + 5-bit quantise done in gamma space (LinearToSRGB) | Project is linear colour space; quantising linear values would band far too coarsely in darks. |
| Fog: per-vertex factor; uses scene fog unless `Ps1Style.OverrideFog` | DayNightCycle owns scene fog; stage 3 decides per-time-of-day tuning. |
| Stage 2: world applier is a 1 s sweep, not per-spawn hooks | One place, catches every spawner (upgrades, tires, ammo packs, walls, loot, FBX props) without touching them. Cost: FindObjectsByType per second (22k slots, unmeasured). |
| Stage 2: one converted material copy per source material (x affine flag) | Keeps SRP batching; ConvertRenderer would instantiate per renderer. Tints use MaterialPropertyBlock `_BaseColor` everywhere in the code, so they keep working. |
| Stage 2: terrain keeps URP Terrain/Lit | Custom splat terrain shader needs instanced heightmap sampling (big). Instead point-filtered 64 px layer textures + coarser mesh (pixel error 8) = chunky faceted ground. No vertex snap/dither on ground until stage 4 post-process. |
| Stage 2: Unlit/Particles/Sprites/Terrain mats skipped | Health bars, muzzle flash, range ring, shell burst, debug lines (all Unlit .mat), tyre tracks/blood/orb trails (runtime Unlit), particles: stage 5 handles FX. |
| Texture sampling via inline `sampler_point_repeat` | Nearest filtering regardless of the texture import settings; stage 2 still downscales textures so texels are chunky. |

| Stage 3: fog/sky driven by new Ps1Atmosphere, DayNightCycle/WeatherSystem untouched | Those files carry unrelated uncommitted edits. Atmosphere overrides RenderSettings fog after them each frame; fog range per day/night/weather (day 240 m, night 110, storm 70, fog 38). |
| Stage 3: soft shadows off via sun light mode, not URP asset | `supportsSoftShadows` is read-only at runtime; PC_RPAsset must stay untouched. Shadow res set on the asset at runtime and restored. |
| Stage 3: SSAO disabled outright, not turned down | Feature settings are not exposed cleanly at runtime; PS1 shading is vertex-lit anyway. |

| Stage 4: runtime reflection injection instead of editing renderer asset | Renderer assets carry others' uncommitted edits. Uses private fields `m_RendererDataList/m_RendererFeatures/m_RendererFeatureMap` and `SetDirty`: can break on a URP upgrade. In a build it works the same (asset is in memory). |
| Stage 4: runs after URP post, on Game + SceneView cameras | Menu camera (MenuBackdrop) and game camera share PC_Renderer, both get it. Screen-space overlay canvases render after cameras, so HUD stays clean (verified). |
| Stage 4: quantise/dither/contrast in gamma space; 0.95 zoom inside barrel | Same reason as stage 1; zoom hides most of the black frame at the corners. |

| ~~Stage 5: default ON, switch~~ | REVERSED: always on, switch deleted. |
| Stage 5: one strength slider (snap + dither + post together), no separate post slider | Keeps the page short; individual values stay in code (How to tune). |
| Stage 5: Ps1Style.Enabled is overwritten from the pref every frame | Single source of truth; debug code must set `GameSettings.Ps1On` instead of `Ps1Style.Enabled`. |
| Stage 5: FX = textures only (point filter, 12-24 px, stepped alpha) | Particle shaders stay `Sprites/Default` (no soft particles to begin with). Not rewriting systems. |
| Stage 5: damage numbers (font text) and Soviet UI left untouched | Readability first; HUD is outside the post (overlay canvas). |

## Known gaps
- Additional lights: loop uses `_ADDITIONAL_LIGHTS(_VERTEX)` variants capped at 4; with the Deferred renderer the forward pass may receive 0 extra lights - not verified. Main light + SH ambient confirmed working. Main light receives shadows (since 2026-11-02).
- Vertex lighting looked fairly flat/bright in the one test (daylight + ambient); stage 3 tunes light balance.
- Ants: not GPU-instanced via DrawMeshInstanced in code (only Blood/TyreTracks use it); shader has `multi_compile_instancing` and SRP-Batcher-compatible CBUFFER, but skinned/animated ant meshes and per-instance colour (MaterialPropertyBlock) not tested. Vertex snapping runs on the skinned result, fine in theory.
- Not tested: transparent variant visually, alpha clip, emission, build (shader variant stripping: keywords use multi_compile_local so they survive), Forward+/other platforms (`noperspective` needs D3D11/Vulkan/modern Metal).
- DepthNormals pass writes view-space-ish world normals only; SSAO result with PS1 objects unchecked. Shadow caster has no snapping so shadows are smooth-edged vs wobbling mesh.
- Only 1 test screenshot (cube/sphere/capsule, 160x90 snap grid, affine on): stair-stepped silhouette, nearest texels and affine warp visible; no console errors.

- Stage 2 not verified: only 2 gameplay screenshots, the first (base, top-down, dark hangar roof) shows dithering/banding and flat shading; the second/third hit the truck-destroyed screen (teleported next to an anthill), so no clean shot of truck+ants+terrain. Ants rendered purple/green tinted (MaterialPropertyBlock tints work). Hangar interior not captured.
- Enabled=false restore path and re-apply never exercised. Material copies are not rebuilt if code edits the source material later (e.g. emissive flash copies made after the sweep keep their own shader = PS1 only if copied from converted mat).
- Wobble on large combined chunk meshes (roads/villages) not checked. 2 `URP/Lit` slots remained in play (swept after count / terrain?); not investigated.
- Textures: only 4 loose PNGs (AmmoPacks) are caught by the importer; FBX-embedded textures (only A05_Hopper + _Rig contain any) and runtime textures are capped at runtime by `Ps1WorldApplier.CapTexture` (see log 2026-10-16 texture cap); generated terrain layer textures are 64 px already.

- Stage 3 (one day + one night shot only, camera top-down 12 m): additional lights - asset mode is PerPixel, headlight glow visible on ground at night but whether PS1 materials on the truck/ants receive the extra lights (Deferred) was NOT verified. Truck looked very dark in the day shot (vertex-colour dark materials x crush); crush/ambient were relaxed afterwards (1.25->1.15, 0.6->0.7, floor 0.035->0.05) without a re-shot. Night is very dark by design. Hangar interior with grade not re-checked. Sky barely visible from the top-down camera, so banding unseen. Terrain (URP Terrain/Lit) is not graded by the vertex-light curve. Fog is per-vertex on PS1 meshes but per-pixel on terrain (slightly different falloff). Restoring the scene's original fog when PS1 is disabled relies on DayNightCycle rewriting it.
- A global `Volume` Bloom is scaled by instance; bloomOrig is re-read after profile reloads only when disabled->enabled.

- Stage 4: 2 screenshots only (menu backdrop at dusk, hangar top-down with HUD). Barrel/vignette/dither visible, HUD readable, 0 errors. Not compared against ref-*.webp side by side; strengths are first guesses. A camera with a render texture target / a camera-space canvas would be distorted. Final blit into the backbuffer is skipped if the active target is the backbuffer (`isActiveTargetBackBuffer`), e.g. renderer with no intermediate texture: not hit here. Not checked: gameplay with ants, other cameras (minimap), hangar garage preview camera, cost in ms. Edits in the Editor to the Renderer asset UI will not show the feature (it is runtime only). Scene view also gets it.

- **Stage 5 (consolidated final list):**
  - "Off" is not byte-identical to the pre-PS1 look: stage 2 permanently converted 193 project .mat to `Ps1/Lit`; off removes snap/dither/banding/post/atmosphere/runtime swaps, but those materials keep vertex lighting + the light grade (verified once: off = smooth image, no barrel/dither; on again = 409 PS1 renderers, 0 errors). Truly restoring needs `git revert` of the stage 2 commit.
  - Checked with 3 screenshots only: Graphics page, gameplay with ants + green poison/blood splats (PS1 on), off (caught on the level-up panel). Not checked: smoke/fire/weather particles, orbs and tyre tracks by eye, hangar garage preview camera, minimap, night with ants, ms cost of the stage 2 sweep and post pass.
  - Graphics page banner slightly overlaps the first row label at 1280x720 (rows pushed down 50 units when the plate grew; same geometry as before).
  - Weather/menu-backdrop/garage marker sprites still bilinear; damage numbers keep the smooth font.
  - Stage 3/4 gaps above still stand (additional lights on deferred, terrain not vertex-graded, reflection injection of the post feature, etc.).

- **Revision gaps (2026-10-16):** checked with 2 gameplay shots (hangar interior, outdoors truck + ants + splats) and the Graphics page; 0 console errors. NOT verified: night, weather, hangar garage preview camera, minimap, build (point upscale on other GPUs), frame cost. The old Graphics rows for AA, STP, render scale, SSAO, bloom, motion blur, vignette are still on the page but now have no effect (should be deleted). FBX-embedded textures are untouched by the importer (only 4 loose PNGs re-capped to 64), so chunkiness mostly comes from PixelScale + vertex-coloured models. Flat shading is fragment-lit: fine on opaque props, terrain (URP Terrain/Lit) is still smooth. Particle counts were NOT reduced. Dither at 4 bits is quite visible as a fine mesh pattern; lower `DitherStrength` if it reads as noise. Texture-cap-32 for ants/props not done. Old `_PS1_AFFINE` keyword may linger inside 193 .mat files (harmless). Distance culling of small props beyond grass/LOD bias not done.
- **Test side effect:** the play test ran NewGame on save slot 1 and overwrote it (the previous slot-1 content was only left in an older `.after-stop-ruined-towns` copy).

## Process notes
- Stage 2: converter run turned 193 .mat in Assets/Prototype into Ps1/Lit (committed). Not committed (not ours): SampleScene.unity, PC_RPAsset, ProjectSettings, other dirty files. Scene rebuild not needed (materials referenced by guid).
- To undo project-wide: git revert the stage 2 commit; at runtime set `Ps1Style.Enabled=false` only restores runtime-swapped renderers, not the converted .mat assets (those stay PS1 shader; the shader itself reads `_Ps1_Enabled`).
- Stage 2: call `Ps1Style.Convert/ConvertRenderer` for runtime-created and FBX-embedded materials (runtime creates instances, does not edit assets). Run the editor converter on project .mat files then.
- Test recipe: create primitives in edit mode via `unity command eval_file`, `Ps1Style.Push()` manually (the runtime component only exists in play mode), `capture_game_view`, destroy objects (scene was not saved).
- Pre-existing uncommitted changes (SampleScene.unity, PC_RPAsset.asset, ProjectSettings, DayNightCycle, etc.) are not ours; commit only own files.

## Low-poly passes

**Status:** pass 1 done (trucks, weapons, spacers, 5 animated ants); pass 2 done (hills/abominations, base, props, loot, upgrades); giants A06-A09/shield, tanks, ammo packs, tires still open. Visual check: one gameplay shot + console clean; not eyeballed at close range in motion.

**Script:** `Docs/Blender/scripts/ps1_lowpoly.py` (run in Blender via MCP: `exec(open(...).read())`, then `lowpoly_obj` / `lowpoly_scene(rules)` + `export_fbx`). Per mesh: optional planar dissolve (hard surface, 4 deg), collapse decimate (target = ratio x tris, with a minimum), flat shading. The Decimate runs BEFORE the Armature modifier so skin weights survive. UVs, materials, empties, armatures and actions are untouched. `export_fbx` = the project exporter (FBX_SCALE_ALL, -Z/Y, bake_space_transform, face smoothing, no leaf bones, baked anims).

| Group | Source | Rule | Before -> after (tris) |
|---|---|---|---|
| Ants LOD0 / LOD1 / LOD2 | `Ants/Ants.blend` | 16% / 9% / 5% (min 150/90/50) | Worker 4900/2450/980 -> 784/220/124; Soldier 5964/2982/1192 -> 954/268/222; Queen 7996/3998/1598 -> 1278/358/132; Hopper 6060/3030/1212 -> 968/272/215; Larva 1380/690/276 -> 220/90/50 |
| Ant limb gibs | same | 15% (min 24) | e.g. Worker leg 404 -> 60 |
| Truck bodies/platform/racks/sponsons | `Trucks/SovietTrucks.blend` | planar 4 deg then 35% (min 60) | e.g. GAZ_53 body 6680 -> 1884, Ural body 11480 -> 3574 |
| Wheels / glass | same | 8% (min 100) / 50% (min 30) | GAZ_53 6-wheel 6368 -> 532 |
| Weapons yaw/pitch (W01-W19) | same | 40% (min 60); barrels 80% | Minigun yaw 1132 -> 436 |
| Spacers SP_* | same | 35% | SP_M_050 968 -> 338 |
| Whole truck/weapon/spacer blend | | | 343 882 -> 81 121 tris (-76%) |

**Decisions and deviations**
| Decision | Why |
|---|---|
| Worked from the .blend files, not re-imported FBX | AGENTS.md: Blender's FBX importer misreads nested nodes; the .blend + the project exporter is the verified path. |
| The `SovietTrucks.blend`/agent FBX (11:56 Oct 8) are NEWER than the old `Assets/Models/Trucks` copies (Sep 24 / Oct 8 00:19), so the new Unity FBX also carry whatever the agent added in between (extra empties/sockets) | Only source available; Unity imported it without errors. Old copies are in git. |
| Agent-side originals of Trucks/Weapons/Spacers FBX were overwritten in `blenderAgentDirectory` (that folder is not in git) | My mistake, no backup of the agent copies; the .blend sources on disk are unchanged (not saved), and the Unity originals are in git. Ant originals are in `blenderAgentDirectory/Ants/_backup_pre_lowpoly/`. |
| Tris targets are ratios, not absolute 15-25 tris | "15-25" read as percent; ants kept ~16% LOD0 so legs/antennae still read. |
| Decimate cannot go below ~200 tris on LOD2 of Hopper/Soldier (boundary/skin constraints) | Accepted. |

**Known gaps / not done:** giants A06-A08, shield A09 (built from separate libs, FBX only; `Rig.fbx` copies refresh via AntAssetBuilder when source is newer), anthills H01-H05, hangar/base, towers, props (Assets/Models/Props, 66+), loot/orbs, projectiles, upgrade kit (Upgrades/), tanks, ammo packs, tires (planned). Truck bodies are still ~1.9-3.6k tris each (hard-surface planar dissolve limited); a second pass at 15-20% would be possible. Wheel ratio gives ~8-12 sided tyres; check close up. Weapon FBX hierarchy (Yaw/Pitch/Muzzle sockets) was re-exported with the same exporter but not aimed/fired in Play Mode. Skin deformation of the decimated ants was checked only for import (50 clips, 3 skinned LODs on the worker), not by watching them walk.

**Pass 2 (2026-10-16)** - script `Docs/Blender/scripts/ps1_lowpoly_fbx_batch.py`. These assets have no .blend source, so the batch imports each Unity FBX, decimates, exports with the project exporter and replaces the file (211 FBX, GUIDs/.meta unchanged; originals in git). Round trip verified per file (same object names, world positions, UV/colour/material counts after re-import).

| Group | Rule | Files changed | Before -> after (tris) |
|---|---|---|---|
| Hills H01-H05 + abominations A/B/C (all variants, LOD1/2 kept) | LOD1/2 30% (min 80), others 20% (min 150); colliders untouched | 7 | 295 057 -> 65 214 (L4 Intact 13 037 -> ~2.6k) |
| Base (Hangar, HQ, walls, towers, gate, fuel station) | planar 4 deg then 35% (min 40) | 16 | 37 390 -> 13 089 (Hangar 16 512 -> 5 606) |
| Props (all 246; 156 changed, the rest <=200 tris) | planar 4 deg then 40% (min 120) | 156 | 107 488 -> 46 594 |
| Loot L01-L18 | 40% (min 60) | 9 | 4 006 -> 2 188 |
| Upgrades (armor/engine/gun/loose kit) | 40% (min 60) | 23 | 9 122 -> 3 851 |
| Projectiles P01-P10 | all <=200 tris | 0 | 900 (unchanged) |
| Total | | 211 | 453 963 -> 131 836 (-71%) |

Decisions: round trip through FBX is OK here because these files are single meshes or flat empties-plus-meshes (checked); armatures/clips (giants) were NOT run this way. Colliders and meshes <=200 tris skipped. Hill LOD1/LOD2 names kept so the LODGroup/AntAssetBuilder wiring is unchanged.

**Pass 2 gaps:** giants A06-A09 + shield A09 (rigged, 8 MB FBX, need their source libs, REQUESTS row 12) still high-poly; tank/ammo-pack/tire models not found as separate FBX in Assets/Models (not measured); orbs are runtime-built. Verification: 1 menu backdrop shot (hills far), 1 hill-side gameplay shot, 1 hangar shot (truck died at 10 HP, hangar only seen dimly behind the death panel); console 0 errors/warnings from import (the existing GPU-resident-drawer 'Ps1/Lit DOTS_INSTANCING' errors are unrelated and were there before). Vertex colour VALUES were not compared, only counts. Running Continue on slot 1 and stopping play may have autosaved over the dev save.

**Process notes:** run the next pass with the same script, backup originals of changed FBX first, copy to `Assets/Models/<group>/`, wait for the Unity import (it takes ~1 min; `eval_file` times out during it), check console. Playing NewGame via eval wipes save slot 1 (restored from a copy this time).

## Implementation log
- 2026-10-16: plan written.
- 2026-10-16 stage 1: shader + Ps1Style + converter built, compiled clean, one test screenshot OK. Committed without running the converter.
- 2026-10-16 stage 2: converter run (193 mats), Ps1WorldApplier, terrain point-filter, texture importer, AntMound material converted. Compiled clean, 0 console errors in 60 s of play, 22165 PS1 material slots live.
- 2026-10-16 stage 3: Ps1Lit light grade, Ps1Atmosphere + Ps1Sky shader, GraphicsApplier guards. Compiled clean, 0 runtime errors, day (14:00) and night (23:30) screenshots OK. Stage 2 leftover (truck+ants+terrain shot) now captured: ants/terrain/hard shadows fine.
- 2026-10-16 stage 4: Ps1PostFeature + Ps1Post shader + Ps1Style post values. Compiled clean, 0 errors, 2 screenshots (menu, hangar+HUD).
- 2026-10-16 stage 5: toggle + strength slider on Graphics page, Ps1Style reads GameSettings, FX textures chunky. Compiled clean, 0 errors, 3 screenshots (page, gameplay+ants, off).
- 2026-10-16 revision: wobble/affine/toggle removed, PixelScale 0.5 point upscale, 4-bit colour, flat lighting, 64 px textures. Compiled clean, 2 gameplay shots + Graphics page.
- 2026-10-16 texture cap: `Ps1WorldApplier.CapTexture` (TexCap 64) replaces any `_BaseMap` > 64 px on world PS1 materials (converted copies and already-PS1 ones) with a point-filtered, no-mip 64 px blit copy (cached per source texture). Decision: runtime, not an FBX postprocessor, because only 2 FBX embed images and embedded sub-assets have no TextureImporter; `QualitySettings.globalTextureMipmapLimit` rejected (would hit UI/HUD sprites). UI, sprites, lightmaps, normal maps, skybox untouched (world renderers only). Finding: in a gameplay play-mode sweep 0 world materials had a `_BaseMap` at all (the world is vertex-coloured), so there was nothing >64 px to cap; the code path for the hopper embedded texture was NOT exercised, 32 px cap for ants/props not done. Compiled clean, 0 console errors, 1 gameplay shot (hangar, HUD crisp).
- 2026-10-16 low-poly pass 1: ps1_lowpoly.py; ants, trucks, weapons, spacers decimated and imported (32 FBX), console clean, 1 gameplay shot (truck + ants raiding base).
- 2026-10-16 low-poly pass 2: 211 FBX (hills, base, props, loot, upgrades) decimated via FBX round trip, -71% tris, console clean, 3 shots.

## REVERT 2026-10-16: low-poly passes 1 and 2 undone
User screenshots showed ants reduced to loose triangles and base walls/fences/gate shredded. All FBX (+ .meta) touched by commits 6bc6b34 and 36883f7 were restored to their pre-pass state (ants first in f20a075, rest in this commit). Cause: blanket Decimate collapse at 16-30% ratios destroys thin/organic shapes, and the passes were validated only by import + console, never by looking at the models in game. The script Docs/Blender/scripts/ps1_lowpoly*.py is kept but must NOT be run in bulk again. Any future simplification: per asset, visual before/after check in game, thin parts rebuilt by hand, one small group per session. The tri counts and "done" statuses in the 'Low-poly passes' section above are void.

## 2026-10-17 Horror fog replaces pale distance haze
User found the pale blue-white fog that washed far objects out ("whitey") bad. `Ps1Atmosphere` now uses a dark sickly grey-green murk (day ~0.20/0.24/0.21, storm darker, near-black night, dried-blood red at dusk), and the sky gradient follows it. Ranges tightened: day 8-150 m (was 18-240), night 70, storm 55, thick fog 26; the end distance slowly "breathes" (+-11%, sin waves). Sky top darkened to match.
- Known gaps: not seen in play (compiled-by-eye only, no Unity run); balance of visibility vs. threat (can the player see ants early enough at 150 m by day?) untested; DayNightCycle's own exp fog (PS1 off only) is unchanged; `HorizonColor` default value still the old pale one until first frame.
- Tuning knobs: `Ps1Atmosphere.FogEndDay/Night/Storm/Thick`, `GameSettings.FogScale`.

## 2026-10-17 Ground (terrain) brought into the PS1 look
**Why it looked smooth:** `Ps1WorldApplier.SweepTerrain` only set `filterMode = Point` on the layer textures. Those 64 px textures (PrototypeSceneBuilder.Layer) had mip maps (distance averaged to flat colour) and only +-5% grain, so even point-filtered the ground read as flat colour. The splat control maps stayed bilinear, and a normal/mask map could soften shading.
**Fix (code: `Ps1WorldApplier.cs` `ChunkyGround`, `SweepTerrain`):** each terrain layer is cloned (project assets not edited) with a 32x32 (`GroundRes`, 6 m tile = ~19 cm texels) mip-less point texture, 3 brightness steps (`GroundVariation` 0.2), normal/mask maps removed; alphamap textures set to Point.
| Decision | Why |
|---|---|
| Runtime rebuild, not a change to the scene builder | No scene rebuild; the generated assets stay as they are. |
| Terrain/Lit shader kept | Custom terrain shader (flat faceted normals, dither) is a big job; see gaps. |
| Menu backdrop ground (`MenuBackdrop.Scenery.MakeGroundMaterial`) not touched | One 64x1024 texture over 3 km: point filtering would give 47 m blocks. |
Verified: editor capture with a test camera at two terrain spots (fields): crisp square texels, no blur; console no new errors. Seen twice-processed (sweep ran on an already swept terrain in the running editor), so variation looked stronger than a clean run; default lowered 0.28 -> 0.2 afterwards and NOT re-shot.
**Known gaps:** terrain lighting is still smooth (heightmap normals, not flat faceted); grass/dirt/road areas not captured (only wheat/sunflower fields); control-map blends between layers are still smooth-ish transitions at point sampling resolution (alphamap grid); road/field edge look unchecked; Menu ground unchanged; no gameplay-camera shot.

## 2026-10-17 Distant objects "turn white": real cause was a colour-space mismatch, not the fog tint
**Correction:** the earlier entry "Horror fog replaces pale distance haze" assumed the tint was the problem. Darkening the tint did not fix it (user report) and the claim "distant things sink into gloom" was never seen in play. Real cause, reproduced in the editor (low camera pitch, truck teleported to 250,250, 09-13h clear):
- Three things consume the same horizon colour but did not read it the same way. `Material.SetColor` (Ps1Sky `_Horizon/_Top`) and `RenderSettings.fogColor` (terrain, Terrain/Lit) treat the numbers as sRGB and convert to linear, so 0.20 shows as ~50/255. `Ps1Style.Push` sent the PS1 shader's fog colour with `Shader.SetGlobalColor` on a plain global (`_Ps1_FogColor`), which arrives as given, i.e. linear, so the same 0.20 showed as ~122/255.
- Result: every Ps1/Lit object (trees, houses, ants, props, combined chunk meshes) that reached full fog turned a pale grey (measured ~112,114,112) against a dark sky (~42,51,41) and dark terrain fog. Those pale silhouettes on the horizon are the "white with distance".
**Fix (`Ps1Style.cs` `Push`):** `Shader.SetGlobalVector("_Ps1_FogColor", FogColor.linear)`; shader untouched. After: same horizon pixels measure ~50,67,50 / 34,51,34 (sky ~47,57,50), objects fade into the murk. Before/after captures were compared in the editor.
| Decision | Why |
|---|---|
| Convert in C# (Vector + `.linear`), not in the shader | Matches how sky/scene fog are converted, no shader recompile, `_Ps1_FogColor` stays the single source. |
| Fog ranges/tints from the horror-fog commit kept | Not the cause; look fine now. Tuning is still via `Ps1Atmosphere.FogEnd*`, `GameSettings.FogScale`. |
Checked and ruled out: fog mode/colour overwritten by DayNightCycle (its Update runs before Ps1Atmosphere.LateUpdate; only matters with PS1 off), Ps1Post (applies equally to everything), bloom/exposure (off), skybox swap (Ps1Sky stays active), fog keyword stripping (`m_FogStripping` automatic, Keep Linear/Exp/Exp2 on; the PS1 fog path does not use keywords, terrain uses scene fog and fades correctly).
**Known gaps:** not verified in a player build (code-only change, **the player must be rebuilt**, no shader change); only clear 09-13h tested, not night/rain/fog weather or dusk; ants/hills at distance not individually inspected; the menu backdrop sets its own scene fog and does not use the PS1 override.
**Editor-only side finding (not fixed):** `Ps1WorldApplier.SweepTerrain` assigns cloned layers to the shared `TerrainData` asset; after leaving Play Mode the clones are destroyed, the next Play Mode shows a pale grey checker terrain until the scene is rebuilt (or layers reassigned from `Assets/Prototype/Terrain/*.terrainlayer`). Builds are not affected. Worth a separate fix (e.g. restore the original layers in `OnDestroy`).

## 2026-10-17 Ground "broken" report: terrain layers null on the second Play Mode (fixed)
**Cause (reproduced):** `Ps1WorldApplier.SweepTerrain` (42fa14b) assigned cloned layers to the shared `MapTerrain.asset` TerrainData and never put the originals back. On leaving Play Mode the clones were destroyed, so the loaded asset kept 5 null layers (checked via eval: `terrainLayers` = NULL x5). Every later Play Mode in the same Editor session showed pale grey checker ground (no layer textures). Project files on disk (`*.terrainlayer`, `*Tex.asset`, `MapTerrain.asset`) were NOT modified; the 6b191ae fog change is unrelated to ground texture.
**Fix (`Ps1WorldApplier.cs`):** keep a backup per terrain (original layers, `heightmapPixelError`, detail distance/density); `OnDestroy` restores them. Also fixes `detailObjectDensity *= 0.5f` compounding on the persistent Terrain across sessions. For an Editor already in the broken state: reassign the 5 `.terrainlayer` assets (Ground, Dirt, Road, Wheat, Sunflower) to `MapTerrain.asset.terrainLayers`, or rebuild the scene.
**Verified:** Edit Mode: layers null -> reassigned; Play 1: layers `*_ps1` chunky, capture shows square texels; Stop: layers back to the 5 originals; Play 2: layers `*_ps1` again, capture correct. Captures were dark (hangar/early light), grass only.
**Known gaps:** built player not run (builds load the scene's own TerrainData, so they should not hit this; unverified). If the user saw something other than grey checker ground in a build, it is not this bug. Other layers (road/dirt/field) not captured. Sweeping in a build still mutates the loaded TerrainData in memory only. Recompiling while another session was in Play Mode reset that session's statics (one WeatherSystem NRE in the console).

## 2026-10-17 Ripple removed: fog "breathing"
User: "remove the ripple filter; pixelated is okay". Audit of everything that animates or warps the image: `Ps1Post.shader` (barrel 0, chroma 0, grain/scanline 0 already, `_Time` only used by grain), `Ps1Lit` (no vertex snap/affine), `DefaultVolumeProfile` LensDistortion intensity 0, `Ps1Sky` (static). The only animated term was in `Ps1Atmosphere.Apply`: `fogEnd *= 1 + 0.07 sin(0.35t) + 0.04 sin(0.93t)`, so the fog edge pulsed +-11% and distant geometry faded in and out in waves over a still camera. Removed (fog end is now constant per weather/time of day). Camera damage shake (`CameraFollow.Shake`) is a gameplay effect and was left.

| Decision | Why |
|---|---|
| Removed only the fog breathing | It is the single time-varying image effect left; everything else was already static. |
| Left the Bayer dither (Ps1Lit + Ps1Post, 4 bits, strength 1) | Static, part of the pixel look, but if the user means the fine mesh pattern crawling over gradients while moving, set `Ps1Style.DitherStrength` to 0 (or lower). Dither is applied twice (lit pass and post). |

Known gaps: verified compile only (0 errors); the play-mode check of two captures a second apart was not achieved (Time.time stayed 0 in the test run, fog end read a constant 70 on the menu). Needs a player rebuild to reach the build. No Graphics toggle existed for this.


## 2026-10-17 Dotted grain removed: no dither, no grain
**Status:** the Bayer ordered dither is gone from both shaders; colour banding (4 bits) kept. Needs a player rebuild.
User: the dotted pattern over sky, ground and base walls is annoying. Cause: the 4x4 Bayer dither in `Ps1Lit.shader` (every lit surface) and again in `Ps1Post.shader` (whole screen, strength 1, at half-res so the dots were chunky). Earlier note "dither kept" is superseded.
**Where the code:** `Assets/Shaders/Ps1/Ps1Lit.shader` (quantise is now plain `floor(g*levels+0.5)/levels`, Bayer table removed), `Ps1Post.shader` (Bayer4, Hash, grain and scanline code removed; `_Ps1_Post2.x` is now unused), `Ps1Style.DitherStrength` default 1 -> 0 (value still pushed in `_Ps1_Colour.y`, ignored). `Ps1Sky` had no dither (its stars/clouds are intentional shapes).
| Decision | Why |
|---|---|
| Removed the dither code, not just set strength 0 | Cannot come back by a stray setting; also saves ALU. |
| Kept 4-bit quantise | Banding is the separate PS1 colour look; gradients now show flat steps instead of dots. |
| Ripple re-checked | Fog breathing already gone (c3f9448); no `_Time` term is left in Ps1Lit/Ps1Post; Ps1Sky only drifts clouds slowly (intended). |
Known gaps: see Process notes below; shaders keep their names/guids so the Always Included list is unaffected.


## 2026-10-17 Skybox (pixel clouds, sun/moon, stars)
**Status:** built and verified with in-editor captures at 10:00, 17:50, 23:00 (camera rendered at 400,12,400). Player needs a rebuild.
**Where the code is:** `Assets/Shaders/Ps1/Ps1Sky.shader` (rewritten; already in Always Included Shaders, guid e5ff5342...) and the `Sky` block of `Assets/Scripts/Game/Ps1Atmosphere.cs`, which feeds `_Top/_Horizon` (horizon == fog colour), `_SunDir/_MoonDir` (same sun path as DayNightCycle, moon opposite), `_SunCol` (yellow -> orange at dusk), `_CloudCol` (grey by day, dark at night, red at dusk, fog colour in thick fog), `_Night`, `_Cloud`, `_Clear` (hides discs/stars in rain/storm/fog).
Look: 6 hard gradient bands, blocky 2-tone cloud cells on a flat deck that drift slowly (`_Time`, 0.012 uv/s), square sun/moon discs, one-cell stars at night. One draw, no textures. Main camera clear flags are Skybox.
**Decisions and deviations**
| Choice | Why |
|---|---|
| Procedural shader, no textures | Nothing to import or strip; point-sharp by construction, also chunky from the 0.5 render scale. |
| Everything extra fades to the horizon colour below d.y 0.02-0.14 | Fogged terrain meets the sky without a seam; discs hide near the horizon. |
| Clouds blend at 70 % and stay present at least at `_Cloud` 0.2 | A clear day still has a few clouds; overcast/rain raise the coverage. |
| Fixed a latent bug: sky material was created once in `Begin()` and never retried | `Shader.Find` returned null on first frames in a run, so the sky stayed Unity's Default-Skybox forever (`skyMat` null). Now `MakeSkyMaterial()` retries every frame until it exists. |
| Menu backdrop left alone | It uses its own quad sky + SolidColor camera and its own fog; not touched. |
| No Graphics option | Sky is cheap (one fullscreen-ish draw); nothing to toggle. |
**Known gaps:** day palette is the existing dark horror one, so the day sky reads dark grey-green with pale clouds; not tuned beyond that. Dawn, rain/storm/fog weather tints not captured. Stars stretch near the zenith (azimuth grid). Sun disc not seen in captures (hidden near horizon). Not checked in a built player (shader is in Always Included Shaders, found via `Shader.Find`).
**Process notes:** the editor is shared with other sessions; play mode was stopped under me several times. Rebuild the player to ship this.

## 2026-10-17 Grey checker ground + magenta blobs after Play/Stop/Play (fixed)
**Report:** screenshot of the base at dusk: ground outside the walls a grey/white checker, bright magenta blobs scattered over the ground inside and around the base.
**Cause 1, checker (reproduced):** `MapTerrain.asset` in the open Editor had 5 null terrain layers (Terrain with no layers draws Unity's grey checker). Play Mode runs with domain reload OFF (`m_EnterPlayModeOptions: 3`), so a Play session that ends without `Ps1WorldApplier.OnDestroy` (recompile while playing, another tool stopping play) leaves the shared TerrainData pointing at destroyed layer clones, and `SweepTerrain` then cloned the nulls again. 9db967f only covers a clean exit. The asset on disk was never modified.
**Cause 2, magenta (reproduced):** `BiomassSystem` builds its orb root as `HideFlags.DontSave`, which survives Play Mode exit, but its Ps1 material copies are destroyed. Next Play: 240 orb renderers with null materials in the scene (audit: `NULLMAT ORB_*`) = magenta blobs wherever ants had died. Blood decals are not the cause (their materials are Resources assets and render green).
**Fix:** `Ps1WorldApplier.RepairLayers` (editor only, reloads the 5 `Assets/Prototype/Terrain/*.terrainlayer` in builder order) called from `SweepTerrain` and from new `Assets/Scripts/Editor/Ps1TerrainGuard.cs` on entering/leaving Play. `BiomassSystem.Awake` destroys a leftover `BiomassPickups` root, `OnDestroy` destroys the root and the tint/trail materials. Also committed: `PlayerBuild.cs` and the 7 always-included-shader lines in `GraphicsSettings.asset` (Ps1/Lit, Ps1/Post, Ps1/Sky, URP Lit/Unlit/Particles-Unlit, Sprites/Default, Unlit/Transparent Cutout) so every `Shader.Find` shader survives in a build.
| Decision | Why |
|---|---|
| Repair from the generated assets instead of changing the sweep to clone TerrainData | Cloning a 6400 m heightmap + collider is heavy; the repair is cheap and runs only when broken. |
| Did not touch the other `new Material(Shader.Find(...))` call sites | All of those shaders are in Always Included, a null-shader guard at ~25 sites would clash with parallel sessions; audit of all renderers in play showed no other null/error shader. |
**Verified:** Edit Mode with layers forced to null -> Play: layers restored (warning logged), ground textured; Stop/Play with orbs on the map: 0 renderers with null/error material; 2 camera captures (orbs red/blue, ground chunky grass, base brown). Dusk was NOT captured exactly (time of day read 0 / bright in the capture), no player build run.
**Known gaps:** other DontSave runtime objects were not found (grep: only BiomassSystem), but other statics can also go stale without a domain reload; magenta in a player build (stripped shader variants) not checked; the user's own Editor must be in the repaired state (the guard repairs on the next Play).

## 2026-10-17 Distant towns solid magenta at night/rain (fixed)
**Report:** town in the south-east seen from far away rendered as solid magenta silhouettes (houses, water tower, trees), night + rain.
**Cause (reproduced in the Editor, teleport 200 m from the town, 19:xx, Rain):** `PC_RPAsset` has `m_GPUResidentDrawerMode: 1` (Unity 6 template default). GPU Resident Drawer draws the static scenery chunks (`Chunk_*`, Mat_P_*) through BatchRendererGroup, which needs a `DOTS_INSTANCING_ON` variant; `Ps1/Lit` had none. Console: "A BatchDrawCommand is using the pass ForwardLit from the shader Ps1/Lit which does not define a DOTS_INSTANCING_ON variant" (MaterialID Mat_P_*, Chunk_16_6...), and those draws render as the error shader = magenta. Materials were fine (all Ps1/Lit, isSupported). Why only far chunks: the GRD path takes over for the far/static chunks; near geometry was drawn by the normal path (not investigated further). Not a fog or night problem; night/rain just made everything else dark.
**Fix:** `Assets/Shaders/Ps1/Ps1Lit.shader`: `#pragma target 4.5` + `#pragma multi_compile _ DOTS_INSTANCING_ON` in all 4 passes, and a DOTS instancing property block (BaseColor, EmissionColor, Cutoff, Lit, TexelRes, VertexColorMul, same pattern as URP Unlit/Lit).
| Decision | Why |
|---|---|
| Add DOTS variant instead of turning GRD off in `PC_RPAsset` | Keeps the GPU Resident Drawer CPU saving (game is CPU-bound). Switch `m_GPUResidentDrawerMode` to 0 if the variant ever misbehaves. |
**Verified:** Editor Play, same spot: before = magenta blobs + BatchDrawCommand errors; after = town rendered normally, 0 console errors, shader 0 messages. 
**Known gaps:** No player build run (cause is not build-only: the variant is a plain multi_compile so it is included in builds; shader size/compile time grows ~2x per pass). Other custom shaders (Ps1/Sky, Ps1/Post are not object shaders so fine). Per-material colour changes at runtime through GRD (material copies) not tested beyond the town.

## 2026-10-17 Ground calmer: texels 2x bigger, softer contrast, mips
**Report:** ground pixels too small/noisy, hard to look at ("x2 size or less pixelated"). Pixelation elsewhere stays.
**Status:** done in code (`Ps1WorldApplier.GroundRes` 32 -> 16 = ~37 cm texels per 6 m tile; `GroundVariation` 0.2 -> 0.14; layer textures now have a hand-built mip chain). Point filtering kept, no dither/grain added (see commit 492524c).
| Decision | Why |
|---|---|
| Halve texture resolution instead of blurring | Keeps the crisp PS1 texel look, just calmer; user asked for x2 or softer. |
| Mips on, point filter | Point filter picks the nearest mip without blending, so distance averages to calmer colour instead of shimmering; before, mip-less point sampling shimmered. |
| Mips built by hand | Automatic chain on an alpha-0 texture was a worry (not proven); the manual RGB average is cheap and safe. |
**Verified:** Play Mode, test camera at (+200,+200 m) from start, same session/lighting, A/B by rebuilding the layers with 32/0.2 vs 16/0.14: 16/0.14 clearly calmer near and mid distance (copies in the session note folder `ground_32px_far.png` / `ground_16px_far.png`). Layers reported 5 mips, Point, correct. No new console errors from this change (an existing "PC_Renderer is missing RendererFeatures" error is unrelated).
**Known gaps:** only grass/dirt mix seen, roads/fields not re-shot; time of day drifted between the very first "before" shot and the later ones (the first was brighter), so before/after compare was done on the A/B pair; moire when actually driving not judged in motion; Menu ground untouched; ~37 cm texels may read too chunky next to ants/props, tune `GroundRes` (24 is not a power of two: use 16 or 32 or adjust mip code).

## 2026-10-17 Concentric ellipses over the screen (post vignette banding)
**Report:** leaving the garage through the gate, big translucent concentric ellipses (brown on the ground, bluish over the wall) covered the picture; screenshot `17.webp`.
**Cause:** not a light/decal/hangar object. `Ps1Post.shader` applied the vignette (smooth radial gradient `r2`) BEFORE the 4-bit quantise; once the Bayer dither was removed (492524c) the 16 levels per channel turn that gradient into hard elliptical bands of the screen's `r2` contours (visible on flat colour areas such as ground, walls, sky).
**Fix:** vignette now multiplies AFTER the quantise (`Ps1Post.shader`), so the gradient is smooth; scene banding stays 4-bit as designed.
| Decision | Why |
|---|---|
| Move vignette instead of lowering `PostVignette` or restoring dither | Keeps the light vignette and the dither-free look the user asked for. |
**Verified:** shader recompiles, Play Mode frame at 12:01 shows no rings and a smooth edge falloff. Exact gate screenshot not reproduced (the shared editor was mid-game in someone else's run; no before/after pair of the same view).
**Known gaps:** the vignette is now 8-bit smooth, not 4-bit banded, so its edge is slightly "cleaner" than the rest of the image; the same banding pattern could still appear in other smooth gradients (sky, fog) through Ps1Lit/Ps1Sky quantise: not seen, not checked.

## 2026-10-17 Pixelation is now a player option
Render scale (`PixelScale`), colour bits and ground texel size are driven by `GameSettings.Pixelation` (Выкл/Низкая/Средняя/Высокая, default Средняя = previous behaviour). Audit of what made 0.1.6 look more pixelated and the level table: see GRAPHICS_OPTIONS.md (section "Pixelation option"). `Ps1Style.PixelScale` const is now only the documented default.
- 2026-10-27: tile look ported from the Godot preview (shader rewrite, Ps1Style.PickTile/Restyle, terrain g_* tiles, pixelation/post removed). Verified in menu backdrop + base screenshots only.
- 2026-10-27: moving things (skinned / Rigidbody renderers, chitin+paint tiles) use _ObjectSpace mapping so tiles do not swim.
- 2026-11-01: clear-day fog 8-150 m -> 60-700 m (`Ps1Atmosphere.FogStartDay/FogEndDay`); it was 3x shorter than the 450 m night after the night fog fix. Rain/cloud (110 m) and thick-fog weather (26 m) still pull it in. Not seen in play yet.
- 2026-11-02: ForwardLit receives main-light shadows (`_MAIN_LIGHT_SHADOWS*` / `_SHADOWS_SOFT*`, `GetMainLight(shadowCoord)`); before, no Ps1/Lit surface (asphalt, base pad, buildings) showed shadows. Added `_OffsetFactor/_OffsetUnits` (Offset in ForwardLit/DepthOnly/DepthNormals), set by `Ps1Style.Convert` for ground overlays. Base pad 6 -> 1.5 cm, hangar floor top 8 -> 3.5 cm (runtime fix in BaseDefense.Build for old scenes). Not play-tested.
- 2026-11-02: fog weather colour near-black/dark green -> pale white by day (0.78,0.80,0.80), dim blue-grey at night (0.20,0.22,0.26), blend x0.9; `FogEndThick` 26 -> 58 m (night heavy fog was a black screen). Not seen in play yet.
- 2026-11-12: PS1 from the origin, no runtime swap. The renderer sweep in `Ps1WorldApplier` is gone (it, and my first per-frame version of it, showed the source material before the swap). Now: FBX-embedded materials are converted at import (`Editor/Ps1ModelPostprocessor`, version bump reimports all models once); project `.mat` assets are converted once on editor load (`Ps1BornOnce`, EditorPrefs key, also `Tools/PS1/Convert ALL Project Materials`); runtime-built materials call `Ps1Style.Born(m, moving)` when finished; `GameObject.CreatePrimitive` was replaced everywhere by `Ps1Style.Primitive`. `Ps1WorldApplier` keeps only `ToPs1`, `CapTexture` and the terrain-layer pass. Untested in the editor; any model still shown with plain URP Lit means a new material creation site that must call `Ps1Style.Born`. Editor builders that regenerate Lit `.mat` files need the converter run again.
- 2026-11-12: look baked into models, no shader on them. `Editor/Ps1ModelPostprocessor` gives every FBX under Assets/Models + Assets/Resources hard normals and the style tile projected into its UVs per submesh (tiling from `Ps1Style.PickTile`); `ModelBake` (Tools/PS1/Bake Model Materials, auto once) writes plain Lit `.mat` files (no gloss) to `Assets/Models/Baked` and remaps them on the FBX. Ant evolution stripes = baked tile copies `Resources/Style/Stripes/chitin_t<tier>_v<variant>.png`, worn via material swap (`Ants/AntStripes.cs`). Not baked yet: runtime-built geometry (primitives, procedural truck parts, POI buildings, mounds) still uses Ps1/Lit via `Ps1Style.Born/Convert`; embedded FBX textures are not capped to 64 px; grunge noise is gone from baked models.
- 2026-11-12: weapon prefabs (W01-W25) rebuilt via GunBaseBuilder.BuildAll after FBX material remap left dangling refs (magenta stands).
- 2026-11-12: anthill exit rim/pit discs copied the collider mesh's default glossy material; now copy the first visual renderer.
- 2026-11-12: grunge baked: Resources/Style/<tile>_g.png (64 px = 2x2 tile periods, +-35 % per 4 px cell), UV tiling halved, Tools/PS1/Apply Baked Grunge Tiles, stripes built from chitin_g.
- 2026-11-12: ProjectUvs skipped submeshes whose (remapped) baked material already had the style tile, so every reimport after the first left meshes without UVs (flat colour). Now only non-Style textures count as "own texture"; importer Version 8. FBX metas with remaps + hard normals committed (were missing). Light grade moved from shader to rig: Ps1Style.SunMul/AmbMul in DayNightCycle and MenuBackdrop; baked colours regraded (Tools/PS1/Regrade Baked Materials).
- 2026-11-12: scenery chunks baked too: CountrysideBuilder.ToMesh projects tile UVs, Mat() makes plain Lit + <tile>_g + graded colour (no Ps1/Lit). Prop material keys strip the baked _RRGGBBAA suffix (palette colour parsed from it), so Mat_ names stay stable. Chunk_* assets are gitignored: after pulling, run Tools/Truck Prototype/Build Scene, otherwise chunk submeshes and scene material lists mismatch (wrong colours on trees/houses/roads). Asphalt 0.12 -> 0.30 grey.
- 2026-11-13: ant joint gaps closed on the low-poly Unity FBX (A01-A03, A05-A10 + _Rig copies) by `Docs/Blender/scripts/ant_joint_fix.py`: flat ball skinned to each Femur/Mandible bone head, pushed into the body (+272 verts LOD0). Animations/bones/sockets verified identical after the round trip. Do NOT copy the generator output of blenderStuff/Ants/*.fbx into Assets: those are the high-poly originals.
