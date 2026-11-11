# Music

Status: implemented, not yet compiled/tested in the editor.

Code: `Game/MusicManager.cs` (auto-created after scene load), `Editor/MusicImportSettings.cs` (streaming + Vorbis for `Resources/Music`), `GameSettings.MusicVolume` (default 50%), slider "Громкость музыки" in Settings.

| Mood | When | Tracks |
|---|---|---|
| Menu | game not started | mainmenu2 (loops) |
| Calm | day, no enemies | calmMusic1, calm4, calm5 (random) |
| Night | night, no enemies | dark5 (loops) |
| Fight | living ant within 45 m of the truck, held 8 s after | fightMusic1-3, fightWithBeat |

Decisions: two sources crossfade 2.5 s (unscaled time, works in pause/garage). calmMusic1 <-> fightMusic1 share tempo, so the switch keeps the playback position (seamless); other pairs just crossfade from 0. Fight check runs every 0.4 s over `AntManager.Alive`.

Known gaps: only calmMusic1/fightMusic1 are verified as a matched pair by name; add more pairs in `Switch`. Source WAVs in `FromUser/` are copied to `Assets/Resources/Music` (large; consider git LFS or ignoring).

## Implementation log
- 2026-10-31: first version.
- 2026-11-01: first-run volume defaults: music 15%, engine 30%, effects 30% (`GameSettings.Default*Volume`; saved slider values still win).

## Ant voices (2026-10-31)
Recordings from `FromUser/*` copied to `Resources/Sfx` as banks: `death_small_` (worker/hopper/light/other), `death_mid_` (soldier/shield), `death_giga_` (giants), `death_queen_`, `splash_small_`/`splash_big_` (played on top of the death cry when the kill was a ram or an explosive hit, via `ramKill` / `AntManager.ExplosiveDamage` in `Kill`), `chat_` (idle/attack chatter, `AntManager.Chatter.cs`; giants use `ChatterGiga` = same clips at 0.55 pitch, louder, as the bass boost). Not yet tested in the editor.
- 2026-11-09: added `calm12` (FromUser/calm1.2.wav, in the calm pool) and `dark12` (dark1.2.wav): fight track paired with calm12, started at the same playback position when a fight begins; resumes calm12 after.
- 2026-11-04: night music removed: `MusicManager.Wanted` never returns `Mood.Night`, calm tracks play at night (dark5 clip left in Resources).
