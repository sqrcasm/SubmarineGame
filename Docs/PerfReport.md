# Performance Report

Target from the brief: **60 FPS at 1080p on an Iris Xe / GTX 1650 laptop**, about **12 ms per frame on Low**,
**under 300-500k triangles and under 400 SetPass calls on Low**, and no per-frame GC allocations.

## Method

- **Automated capture in a player build.** `PerfCapture` (`Assets/Scripts/Rendering/PerfCapture.cs`) runs in a
  Windows development build when launched with `-perfcapture` at 1920x1080 windowed, VSync off, no frame cap. For each
  quality tier and four fixed viewpoints it warms up 1.5 s, samples 4 s, and writes `perf_results.md` next to the
  executable:
  - Viewpoints: hangar overview, dock (sub plus services), sub interior, open water under the station.
  - Frame timing: average and 95th percentile frame time; CPU main thread, CPU render thread and GPU time from
    `FrameTimingManager`.
  - Render counters from `ProfilerRecorder`: SetPass calls, draw calls, batches, triangles, and (from Pass 1) GC bytes
    allocated per frame.
  - The environment is pointed at the capture camera, so fog, volumes and the sun match the view.
- **Run it yourself:** `Builds/Win64/SubmarineGame.exe -perfcapture -screen-width 1920 -screen-height 1080 -screen-fullscreen 0`
  (build with *SubGame > Build Windows Player*).
- **Hardware caveat.** The machine available for this work is a desktop with an **RTX 4070 SUPER + i7-14700F**,
  far faster than the target laptops. Hardware-independent counters (SetPass, draws, triangles, allocations) are
  measured directly. GPU milliseconds are converted to rough estimates for the target hardware with throughput ratios
  of **≈6× (GTX 1650)** and **≈11× (Iris Xe 96EU)** from public raster benchmarks. These estimates are for planning only
  and need confirming on real target hardware (see *Manual steps*).

## Results

### Baseline (before Pass 1)

Development build of commit `c435f6c` plus the capture tooling, 1920x1080 windowed, RTX 4070 SUPER / i7-14700F,
Direct3D 12. Captured 2026-10-05. The draw-call and batch columns of this capture read 0 because the counter names were
wrong ("Batches Count" instead of "Total Batches Count"). That is fixed for the Pass 1 capture, where unavailable counters
now print "n/a". This build has no GC column.

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Triangles |
|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.26 / 1.55 | 1.06 | 0.51 | 0.48 | 65 | 217,373 |
| Low | Dock (sub + services) | 1.16 / 1.39 | 1.01 | 0.51 | 0.52 | 53 | 177,820 |
| Low | Sub interior (mid deck) | 0.97 / 1.17 | 0.84 | 0.35 | 0.49 | 49 | 62,058 |
| Low | Open water under station | 1.13 / 1.32 | 1.03 | 0.39 | 0.40 | 85 | 146,184 |
| Medium | Hangar overview | 1.27 / 1.49 | 1.15 | 0.52 | 0.81 | 54 | 228,717 |
| Medium | Dock (sub + services) | 1.28 / 1.53 | 1.10 | 0.52 | 0.91 | 42 | 188,453 |
| Medium | Sub interior (mid deck) | 1.05 / 1.30 | 0.92 | 0.32 | 0.80 | 38 | 62,960 |
| Medium | Open water under station | 1.25 / 2.57 | 1.14 | 0.42 | 0.41 | 76 | 154,884 |
| High | Hangar overview | 1.67 / 2.19 | 1.24 | 0.60 | 1.23 | 67 | 350,874 |
| High | Dock (sub + services) | 1.69 / 2.14 | 1.18 | 0.61 | 1.41 | 54 | 271,226 |
| High | Sub interior (mid deck) | 1.46 / 1.69 | 0.98 | 0.47 | 1.38 | 48 | 122,222 |
| High | Open water under station | 1.52 / 1.80 | 1.32 | 0.62 | 0.68 | 97 | 411,011 |

Build facts: a clean build took 1,370 s, most of it compiling 2,496 URP Lit `ForwardLit` fragment variants. The player
is 245 MB (development, uncompressed). Errors: 0. The 6 warnings all come from pre-existing team scripts
(`MonsterSpawner.cs`, `Player.cs`) and Unity packages.

**What the baseline says.** Every hardware-independent budget is met with a wide margin on Low: at most 85 SetPass
calls (budget 400) and at most 217k triangles (budget 300–500k). Scaling the GPU times by the ratios above puts Low at
roughly 2.4–3.1 ms on a GTX 1650 and 4.4–5.7 ms on Iris Xe. Scaling the CPU main thread for a laptop i5 (about 2–2.5x
slower single-thread) gives roughly 2–2.7 ms. Both sit well inside the 12 ms target. These are estimates and still
need checking on real hardware.

### Pass 1

Same machine and settings. Captured 2026-10-05 from the Pass 1 development build. Draw calls are the sum of Unity 6.5's
per-path counters (SRP Batcher / BRG / other). "Shadow casters" counts objects rendered into shadow maps.

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |
|---|---|---|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.22 / 1.55 | 1.05 | 0.53 | 0.55 | 66 | 998 (994 / 0 / 3) | 180 | 235,425 | 173 |
| Low | Dock (sub + services) | 1.21 / 1.52 | 1.01 | 0.53 | 0.58 | 53 | 729 (725 / 0 / 3) | 180 | 201,757 | 170 |
| Low | Sub interior (mid deck) | 1.03 / 1.37 | 0.86 | 0.40 | 0.52 | 49 | 428 (424 / 0 / 3) | 0 | 87,656 | 149 |
| Low | Open water under station | 1.12 / 1.36 | 1.05 | 0.40 | 0.40 | 84 | 928 (923 / 0 / 4) | 0 | 166,145 | 160 |
| Medium | Hangar overview | 1.36 / 1.70 | 1.21 | 0.54 | 0.84 | 53 | 628 (0 / 622 / 4) | 295 | 253,091 | 365 |
| Medium | Dock (sub + services) | 1.36 / 1.74 | 1.13 | 0.54 | 0.97 | 42 | 533 (0 / 528 / 4) | 301 | 213,153 | 364 |
| Medium | Sub interior (mid deck) | 1.14 / 1.55 | 0.95 | 0.37 | 0.80 | 38 | 236 (0 / 232 / 3) | 0 | 96,341 | 338 |
| Medium | Open water under station | 1.29 / 1.59 | 1.20 | 0.43 | 0.42 | 76 | 392 (0 / 386 / 4) | 0 | 188,661 | 358 |
| Medium (GRD off) | Hangar overview | 1.24 / 1.57 | 1.06 | 0.53 | 0.63 | 64 | 1,004 (999 / 0 / 4) | 180 | 242,476 | 174 |
| Medium (GRD off) | Dock (sub + services) | 1.23 / 1.58 | 1.00 | 0.52 | 0.71 | 52 | 731 (726 / 0 / 4) | 180 | 203,144 | 173 |
| Medium (GRD off) | Sub interior (mid deck) | 1.09 / 1.43 | 0.85 | 0.39 | 0.64 | 47 | 433 (429 / 0 / 3) | 0 | 95,049 | 156 |
| Medium (GRD off) | Open water under station | 1.13 / 1.37 | 1.07 | 0.38 | 0.42 | 82 | 928 (923 / 0 / 4) | 0 | 166,543 | 161 |
| High | Hangar overview | 1.81 / 2.36 | 1.34 | 0.63 | 1.36 | 68 | 928 (2 / 920 / 6) | 296 | 405,063 | 416 |
| High | Dock (sub + services) | 1.82 / 2.47 | 1.21 | 0.64 | 1.51 | 54 | 745 (0 / 739 / 5) | 301 | 320,807 | 421 |
| High | Sub interior (mid deck) | 1.62 / 2.39 | 1.03 | 0.50 | 1.49 | 48 | 445 (0 / 440 / 4) | 0 | 196,641 | 397 |
| High | Open water under station | 1.60 / 1.92 | 1.42 | 0.64 | 0.76 | 98 | 1,061 (2 / 1,053 / 6) | 341 | 478,602 | 393 |

**Shader variants.** URP Lit `ForwardLit` went from 2,496 to **480** fragment variants and from 240 to 48 vertex
variants. Changes:
- Main-light shadows are off, since the sun never casts shadows.
- Reflection-probe blending is the same on every tier.
- LOD cross-fade is off.
- The unused PC quality level is excluded from Windows builds.

`ShaderVariantReport` logs the surviving keywords at every build.

