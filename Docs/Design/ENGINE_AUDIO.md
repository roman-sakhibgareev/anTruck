# Engine audio and sound volumes

**Status:** 2026-10-17 anti-whine pass added (soft voicing, compiles, not heard); no free diesel asset adopted. Earlier: built, compiles, verified by log in Play Mode (synth state per frame through gear shifts, audio-thread callbacks and level). Not heard by ear (no audio on the CLI): every number below is a guess to be tuned by ear.

## Where the code is
| What | File |
|---|---|
| Diesel engine synthesizer (audio thread, `OnAudioFilterRead`) | `Assets/Scripts/Game/EngineSynth.cs` |
| Engine voice control (rpm mapping, shift dip, load), all synthesized effects, `Sfx.MasterVolume` (effects), `Sfx.EngineVolume`, `Sfx.EngineLog` (test recorder) | `Assets/Scripts/Game/Sfx.cs` |
| Saved prefs `audio.effects`, `audio.engine` (old `audio.volume` = migration source) | `Assets/Scripts/Game/GameSettings.cs` (`EffectsVolume`, `EngineVolume`) |
| Settings sliders "Громкость эффектов" / "Громкость двигателя" | `Assets/Scripts/Game/UI/MenuUI.cs` (`BuildSettings`) |
| Shift progress for the dip | `Drivetrain.ShiftProgress` -> `CarController.ShiftProgress` |

## How it works
- **Two volumes.** Effects (guns, impacts, ants, UI, and the weather rain/thunder, which already used `Sfx.MasterVolume`) and Engine (only the truck engine). Engine volume = base gain x shift dip x engine slider.
- **Migration.** `EffectsVolume`/`EngineVolume` read their own key; when it was never saved they fall back to the old `audio.volume`. The old key is left in place.
- **Diesel synth (2026-10-17, replaces the pitch-shifted sine loop).** No clip: `EngineSynth` writes samples live. Gearbox rpm (`CarController.Rpm`, idle 900..redline 3800) is rescaled to a *feel* rpm 700..2600 (diesel: low idle, low redline). Firing rate = feel rpm / 120 x cylinders (4 cyl <3 t, 6 cyl 3-7 t, 8 cyl >7 t; truck mass from the profile). At 700 rpm on 4 cylinders that is 23 Hz: a slow lumpy chug; at 2600 rpm 87 Hz.
- Per firing stroke: **thump** (sine 48..72 Hz, decay 34..60 /s) + **clatter** (white noise through a one-pole low-pass, ~1.5 kHz, 4 ms envelope, loudest at idle and without load). Each stroke has a random amplitude (up to 45% lower at idle, 12% at redline) and the first stroke of each cycle is weaker: that is the lumpy idle. Plus a half-firing-rate body rumble. Soft-clipped.
- **Load:** the throttle pedal raises thump strength and volume (chug rises under load) and slightly lowers the clatter share.
- **Turbo:** only trucks over 7 t (Урал, КамАЗ, КрАЗ) get a faint whistle (1.5..4 kHz sine, scaled by load x rpm). Turbo-less otherwise.
- **Shift dip.** The feel rpm is lowered 7% and the volume up to 50% over a half sine of `ShiftProgress` (0..1 over the shift), so it follows the (tunable) shift time. Revs fall at an upshift because the gearbox rpm does.
- **Volume lives in the synth.** `AudioSource.volume` does not scale what `OnAudioFilterRead` writes (measured: the output level ignored the volume), so `Sfx.Update` passes the final gain (engine ramp x shift dip x Engine slider) to `EngineSynth.Set`, which multiplies it in (smoothed) and `Sfx` also mutes the source below 0.0005. This is what keeps the engine silent in the main menu, paused (Esc / level-up / menu), and with a dead truck (same condition as before: started, not paused, local truck alive). The garage slowdown is not a pause, so it still plays.
- Controls are smoothed per sample (~15 ms) inside the audio thread to avoid clicks.

## Decisions and deviations
| Decision | Why |
|---|---|
| Effects slider keeps feeding `Sfx.MasterVolume` | Weather and the F1 debug stepper already use that static; renaming would have touched unrelated files. |
| Rpm from the drivetrain, not speed | Speed cannot show a drop at a shift. |
| Live synth instead of pitch-shifting a loop | Pitching any loop up with rpm gives a high whine (the petrol V6 feel the user disliked); a diesel is a train of pulses whose *rate* changes while the pulse timbre stays low. |
| Cylinders from truck mass, not real engine data | Cheap, and heavier trucks sound busier; real data (V8, inline-6) not wired. |
| Dip shaped by `ShiftProgress` (not a fixed-time envelope) | Keeps the dip in step with the x2 longer shift and with the F3 slider. |
| `Sfx.EngineLog` recorder left in code (null unless a test sets it) | Needed to verify audio without ears; costs one null check per frame. |
| Old key `audio.volume` not deleted | Rollback-safe, and the fallback needs it until a slider is moved. |

