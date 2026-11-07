# Day-night cycle and weather

**Status:** day view distance x2 added 2026-10-17 (see last section). Rain/thunder sound, H headlight switch and longer dusk added (2026-10-09, seen/measured in Play Mode). First pass built and seen in Play Mode (noon, dusk, night, storm, fog, night rain). Visual + tyre grip only; no gameplay effect on ants yet. Branch `feature/day-night-weather`.

## Where the code is
- `Assets/Scripts/Game/Environment/DayNightCycle.cs`: hour, sun/moon light, flat ambient, procedural skybox exposure, fog colour, truck headlights. Created at runtime (`RuntimeInitializeOnLoadMethod`), no scene rebuild.
- `Assets/Scripts/Game/Environment/WeatherSystem.cs`: Clear / Cloudy / Rain / Storm / Fog, rain particles, lightning flash, `GripMultiplier`.
- Hooks: `Hangar.UpdateSun` (hands the indoor fade to `DayNightCycle.IndoorFade`), `DriveTuning.GripOf` (x wet grip), `GameUI` info panel (clock + weather line), `DebugOptions.SetHour(h)`, `SetWeather("Storm"|"")`, clock/weather in `Report()`.

## How it works
- Hour = `startHour (9) + GameTime / dayLength * 24` (+ debug offset). `GameTime` is already saved, so a load restores the time of day with no save change. Day = 20 real minutes.
- Weather for each 240 s slot = pure function of (world seed, slot number), first slot always Clear; values fade over 25 s. Also reproduced after load with nothing stored.
- Back at the main menu everything is restored to the scene's authored lighting.

## Decisions and deviations
| Choice | Why |
|---|---|
| Time derived from `GameTime`, weather from seed+slot | Zero save-format change, deterministic after load. Cost: cannot save a debug time offset; `GameTime` speed-ups also speed the sun. |
| One directional light is sun by day, moon by night | Reuses the scene's light and its shadows; no second shadow caster. Moon is blue, 0.24 intensity. |
| Flat ambient instead of skybox ambient | Skybox ambient needs `DynamicGI.UpdateEnvironment` every frame; flat colour is cheap and fully controllable. Changes the day look slightly vs the old skybox ambient. |
| Procedural skybox cloned at runtime (`_Exposure`, `_SkyTint`) | Does not edit the shared material asset. Skipped silently if the skybox shader has no `_Exposure`. |
| Hangar no longer touches sun intensity when the cycle exists | Both fought over `sun.intensity`. Hangar keeps its own fallback if the cycle is absent. |
| Wet grip = lerp(1, 0.78, rain) on every surface | Simple, readable gameplay hook. Value is a guess. |
| Headlights: two spot lights child of the local truck, no shadows | Night is unplayable without them. Since 2026-11-01 placed on each chassis' lenses (TRUCK_LIGHTS.md). |
| Dusk: sun keeps lighting until it is 0.30 below the horizon; ambient and skybox follow sqrt(day) | Direct sun fades fast near the horizon, which made 18:30 near black. Sky glow now outlasts the sun (about 17:00 to 19:00 gradual). |
| H cycles headlights Auto / On / Off | Auto = from dusk and heavy rain. Shown in the info panel and key help. Not saved between sessions. |
| Rain and thunder are synthesized (noise clips built at startup) | Same approach as Sfx; no audio assets. Rain loop muted while paused, 30% indoors. |
| Rain is a camera-following Sprites/Default particle system | Same shader ImpactFx uses; no new assets. |

## Known gaps
- Balance untested: day length, night darkness, headlight reach, wet grip.
- Rain/thunder sounds were only confirmed playing (volume read back), not listened to for quality; they are plain filtered noise. Not on the Sfx master mixer beyond `Sfx.MasterVolume`.
- Headlight mode resets to Auto each launch; H press itself not exercised (mode set by script).
- Rain streaks are not occluded by roofs (rain falls through the hangar), no ground splashes, no wet-ground look.
- Headlights not checked with the menu backdrop.
- No gameplay tie-in for ants (night aggro, rain slowing them, fog hiding hives). Ideas only.
- Stars / moon disc / cloud layer not drawn (would need a skybox or Blender kit; not requested).
- Tested with Time.timeScale 1, one new game; saves/loads not exercised.

