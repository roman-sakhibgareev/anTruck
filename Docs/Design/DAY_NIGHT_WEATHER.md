# Day-night cycle and weather

**Status:** first pass built and seen in Play Mode (noon, dusk, night, storm, fog, night rain). Visual + tyre grip only; no gameplay effect on ants yet. Branch `feature/day-night-weather`.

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
| Rain is a camera-following Sprites/Default particle system | Same shader ImpactFx uses; no new assets. |

## Known gaps
- Balance untested: day length, night darkness, headlight reach, wet grip.
- Dusk is short: about 20 game minutes after nominal sunset it is already near black (see `18:28` capture). Widen twilight if it feels abrupt.
- Lightning only flashes; no thunder / rain audio (no sounds exist for it).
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
- 2026-10-09: DayNightCycle + WeatherSystem + hooks; verified visually; twilight, fog density, rain size tuned after first screenshots.
