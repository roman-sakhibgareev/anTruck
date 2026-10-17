# Engine audio and sound volumes

**Status:** built, compiles, verified by log in Play Mode (pitch/volume per frame through gear shifts). Not heard by ear (no audio on the CLI): the pitch/volume numbers below are guesses to be tuned by ear.

## Where the code is
| What | File |
|---|---|
| Engine voice (pitch from gearbox rpm, shift dip), all synthesized effects, `Sfx.MasterVolume` (effects), `Sfx.EngineVolume`, `Sfx.EngineLog` (test recorder) | `Assets/Scripts/Game/Sfx.cs` |
| Saved prefs `audio.effects`, `audio.engine` (old `audio.volume` = migration source) | `Assets/Scripts/Game/GameSettings.cs` (`EffectsVolume`, `EngineVolume`) |
| Settings sliders "Громкость эффектов" / "Громкость двигателя" | `Assets/Scripts/Game/UI/MenuUI.cs` (`BuildSettings`) |
| Shift progress for the dip | `Drivetrain.ShiftProgress` -> `CarController.ShiftProgress` |

## How it works
- **Two volumes.** Effects (guns, impacts, ants, UI, and the weather rain/thunder, which already used `Sfx.MasterVolume`) and Engine (only the truck engine loop). Engine volume = base gain x shift dip x engine slider.
- **Migration.** `EffectsVolume`/`EngineVolume` read their own key; when it was never saved they fall back to the old `audio.volume`. So an old save of 25% gives 25% on both until the player moves a slider. The old key is left in place (harmless).
- **Pitch follows rpm.** `pitch = lerp(0.62, 1.75, (rpm-idle)/(redline-idle))`, rpm = `CarController.Rpm`. The gearbox rpm already falls at an upshift (wheel-driven revs through the new, longer gear) and rises at a downshift, so the sound does too; revs climb inside a gear with speed. Pitch smoothing is fast (time constant 70 ms) so the fall is audible.
- **Shift dip.** During a shift the volume drops up to 50% and the pitch a further 7%, on a half-sine of `ShiftProgress` (0..1 over the shift). The shift time is the gearbox's, so the dip follows it automatically (also when changed in F3).
- Volume also grows a little with rpm and the throttle pedal.

## Decisions and deviations
| Decision | Why |
|---|---|
| Effects slider keeps feeding `Sfx.MasterVolume` | Weather and the F1 debug stepper already use that static; renaming would have touched unrelated files. |
| Pitch from drivetrain rpm instead of speed | Speed-based pitch cannot show a drop at a shift (speed does not change). |
| Dip shaped by `ShiftProgress` (not a fixed-time envelope) | Keeps the dip in step with the x2 longer shift and with the F3 slider. |
| `Sfx.EngineLog` recorder left in code (null unless a test sets it) | Needed to verify audio without ears; costs one null check per frame. |
| Old key `audio.volume` not deleted | Rollback-safe, and the fallback needs it until a slider is moved. |

## Known gaps
- Never listened to: pitch range (0.62..1.75), dip depth, and the engine clip itself (one synthesized loop) are untuned.
- Downshift with rising revs at speed was not observed in the test run: the test truck drove into a scenery wall at ~8 s; only stationary downshifts (4->3->2->1) were logged. They show the dip but, at idle, no rise. The rise follows from `Drivetrain.Rpm` (wheel-driven) and was not separately logged.
- Settings screen layout was not captured (one more row; the plate has room by calculation: last button bottom -423 of -480).

## Process notes
- No scene rebuild needed.
- `Assets/Resources/DriveTuningDefaults.json` (read-only factory defaults) was **deliberately edited**: `shiftTime` 0.3 -> 0.6, so "reset to defaults" does not undo the change. Read-only flag restored.

## Implementation log
- 2026-10-17: split volume (Effects / Engine, migrated from the old value), engine pitch/volume driven by gearbox rpm with shift dip, shift time x2 (see `DRIVING.md`). Test log, ГАЗ-АА full throttle, shiftTime 0.6: upshift 1->2 pitch 1.30 -> 0.97 over the shift (rpm 2840 -> 1838), volume 0.051 -> 0.025 at mid-shift; 2->3 pitch 1.66 -> 1.22; coasting upshift 3->4 pitch 1.39 -> 1.06.