## Process notes
- No scene rebuild needed. Test: `DebugOptions.SetHour(23)`, `SetWeather("Storm")`; `SetWeather("")` releases.
- The truck inside the hangar never sees the sun (by design, see HANGAR_LIGHTING.md); test outside the base.
- Files left out of the commit: `MenuUI.cs`, `AntAnimator.controller`, scratch/untracked dirs (not mine).

## Implementation log
- 2026-11-01: headlight spots moved onto the chassis lenses; glowing lenses, brake and reverse lamps in `TruckLights.cs` (see TRUCK_LIGHTS.md).
- 2026-10-22: rain/storm weights 11/4 -> 3.2/1.2 (freed weight to clear): wet-slot share 13.3% -> 4.49% measured over 200k slots (x0.34), duration unchanged; nights 2x shorter than days: clock hour is warped to a sun-path hour (`DayNightCycle.SunHour`, sunrise 05:15 / sunset 18:45, cycle still 20 min) so Night>0.5 lasts 7.98 h vs 16.0 h of light (was 9.1 / 14.9); `Ps1Atmosphere` reads `SunHour`. Clock, save, tracks (2 in-game days) unchanged. Checked by formula and eval in the editor, not by eye in Play Mode.
- 2026-10-22: rain fixes: slot 240 -> 180 s, rain/storm weights 20/7 -> 11/4, never two wet slots in a row (second becomes Cloudy); sun dim `1-0.30c-0.04r`; PS1 rain fog end pull halved (`rain*0.5+cloud*0.25`, `FogEndStorm` 110) and rain horizon/sky colours brighter. Stuck darkness after rain NOT reproduced: forced and natural Storm->Clear both blend back to the clear values in ~15 s (sampled in Play Mode); likely cause was back-to-back wet/cloudy slots. Note: `Hangar.IsInside` ignores Y, so the test polygon (above the base) reads as indoors, use a point away from x,z=0.
- 2026-10-31: fix: Environment (DayNightCycle + WeatherSystem) was created only once per app run (AfterSceneLoad), so any scene reload (load save, quit to menu -> continue) lost the clock and left authored daylight. Now recreated on `SceneManager.sceneLoaded`.
- 2026-10-09: longer dusk, rain/thunder audio, H headlight switch.
- 2026-10-09: DayNightCycle + WeatherSystem + hooks; verified visually; twilight, fog density, rain size tuned after first screenshots.

## Night lighting pass (headlights + base lights) — UNVERIFIED
**Status:** code written and compiles (no console errors); NOT yet seen in Play Mode, no night captures taken, values untuned.
**Where:** `DayNightCycle.cs` (HeadlightRange 90 / HeadlightIntensity 450, spot 80/35 deg, lamps 1.3 m high), new `Environment/BaseLights.cs` (4 tower spots, HQ + gate floodlights = 6 real lights; 6 lamp posts with emissive bulbs + fake ground-pool quads; fades with `DayNightCycle.Night`, off when truck >220 m away), `Shaders/Ps1/Ps1Lit.shader` (additional lights now wrapped lambert + per-light cap 1.6).
**Decisions:** URP falloff is 1/d^2, so the old intensity 9 gave almost nothing beyond a few metres; low lamps also hit the ground at grazing angles (plain N.L ~0), hence the wrap and the cap in the PS1 shader (also slightly brightens the hangar lights). Lamp posts use fake pools to stay under the 4-lights-per-object limit.
**Known gaps:** not play-tested; intensities/pool alpha need tuning with F1 SetHour(22) captures; terrain shader response to additional lights unchecked; no Graphics toggle; lamp models are primitives, Blender request not yet logged in `Docs/Blender/REQUESTS.md` (+ mirror in blenderAgentDirectory).