**Allocations.** `ProfileAllocReport` reads the profiler logs `PerfCapture` writes (`perf_alloc_low.raw`,
`perf_alloc_medium.raw`, dock view, 231 frames each):
- **Low: 34 B/frame**, all engine or package code: Unity's `EventSystem.Update` 32 B, URP light-cookie setup about
  1 B, UI Toolkit repaint about 1 B.
- **Medium: 223 B/frame**, of which 171 B is the GPU Resident Drawer (`WorldProcessor.Update`: material/mesh change
  tracking and LOD-group transforms).
- No project script allocates per frame. The HUD closure was the last one.
- The capture's own "GC Allocated In Frame" column reads about 140 B/frame higher on every tier. That column is
  measured with eight profiler counters attached, while the profile of the same view without them does not show those
  bytes. Treat the profile as the steady-state figure.

**GPU Resident Drawer.** On Medium, GRD submits about 40% fewer draw calls, but costs about +0.2 ms GPU and +0.1 ms CPU
main here, plus about 190 B/frame of allocations. The content is a few hundred static, SRP-Batcher-friendly props, which
is not the many-instances case GRD is built for. Pass 2 turns it off on every tier (see `Pass_2_Critique.md`).

**Target estimate (Low).** GPU 0.40–0.58 ms here, so roughly 2.4–3.5 ms on a GTX 1650 and 4.4–6.4 ms on Iris Xe. CPU
main is about 1.05 ms here, roughly 2.1–2.6 ms on a laptop i5. Both are comfortably inside the 12 ms budget.

### Pass 2

Same machine and settings, Pass 2 development build. Changes since Pass 1:
- The GPU Resident Drawer is off on every tier, and the BRG variants are stripped.
- The engine-room bulb only casts shadows while the player is aboard.
- Bloom is clamped.

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |
|---|---|---|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.08 / 1.35 | 0.94 | 0.39 | 0.50 | 60 | 823 (819 / 0 / 3) | 0 | 143,125 | 157 |
| Low | Dock (sub + services) | 1.07 / 1.36 | 0.88 | 0.36 | 0.53 | 47 | 550 (546 / 0 / 3) | 0 | 109,242 | 154 |
| Low | Sub interior (mid deck) | 0.98 / 1.18 | 0.83 | 0.36 | 0.52 | 49 | 434 (430 / 0 / 3) | 0 | 87,942 | 143 |
| Low | Open water under station | 1.07 / 1.21 | 1.01 | 0.39 | 0.38 | 83 | 931 (926 / 0 / 4) | 0 | 166,273 | 155 |
| Medium | Hangar overview | 1.09 / 1.42 | 0.90 | 0.40 | 0.55 | 59 | 829 (824 / 0 / 4) | 0 | 149,913 | 157 |
| Medium | Dock (sub + services) | 1.11 / 1.46 | 0.86 | 0.35 | 0.65 | 45 | 551 (547 / 0 / 3) | 0 | 110,542 | 159 |
| Medium | Sub interior (mid deck) | 1.05 / 1.33 | 0.82 | 0.35 | 0.66 | 47 | 440 (436 / 0 / 3) | 0 | 95,474 | 152 |
| Medium | Open water under station | 1.07 / 1.19 | 1.02 | 0.35 | 0.40 | 80 | 930 (925 / 0 / 4) | 0 | 166,609 | 155 |
| High | Hangar overview | 1.43 / 1.91 | 0.98 | 0.58 | 1.01 | 80 | 1,626 (1,620 / 0 / 5) | 0 | 300,299 | 195 |
| High | Dock (sub + services) | 1.42 / 1.88 | 0.88 | 0.47 | 1.13 | 62 | 1,084 (1,079 / 0 / 4) | 0 | 218,113 | 194 |
| High | Sub interior (mid deck) | 1.43 / 1.70 | 0.84 | 0.46 | 1.25 | 61 | 852 (847 / 0 / 4) | 0 | 194,861 | 196 |
| High | Open water under station | 1.27 / 1.50 | 1.09 | 0.49 | 0.65 | 99 | 1,799 (1,793 / 0 / 5) | 0 | 328,224 | 177 |

- **Variants.** Lit `ForwardLit` is down to 256 fragment variants, about a tenth of the 2,496 baseline.
- **Allocations** (profiled, dock view, 231 frames): Low 36 B/frame, Medium 34 B/frame.
  - Unity's `EventSystem.Update` makes 32 B of that every frame.
  - URP light-cookie setup and UI Toolkit repaint make the rest, a byte or two each.
  - Project code allocates 0 B/frame.
- **Budgets on Low, worst view:** 83 SetPass calls (budget 400); 166k triangles (budget 300–500k, open water).
- **Estimated Low frame on the target laptops:**
  - GPU: about 0.53 ms here, roughly 3.2 ms on a GTX 1650 and 5.8 ms on Iris Xe.
  - CPU main: about 1.0 ms here, roughly 2.5 ms on a laptop i5.
  - Both are well inside 12 ms, with room for the ruin, the monster and multiplayer.
  - These ratios are estimates. Confirm on real hardware with
    `SubmarineGame.exe -perfcapture -screen-width 1920 -screen-height 1080 -screen-fullscreen 0`, which writes
    `perf_results.md` next to the executable.

### Playtest pass (E4), 2026-10-06

Same machine and settings, development build of the playtest branch after passes A–E: the HD diver with foot and hand
IK, the underwater volume pass, the rebuilt sub (exterior and interior), station kit, props and rocks (with LODs), the
station's exterior lamps, CRT terminals and SSAO on Medium and High.

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |
|---|---|---|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.69 / 2.31 | 1.25 | 0.52 | 0.64 | 96 | 1,136 (1,088 / 0 / 47) | 0 | 403,977 | 448 |
| Low | Dock (sub + services) | 1.70 / 2.34 | 1.25 | 0.50 | 0.61 | 81 | 724 (680 / 0 / 43) | 0 | 268,622 | 445 |
| Low | Sub interior (mid deck) | 1.61 / 2.24 | 1.14 | 0.48 | 0.73 | 76 | 606 (574 / 0 / 31) | 0 | 229,016 | 433 |
| Low | Open water under station | 1.69 / 2.22 | 1.34 | 0.52 | 0.54 | 118 | 1,367 (1,318 / 0 / 48) | 0 | 374,449 | 443 |
| Medium | Hangar overview | 1.85 / 2.57 | 1.30 | 0.59 | 0.90 | 115 | 2,220 (2,151 / 0 / 68) | 0 | 834,535 | 465 |
| Medium | Dock (sub + services) | 1.81 / 2.58 | 1.23 | 0.54 | 0.89 | 92 | 1,410 (1,350 / 0 / 59) | 0 | 588,091 | 459 |
| Medium | Sub interior (mid deck) | 1.82 / 2.47 | 1.17 | 0.55 | 1.12 | 83 | 1,159 (1,123 / 0 / 35) | 0 | 530,337 | 461 |
| Medium | Open water under station | 1.82 / 2.45 | 1.39 | 0.60 | 0.67 | 133 | 2,673 (2,604 / 0 / 68) | 0 | 743,250 | 461 |
| High | Hangar overview | 2.09 / 2.86 | 1.35 | 0.67 | 1.29 | 131 | 2,247 (2,178 / 0 / 68) | 0 | 913,432 | 495 |
| High | Dock (sub + services) | 2.03 / 2.72 | 1.24 | 0.61 | 1.28 | 108 | 1,416 (1,356 / 0 / 59) | 0 | 642,830 | 488 |
| High | Sub interior (mid deck) | 2.10 / 2.51 | 1.19 | 0.69 | 1.62 | 99 | 1,167 (1,131 / 0 / 35) | 0 | 561,996 | 497 |
| High | Open water under station | 2.00 / 2.72 | 1.46 | 0.68 | 0.90 | 145 | 2,681 (2,612 / 0 / 68) | 0 | 774,841 | 484 |

**Allocations.** The first capture of this pass showed about 1,045 B/frame. `ProfileAllocReport` put 605 B of it in
`DiverIK` (scratch arrays made per foot per frame in the IK pass, and a tuple array in the review counters). Both now
reuse buffers (FixLog 61). Profiled again (dock view, 231 frames):
- **Low 263 B/frame, Medium 276 B/frame.**
- **Project code: 0 B per frame.** The only script entry is the dash page rebuild (`HelmDisplay`, about 45 B four times
  a second).
- **Unity's `EventSystem.Update`: 224 B/frame in 7 allocations**, one per world-space CRT panel (five terminals, the dash
  and its sonar scope). Pass 2 measured 32 B with no CRTs. This is package code, so it is left alone. The next step, if
  it ever matters, is to enable the panels' event handling only while a terminal is in use.
- UI Toolkit layout and repaint, and URP light-cookie setup, add a few bytes.

**Budgets on Low (worst view):**

