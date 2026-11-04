# Performance notes (scaling to more enemies)

**Status:** notes only, nothing implemented. Written 2026-10-10 after the graphics-options measurements ([GRAPHICS_OPTIONS.md](GRAPHICS_OPTIONS.md)).

## Baseline (editor Play Mode, RTX 4080 SUPER / i7-13700F, 300 model ants, 1328x747)
- Frame is CPU-bound: main thread 7-8 ms (of which ant script update about 2.5 ms, animation about 0.5 ms), GPU 3-4 ms, 84-118 fps.
- Linear extrapolation (unverified): 2x ants about 5 ms script update, 5x about 12 ms, so 5x does not fit a 16 ms frame.
- Ants are full GameObjects (Animator + LODGroup + skinned mesh). Existing mitigations: LODGroup, Animator culls off screen, far ants advanced by hand (`AntManager.UpdateAnimatorRate`). `maxMaterializedAnts` 800, `materializeRadius` 280 m (`AnthillSettings`).

## Ideas, by expected payoff (not yet verified by profiling)
1. Cap and prioritise materialised ants: real GameObjects for the nearest ~300-400, the rest as simulated data; scale the cap with frame time.
2. Burst + `IJobParallelFor` for steering, target picking and movement (idle CPU cores). Largest gain, large `AntManager` refactor.
3. Spread work across frames: far ants think every 3-6 frames, time-slice help calls / tactics / group logic.
4. Vertex-animation-texture rendering (`RenderMeshInstanced`) for far ants instead of Animator + skinning. Needs a bake step per animation.
5. Cull earlier (behind camera / off screen at a low update rate); no shadows for far LODs (shadow tier 2 added about 350k tris).
6. Check queries use a spatial grid and `NonAlloc`, no per-frame garbage. No `Physics.Overlap` calls seen in `AntManager.cs`; the other ant files were not checked.
7. GPU side only for weak GPUs: auto-lower shadow tier on high GPU time; keep TAA/STP/150 m shadows off by default.

## Next step when picked up
Profile 600 / 900 / 1500 ants (Unity Profiler, deep profile off) and a per-function breakdown of script time before choosing between 1+3 (cheap) and 2/4 (big). Use `PerfTest.BeginGraphics()` / `-perftest`; a standalone player run from a shell rendered a blank frame, so measure in the editor or a focused player window.

## Implementation log
- 2026-10-10: notes written, no code changed.
- 2026-11-04: profiled in editor at ~60 min game time (20-40x fast-sim, L9 hill forced, ~550 ants). Main-thread ant update 5.8 ms, of which `Animate` 2.3 ms (manual far-ant `animator.Update` + two `SetFloat` per ant per frame). Fixes: far-ant step interval grows with camera distance (`farAnimationDistanceStep`, `farAnimationMaxInterval`), animator params pushed only when changed. Result: Animate 1.24 ms, ant update 4.3 ms (~2x per ant). Added `ProfilerMarker`s `Ant.Mgr.*`, `Ant.Hill.*`, `Ant.U.*` (Profiler window). Not solved: main thread waits 7-11 ms on the render thread (~1200-1700 draw calls, 600-800k tris, scenery alone ~10 ms CPU, hill view ~2 ms); the render A/B was inconclusive because ants despawned mid-test. Next: shadows for ants/hills at distance, hill LOD, profile a real build with the Profiler attached.