## Day view distance x2 (2026-10-17)
**Status:** built, compiled, seen in Play Mode (captures `Docs/Design/img/day_view_x1.png` vs `day_view_x2.png`, same spot, noon, clear). Default is x2 for the clear day.
**Where the code is:** `GameSettings.ViewDistHalves` / `ViewDistScale` (pref `gfx.viewdist`, 2..6 halves = x1..x3, default 4 = x2, master switch off = x1); `Ps1Atmosphere.cs` multiplies only `FogEndDay` (150 m -> 300 m) by it inside the `glow` lerp; Graphics page row "Дальность видимости днём" (`MenuUI.BuildGraphics`, row pitch shrunk 49.5 -> 46 to fit the 13th row).
**Decisions and deviations:**
| Choice | Why |
|---|---|
| Scale only `FogEndDay`, not night / storm / thick-fog ends | Brief: night and bad weather stay close. The weather lerps still blend day end toward their own ends, so a half-rainy day lands between. |
| `FogStartDay` (8 m) unchanged | Start is tiny vs end; the fog ramp just gets longer. |
| Camera far clip (2200 m) left as is | Already far beyond 300-450 m; fog hides everything past the end. |
| Ant draw distance left | `AntManager` LOD cull is screen-height based, scaled by `AntViewScale` (default x4): ants stay drawn to roughly 1 km, well past the fog. |
| Terrain `detailObjectDistance` 40 m / pixelError 8 left | Grass detail is meant to be near-only; the mesh error is a PS1 look choice. |
| Map props are combined chunk meshes, no streaming/culling distance | Nothing to raise; they simply appear as the fog thins (seen: trees/bushes visible at x2, fogged out at x1). |
| Weather density fog (`DayNightCycle.ApplyFog`) untouched | Not used while the PS1 atmosphere is on. |
**Performance** (editor, 1280x720 Game view, truck stationary after hitting a tree at z~330 so the view was fixed; avg over 12 s; the second pass runs ~15% slower from editor drift, so compare within a pass):
| view | pass 1 fps | pass 2 fps |
|---|---|---|
| x1 (150 m) | 204 | 174 |
| x2 (300 m) | 201 | 168 |
| x3 (450 m) | 180 | not finished |
x2 costs about 1.5-3% (inside noise); x3 about 12%. The option stays in Graphics so slow machines can drop it; no further optimisation was needed.
**Known gaps:** the autopilot driving test got stuck on a tree, so this is a static-view measurement, not a true moving one; GPU time not captured (FrameTimingManager gave 0 in this run); editor numbers, not a player build. In the captures the terrain's checker ground does NOT fog at all (it stays pale to the horizon while trees fog out), at 150 m and at the 40 m test value alike, so the ground edge is a hard line against the sky: pre-existing, not touched here (`Ps1WorldApplier` terrain layers / Terrain/Lit fog); worth a separate look. Night / dusk / rain not re-captured. Graphics page with 13 rows not looked at on screen.
**Process notes:** no scene rebuild. Test: `GameSettings.ViewDistHalves = 2|4|6`. Files left out of the commit: everything else in the dirty tree (other sessions).

## Turret headlight (2026-10-17)
**Status:** built and compiles; seen lit in Play Mode at night (spot aligned with the barrel), but no clean close-up capture of the lamp model (see gaps).
**Where the code is:** `Environment/TurretHeadlight.cs` (attached by `TruckWeapons.Build` for mount 0 only, so one lamp per truck whatever the weapon or chassis), `DayNightCycle.HeadlightFactor` (0..1, shared fade with the truck headlights), model `Assets/Resources/TurretLamp/TurretLamp.fbx` (Blender source `blenderAgentDirectory/Weapons/TurretLamp.blend`, Blender row 19).
**Decisions and deviations:**
| Choice | Why |
|---|---|
| Lamp child of the weapon's yaw pivot, tilted each frame to the pitch pivot's elevation | turns with the turret and aims where the barrel aims; one lamp on the base, not per weapon or twin |
| Placed from the pitch renderers' bounds (top, 20% from the rear) | works for every weapon model and chassis without per-weapon data |
| Spot 70/28 deg, range 75 m, intensity 480, no shadows (raised 2026-10-17 from 46/14, 55 m, 170: too weak to light targets) | now as bright as the truck lamps at the same distance but narrower; 75 m covers the 40 m common weapon range (also with range cards) with margin; still one light, no shadows |
| Brightness = `HeadlightFactor`, lit only for the local truck | same H mode / dusk / rain logic as the headlights, other trucks stay dark |
| Lens glow by per-instance material emission | FBX materials import without emission |
**Known gaps:** lamp model not inspected up close in game (the test truck died after a teleport and the camera was overridden); position on top of the weapon uses AABB bounds so it may sit a bit high on some weapons; URP per-object additional light limit is 4 (truck lamps + this + base lights may exceed it near the base, the weakest are dropped); lamp stays lit while the truck is dead (as the main lamps); no Graphics toggle.
**Process notes:** no scene rebuild. `Assets/Resources/TurretLamp*` committed with the code.