| Budget | Measured | Limit |
|---|---|---|
| SetPass calls | 118 | 400 |
| Triangles | 404k (hangar) | 300–500k |
| Frame here | 1.70 ms | — |

**Estimated frame on the target hardware.** Per the brief, each tier is meant for one class of machine. The GPU
ratios are the same as above. The CPU estimate assumes a laptop i5 at 2–2.5× slower single-thread.

| Tier | Target machine | GPU here | GPU estimate | CPU main estimate | Estimated frame |
|---|---|---|---|---|---|
| Low | Iris Xe | 0.54–0.73 ms | ×11 → 5.9–8.0 ms | 2.3–3.4 ms | GPU-bound, about 8 ms or less (60 fps with about 4 ms to spare) |
| Medium | GTX 1650 | 0.67–1.12 ms | ×6 → 4.0–6.7 ms | 2.5–3.5 ms | about 7 ms or less |
| High | RTX 3060 | 0.90–1.62 ms | ×2 → 1.8–3.2 ms | 2.5–3.7 ms | CPU-bound, about 4 ms |

The heaviest view on the GPU is now the sub interior (78k-triangle interior, many lamps), not the hangar. These are
still estimates: confirm them on real laptops (*Manual steps*).

**Draw calls.** The kit and props went from boxes to detailed meshes with several materials each, so draws rose. On
Low they went from 931 to 1,367, and on High from 1,799 to 2,681. Kit LODs and rock LODs held the triangles down:
the editor hangar view went from 1,046k to 890k when they went in. The draws are SRP-Batched and cost 0.5–0.7 ms of
render thread here, which is not where any tier is bound. Static batching of the station kit is the next lever if a
CPU-bound machine shows up. It is not switched on, because it would cost memory and build time for no frame-time gain on
the GPU-bound tiers.

### Final (Phase C loop 2), 2026-10-06

The shipped state of the branch: E4 plus the turned gauges, lettered placards and rebuilt scrap pickups. Same machine
and settings. The editor still held a leaked socket on port 7777, so this solo session ran on 7778 (FixLog 64).

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |
|---|---|---|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.73 / 2.32 | 1.28 | 0.56 | 0.64 | 101 | 1,138 (1,094 / 0 / 43) | 0 | 416,166 | 451 |
| Low | Dock (sub + services) | 1.73 / 2.32 | 1.27 | 0.50 | 0.62 | 84 | 725 (685 / 0 / 40) | 0 | 280,293 | 449 |
| Low | Sub interior (mid deck) | 1.71 / 2.29 | 1.25 | 0.55 | 0.73 | 78 | 605 (577 / 0 / 28) | 0 | 237,704 | 446 |
| Low | Open water under station | 1.76 / 2.28 | 1.42 | 0.57 | 0.55 | 126 | 1,385 (1,340 / 0 / 44) | 0 | 410,226 | 452 |
| Medium | Hangar overview | 2.15 / 2.85 | 1.61 | 0.67 | 1.09 | 120 | 2,221 (2,156 / 0 / 64) | 0 | 856,792 | 504 |
| Medium | Dock (sub + services) | 1.93 / 2.68 | 1.31 | 0.57 | 1.02 | 95 | 1,411 (1,355 / 0 / 55) | 0 | 609,586 | 475 |
| Medium | Sub interior (mid deck) | 1.90 / 2.43 | 1.22 | 0.60 | 1.22 | 85 | 1,158 (1,126 / 0 / 32) | 0 | 546,514 | 470 |
| Medium | Open water under station | 1.87 / 2.50 | 1.42 | 0.62 | 0.69 | 140 | 2,703 (2,638 / 0 / 64) | 0 | 811,922 | 466 |
| High | Hangar overview | 2.17 / 2.79 | 1.41 | 0.73 | 1.43 | 136 | 2,247 (2,182 / 0 / 64) | 0 | 935,246 | 506 |
| High | Dock (sub + services) | 2.19 / 2.95 | 1.36 | 0.67 | 1.39 | 111 | 1,417 (1,361 / 0 / 56) | 0 | 664,590 | 509 |
| High | Sub interior (mid deck) | 2.21 / 2.51 | 1.23 | 0.74 | 1.77 | 101 | 1,166 (1,134 / 0 / 32) | 0 | 578,194 | 511 |
| High | Open water under station | 2.10 / 2.87 | 1.52 | 0.72 | 1.01 | 152 | 2,711 (2,646 / 0 / 64) | 0 | 843,449 | 497 |

**Allocations** (profiled, dock view): Low 265 B/frame, Medium 284 B/frame.
- Unity's `EventSystem` makes 224 B of it.
- The dash page rebuild makes 11–17 B (four times a second).
- Project code allocates nothing every frame.

**Budgets on Low (worst view):**

| Budget | Measured | Limit |
|---|---|---|
| SetPass calls | 126 | 400 |
| Triangles | 416k | 300–500k |
| Frame here | 1.76 ms | — |

**Estimated frame per target machine:**

| Tier | Target machine | GPU estimate | CPU main estimate | Estimated frame |
|---|---|---|---|---|
| Low | Iris Xe | 0.55–0.73 ms × 11 = 6.1–8.0 ms | 2.5–3.6 ms | about 8 ms or less |
| Medium | GTX 1650 | 0.69–1.22 ms × 6 = 4.1–7.3 ms | — | about 7.3 ms or less |
| High | RTX 3060 | 1.01–1.77 ms × 2 = 2.0–3.5 ms | — | about 4 ms |

All three are inside 16.6 ms with room to spare. They are still estimates until the laptops are measured.

### Milestone 2: the Sunken Chapel (first version), 2026-10-25

Branch `feature/chapel-dive`, development build, same machine and settings. `PerfCapture` gained three views of the
chapel, 100 m down, each lit only by a copy of the diver's helmet lamp on the camera (the chapel has no other light):
from the quay, down the nave from the west door, and in the crypt by the bell. The editor was open during the run.

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |
|---|---|---|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.86 / 2.48 | 1.42 | 0.58 | 0.78 | 102 | 1,144 (1,095 / 0 / 48) | 0 | 403,785 | 468 |
| Low | Dock (sub + services) | 1.92 / 2.65 | 1.39 | 0.55 | 0.84 | 85 | 732 (687 / 0 / 44) | 0 | 279,879 | 474 |
| Low | Sub interior (mid deck) | 1.87 / 2.55 | 1.35 | 0.54 | 0.85 | 83 | 626 (591 / 0 / 34) | 0 | 239,819 | 466 |
| Low | Open water under station | 1.87 / 2.41 | 1.54 | 0.59 | 0.61 | 127 | 1,390 (1,340 / 0 / 49) | 0 | 397,626 | 467 |
| Low | Chapel from the quay | 1.12 / 1.47 | 0.99 | 0.39 | 0.44 | 36 | 304 (276 / 0 / 27) | 0 | 68,365 | 369 |
| Low | Chapel nave | 1.14 / 1.48 | 0.98 | 0.40 | 0.45 | 36 | 220 (192 / 0 / 28) | 0 | 68,301 | 372 |
| Low | Chapel crypt | 1.11 / 1.46 | 0.97 | 0.39 | 0.44 | 36 | 102 (74 / 0 / 27) | 0 | 35,354 | 368 |
| Medium | Hangar overview | 2.07 / 2.79 | 1.54 | 0.65 | 1.07 | 120 | 2,229 (2,158 / 0 / 70) | 0 | 831,625 | 494 |
| Medium | Dock (sub + services) | 2.14 / 2.97 | 1.42 | 0.60 | 1.29 | 98 | 1,422 (1,359 / 0 / 62) | 0 | 609,907 | 503 |
| Medium | Sub interior (mid deck) | 2.05 / 2.75 | 1.35 | 0.60 | 1.31 | 95 | 1,197 (1,154 / 0 / 42) | 0 | 550,948 | 490 |
| Medium | Open water under station | 2.01 / 2.61 | 1.59 | 0.66 | 0.81 | 143 | 2,712 (2,640 / 0 / 71) | 0 | 787,289 | 485 |
| Medium | Chapel from the quay | 1.25 / 1.64 | 1.04 | 0.43 | 0.57 | 38 | 560 (532 / 0 / 28) | 0 | 164,739 | 387 |
| Medium | Chapel nave | 1.27 / 1.67 | 1.03 | 0.43 | 0.59 | 36 | 401 (373 / 0 / 27) | 0 | 186,826 | 389 |
| Medium | Chapel crypt | 1.26 / 1.68 | 0.99 | 0.42 | 0.60 | 36 | 186 (158 / 0 / 28) | 0 | 94,991 | 387 |
| High | Hangar overview | 2.31 / 3.09 | 1.57 | 0.77 | 1.52 | 136 | 2,256 (2,185 / 0 / 70) | 0 | 910,261 | 525 |
| High | Dock (sub + services) | 2.41 / 3.19 | 1.48 | 0.76 | 1.75 | 113 | 1,428 (1,365 / 0 / 62) | 0 | 664,567 | 538 |
| High | Sub interior (mid deck) | 2.37 / 3.04 | 1.41 | 0.77 | 1.81 | 111 | 1,205 (1,162 / 0 / 42) | 0 | 582,953 | 533 |
| High | Open water under station | 2.19 / 2.98 | 1.64 | 0.76 | 1.02 | 154 | 2,721 (2,649 / 0 / 71) | 0 | 819,307 | 508 |
| High | Chapel from the quay | 1.49 / 2.01 | 1.11 | 0.52 | 0.81 | 41 | 586 (558 / 0 / 27) | 0 | 189,014 | 417 |
| High | Chapel nave | 1.55 / 2.03 | 1.09 | 0.54 | 0.95 | 40 | 418 (390 / 0 / 28) | 0 | 196,045 | 425 |
| High | Chapel crypt | 1.58 / 2.07 | 1.07 | 0.55 | 1.04 | 40 | 203 (175 / 0 / 27) | 0 | 103,984 | 429 |

