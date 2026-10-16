# Day-night cycle and weather

**Status:** rain/thunder sound, H headlight switch and longer dusk added (2026-10-09, seen/measured in Play Mode). First pass built and seen in Play Mode (noon, dusk, night, storm, fog, night rain). Visual + tyre grip only; no gameplay effect on ants yet. Branch `feature/day-night-weather`.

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
| Headlights: two spot lights child of the local truck, no shadows | Night is unplayable without them. Offsets (+-0.9, 1.0, 2.8) are tuned for one chassis only. |
| Dusk: sun keeps lighting until it is 0.30 below the horizon; ambient and skybox follow sqrt(day) | Direct sun fades fast near the horizon, which made 18:30 near black. Sky glow now outlasts the sun (about 17:00 to 19:00 gradual). |
| H cycles headlights Auto / On / Off | Auto = from dusk and heavy rain. Shown in the info panel and key help. Not saved between sessions. |
| Rain and thunder are synthesized (noise clips built at startup) | Same approach as Sfx; no audio assets. Rain loop muted while paused, 30% indoors. |
| Rain is a camera-following Sprites/Default particle system | Same shader ImpactFx uses; no new assets. |

## Known gaps
- Balance untested: day length, night darkness, headlight reach, wet grip.
- Rain/thunder sounds were only confirmed playing (volume read back), not listened to for quality; they are plain filtered noise. Not on the Sfx master mixer beyond `Sfx.MasterVolume`.
- Headlight mode resets to Auto each launch; H press itself not exercised (mode set by script).
- Rain streaks are not occluded by roofs (rain falls through the hangar), no ground splashes, no wet-ground look.
- Headlights not checked on other chassis; not checked while driving or with the menu backdrop.
- No gameplay tie-in for ants (night aggro, rain slowing them, fog hiding hives). Ideas only.
- Stars / moon disc / cloud layer not drawn (would need a skybox or Blender kit; not requested).
- Tested with Time.timeScale 1, one new game; saves/loads not exercised.

## Process notes
- No scene rebuild needed. Test: `DebugOptions.SetHour(23)`, `SetWeather("Storm")`; `SetWeather("")` releases.
- The truck inside the hangar never sees the sun (by design, see HANGAR_LIGHTING.md); test outside the base.
- Files left out of the commit: `MenuUI.cs`, `AntAnimator.controller`, scratch/untracked dirs (not mine).

## Implementation log
- 2026-10-09: longer dusk, rain/thunder audio, H headlight switch.
- 2026-10-09: DayNightCycle + WeatherSystem + hooks; verified visually; twilight, fog density, rain size tuned after first screenshots.

## Night lighting pass (headlights + base lights) — UNVERIFIED
**Status:** code written and compiles (no console errors); NOT yet seen in Play Mode, no night captures taken, values untuned.
**Where:** `DayNightCycle.cs` (HeadlightRange 90 / HeadlightIntensity 450, spot 80/35 deg, lamps 1.3 m high), new `Environment/BaseLights.cs` (4 tower spots, HQ + gate floodlights = 6 real lights; 6 lamp posts with emissive bulbs + fake ground-pool quads; fades with `DayNightCycle.Night`, off when truck >220 m away), `Shaders/Ps1/Ps1Lit.shader` (additional lights now wrapped lambert + per-light cap 1.6).
**Decisions:** URP falloff is 1/d^2, so the old intensity 9 gave almost nothing beyond a few metres; low lamps also hit the ground at grazing angles (plain N.L ~0), hence the wrap and the cap in the PS1 shader (also slightly brightens the hangar lights). Lamp posts use fake pools to stay under the 4-lights-per-object limit.
**Known gaps:** not play-tested; intensities/pool alpha need tuning with F1 SetHour(22) captures; terrain shader response to additional lights unchecked; no Graphics toggle; lamp models are primitives, Blender request not yet logged in `Docs/Blender/REQUESTS.md` (+ mirror in blenderAgentDirectory).