### Follow-up: stronger turret and tower lamps (2026-10-17)
Turret lamp raised as in the table above. Base tower spots (`BaseLights.TowerSpotIntensity` 520 -> 1000, range 95 -> 130 m, angle unchanged 115/60 deg) so ants at the walls are lit; they are still 4 fixed lights, switched off when the truck is >220 m from the base. No new lights were added, so the URP limit (4 additional lights per object) is no worse than before.
**Not verified:** the new values were NOT seen lit. At the F1 polygon (night, 23:00) the lamp state was correct (spot on, 480, aimed with the barrel), but in the capture no additional light lit any surface, not even a test point light: the render pipeline was mid-edit by another session (`PC_RPAsset`/`PC_Renderer` modified, SSAO/upscaling prefilter changes; console "PC_Renderer is missing RendererFeatures"). Re-check at night once that settles; if still dim, raise intensity further (1/d^2: 480 gives ~0.3 at 40 m). Towers not looked at on screen.

## Lighting review pass (rain darkness, blue night, base readability) — 2026-10-17
**Status:** fixed and seen in captures (rain 14:36, night open ground, night at the gate). Not checked: dusk/dawn transitions end to end, storm, hangar interior, fuel station at night.
**Decisions:**
| Change | Why |
|---|---|
| Sun dim by weather `1-0.72c-0.1r` -> `1-0.42c-0.06r`; ambient cloud loss 0.35 -> 0.12; sky exposure loss 0.55 -> 0.3 | rain at 14:36 was night-dark; now grey overcast, readable |
| Ps1Atmosphere: rain fog/sky/cloud colours brighter, `FogEndStorm` 55 -> 85 | same cause (PS1 fog was a second darkening layer) |
| `moonColor` (0.55,0.65,1) -> (0.78,0.82,0.92), `ambientNight` (0.05,0.06,0.11) -> (0.095,0.10,0.115), moon 0.24 -> 0.36 | night shadows were blue: ambient is all that lights shadowed faces, and Ps1Lit saturation x1.4 amplified it |
| Moon casts no shadows (`sunUp` required for shadows) | 1024 map over 150 m under a faint light gave acne/banding on base materials |
| `Ps1Style.AmbientFloor` 0.05 -> 0.075 | stronger night floor |
**Known gaps:** night is now olive/grey rather than blue (fog/ground tint, not retuned); tower/gate lamps from the earlier pass were visible at the gate but not tuned; Ps1Lit itself receives no main-light shadows (unchanged). Test overrides were cleared by stopping Play Mode; slot 1 was restored from its .bak after NewGame.

- 2026-10-22: headlight and turret lamp reach x2: truck lamps 90 -> 180 m, intensity 450 -> 1800; turret lamp 75 -> 150 m, intensity 480 -> 1920 (intensity x4 keeps the same brightness at double distance under 1/d^2; Ps1Lit per-light cap prevents near blow-out). Values confirmed in Play Mode at night, no visual blow-out seen on the test polygon.
- 2026-10-28: rain bed follows the effects slider on unscaled time and is cut at once while paused (it used scaled dt, so it never faded when the game was frozen).
- 2026-10-29: rain and fog split into light/normal/heavy (LightRain/Rain/Storm, LightFog/Fog/HeavyFog; enum append-only, weights retuned so seeds roll different weather than before); rain/fog hold only the first half of their slot, then cloud. Save now stores the clock offset and forced weather (`clockOffsetHours`, `forcedWeather`, -1 = by seed); previously a debug-set hour/weather was lost on load. Corner minimap now draws the terrain picture, town rings and nearby ants (max 200). Not yet compiled or tested in the editor.

- 2026-11-08: HeavyFog eased (Ps1Atmosphere): end 58 -> 120 m, day colour 0.78 -> 0.58 grey. At 58 m / near-white the ground and grass washed out by day and the ground became a flat dark wall at night. Checked clear/light fog/rain/heavy fog, day and night.