- **The chapel is the cheapest place in the game.** It is 79,486 triangles at LOD0 with stripped LOD1s, nothing in it
  is lit but the lamp, and the water swallows everything past about 30 m. On Low it draws 35–68k triangles at 36
  SetPass calls; on High, 104–196k at 40–41.
- **The station's views** keep milestone 1's draws, triangles and SetPass calls to within 1%. Their frame and GPU
  times are 0.1–0.2 ms higher than the final capture's, on this machine with the editor open. That is within the
  run-to-run spread on these numbers: nothing new draws there except one 2.6 m status lamp inside the airlock, which
  is culled with the cabin from outside.
- **Allocations.** The first capture of this build showed about 60 B/frame more than milestone 1. `ProfileAllocReport`
  traced it to `DiverAnimator.Update` and `DiverIK.OnAnimatorIK`, 30 B each: the new `DiverStance` looked each clip
  up by `Object.name`, which makes a new string on every read. It now caches the lookup per clip. After the fix the
  profiled total is 272 B/frame (Low, dock view): Unity's `EventSystem` 224 B, the dash page 17 B (four times a
  second, as before), and UI Toolkit's own. Project code allocates nothing else every frame.

**Budgets on Low (worst view), unchanged:** 127 SetPass calls (limit 400) and 404k triangles (limit 300–500k), both
in the station's open water; the chapel's worst is 36 and 68k. **Estimated frame on the target machines,** with the
same ratios as before: Low on Iris Xe 0.44–0.85 ms × 11 ≈ 4.8–9.4 ms, Medium on a GTX 1650 0.57–1.31 ms × 6 ≈
3.4–7.9 ms, High on an RTX 3060 0.81–1.81 ms × 2 ≈ 1.6–3.6 ms. All are inside 16.6 ms. They are still estimates
until the laptops are measured.

### Milestone 2, final (after improvement pass 2), 2026-10-25

Same build settings, machine and views, after both improvement passes. Pass 2 added 1,068 triangles (the remodelled
stone figures), two replicated booleans on the boat, and straight alpha on the marine snow.

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |
|---|---|---|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.92 / 2.61 | 1.47 | 0.63 | 0.77 | 102 | 1,141 (1,095 / 0 / 46) | 0 | 403,636 | 477 |
| Low | Dock (sub + services) | 1.98 / 2.82 | 1.43 | 0.59 | 0.84 | 85 | 730 (687 / 0 / 42) | 0 | 280,123 | 481 |
| Low | Sub interior (mid deck) | 1.88 / 2.64 | 1.35 | 0.60 | 0.85 | 83 | 624 (591 / 0 / 32) | 0 | 239,742 | 469 |
| Low | Open water under station | 1.90 / 2.51 | 1.55 | 0.65 | 0.60 | 127 | 1,388 (1,341 / 0 / 47) | 0 | 397,686 | 471 |
| Low | Chapel from the quay | 1.21 / 1.55 | 1.02 | 0.48 | 0.45 | 37 | 302 (277 / 0 / 25) | 0 | 68,464 | 381 |
| Low | Chapel nave | 1.21 / 1.56 | 1.03 | 0.48 | 0.46 | 36 | 218 (192 / 0 / 25) | 0 | 68,598 | 382 |
| Low | Chapel crypt | 1.18 / 1.53 | 1.00 | 0.48 | 0.45 | 36 | 100 (75 / 0 / 25) | 0 | 35,528 | 377 |
| Medium | Hangar overview | 2.11 / 2.93 | 1.55 | 0.67 | 1.07 | 120 | 2,227 (2,158 / 0 / 68) | 0 | 831,707 | 499 |
| Medium | Dock (sub + services) | 2.21 / 3.15 | 1.45 | 0.63 | 1.29 | 98 | 1,419 (1,359 / 0 / 60) | 0 | 609,538 | 511 |
| Medium | Sub interior (mid deck) | 2.16 / 3.09 | 1.44 | 0.64 | 1.31 | 95 | 1,195 (1,154 / 0 / 40) | 0 | 551,136 | 505 |
| Medium | Open water under station | 2.11 / 2.79 | 1.71 | 0.70 | 0.82 | 143 | 2,709 (2,640 / 0 / 69) | 0 | 787,318 | 498 |
| Medium | Chapel from the quay | 1.32 / 1.70 | 1.09 | 0.51 | 0.57 | 38 | 552 (526 / 0 / 25) | 0 | 164,997 | 395 |
| Medium | Chapel nave | 1.33 / 1.73 | 1.07 | 0.51 | 0.61 | 36 | 399 (373 / 0 / 25) | 0 | 187,454 | 396 |
| Medium | Chapel crypt | 1.33 / 1.75 | 1.06 | 0.51 | 0.62 | 36 | 183 (157 / 0 / 25) | 0 | 95,359 | 397 |
| High | Hangar overview | 2.39 / 3.28 | 1.60 | 0.79 | 1.53 | 136 | 2,254 (2,186 / 0 / 68) | 0 | 910,288 | 536 |
| High | Dock (sub + services) | 2.51 / 3.42 | 1.52 | 0.77 | 1.76 | 113 | 1,425 (1,365 / 0 / 60) | 0 | 664,538 | 551 |
| High | Sub interior (mid deck) | 2.46 / 3.22 | 1.46 | 0.82 | 1.85 | 111 | 1,202 (1,162 / 0 / 40) | 0 | 582,586 | 544 |
| High | Open water under station | 2.26 / 3.11 | 1.71 | 0.79 | 1.03 | 154 | 2,719 (2,649 / 0 / 69) | 0 | 819,326 | 518 |
| High | Chapel from the quay | 1.57 / 2.07 | 1.17 | 0.58 | 0.83 | 42 | 584 (558 / 0 / 25) | 0 | 189,970 | 427 |
| High | Chapel nave | 1.62 / 2.13 | 1.16 | 0.59 | 0.98 | 40 | 415 (389 / 0 / 25) | 0 | 196,695 | 434 |
| High | Chapel crypt | 1.66 / 2.18 | 1.13 | 0.59 | 1.08 | 40 | 201 (175 / 0 / 25) | 0 | 104,846 | 440 |

- **The chapel's views** draw what they did before, plus the new figures in view (100–960 triangles more), with the
  same SetPass calls (36–42). Draws outside the SRP Batcher are 25 in every chapel view, against 27–28.
- **Times.** The frame and CPU render times are 0.05–0.1 ms higher than the first version's capture in every view.
  That includes the station's views, which pass 2 didn't change, and the GPU times match within 0.04 ms. So the
  difference is this machine's run-to-run spread, with the editor open.
- **Allocations.** Profiled on Low in the dock view: 272 B/frame, the same as the first version. Unity's
  `EventSystem` takes 224 B and the dash page 17 B, plus UI Toolkit's own. Project code allocates nothing else every
  frame; the new hold latch is a value type.
- **Budgets on Low (worst view):** 127 SetPass calls (limit 400) and 404k triangles (limit 300–500k), both the
  station's. The chapel's worst is 37 and 69k. The estimates for the target machines are unchanged.

### Milestone 3: the air banks (first version), 2026-11-06

