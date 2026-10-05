# Pass 1 Critique: correctness, feel, performance, style

**Scope.** The `RestStation_Start` loop: spawn, station services, boarding, the helm, undocking and driving, open water.

**Method.** Nothing in this pass is judged on looks alone. Each finding comes from one of these sources:

- **Baseline capture.** `PerfCapture` in a Windows development build (`Docs/PerfReport.md`, "Baseline").
- **Code audit.** Every runtime script, checking each per-frame path against the compiled IL for allocations,
  lookups, execution order and leaks.
- **Feel test.** A new PlayMode test, `Feel_SubmarineAndDiverHandlingMetrics`, that drives the real diver and
  submarine and logs:
  - diver: start-up time, top walking speed, stop time and slide;
  - sub: time to 50% and 90% speed, top speed, coast-down time and distance, full-rudder turn rate and turning circle;
  - dive: dive rate, and how far the sub keeps sinking after the ballast control is released.
- **Screenshots.** The PlayMode shots in `Docs/Screenshots/PlayTests`.
- **Build and bake logs.** Shader variant counts, warnings and occlusion data.

**Play-testing.** I asked for computer-use access to play the build by hand and it was declined. Feel was measured with
the automated test instead, plus the scripted `-democapture` walkthrough.

Severity: **High** means broken or misleading behaviour. **Med** means a noticeable feel, performance or style
problem. **Low** means polish or tooling.

