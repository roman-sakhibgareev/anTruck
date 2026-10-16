# Ant animation fix (ants slid instead of walking)

**Status:** fixed in `AntManager.UpdateAnimatorRate`; verified in Play Mode with debug-spawned workers (far ants' Animator time advances again). Not play-tested by the user yet.

## Cause
Ants beyond the "far" range (`farAnimationScreenHeight` 0.07, about 20 m for a worker) have their Animator disabled and advanced by hand: `animator.Update(accumulatedDt)` every `farAnimationInterval` frames, only if a renderer `isVisible`. The prefab Animators use `cullingMode = CullCompletely`. In the current Unity (6000.6) that culling also vetoes the manual `Update` of a disabled Animator, so every far ant stayed frozen in its first pose (`normalizedTime` stuck at 0 in the live check) while the body kept moving: sliding. Most ants on screen are in that range, hence "all enemies slide".

## Fix
- Entering far mode: `cullingMode = AlwaysAnimate` (the code already gates the manual `Update` with its own `isVisible` check); leaving it (near, or a far ant reused): back to `CullCompletely`.
- Code: `Assets/Scripts/Game/AntManager.cs` (`UpdateAnimatorRate`, and the corpse/reuse path that re-enables the Animator).

## Checked and ruled out
- `AntAnimator.controller` diff is only Unity re-serialising (state order / fileIDs): every state and blend tree resolves its clips, nothing null. Not committed.
- Role override controllers point at the clips in the A0x FBX files; curves present. Low-poly pass reverts left the clips intact.
- Near ants (Animator enabled) already animated correctly.

## Known gaps
- Missing override clips (Jump_*, Leap_Attack, Shield_*, Climb_* on the worker) are null in `AntAnimator_Worker`; unrelated to this bug.
- Verified with the editor in the background and a debug-spawned group, not by eye at game speed. Far-range ants animate every 3rd frame by design (looks choppy at high speed).
- `Camera.main`-based `viewCamera` is looked up each frame; if no MainCamera exists far mode is never entered (unchanged).

## Implementation log
- 2026-10-17: diagnosed (disabled Animator + CullCompletely ignores manual Update), switched culling mode with far/near transitions.