Branch `feature/air-banks`, development build, same machine, settings and views; the editor was open during the run.
The milestone adds no place to look at, so there is no new view. What it adds to the frame is small:
- the dash's AIR BANKS dial, needle and reserve jewel (the sub's model is 1,542 triangles larger, three draws);
- two more jewels on the checklist board (641 triangles);
- the wrist gauge (962 triangles, drawn only while the arms are);
- per frame, the air's server step, two volume weights and two breathing loops' volumes.

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |
|---|---|---|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.80 / 2.40 | 1.37 | 0.56 | 0.69 | 102 | 1,149 (1,098 / 0 / 51) | 0 | 406,000 | 463 |
| Low | Dock (sub + services) | 1.89 / 2.59 | 1.38 | 0.52 | 0.75 | 84 | 734 (688 / 0 / 45) | 0 | 282,068 | 472 |
| Low | Sub interior (mid deck) | 1.79 / 2.46 | 1.26 | 0.49 | 0.76 | 84 | 629 (594 / 0 / 35) | 0 | 242,021 | 458 |
| Low | Open water under station | 1.80 / 2.34 | 1.46 | 0.56 | 0.57 | 127 | 1,401 (1,349 / 0 / 51) | 0 | 403,599 | 461 |
| Low | Chapel from the quay | 1.05 / 1.34 | 0.95 | 0.35 | 0.40 | 36 | 303 (276 / 0 / 27) | 0 | 68,592 | 362 |
| Low | Chapel nave | 1.07 / 1.38 | 0.94 | 0.38 | 0.41 | 36 | 220 (193 / 0 / 27) | 0 | 68,735 | 364 |
| Low | Chapel crypt | 1.05 / 1.36 | 0.93 | 0.37 | 0.41 | 36 | 102 (75 / 0 / 27) | 0 | 35,674 | 362 |
| Medium | Hangar overview | 2.03 / 2.75 | 1.44 | 0.61 | 1.10 | 121 | 2,240 (2,164 / 0 / 75) | 0 | 836,075 | 491 |
| Medium | Dock (sub + services) | 2.07 / 2.86 | 1.35 | 0.57 | 1.26 | 97 | 1,427 (1,361 / 0 / 66) | 0 | 613,623 | 496 |
| Medium | Sub interior (mid deck) | 2.02 / 2.71 | 1.29 | 0.60 | 1.29 | 97 | 1,204 (1,160 / 0 / 44) | 0 | 554,996 | 489 |
| Medium | Open water under station | 1.96 / 2.57 | 1.55 | 0.64 | 0.72 | 144 | 2,735 (2,658 / 0 / 76) | 0 | 799,163 | 481 |
| Medium | Chapel from the quay | 1.20 / 1.60 | 1.00 | 0.42 | 0.54 | 38 | 554 (526 / 0 / 27) | 0 | 165,185 | 381 |
| Medium | Chapel nave | 1.21 / 1.60 | 0.98 | 0.42 | 0.58 | 36 | 401 (373 / 0 / 27) | 0 | 187,624 | 383 |
| Medium | Chapel crypt | 1.20 / 1.62 | 0.96 | 0.42 | 0.59 | 36 | 185 (158 / 0 / 27) | 0 | 95,534 | 382 |
| High | Hangar overview | 2.28 / 2.94 | 1.48 | 0.73 | 1.56 | 137 | 2,266 (2,190 / 0 / 75) | 0 | 914,132 | 523 |
| High | Dock (sub + services) | 2.35 / 2.89 | 1.37 | 0.73 | 1.73 | 112 | 1,433 (1,367 / 0 / 65) | 0 | 668,451 | 532 |
| High | Sub interior (mid deck) | 2.37 / 2.90 | 1.36 | 0.75 | 1.81 | 113 | 1,212 (1,168 / 0 / 44) | 0 | 586,619 | 535 |
| High | Open water under station | 2.18 / 2.96 | 1.63 | 0.73 | 1.04 | 155 | 2,744 (2,667 / 0 / 77) | 0 | 831,077 | 510 |
| High | Chapel from the quay | 1.43 / 1.93 | 1.07 | 0.51 | 0.75 | 42 | 586 (559 / 0 / 27) | 0 | 190,124 | 411 |
| High | Chapel nave | 1.55 / 2.09 | 1.08 | 0.53 | 0.98 | 40 | 417 (390 / 0 / 27) | 0 | 196,884 | 427 |
| High | Chapel crypt | 1.58 / 2.11 | 1.05 | 0.53 | 1.10 | 40 | 202 (175 / 0 / 27) | 0 | 104,971 | 432 |

- **Against milestone 2's final capture.** SetPass calls are within two in every view.
  - On Low, draws are up 4–8 in the station's views, 13 in open water and 1–2 in the chapel's.
  - On Low, triangles are up 1.9–2.4k in the hangar, dock and interior views, about the dial and the board.
  - In open water they are up 5.9k, about twice that, and its 13 extra draws are about twice the other views' too. It
    looks as if that view draws the new parts twice; that wasn't traced further.
  - Medium and High add about twice Low's draws and triangles in each view. Their totals are about twice Low's as well
    (836k triangles in the hangar against 406k).
  - The frame times are 0.07–0.16 ms lower in every view, the chapel's included, which the milestone didn't touch:
    this machine's spread.
- **Allocations.** Profiled on Low in the dock view: 267 B/frame (milestone 2: 272). Unity's `EventSystem` takes
  224 B and the dash page 14 B, plus UI Toolkit's own. Nothing new comes from project code: the air's server step,
  the effects, the breathing loops and the wrist gauge allocate nothing per frame.
- **Budgets on Low (worst view):** 127 SetPass calls (limit 400) and 406k triangles (limit 300–500k), both the
  station's. The estimates for the target machines are unchanged.

### Milestone 3, final (after improvement pass 2), 2026-11-06

Same build settings, machine and views, after both improvement passes. They add no geometry (the refitted wrist strap
keeps its 962 triangles), one float and one bool to the save, a per-diver `SecondsLeft` (a few comparisons) in the
server's breathing step, and two once-per-dive flags.

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |
|---|---|---|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.77 / 2.41 | 1.32 | 0.56 | 0.78 | 102 | 1,149 (1,098 / 0 / 50) | 0 | 405,958 | 459 |
| Low | Dock (sub + services) | 1.86 / 2.59 | 1.33 | 0.52 | 0.84 | 84 | 734 (688 / 0 / 46) | 0 | 282,184 | 469 |
| Low | Sub interior (mid deck) | 1.80 / 2.48 | 1.26 | 0.52 | 0.84 | 84 | 629 (594 / 0 / 35) | 0 | 241,793 | 460 |
| Low | Open water under station | 1.79 / 2.35 | 1.44 | 0.56 | 0.61 | 127 | 1,402 (1,350 / 0 / 51) | 0 | 403,789 | 459 |
| Low | Chapel from the quay | 1.08 / 1.43 | 0.94 | 0.37 | 0.44 | 36 | 303 (276 / 0 / 27) | 0 | 68,601 | 365 |
| Low | Chapel nave | 1.10 / 1.47 | 0.94 | 0.40 | 0.44 | 36 | 220 (193 / 0 / 27) | 0 | 68,746 | 369 |
| Low | Chapel crypt | 1.08 / 1.43 | 0.93 | 0.38 | 0.44 | 36 | 101 (74 / 0 / 27) | 0 | 35,676 | 365 |
| Medium | Hangar overview | 2.00 / 2.72 | 1.40 | 0.60 | 1.09 | 121 | 2,241 (2,165 / 0 / 76) | 0 | 836,620 | 487 |
| Medium | Dock (sub + services) | 2.10 / 2.94 | 1.37 | 0.59 | 1.29 | 97 | 1,427 (1,361 / 0 / 66) | 0 | 613,754 | 500 |
| Medium | Sub interior (mid deck) | 2.00 / 2.64 | 1.26 | 0.60 | 1.32 | 97 | 1,204 (1,160 / 0 / 44) | 0 | 555,029 | 486 |
| Medium | Open water under station | 1.96 / 2.63 | 1.49 | 0.63 | 0.81 | 144 | 2,736 (2,659 / 0 / 77) | 0 | 799,540 | 481 |
| Medium | Chapel from the quay | 1.23 / 1.63 | 0.99 | 0.43 | 0.56 | 37 | 553 (526 / 0 / 27) | 0 | 165,139 | 385 |
| Medium | Chapel nave | 1.23 / 1.68 | 0.96 | 0.42 | 0.59 | 36 | 401 (373 / 0 / 27) | 0 | 187,606 | 385 |
| Medium | Chapel crypt | 1.25 / 1.68 | 0.95 | 0.42 | 0.60 | 36 | 184 (157 / 0 / 27) | 0 | 95,518 | 387 |
| High | Hangar overview | 2.25 / 2.91 | 1.45 | 0.76 | 1.56 | 137 | 2,266 (2,190 / 0 / 75) | 0 | 914,162 | 519 |
| High | Dock (sub + services) | 2.34 / 2.90 | 1.37 | 0.74 | 1.79 | 112 | 1,433 (1,367 / 0 / 66) | 0 | 668,459 | 532 |
| High | Sub interior (mid deck) | 2.34 / 2.81 | 1.31 | 0.76 | 1.88 | 113 | 1,212 (1,168 / 0 / 44) | 0 | 586,682 | 531 |
| High | Open water under station | 2.13 / 2.91 | 1.57 | 0.73 | 1.03 | 155 | 2,744 (2,667 / 0 / 77) | 0 | 831,092 | 502 |
| High | Chapel from the quay | 1.45 / 1.97 | 1.05 | 0.52 | 0.79 | 41 | 585 (558 / 0 / 27) | 0 | 190,058 | 414 |
| High | Chapel nave | 1.52 / 2.02 | 1.05 | 0.53 | 0.95 | 39 | 416 (389 / 0 / 27) | 0 | 196,826 | 423 |
| High | Chapel crypt | 1.58 / 2.08 | 1.04 | 0.55 | 1.10 | 40 | 203 (176 / 0 / 27) | 0 | 105,030 | 432 |