| # | Area | Severity | Issue | Fix | Result |
|---|---|---|---|---|---|
| 1 | Correctness | High | **Gauge needles swept backwards.** The dial's local +Z faces the pilot, so a positive Z rotation reads clockwise from the seat, but `min/maxAngle` were 135 → -135. Empty and zero sat at 4:30 and the needle climbed anticlockwise. | `SubInstruments` sweep is now -135 → +135 (7:30 clockwise to 4:30), and the printed dials (#13) are drawn for the same sweep. | Demo shot `06_Helm_Docked` plus the logged gauge values |
| 2 | Feel / correctness | High | **The sub topped out 12% below its speed stat.** The quadratic drag was sized as `thrust / vMax²`, which ignores the linear creep damping. Full throttle settled at about 5.25 m/s instead of 6, engine upgrades under-delivered by the same factor, and the speed gauge never reached its FULL mark. | Drag is now sized so that thrust equals drag plus creep at exactly `vMax`. | Feel test top speed: **6.00 m/s**, matching the stat |
| 3 | Feel | High | **Ballast overshoot.** Releasing the dive control at full sink rate left only vertical drag to stop the sub, and it kept sinking about 11 m (calculated from the drag terms). In the first feel run, the sub settled onto the new seabed and lost **21% hull**. | Depth-keeping trim: while the ballast control is centred and the sub has power, the trim pumps cancel 70% of vertical velocity per second. It fades in over the centre 20% of the stick. | Sinks **2.6 m** after release; hull 100 → 100 over all runs |
| 4 | Correctness | Med | **The environment lagged one frame behind the camera.** `UnderwaterEnvironment` (order -50) sampled the camera before `DiverController.LateUpdate` (order 0) applied eye height, bob and shake. Fog, volume weights, marine snow and god rays switched one frame late when the camera crossed the waterline. | `DiverController` runs at -60. Input is read on demand, so running it earlier adds no input latency. | Code |
| 5 | Correctness | Med | **A terminal could lock input permanently.** If the terminal object was destroyed while its panel was open (scene change, despawn), `Tick` hit the Unity-null check and returned, and `Close()` refused to run. The input block was never released. Re-opening also subscribed the state handlers twice. | Open/closed state is tracked by reference. A destroyed terminal forces `Close()`, and handlers are unsubscribed before a re-open. | Code |
| 6 | Correctness | Med | **Saving was not atomic.** `FileSaveStorage` deleted the old save and then moved the temp file into place, so a crash between the two lost the game. | `File.Replace`, which is atomic on NTFS. | EditMode save tests |
| 7 | Correctness / style | High | **There was no ground.** The open water below the station was a void: a diver could sink to the -400 m kill plane, ruin markers and bioluminescent clusters floated at a hard-coded -24.2 m, and nothing gave depth a reference. | Chunked seabed from Blender (`build_seabed.py`): 80 chunks of 100 m, 100k triangles, mesh colliders. The plateau is pinned to the station's leg footings, then slopes toward the chapel and the foundry. 170 boulders are scattered clear of the departure lane, and markers and clusters snap to the terrain. The terrain gets no lightmap UVs, and the occlusion view volume is bounded to the station. | Scene objects 811; bake 15 s; feel runs collision-free |
| 8 | Performance | Med | **One per-frame GC allocation in the main loop.** `HudView.Tick` built a closure every frame (`newobj <>c__DisplayClass48_0` in the IL, about 24 B per frame). It also captured the first `GameSession` for good. | A static formatter that reads `GameSession.Instance`. | GC alloc column in the Pass 1 capture |
| 9 | Performance | Med | **Lookups every frame.** Three cases: (a) aboard, `GetComponent<ProxyLink>()` ran on every interaction ray, and the ray mostly hits wall copies that have no link, which allocates in the Editor; (b) `GetComponentInParent<IInteractable>()` ran every frame the ray hit anything, including floors and walls; (c) `GameSession.SelectedMap/Difficulty` did linear string searches several times per frame (HUD, every ruin marker, threat director). | A collider→link dictionary; a last-collider cache that checks for destroyed targets; map and difficulty lookups cached and refreshed only when the state's id string changes. | Code + capture |
| 10 | Performance / build | Med | **Shader variant bloat.** URP Lit `ForwardLit` compiled **2,496** fragment variants, which was most of a 23-minute clean build and adds to load time and pipeline-state hitches. Causes: tiers differed in reflection-probe blending and LOD cross-fade, which doubled the variants; main-light shadows were supported although the sun never casts realtime shadows by design; and the unused "PC" quality level (legacy probes, high soft shadows) shipped too. | Blending is on for every tier. Cross-fade is off, since no LOD group uses it and the sub's LOD swaps happen in fog. Main-light shadows are off. "PC" is excluded from Standalone builds (it stays in the project). `ShaderVariantReport` now logs the surviving variants per keyword at every build. | **480** fragment / **48** vertex variants (was 2,496 / 240) |
| 11 | Tooling | Low | **The perf capture misreported.** "Draw calls" and "Batches" read 0 because the counter name was wrong (`Batches Count` instead of `Total Batches Count`), and the capture's own sample lists grew while sampling, which polluted the GC column. | Correct counter name, "n/a" when a counter is missing, pre-sized lists, and the player's available render counters are logged. | Pass 1 capture |
| 12 | Style | Med | **No wayfinding.** The five service points looked alike from the dock, and nothing told a new player where fuel, salvage, supplies, the workshop and the expedition board were. | Enamel sign kit (`build_signs.py`): one 2048×1024 atlas and eight plates of 324 triangles each. Signs are mounted over every service, plus a station nameplate ("HADAL REST STATION · DEPTH 40 M · EST. 1931"), a dock sign and moon-pool hazard plates. | Demo shots 01–05 |
| 13 | Style | Med | **Blank, blown-out gauges.** Flat cream faces with strong emission bloomed into white discs (`Sub_Cockpit.png`), and the six decorative gauges had no needles at all. | Printed dial atlas (`build_gauges.py`): 8 dials with scales, red zones, units and a maker's mark, drawn for the needle sweep in #1. The decorative gauges (cockpit sides, airlock, engine room) get their own faces and fixed needles. The emission is dimmer and runs through the dial map. | Demo shot 06 |
| 14 | Tooling | Low | **The occlusion bake looked empty.** Every bake reported "umbra size 0 bytes", which suggested occlusion culling had never worked. The log shows Umbra building a 41-tile, 545-target tome and a 256 KB `OcclusionCullingData.asset`. Unity 6.5's `umbraDataSize` simply reports 0. | The baker reports the data asset's size instead. | Bake log |

## Observed but not changed

- **Build Settings ship the team's test scenes.** The project's Build Settings still list SampleScene, Submarine Test
  and Monster Test, so a *File > Build* would ship:
  - the **CC BY-NC** Orthoceras model;
  - the legacy scripts flagged by the audit: `SubmarineController` logs the sub's position and sends a reliable RPC
    every frame, `NetworkUI.OnGUI` allocates every frame, and `RoamMonster` calls `SetDestination` every frame.

  The agent builds use `PlayerBuilder`, which builds only `RestStation_Start`. Those scenes and scripts belong to the
  team, so they are left as they are (see the final notes).
- **Saving blocks the main thread.** The save is pretty-printed JSON written synchronously on each commit (dock,
  undock, purchase). At the current state size that costs well under a millisecond. Move it to a background write
  when the save grows (inventory, map discovery).

## Found while verifying, fixed in this pass

