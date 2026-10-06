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

Development build of commit `a6ca280` plus the capture tooling, 1920x1080 windowed, RTX 4070 SUPER / i7-14700F,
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

## Summary across passes (Low tier, worst view)

| | Baseline | Pass 1 | Pass 2 |
|---|---|---|---|
| Frame ms (this machine) | 1.26 | 1.24 | 1.08 |
| GPU ms | 0.52 | 0.58 | 0.53 |
| SetPass | 85 | 84 | 83 |
| Triangles | 217k | 235k | 166k |
| Lit fragment variants | 2,496 | 480 | 256 |
| Profiled GC from project code | 24 B/frame (HUD) | 0 | 0 |