- **Against the first version's capture.**
  - SetPass calls are the same in every view on Low, and within one on Medium and High.
  - Draws are within one in every view, and triangles within 0.3k on Low and High and 0.6k on Medium.
  - Low's station views run 1.77–1.86 ms (1.79–1.89), its GPU 0.61–0.84 ms (0.57–0.76), and the chapel's views
    1.08–1.10 ms (1.05–1.07). The milestone's passes changed nothing drawn, so this is the machine's spread.
- **Allocations.** Profiled on Low in the dock view: 267 B/frame, the same as the first version, with the same
  breakdown: Unity's `EventSystem` 224 B, the dash page about 14 B, and UI Toolkit's own. Nothing new comes from project
  code.
- **Budgets on Low (worst view):** 127 SetPass calls (limit 400) and 406k triangles (limit 300–500k), both the
  station's. The estimates for the target machines are unchanged.

### Milestone 3, follow-up (the recorded issues), 2026-11-09

Same build settings, machine and views, after the follow-up: the diver's sleeve tucked inside the rubber gauntlets and
the gauntlets' texels re-toned (no triangles added), the wrist gauge on the forearm bone with its tapered strap (962
triangles, as before), the server classing where each diver breathes, and the save written every 10 s at sea.

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |
|---|---|---|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.75 / 2.35 | 1.30 | 0.54 | 0.69 | 102 | 1,149 (1,098 / 0 / 51) | 0 | 406,162 | 457 |
| Low | Dock (sub + services) | 1.81 / 2.49 | 1.29 | 0.50 | 0.76 | 84 | 734 (688 / 0 / 46) | 0 | 282,198 | 462 |
| Low | Sub interior (mid deck) | 1.76 / 2.41 | 1.24 | 0.51 | 0.76 | 84 | 629 (594 / 0 / 35) | 0 | 241,857 | 454 |
| Low | Open water under station | 1.77 / 2.34 | 1.41 | 0.54 | 0.57 | 127 | 1,401 (1,349 / 0 / 51) | 0 | 403,607 | 456 |
| Low | Chapel from the quay | 1.03 / 1.31 | 0.92 | 0.35 | 0.40 | 36 | 303 (276 / 0 / 27) | 0 | 68,590 | 358 |
| Low | Chapel nave | 1.06 / 1.35 | 0.93 | 0.39 | 0.41 | 36 | 220 (193 / 0 / 27) | 0 | 68,747 | 363 |
| Low | Chapel crypt | 1.03 / 1.32 | 0.91 | 0.36 | 0.41 | 36 | 101 (74 / 0 / 27) | 0 | 35,694 | 358 |
| Medium | Hangar overview | 2.00 / 2.76 | 1.38 | 0.59 | 1.09 | 121 | 2,240 (2,164 / 0 / 75) | 0 | 836,207 | 487 |
| Medium | Dock (sub + services) | 2.03 / 2.74 | 1.29 | 0.57 | 1.25 | 97 | 1,426 (1,360 / 0 / 65) | 0 | 613,307 | 490 |
| Medium | Sub interior (mid deck) | 1.99 / 2.59 | 1.25 | 0.59 | 1.27 | 97 | 1,204 (1,160 / 0 / 43) | 0 | 554,992 | 485 |
| Medium | Open water under station | 1.92 / 2.57 | 1.46 | 0.62 | 0.72 | 144 | 2,735 (2,658 / 0 / 76) | 0 | 799,122 | 476 |
| Medium | Chapel from the quay | 1.16 / 1.52 | 0.95 | 0.41 | 0.55 | 37 | 553 (526 / 0 / 27) | 0 | 165,136 | 376 |
| Medium | Chapel nave | 1.18 / 1.57 | 0.95 | 0.42 | 0.58 | 36 | 400 (373 / 0 / 27) | 0 | 187,590 | 379 |
| Medium | Chapel crypt | 1.17 / 1.54 | 0.92 | 0.41 | 0.59 | 36 | 185 (158 / 0 / 27) | 0 | 95,519 | 377 |
| High | Hangar overview | 2.21 / 2.75 | 1.40 | 0.74 | 1.55 | 137 | 2,266 (2,190 / 0 / 75) | 0 | 914,171 | 515 |
| High | Dock (sub + services) | 2.31 / 2.77 | 1.32 | 0.73 | 1.72 | 112 | 1,433 (1,367 / 0 / 65) | 0 | 668,441 | 526 |
| High | Sub interior (mid deck) | 2.30 / 2.68 | 1.29 | 0.74 | 1.80 | 113 | 1,212 (1,168 / 0 / 44) | 0 | 586,681 | 526 |
| High | Open water under station | 2.12 / 2.97 | 1.53 | 0.72 | 1.04 | 155 | 2,744 (2,667 / 0 / 77) | 0 | 831,090 | 503 |
| High | Chapel from the quay | 1.40 / 1.88 | 1.02 | 0.51 | 0.76 | 41 | 585 (558 / 0 / 27) | 0 | 190,069 | 408 |
| High | Chapel nave | 1.48 / 1.96 | 1.01 | 0.52 | 0.96 | 40 | 417 (390 / 0 / 27) | 0 | 196,828 | 418 |
| High | Chapel crypt | 1.53 / 1.93 | 0.99 | 0.53 | 1.10 | 40 | 202 (175 / 0 / 27) | 0 | 104,983 | 425 |

- **Against the final capture.** SetPass calls and draws match in every view (within one), and triangles are within
  0.4k. Low's station views run 1.75–1.81 ms (1.77–1.86), the chapel's 1.03–1.06 ms (1.08–1.10): the machine's spread.
- **Allocations.** Profiled on Low in the dock view: 272 B/frame (267), Unity's `EventSystem` 224 B and the dash page
  20 B. Nothing new comes from project code.
- **The save at sea** is outside these views: 0.03 ms of serializing on the main thread every 10 s under way, the file
  written on a worker (8.7 ms there), measured in the `chapelquit` bot.

### Milestone 4: the Congregation (first version), 2026-11-09