| # | Area | Severity | Issue | Fix | Result |
|---|---|---|---|---|---|
| 15 | Correctness / UI | Med | **A stray "E" keycap from spawn.** In the `-democapture` walkthrough, shot 01 shows the HUD prompt row visible with no text. The row was created visible, and `Tick` only reacts to changes (`null == null` at start), so it stayed up until the first real prompt appeared. | The row starts hidden. | Code; checked in the Pass 2 walkthrough |
| 16 | Tooling | Low | **The perf capture still had blind spots.** Unity 6.5 dropped the "Draw Calls Count" counter in favour of per-path counters. One GPU timing sample right after a pipeline change read 671,380,586 ms. And the GC column couldn't say *who* allocates. | Draw calls are summed over the SRP Batcher, BRG and standard paths and broken out. Shadow casters are reported. Invalid GPU samples are dropped. `PerfCapture` records a short binary profiler log per tier, and the new `ProfileAllocReport` editor tool attributes every `GC.Alloc` to its call path. | Pass 1 capture below |

## Results

**Feel (PlayMode `Feel_SubmarineAndDiverHandlingMetrics`, all within the design envelope, test passing):**

| Metric | Before | After |
|---|---|---|
| Sub top speed at full throttle (stat 6.0 m/s) | 5.25 m/s calculated; 4.81 m/s measured while scraping the seabed | **6.00 m/s** |
| Time to 50% / 90% speed | n/a | 3.0 s / 6.5 s |
| Coast-down from full speed to 10% | n/a | 16.1 s over 32.9 m |
| Full-rudder turn | n/a | 14.3 °/s at 5.3 m/s, 42 m turning circle |
| Dive rate / sink after releasing the ballast control | 2.2 m/s / about 11 m (bottomed out, hull -21%) | 1.7 m/s within 3 s / **2.6 m**, hull untouched |
| Diver: walk speed, 0→90%, stop time and slide | n/a | 1.60 m/s, 0.22 s, 0.24 s / 0.14 m |

**Performance** (Windows development build, 1080p, RTX 4070 SUPER; full table in `Docs/PerfReport.md`):

| | Baseline | Pass 1 |
|---|---|---|
| URP Lit `ForwardLit` variants (fragment / vertex) | 2,496 / 240 | **480 / 48** |
| Clean build time | 1,370 s | 296 s on the first rebuild after the change (shader cache partly warm); 15 s incremental |
| Low: frame / GPU ms, worst view | 1.26 / 0.52 | 1.24 / 0.58 (the seabed and signs add about 20k triangles) |
| Low: SetPass, worst view | 85 | 84 |
| Low: triangles, worst view | 217k | 235k (budget 300–500k) |
| Low: draw calls, worst view | n/a | 998 (994 through the SRP Batcher) |
| Managed allocations, profiled steady state | 24 B/frame from our HUD plus engine allocations | **0 B/frame from project code.** Low: 34 B/frame, all engine (EventSystem 32 B, URP cookies and UI Toolkit about 2 B). Medium: 223 B/frame, of which 171 B is the GPU Resident Drawer |

**GPU Resident Drawer evaluation** (Medium, same views, on vs off):

| | GRD on | GRD off |
|---|---|---|
| GPU ms (hangar / dock / interior / open water) | 0.84 / 0.97 / 0.80 / 0.42 | 0.63 / 0.71 / 0.64 / 0.42 |
| CPU main ms | 0.95–1.21 | 0.85–1.07 |
| SetPass | 38–76 | 47–82 |
| Draw calls | 236–628 (BRG) | 433–1,004 (SRP Batcher) |
| GC B/frame (counter) | 338–365 | 156–174 |

GRD batches roughly 40% fewer draw calls. On this content (a few hundred static props) that costs more than it saves: about +0.2 ms GPU and +0.1 ms CPU on this machine, which scales to roughly +1–1.5 ms GPU on a GTX 1650, plus about 190 B/frame of allocations. **Decision for Pass 2:** turn GRD off on every tier. That also lets the BRG `DOTS_INSTANCING` variants be stripped.

**Verification:**
- PlayMode: 5 of 5 pass (spawn/money, economy, undock/dive/drive/fuel, interior no-jitter, feel envelope).
- EditMode: 22 of 22 pass, including the new `FileSaveStorage` overwrite test.
- `-democapture` walkthrough: 12 screenshots, zero errors in the player log, gauge readings logged and checked against the needles (depth 39 m, fuel 65%, hull 100%, speed 0).
- Screenshots: `Docs/Screenshots/Demo` (walkthrough) and `Docs/Screenshots/PlayTests`.
