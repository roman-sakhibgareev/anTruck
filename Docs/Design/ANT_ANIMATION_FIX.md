# Ant animation fix (ants slid instead of walking)

**Status:** fixed in `AntManager.UpdateAnimatorRate`; verified in Play Mode with debug-spawned workers (far ants' Animator time advances again). Not play-tested by the user yet.

## Cause
Ants beyond the "far" range (`farAnimationScreenHeight` 0.07, about 20 m for a worker) have their Animator disabled and advanced by hand: `animator.Update(accumulatedDt)` every `farAnimationInterval` frames, only if a renderer `isVisible`. The prefab Animators use `cullingMode = CullCompletely`. In the current Unity (6000.6) that culling also vetoes the manual `Update` of a disabled Animator, so every far ant stayed frozen in its first pose (`normalizedTime` stuck at 0 in the live check) while the body kept moving: sliding. Most ants on screen are in that range, hence "all enemies slide".

## Fix
- Entering far mode: `cullingMode = AlwaysAnimate` (the code already gates the manual `Update` with its own `isVisible` check); leaving it (near, or a far ant reused): back to `CullCompletely`.
- Code: `Assets/Scripts/Game/AntManager.Animation.cs` (`UpdateAnimatorRate`); `AntManager.Corpses.cs` handles the corpse animation reset, and `AntManager.cs` retains the visual reuse path that re-enables the Animator.

## Checked and ruled out
- `AntAnimator.controller` diff is only Unity re-serialising (state order / fileIDs): every state and blend tree resolves its clips, nothing null. Not committed.
- Role override controllers point at the clips in the A0x FBX files; curves present. Low-poly pass reverts left the clips intact.
- Near ants (Animator enabled) already animated correctly.

## Development contract

- **Entry points:** `AntManager.Animation.cs` contains PlaceVisual, Animate, UpdateAnimatorRate, locomotion/state selection, PlayAttack, AlertGroup/PlayAlert, SetFlash/ApplyTint and RoleStripeBlock. Main-loop scheduling and all callers are unchanged.
- **Owned state:** per-ant heading/up/transform, animator parameters/cached state, pending animation time, actionTimer and carry lock remain on Ant. Main AntManager.cs retains animCamFrame/animCamPos, HitFlashEnabled and roleStripeBlocks at their original field locations; existing animator hashes, tuning, materials and original MonoBehaviour/meta are unchanged.
- **Dependencies:** GroundNormal and terrain alignment; role clip/native-speed data; manager camera/frame cache and animation LOD tuning; seeded RNG for alert selection; DropLootNow for attack transitions; TierBlock, AntStripes and BossGuardLook for rendering. Attack/alert playback also updates gameplay action timers and movement; this is a shared-state partial, not an independent rendering service.
- **Gameplay boundary:** CrawlSpeed, GiantBiteSlow and BiteInterval remain in AntManager.cs. NativeCrawl stays with animation and is shared with CrawlSpeed; no formula or timing changes were made.
- **Focused check:** exact moves reconstruct the pre-edit source, compare moved methods verbatim, verify original field order/meta, then compile and query only new console errors. Culling, clip timing, terrain alignment or tint changes additionally need focused isolated visual checks under [current test rules](AGENT_WORKFLOW.md#workflow-rules). Compilation alone does not verify their appearance.

## Known gaps
- Missing override clips (Jump_*, Leap_Attack, Shield_*, Climb_* on the worker) are null in `AntAnimator_Worker`; unrelated to this bug.
- Verified with the editor in the background and a debug-spawned group, not by eye at game speed. Far-range ants animate every 3rd frame by design (looks choppy at high speed).
- `Camera.main`-based `viewCamera` is looked up each frame; if no MainCamera exists far mode is never entered (unchanged).

## Implementation log
- 2026-10-17: diagnosed (disabled Animator + CullCompletely ignores manual Update), switched culling mode with far/near transitions.

- 2026-11-16: Extracted 257 unchanged visual/animation lines to AntManager.Animation.cs, retaining fields and gameplay speed/bite helpers in the main file. Exact source reconstruction and original meta identity passed; Unity compiled without errors. No new visual or Play Mode verification; existing visual gaps remain.