Same build settings, machine and views, with the Congregation: the chapel's seven figures are networked statues now
(each a three-pose figure of which one shows), the walking mesh is loaded, and the light test runs on the server for the
live figures once they wake and on every peer for drawing. None of these views has a diver inside the chapel, so the
figures are asleep in all of them, as at the start of every dive.

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |
|---|---|---|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.74 / 2.34 | 1.29 | 0.53 | 0.69 | 102 | 1,149 (1,098 / 0 / 50) | 0 | 406,043 | 455 |
| Low | Dock (sub + services) | 1.81 / 2.50 | 1.29 | 0.50 | 0.75 | 84 | 734 (688 / 0 / 45) | 0 | 282,029 | 462 |
| Low | Sub interior (mid deck) | 1.77 / 2.40 | 1.25 | 0.49 | 0.75 | 84 | 629 (594 / 0 / 34) | 0 | 241,938 | 455 |
| Low | Open water under station | 1.77 / 2.32 | 1.42 | 0.54 | 0.56 | 127 | 1,401 (1,349 / 0 / 51) | 0 | 403,695 | 456 |
| Low | Chapel from the quay | 1.01 / 1.28 | 0.92 | 0.34 | 0.38 | 37 | 303 (276 / 0 / 27) | 0 | 68,686 | 357 |
| Low | Chapel nave | 1.05 / 1.34 | 0.93 | 0.38 | 0.41 | 36 | 220 (193 / 0 / 27) | 0 | 68,810 | 362 |
| Low | Chapel crypt | 1.03 / 1.32 | 0.90 | 0.36 | 0.41 | 36 | 101 (74 / 0 / 26) | 0 | 35,753 | 359 |
| Medium | Hangar overview | 2.00 / 2.76 | 1.41 | 0.61 | 1.08 | 121 | 2,240 (2,164 / 0 / 75) | 0 | 836,266 | 488 |
| Medium | Dock (sub + services) | 2.05 / 2.77 | 1.31 | 0.56 | 1.25 | 97 | 1,426 (1,360 / 0 / 65) | 0 | 613,357 | 493 |
| Medium | Sub interior (mid deck) | 1.97 / 2.56 | 1.24 | 0.58 | 1.27 | 97 | 1,204 (1,160 / 0 / 43) | 0 | 555,050 | 483 |
| Medium | Open water under station | 1.93 / 2.57 | 1.48 | 0.62 | 0.73 | 144 | 2,735 (2,658 / 0 / 76) | 0 | 799,112 | 477 |
| Medium | Chapel from the quay | 1.14 / 1.48 | 0.96 | 0.40 | 0.50 | 38 | 553 (526 / 0 / 27) | 0 | 165,257 | 373 |
| Medium | Chapel nave | 1.19 / 1.56 | 0.96 | 0.42 | 0.58 | 36 | 400 (373 / 0 / 26) | 0 | 187,623 | 379 |
| Medium | Chapel crypt | 1.17 / 1.56 | 0.94 | 0.40 | 0.59 | 36 | 184 (157 / 0 / 27) | 0 | 95,604 | 378 |
| High | Hangar overview | 2.24 / 2.87 | 1.46 | 0.74 | 1.52 | 137 | 2,266 (2,190 / 0 / 75) | 0 | 914,239 | 518 |
| High | Dock (sub + services) | 2.31 / 2.83 | 1.36 | 0.71 | 1.71 | 112 | 1,433 (1,367 / 0 / 65) | 0 | 668,549 | 527 |
| High | Sub interior (mid deck) | 2.29 / 2.71 | 1.30 | 0.73 | 1.75 | 113 | 1,212 (1,168 / 0 / 43) | 0 | 586,673 | 524 |
| High | Open water under station | 2.11 / 2.91 | 1.53 | 0.71 | 1.05 | 155 | 2,743 (2,666 / 0 / 76) | 0 | 830,862 | 501 |
| High | Chapel from the quay | 1.38 / 1.87 | 1.04 | 0.50 | 0.70 | 42 | 586 (559 / 0 / 27) | 0 | 190,228 | 405 |
| High | Chapel nave | 1.48 / 1.96 | 1.02 | 0.51 | 0.94 | 40 | 416 (389 / 0 / 26) | 0 | 196,859 | 418 |
| High | Chapel crypt | 1.51 / 1.95 | 1.01 | 0.51 | 1.05 | 40 | 203 (176 / 0 / 27) | 0 | 105,117 | 422 |

- **Against milestone 3's follow-up.** Frame times within 0.03 ms in every view; draws within one; SetPass one more in
  "Chapel from the quay" on every tier (37 against 36 on Low); triangles within 0.2k. The seven figures draw what the
  seven stone pieces drew.
- **Allocations** per frame are the follow-up's to within a few bytes in every view: the figures, the flares and the
  pouch allocate nothing per frame.

### Milestone 4, pass 1, 2026-11-09

Same build settings, machine and views, after pass 1: the faces' hollow (about 190 triangles more a figure), the rood
screen's open collider, the bell, and on every peer but the server a still statue tested four times a second instead of
every frame. The figures are asleep in every view, as before.

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |
|---|---|---|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.78 / 2.44 | 1.31 | 0.52 | 0.78 | 102 | 1,146 (1,098 / 0 / 48) | 0 | 406,110 | 461 |
| Low | Dock (sub + services) | 1.81 / 2.52 | 1.27 | 0.48 | 0.84 | 84 | 731 (688 / 0 / 43) | 0 | 282,046 | 463 |
| Low | Sub interior (mid deck) | 1.78 / 2.49 | 1.24 | 0.49 | 0.84 | 84 | 626 (594 / 0 / 32) | 0 | 242,101 | 458 |
| Low | Open water under station | 1.77 / 2.35 | 1.40 | 0.53 | 0.61 | 127 | 1,399 (1,350 / 0 / 49) | 0 | 403,826 | 457 |
| Low | Chapel from the quay | 1.04 / 1.38 | 0.93 | 0.34 | 0.42 | 36 | 300 (276 / 0 / 24) | 0 | 68,910 | 361 |
| Low | Chapel nave | 1.08 / 1.43 | 0.93 | 0.37 | 0.44 | 36 | 217 (193 / 0 / 24) | 0 | 69,191 | 366 |
| Low | Chapel crypt | 1.05 / 1.39 | 0.91 | 0.35 | 0.44 | 36 | 99 (75 / 0 / 24) | 0 | 35,987 | 361 |
| Medium | Hangar overview | 1.95 / 2.68 | 1.35 | 0.60 | 1.07 | 121 | 2,238 (2,165 / 0 / 73) | 0 | 836,594 | 481 |
| Medium | Dock (sub + services) | 2.05 / 2.78 | 1.30 | 0.55 | 1.29 | 97 | 1,423 (1,360 / 0 / 63) | 0 | 613,448 | 493 |
| Medium | Sub interior (mid deck) | 1.98 / 2.63 | 1.23 | 0.57 | 1.31 | 97 | 1,201 (1,160 / 0 / 41) | 0 | 555,081 | 485 |
| Medium | Open water under station | 1.94 / 2.65 | 1.44 | 0.61 | 0.81 | 144 | 2,732 (2,658 / 0 / 74) | 0 | 799,365 | 479 |
| Medium | Chapel from the quay | 1.16 / 1.54 | 0.96 | 0.40 | 0.51 | 37 | 550 (526 / 0 / 24) | 0 | 166,270 | 377 |
| Medium | Chapel nave | 1.22 / 1.63 | 0.95 | 0.40 | 0.59 | 36 | 397 (373 / 0 / 24) | 0 | 188,428 | 384 |
| Medium | Chapel crypt | 1.22 / 1.65 | 0.94 | 0.40 | 0.60 | 36 | 182 (158 / 0 / 24) | 0 | 96,294 | 384 |
| High | Hangar overview | 2.19 / 2.82 | 1.40 | 0.74 | 1.52 | 137 | 2,263 (2,190 / 0 / 73) | 0 | 914,242 | 513 |
| High | Dock (sub + services) | 2.30 / 2.82 | 1.32 | 0.69 | 1.76 | 112 | 1,430 (1,367 / 0 / 63) | 0 | 668,514 | 526 |
| High | Sub interior (mid deck) | 2.28 / 2.72 | 1.27 | 0.71 | 1.81 | 113 | 1,209 (1,168 / 0 / 41) | 0 | 586,762 | 524 |
| High | Open water under station | 2.08 / 2.88 | 1.50 | 0.70 | 1.04 | 155 | 2,741 (2,667 / 0 / 74) | 0 | 831,150 | 498 |
| High | Chapel from the quay | 1.39 / 1.91 | 1.02 | 0.48 | 0.73 | 41 | 582 (558 / 0 / 24) | 0 | 191,391 | 407 |
| High | Chapel nave | 1.47 / 1.97 | 1.02 | 0.50 | 0.94 | 40 | 413 (389 / 0 / 24) | 0 | 197,868 | 418 |
| High | Chapel crypt | 1.51 / 1.93 | 1.00 | 0.50 | 1.05 | 40 | 199 (175 / 0 / 24) | 0 | 106,215 | 422 |

- **Against the first version.** Frame times within 0.05 ms in every view. Two or three fewer draws everywhere (the
  unbatched "other" column), and in "Chapel from the quay" SetPass is back to milestone 3's (36 on Low, 37 on Medium,
  41 on High). The chapel views draw up to 1.2k more triangles (the faces of the figures in view). GPU time in the
  station's views reads 0.05–0.09 ms higher on Low, in views pass 1 doesn't touch: the run-to-run spread this summary's
  GPU row has always shown (0.76–0.85 across milestone 3).
- **Allocations** per frame within a few bytes of the first version in every view.
- None of these views has a figure awake; pass 2 measures the server's step with every figure awake.

### Milestone 4, final (after improvement pass 2), 2026-11-09

Same build settings, machine and views, on the final code: pass 2, the last review's fixes and the final
verification's two (the shove check, a test; the pouch's top-up, below). Nothing drawn changed. A peer's drawing test now
also runs on a frame the server moved, turned or re-posed a figure, each figure's idle test keeps its own point in the
quarter second, and a diver who comes to rest resends their transform once. The figures are asleep in every view, so the
server's step with them awake is measured in the `congregationedge` bot, and a peer's drawing test in `coop` (below).