## Anti-whine pass (user: high rpm sounds like a mosquito)
- **Free assets:** searched OpenGameArt (CC0 candidates: GGBotNet "Car Sound Effects Pack (Low Quality)" - phone recording of a petrol car, 64 kb/s; domasx2 "racing car engine sound loops" - petrol, pitch variants only; jwiese "Engine/Mechanic working sound" - single machine loop). Freesound needs a login to download. No CC0 multi-rpm *diesel truck* set found; the paid MagicSoundEffects truck pack is not redistributable. Nothing was downloaded or added. Pitch-shifted petrol loops would be the same whine, so the synth was fixed instead.
- **Likely causes of the whine:** feel rpm up to 2600 and firing rate up to 87 Hz (4 cyl) / 173 Hz (8 cyl) fuse the noise bursts into a buzz; the clatter low-pass stayed at ~1.5 kHz; the turbo was a pure 1.5-4 kHz sine on trucks over 7 t.
- **Changes ("soft" voicing, default):** redline feel rpm 2600 -> 2100 (`Sfx.FeelRedline`); firing rate above 55 Hz compressed (x0.35 slope); thump 46..60 Hz; clatter low-pass closes with rpm (0.14 -> 0.05) and clatter drops to 60%; turbo hum 600-1100 Hz at 1/3 level; a ~100 Hz noise roar fades in with rpm; master one-pole low-pass closes from ~2.2 kHz (idle) to ~0.9 kHz (redline) before the soft clip. Shift dip, sliders, menu/pause gain untouched.
- **Switch:** `EngineSynth.Legacy = true` restores the old voicing (static, no UI; flip with eval for A/B by ear).

## Known gaps
- Not listened to: the anti-whine constants are a guess; the roar level and low-pass may make it muddy. Tune by ear (`EngineSynth.cs`, soft branches).
- Never listened to: all constants (thump/clatter balance, rpm range, lump depth, turbo level) are untuned. Risk: the thump may be too quiet on small speakers (fundamental 48-72 Hz; the 2nd harmonics come only from the soft clip).
- Downshift at speed (revs rising) was not logged; the test truck hit scenery at ~8 s.
- Heavy trucks (8 cyl + turbo) not run in the test: only the ГАЗ-АА (4 cyl).
- The audio-thread work is per sample with `System.Random` and `Mathf` calls: fine on desktop, not profiled.
- Settings screen layout was not captured.

## Process notes
- No scene rebuild needed.
- `Assets/Resources/DriveTuningDefaults.json` (read-only factory defaults) was **deliberately edited**: `shiftTime` 0.3 -> 0.6, so "reset to defaults" does not undo the change. Read-only flag restored.

## Implementation log
- 2026-10-17: split volume (Effects / Engine, migrated from the old value), engine pitch/volume driven by gearbox rpm with shift dip, shift time x2 (see `DRIVING.md`). Test log, ГАЗ-АА full throttle, shiftTime 0.6: upshift 1->2 pitch 1.30 -> 0.97 over the shift (rpm 2840 -> 1838), volume 0.051 -> 0.025 at mid-shift; 2->3 pitch 1.66 -> 1.22; coasting upshift 3->4 pitch 1.39 -> 1.06.
- 2026-10-17 (diesel): replaced the looped sine + pitch with `EngineSynth`. Test log (ГАЗ-АА, 4 cyl, full throttle, shift 0.6 s), feel rpm / firing Hz: idle 700 / 23 Hz; gear 1 at 2216 gear-rpm 1562 / 52; gear 2 climbs 1404 / 47 -> 2435 / 81; upshift 2->3 drops to 1817 / 61 (clatter share 0.40 -> 0.54), volume at mid-shift 0.122 vs 0.227; 3rd 1733 / 58 -> 2389 / 80. Audio-thread callbacks counted (cb) and synth level rms 0.2-0.3, peak <0.47 (no clipping); `AudioListener.GetOutputData` rms 0.24.
- 2026-10-17 (bug fix): the diesel synth was audible in the main menu and when paused because the source volume (0) was ignored by the filter. Gain is now applied inside the synth plus `mute`. Verified in Play Mode: menu peak 0, driving peak 0.09, paused peak ~0 (muted), resumed 0.09.
- 2026-10-17 (anti-whine): see section above; recompiled clean, no Play test (nothing audible on CLI).
- 2026-10-17 (engine upgrades): `Sfx.Update` adds `TruckEngine.ExtraCylinders` (swapped engine +2, cap 8) and turns the turbo hum on from stage 3 / for engines flagged `turboSound`. No synth change, not heard. See `ENGINE_UPGRADES.md`.
- 2026-10-30: petrol vs diesel voicing. `Sfx` reads cylinders/diesel/redline from `TruckSpecs` (turbo hum = diesel with >= 200 hp; the Mamont swap = V8 diesel). `EngineSynth.Set(..., diesel)`: petrol has much less clatter (x0.15-0.2), a softer, lower thump, and a V8 cross-plane burble (strokes 3 and 7 accented at low rpm). Feel rpm top = clamp(redline x 0.85, 2100, 2600). Compiled; not heard (no audio on the CLI).
- 2026-11-03: per-engine voicing from the real engine (ENGINE_SPECS.md): litres per cylinder -> thump pitch/length + body, V6 uneven firing, V8 burble on diesels too, Мамонт swap is a V10 (`TruckEngine.Cylinders/Vee/Diesel/Displacement`).