| Tier | View | Frame ms (avg / p95) | CPU main ms | CPU render ms | GPU ms | SetPass | Draw calls (SRP Batcher / BRG / other) | Shadow casters | Triangles | GC alloc B/frame |
|---|---|---|---|---|---|---|---|---|---|---|
| Low | Hangar overview | 1.77 / 2.42 | 1.30 | 0.54 | 0.78 | 102 | 1,149 (1,098 / 0 / 50) | 0 | 406,040 | 459 |
| Low | Dock (sub + services) | 1.85 / 2.58 | 1.32 | 0.51 | 0.84 | 84 | 734 (688 / 0 / 46) | 0 | 282,165 | 468 |
| Low | Sub interior (mid deck) | 1.82 / 2.52 | 1.29 | 0.53 | 0.84 | 84 | 629 (594 / 0 / 35) | 0 | 242,000 | 463 |
| Low | Open water under station | 1.83 / 2.42 | 1.49 | 0.58 | 0.61 | 127 | 1,401 (1,349 / 0 / 51) | 0 | 403,647 | 465 |
| Low | Chapel from the quay | 1.05 / 1.36 | 0.93 | 0.35 | 0.42 | 36 | 303 (276 / 0 / 27) | 0 | 68,890 | 361 |
| Low | Chapel nave | 1.08 / 1.43 | 0.94 | 0.38 | 0.44 | 36 | 219 (192 / 0 / 27) | 0 | 69,183 | 366 |
| Low | Chapel crypt | 1.07 / 1.42 | 0.94 | 0.38 | 0.44 | 36 | 102 (75 / 0 / 27) | 0 | 35,988 | 365 |
| Medium | Hangar overview | 1.96 / 2.70 | 1.37 | 0.62 | 1.07 | 121 | 2,240 (2,164 / 0 / 75) | 0 | 836,297 | 482 |
| Medium | Dock (sub + services) | 2.09 / 2.90 | 1.35 | 0.57 | 1.29 | 97 | 1,426 (1,360 / 0 / 65) | 0 | 613,398 | 498 |
| Medium | Sub interior (mid deck) | 2.09 / 2.92 | 1.36 | 0.61 | 1.31 | 97 | 1,204 (1,160 / 0 / 44) | 0 | 555,369 | 497 |
| Medium | Open water under station | 2.01 / 2.68 | 1.57 | 0.65 | 0.81 | 144 | 2,736 (2,659 / 0 / 77) | 0 | 799,620 | 488 |
| Medium | Chapel from the quay | 1.19 / 1.57 | 0.98 | 0.42 | 0.52 | 38 | 554 (526 / 0 / 27) | 0 | 166,301 | 380 |
| Medium | Chapel nave | 1.28 / 1.71 | 1.03 | 0.44 | 0.61 | 36 | 401 (374 / 0 / 27) | 0 | 188,463 | 392 |
| Medium | Chapel crypt | 1.22 / 1.66 | 0.94 | 0.41 | 0.61 | 36 | 185 (158 / 0 / 27) | 0 | 96,310 | 384 |
| High | Hangar overview | 2.26 / 3.05 | 1.46 | 0.75 | 1.55 | 137 | 2,266 (2,190 / 0 / 75) | 0 | 914,045 | 522 |
| High | Dock (sub + services) | 2.36 / 3.05 | 1.38 | 0.73 | 1.78 | 112 | 1,433 (1,367 / 0 / 65) | 0 | 668,516 | 533 |
| High | Sub interior (mid deck) | 2.38 / 3.04 | 1.37 | 0.76 | 1.85 | 113 | 1,212 (1,168 / 0 / 44) | 0 | 586,919 | 536 |
| High | Open water under station | 2.15 / 2.96 | 1.58 | 0.73 | 1.03 | 155 | 2,743 (2,666 / 0 / 76) | 0 | 830,710 | 506 |
| High | Chapel from the quay | 1.43 / 1.96 | 1.06 | 0.50 | 0.74 | 42 | 586 (559 / 0 / 27) | 0 | 191,436 | 411 |
| High | Chapel nave | 1.50 / 1.99 | 1.02 | 0.52 | 0.97 | 40 | 417 (390 / 0 / 27) | 0 | 197,962 | 421 |
| High | Chapel crypt | 1.55 / 2.01 | 1.01 | 0.52 | 1.10 | 40 | 203 (176 / 0 / 27) | 0 | 106,280 | 427 |

- **Against pass 1.** GPU times within 0.05 ms in every view, triangles within 0.5k, and SetPass calls the same in every
  view but "Chapel from the quay" on Medium and High (one more). Frame times within 0.11 ms, the chapel's within 0.06.
  The CPU main time reads up to 0.13 ms higher in the station views, where pass 2 changed nothing that runs. Three
  captures of pass 2's code (before the last review, after it, and this one) differ by as much: Medium's sub interior
  reads 1.25, 1.24 and 1.36 ms, Low's dock 1.80, 1.91 and 1.85 ms a frame. That is the spread between captures.
- **Draws.** Two or three more unbatched draws in every view, the station's included: the first version's counts again.
  Pass 1's capture was the one that lacked them, and neither pass changed what the station views draw, so it is the
  capture's own variation.
- **Allocations.** Profiled on Low in the dock view: 254 B/frame in 7.5 allocations (milestone 3's follow-up: 272).
  Unity's `EventSystem` makes 224 B, the dash page 20 B and URP's light cookies 9 B; nothing else comes from project
  code. The profile before the final fix found the pouch's top-up at 0.7 B a frame: two allocations every half second
  the pouch isn't full, about 320 bytes a second (FixLog 193). Pass 1 brought it in and took no profile, so the
  summary's pass 1 column is corrected.
- **The server's step with every figure awake** (the `Congregation.Step` profiler marker, read by the `congregationedge`
  bot in the editor): all six figures on the walking mesh live and awake, most of them still moving at the end, one
  diver in the nave: 0.046 ms a frame on average and 0.083 ms at worst, over 240 frames (pass 2's two earlier runs:
  0.044 and 0.073 ms, 0.043 and 0.088 ms). The bot's budget is 0.5 ms on average and 3 ms at worst.
- **A peer's drawing test** (`Congregation.Draw`, recorded by the co-op client over the whole session): 0.001 ms a frame
  on average in both `coop` and `cooplag`, over about 50,000 frames each (one in five with a test), and 0.64 and 0.45 ms
  at worst (the run before: 0.43 and 0.44), inside the same budget. The client is a development build sharing the
  machine with the editor's host, so its worst frame moves from run to run.

## Summary across passes (Low tier, worst view)

| | Baseline | Pass 1 | Pass 2 | Playtest E4 | Final (C2) | M2 first version | M2 final | M3 first version | M3 final | M3 follow-up | M4 first version | M4 pass 1 | M4 final |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Frame ms (this machine) | 1.26 | 1.24 | 1.08 | 1.70 | 1.76 | 1.92 | 1.98 | 1.89 | 1.86 | 1.81 | 1.81 | 1.81 | 1.85 |
| GPU ms | 0.52 | 0.58 | 0.53 | 0.73 | 0.73 | 0.85 | 0.85 | 0.76 | 0.84 | 0.76 | 0.75 | 0.84 | 0.84 |
| SetPass | 85 | 84 | 83 | 118 | 126 | 127 | 127 | 127 | 127 | 127 | 127 | 127 | 127 |
| Triangles | 217k | 235k | 166k | 404k | 416k | 404k | 404k | 406k | 406k | 406k | 406k | 406k | 406k |
| Lit fragment variants | 2,496 | 480 | 256 | — | — | — | — | — | — | — | — | — | — |
| Profiled GC from project code | 24 B/frame (HUD) | 0 | 0 | 0 (after FixLog 61) | 0 | 0 (after the `DiverStance` fix) | 0 | 0 | 0 | 0 | 0 | 0.7 B (the pouch's top-up, found in pass 2) | 0 (after FixLog 193) |

## Manual steps

These need a person and a target machine:

1. Build with *SubGame > Build Windows Player* (development, so the allocation profiles are written), or use the
   build in `Builds/Win64`.
2. On each target laptop (Iris Xe for Low, GTX 1650 for Medium, RTX 3060 for High), plugged in and in the
   performance power mode, run:
   `SubmarineGame.exe -perfcapture -screen-width 1920 -screen-height 1080 -screen-fullscreen 0`
3. Each run writes `perf_results.md` (every tier, four views) and `perf_alloc_low.raw` / `perf_alloc_medium.raw` next
   to the executable, then quits after about two minutes.
4. Paste the tables into this report in place of the estimates. If a tier misses 16.6 ms, the cheapest levers in order:
   SSAO off on that tier, lower render scale, fewer marine-snow particles, then static batching of the station kit.
