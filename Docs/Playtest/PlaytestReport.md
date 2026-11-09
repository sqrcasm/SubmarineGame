# Playtest Report: `RestStation_Start`

**Build under test:** `feature/starting-scene` at `abd8d07` (the previous session's "Pass 2"). Fixes go on `fix/playtest-pass`.
**Date:** 2026-10-05/06. **Unity** 6000.5.9f1, URP 17.5, NGO 2.13, Input System 1.20.
**Machine:** RTX 4070 SUPER, i7-14700F. These numbers are not laptop numbers; see Performance.

## How this was tested

Every claim below comes from one of these sources:

1. **Input-driven playtest bot.** `Assets/Scripts/Tools/Playtest/PlaytestBot.cs` adds a virtual keyboard and mouse to the Input System and plays the real game path: WASD with mouse steering, E, Space, Escape. Earlier tests and `DemoCapture` teleported into the sub and called `seat.Interact()` / `DebugUndock()` directly. That is exactly why the helm bugs were never caught (see CR-34 in Logic).
   - Scenarios: `helm`, `station`, `doors`, `edge`, `ui`, `hero` (Phase A); `recovery`, `diver`, `views` and `pad` (a virtual gamepad) were added during the fixes. The PlayMode suite (`InputDrivenPlaytests`) wraps `helm`, `recovery`, `doors` and `pad`.
   - Logs: `Docs/Playtest/Logs/playtest_*.log`.
   - Screenshots: `Docs/Playtest/Screenshots/before/`.
   - The bot only uses **NAV ASSIST** (a logged teleport) to continue a test after it has documented that a player cannot get somewhere.
2. **Static scan.** `Assets/Editor/Validation/SceneValidator.cs` checks for floating objects and floating mesh islands, interpenetration, door fit measured by ray marching, colliders, materials, scripts and references, scale, grid and lights.
   - Report: `Docs/Playtest/Logs/static_scan.md`. Every MAJOR finding was checked against a close-up render (`Screenshots/before/scan_*.jpg`).
3. **Asset inventory.** `Assets/Editor/Validation/AssetAuditor.cs` writes `Docs/Playtest/Logs/asset_inventory.md` and `.csv`. Judgement is in `AssetAudit.md`.
4. **Animation gates.** `Assets/Editor/Validation/AnimationValidator.cs` samples every clip at 120 Hz on the Humanoid avatar.
   - Reports: `Docs/Playtest/Logs/animation_gates_before.md`.
5. **Performance capture.** The existing `-perfcapture` run on the Pass 2 build: `Docs/Playtest/Logs/perf_before.md`.
6. **Code review.** A full read-only review of all runtime scripts found 37 issues (CR-01 to CR-37). They are folded in below; the IDs are kept so they can be traced.
7. **Research.** `UIResearch.md`, `GraphicsResearch.md` and `AnimationResearch.md` set the bar the scores are judged against.

Computer-use play by hand was not available in this session; the user declined it on 2026-10-05 (see memory). The bot is the stand-in: it presses real keys, so anything it reports is something a player would hit.

## Executive summary

The starting scene cannot be played through. A new player can board and sit at the helm. Then:

1. Nothing happens on W. The sub is clamped, and nothing on screen says so.
2. The clamp-release lever can't be clicked from the seat.
3. Standing up drops you into a sealed pocket you can never leave.

Even with the clamps released (by teleport), going ahead too early drives the sail into the moon-pool lip for **-41% hull**. The releasing hatch also shoves the sub into a **-24° pitch** with no input.

Outside the blockers, the scene reads as a tidy procedural prototype, not a AAA horror game:

- Primitive, low-poly meshes at 1–10% of the realistic triangle budgets.
- Procedural noise textures.
- A generic dark-panel UI.
- A void for an ocean.
- Robotic animation, with 14–61 cm/s of foot slide and visible loop seams.

### Top 10 problems

| # | ID | Severity | Problem |
|---|---|---|---|
| 1 | PT-001 | BLOCKER | Leaving the helm traps the diver in a sealed cockpit pocket. The capsule is 0.80 m wide; the gap between the seat back and the bulkhead is 0.15 m. (Known Problem 3) |
| 2 | PT-002 | BLOCKER | The sub can't be undocked by a player. W/A/D do nothing while clamped, with no feedback. The release lever's collider sits inside the console's collision box, so it can't be targeted from the seat or reached on foot. (Known Problem 4) |
| 3 | PT-003 | MAJOR | The moon pool is a trap. Throttle before sinking about 7 m rams the sail into the pool lip: IMPACT 1.00, hull 100 → 59. |
| 4 | PT-004 | MAJOR | Undocking lurches the sub (pitch -24°, 1 m/s backwards). The closing hatch sweeps through the gangway rails while the body is already dynamic. |
| 5 | GFX-001 | MAJOR | There is no ocean. The surface at +40 m doesn't exist, open water is a flat navy void, and the waterline is a white band. (Known Problem 7) |
| 6 | ART-001 | MAJOR | Every asset reads low-poly. The sub hull is 15.7k tris against a 150–300k target, kit walls 270, the floor 28, the fuel pump 1.9k. Materials are procedural noise with no wear story. (Known Problem 7) |
| 7 | AN-001 | MAJOR | Locomotion slides and seams. Walk 27 cm/s and run 61 cm/s mean planted-foot slide. Loop velocity seams of 74–200 °/s. Strafes play at 1.52× (3.05 steps/s vs ~1.84 natural). No starts, stops, turns or IK. (Known Problem 2) |
| 8 | UI-001 | MAJOR | The UI is a generic dark-glass dashboard: default runtime font, teal outline buttons, one box template for every screen. It duplicates the cockpit gauges and drops to about 9 px text at 1280×720. (Known Problem 5) |
| 9 | PT-006 | MAJOR | A mooring bollard sits on the boarding gangway and blocks the only path to the hatch. A player has to discover the jump. (Known Problem 1) |
| 10 | LV-001 | MAJOR | Floating and misplaced props: a toolbox hanging in mid-air beside the workbench, crate side handles 1.5 cm off the crate (the "handle in mid-air"), floodlights hanging free under the station, ruins 2–3 m above the seabed, and more. Door gaps are 2–4.5 cm (the engine-room door is 4.3 cm off-centre). (Known Problems 1 and 6) |

### Scores (before)

| Category | Score | One-line justification |
|---|---|---|
| Gameplay & feel | **3/10** | The core loop can't be completed without debug teleports. Walking feel, the moving-platform interior and the terminals work. |
| Graphics | **3/10** | Flat procedural textures and low-poly forms, no water surface, fog-only underwater, card god rays, white waterline smear. |
| 3D assets | **2/10** | Primitive boxes and cylinders on hero assets, 1–10% of AAA triangle budgets, 28-tri floors, missing maps, no LODs on the kit. |
| Animation | **3/10** | Procedural clips slide 14–61 cm/s, loops pop, playback rates are mismatched, and there are no transitions, turns or IK. Sub-scores below. |
| UI | **3/10** | Works and is readable at 1080p. Template look, redundant panels, unreadable at 720p, keyboard-only prompts. |
| Logic / code | **5/10** | Clean server-authoritative core and economy tests, but soft-locks, double-bound keys and an infinite money exploit. |
| Audio | **4/10** | Data-driven mix and 3D one-shots, but every sound is synthesized, there is no reverb, and a disabled source logs 794 warnings per minute. (Judged from data and code, not by ear.) |
| Performance | **9/10** | 0.4–1.4 ms GPU on this machine (estimates: Iris Xe about 7 ms, GTX 1650 about 5 ms). Cheap because the content is cheap. |
| Overall atmosphere | **3/10** | The station has story (notices, memorial) and the interior has warm light. Outside is a dark-blue nothing with no dread. |

Animation sub-scores (the rubric from `AnimationResearch.md`):

| Weight and momentum | Foot planting | Transitions | Arcs and follow-through | Pose clarity | Hand contact | Consistency | Responsiveness | Believability |
|---|---|---|---|---|---|---|---|---|
| 3 | 2 | 2 | 3 | 4 | 2 | 4 | 6 | 3 |


### Scores (after Phase C)

Judged against the same research bar, from the evidence in this report, the Phase C loops (below) and the shots in
`Screenshots/graphics_before_after/*_final.jpg`. They are judgements, not measurements. The numbers behind them
(bot checks, gates, scan, perf) are listed with each loop.

| Category | Before | After | One-line justification |
|---|---|---|---|
| Gameplay & feel | 3 | **8** | The loop completes on real input: board, sit, release, dive out, follow the course home, rise into the cradle (`helm`, `recovery`). A pre-dive checklist board teaches it, a hull breach ends a dive with a tow, and the pad works (`pad`). Not 9: co-op untested on two machines, no crouch or ladder. |
| Graphics | 3 | **8** | Per-channel underwater absorption, a Gerstner moon pool with Snell's window, scanned PBR materials with decals, SSAO tiers, scattering beams, and a station that reads from 30–50 m by its lamps. Not 9: cone beams rather than raymarched volumetrics, no marine growth outside, a murky far view by design. |
| 3D assets | 2 | **8** | Every hero asset rebuilt: sub exterior and a 90k interior with lettered placards and real gauges, station kit with LODs, props at 4–16k, rocks at size, an HD diver. Not 9: some medium props stay simple, and the ruins are kit pieces rather than ruins. |
| Animation | 3 | **8.6** | Every sub-score at 8 or above (below). |
| UI | 3 | **8** | Diegetic CRT terminals with receipts, the dashboard as the HUD, stamped-plate menus, Barlow and VT323, legible at 1280×720, glyphs for keyboard and pad. Not 9: Figma covers S1–S3 only (HTML mockups for the rest). |
| Logic / code | 5 | **8** | Blockers, soft-locks, the money exploit and double bindings fixed; saves set aside instead of overwritten; server checks on client actions; 27 EditMode and 9 PlayMode tests. Open: CR-32 (tuning on components), legacy scripts still compiled (CR-36). |
| Audio | 4 | **7** | Recorded CC0 layers under the synthesis, reverb per space, breathing that follows exertion and fear, contact-driven footsteps per surface. Judged from data and code, not by ear; most sounds are still synthesized. |
| Performance | 9 | **8** | Low on the worst view is 1.70 ms here, about 8 ms or less estimated on Iris Xe. SetPass and triangles inside budget, 0 B/frame from project code. Lower than before only because the content now spends what the budget allowed. |
| Overall atmosphere | 3 | **8** | Warm, lived-in hangar against a murk where red dies first; the station's lamps and strobes in the dark; breathing that quickens when something moans in the water. Not 9: no ambient life or set pieces beyond the threat cues. |

Animation sub-scores (`AnimationReview.md`):

| Weight and momentum | Foot planting | Transitions | Arcs and follow-through | Pose clarity | Hand contact | Consistency | Responsiveness | Believability |
|---|---|---|---|---|---|---|---|---|
| 9 | 9 | 8 | 9 | 8 | 8 | 8 | 9 | 9 |

### Phase C: retest loops

Each loop is a full retest: rebuild all content from the generators, re-bake, then run every bot scenario, the static
scan, the animation gates, the EditMode and PlayMode suites, and (from C2) the player perf capture. Exit rule from the
brief: no BLOCKER or MAJOR open, every category at its threshold.

| | Loop C1 | Loop C2 | Loop C3 (final) |
|---|---|---|---|
| Content | Full re-import, content build 22 s, bake 11 s | Scrap pickups rebuilt (FixLog 67), content build 13 s, bake 10 s | Arm skin weights fixed (FixLog 68): diver re-imported, animator and prefabs rebuilt (the scene is unchanged) |
| Bot scenarios (10) | 0 failures: helm, station, doors, recovery, edge, ui, diver. Pad, views and hero first broke after a mid-play recompile leaked the editor's port; FixLog 64 and 65 fixed it, and the re-runs had 0 failures | 0 failures on the first run, all ten | 0 failures, all ten (the run was split by a machine crash after `diver`; `pad`, `views` and `hero` finished after the restart, on the unchanged committed scene) |
| Static scan | BLOCKER 0, MAJOR 0, MINOR 609 (by design: off-grid wall lamps, decorative parts without colliders); one real MINOR fixed (a crate inside the scrap pile) | BLOCKER 0, MAJOR 0, MINOR 609 | BLOCKER 0, MAJOR 0 |
| Animation gates | 33 / 33 clips pass | 33 / 33 | 33 / 33 |
| EditMode | 27 / 27 (with the scan and the gates as tests) | 27 / 27 | 27 / 27 |
| PlayMode | 8 / 9, then 9 / 9 (the feel test's walk range predated B2, FixLog 66) | 9 / 9 | 9 / 9 |
| Perf (player) | E4 capture (`PerfReport.md`) | Final capture: Low worst view 1.76 ms here, 126 SetPass, 416k triangles, 0 B/frame from project code | Unchanged from C2 (skin weights only) |
| Open after the loop | No BLOCKER or MAJOR. PT-011 needs a physical pad (virtual pad passes). AN-009 and AN-007 rest are MINOR. CR-32 and CR-36 are POLISH | Same | Same |

Untested here, and why:
- **Real target laptops.** Only an RTX 4070 SUPER desktop was available; Iris Xe, GTX 1650 and RTX 3060 times are
  estimates (`PerfReport.md`, Manual steps).
- **A physical gamepad.** The `pad` scenario drives a virtual Xbox-layout pad through the Input System.
- **Two-machine co-op.** The CR-13 and CR-14 server checks and the late-joiner seat claim were checked in code and with
  the host only.
- **The hatch interlock** (FixLog 48) is not bot-tested; the doors scenario passes with it in place.
- **Audio by ear.** Mix levels come from measured loudness targets; nobody listened.

---

## 1. Gameplay and game feel

| ID | Sev | Problem | Location | Repro | Root cause | Proposed fix | Evidence | Status |
|---|---|---|---|---|---|---|---|---|
| PT-001 | BLOCKER | **Stuck after leaving the helm.** Standing up teleports the diver to sub-local (1.05, -0.8, 7.95). They can shuffle about 0.3 m but can never leave the cockpit. Pressing E again just re-seats them. Jump spam makes the capsule climb onto the console (y -0.13 → 0.51) and wedge inside `Col_Cockpit_COL` (all four directions 0.00 m). | `PilotSeat.cs:16-17` (`standLocalPosition`), `DiverController.ApplySeat` (`DiverController.cs:584`), cockpit collision in `build_submarine.py:598,607,637` | `helm` scenario: board, sit from the walkway, press E. `MobilityProbe` W/S/A/D moves 0.30/0.48/0.37/0.44 m inside the pocket. `WalkTo` the bulkhead door fails ("STUCK"). | The stand pose is a hand-typed constant that was never checked against the generated collision. That spot is boxed in: the bulkhead B1 (door only \|x\| < 0.65) behind, the seat box (x ±0.32, z 7.73–8.37, 1.0 m tall) left, the throttle pedestal, the console (z ≥ 8.75) in front, and the hull. The seat starts 0.15 m in front of the bulkhead face, so a 0.8 m capsule can't pass. The cockpit was never walkable; you sit by reaching through the doorway. | Redesign the cockpit floor plan so the pilot area is reachable: move the seat and console forward and widen the B1 doorway. Restore the pre-sit pose on stand-up. Fall back to an exported `Anchor_HelmStand` checked with `Physics.CheckCapsule`, then a ring of candidates. Add a PlayMode regression test (sit, stand, walk out). | `playtest_helm.log` lines "after E (stand up)", "FAIL after standing up…"; `helm_06b_after_standing_up.jpg` | FIXED: FixLog 1 |
| PT-002 | BLOCKER | **Helm driving doesn't work.** At spawn the sub is clamped. W/S/A/D/R/F at the helm do nothing (`thrVis` stays 0.00, the lever, propeller and engine don't react), and no message appears (toasts: none). The release lever (red knob on the console's left wing) shows no prompt from the seat (`FAIL clamp lever reachable from the pilot seat`, 1.54 m away). It can't be reached on foot either, because it sits in the sealed left pocket. | `SubmarineVessel.FixedUpdate` (`SubmarineVessel.cs:260`: `if (docked.Value) { HoldPose; return; }`), `HudView.cs:97-103`, console collision box (`build_submarine.py:607`, top at y +0.20 vs the desk at -0.035) | `helm` scenario: sit, hold W 2.5 s. Look at the lever. | (1) The docked state silently swallows pilot input. (2) No onboarding or helm status for "clamped". (3) The console's collision box is 23.5 cm taller than the desk and encloses the lever pivot, so the interaction ray hits a wall copy without a link (CR-02). (4) The lever is outside the walkable area (PT-001). | Put clamp release on the helm itself: a held key with a hold-to-confirm ring on the dashboard, plus a pullable lever beside the seat inside reach. While clamped, throttle input pings a "CLAMPED" lamp, a buzzer and a label tag ("Release clamps: hold Q"). The throttle lever animates even while docked. Fit the console collision to the desk. | `playtest_helm.log` ("W at the helm moves the sub… FAIL", "toasts so far: (none)"), `helm_05_seated_docked.jpg`, `helm_06_seated_look_clamps.jpg` | FIXED: FixLog 2 |
| PT-003 | MAJOR | **The moon pool rams the sub.** After release, 5 s of full ballast sinks the sub only 2.75 m. Throttle at that point drives the sail's top-front edge into the pool lip: IMPACT 1.00 at sub-local (-0.76, 4.65, 5.24), hull 100 → 59. | Pool walls in `build_station_kit.py:101` (down to y -1.7); `SubmarineMotor` | `helm` scenario: release, Ctrl 3 s, then W. | The sail top is 4.65 m above the hull axis. The pilot must sink the axis below about -6.35 m before any forward motion, and nothing says so or enforces it (CR-03). | A scripted launch: on release the cradle lowers the sub kinematically about 9 m below the pool lip over about 5 s (lamps, chains, hydraulic audio). Then control hands over with a "CLEAR OF THE POOL" lamp. Throttle is capped while the sail is inside the pool volume. | `playtest_helm.log` IMPACT lines | FIXED: FixLog 3 |
| PT-004 | MAJOR | **Undocking lurch.** About 1.3–1.6 s after release the sub yaws 9.6°, pitches -24.3° and drifts backwards at 1 m/s with no input, striking the pool rims. | `SubmarineVessel.ServerUndock` (`SubmarineVessel.cs:218-223`), hatch collider still enabled on the hull (`SubmarineInterior.cs:111`) | Board through the hatch (it stays open), release the clamps. | The body turns dynamic while the outer hatch is still swinging shut. The leaf's collider sweeps through the gangway rail colliders (x -5.15…-2.55) and PhysX depenetrates the 67 t body. Also a -0.6·m downward impulse. Pitch recovery is slow because the restoring torque is scaled by rudder authority (CR-04, CR-19). | Close and lock the hatch before release ("Close the hatch first" if open). Keep the sub kinematic during the scripted launch. Put door leaves on a layer that doesn't collide with world geometry. Set `maxDepenetrationVelocity`. Make the pitch restoring term independent of speed. | `playtest_helm.log` ("after clamp release (4 s): … yaw=9.6 pitch=-24.3 … fwdSpeed=-1.05") | FIXED: FixLog 3 |
| PT-005 | MAJOR | **Out of fuel at sea is a soft-lock.** A new save has 70 L, while the board's round-trip estimate for the first ruin is about 132 L. An empty tank kills thrust and ballast, and fuel can only be bought docked. | `SubmarineVessel.CanUndock`, `GameSession` | Undock with the starting fuel and drive out to the chapel and back. | Undocking only checks `fuel > 0` (CR-05). | Require the round-trip reserve to undock, or warn with the estimate ("Tank 70 L, round trip ≈ 132 L. Launch anyway?" on the helm). Add an emergency tow beacon (paid on return). Start the new save with 140 L. | Code review, economy math | FIXED: FixLog 5 |
| PT-006 | MAJOR | **A bollard blocks the gangway.** `SM_Prop_Bollard` (0.5 m box) stands in the middle of the boarding gangway at (-4.55, 0, 0.40). Walking to the hatch stops at x -5.18; only a jump gets past it. | `SceneBuilder.BuildClutter` (`SceneBuilder.cs:521`) | Walk from spawn to the hatch. | The bollards were placed on a z-pattern (-9.6 / 0.4 / 11.4) before the gangway was added at z 0.3; nobody re-checked. | Remove that bollard, move bollards to the pool corners, and add a validator rule that walkways stay clear (a capsule sweep along every gangway). | `scan_bollard_gangway.jpg`, `playtest_helm.log` "STUCK walking to (-3.30…)" | FIXED: FixLog 13 |
| PT-007 | MAJOR | **Infinite money.** The dock scrap respawns every session while money persists: about $450–560 per relaunch, roughly the starting purse. | `GameSession` scrap spawning, `ScrapSpawnPoint.cs` | Pick up and sell the dock scrap, quit, relaunch, repeat. | Collected spawn IDs are never saved (CR-08). | Persist the collected spawn IDs; the dock haul is a one-time tutorial stash. | Code review | FIXED: FixLog 6 |
| PT-008 | MAJOR | **No onboarding.** In the first 60 s nothing tells a new player the loop: plot a course, fuel up, board, release the clamps, dive clear of the pool, follow the course. The HUD lists keys (W/S, A/D…) but never the goal or the next step. | `HudView`, `GameSession` | Spawn and wait. | Not designed. | An in-world "launch checklist" clipboard at the gangway, plus a tick-list on the dashboard CRT (COURSE PLOTTED / FUEL ≥ RESERVE / HATCH SECURED / CLAMPS RELEASED / CLEAR OF POOL) whose lamps go green. Contextual label tags only at the moment of use. | `helm_00_spawn_view.jpg` | FIXED: FixLog 38 |
| PT-009 | MAJOR | **E stands you up and re-seats you in the same frame** (on the host, i.e. single player) when the stand-up ray hits the seat trigger. | `DiverController.cs` order -60, `DiverInteractor.cs:52-55`, input asset | Seated, look down-left at the ballast lever, press E. | E is bound to both Interact and Exit, both maps are enabled, and the host runs the RPC synchronously (CR-06). | One input context at a time (on foot / swimming / seated / UI). The seat consumes the press; skip interaction on the frame the seat changes. | Code review (computed repro) | FIXED: FixLog 4 |
| PT-010 | MAJOR | **First-person body clutter.** Looking down shows the inside of the diver's own collar and shoulders: low-poly, stretched texture, a third of the screen. | `DiverAnimator.SetHeadHidden` only collapses the head bone | Look down anywhere (`helm_07`, `door_*_otherside`, pause shot). | The full-body mesh renders for the owner; the camera sits inside the helmet collar. | Render the owner's body shadow-only above the hips, and add proper first-person arms that render on top (a separate arms mesh from the upgraded diver, plus FP animations). | `helm_07_clamp_lever_prompt.jpg`, `station_Workshop_terminal.jpg` | FIXED: FixLog 21 |
| PT-011 | MAJOR | **Gamepad is broken.** Look is about 12× too fast (about 1,680 °/s). B both descends and drops your scrap. Prompts and hints only ever show keyboard keys. | Input asset, `DiverController.cs:279` | Plug in a pad. | Stick scaled twice (a processor plus `gamepadLookSpeed`) (CR-09, CR-10, CR-27). | One scaling with a response curve and deadzone. Context-separated maps. Glyphs from the active device. | Code review | FIXED: FixLog 4, 24, 63 (look 140 deg/s at full stick, glyphs, B no longer drops; checked on a virtual pad, not on a physical one) |
| PT-012 | MAJOR | **Single player opens a public socket.** The host binds 0.0.0.0:7777, which brings up a firewall prompt. If the port is busy, the game hangs on the boot camera. | `SessionBootstrap.cs:40-44` | Launch two instances. | Uses UnityTransport for solo play (CR-11). | Solo play uses the loopback-only `127.0.0.1` bind (no firewall prompt), with an on-screen error if hosting fails. | Code review | FIXED: FixLog 7, 64 (solo play falls back to a free port) |
| PT-013 | MINOR | The seat prompt depends on angle (20/20 frames from the walkway, 0/20 from the cockpit pocket), and the bot's first sit attempt flickered (`helm_04` shows the prompt, the next frame doesn't). | Seat trigger 0.66 × 0.75 × 0.66 vs the seat's static collision | `helm` scenario. | The trigger is smaller than the seat's own wall copy, so the ray hits the wall first (CR-07 mechanism). | Interact copies are inflated 2 cm and resolved by the nearest *linked* hit (RaycastNonAlloc). | `playtest_helm.log` TrySit lines | FIXED: FixLog 8 |
| PT-014 | MINOR | Interaction prompts are tiny (17 px label, 18 px keycap at 1080p, about 11 px at 720p) and say "E" even on gamepad. | `HudView`, `SubGame.uss` | Any prompt. | — | Replace with diegetic label-tape tags (UI redesign). | `ui_hud_prompt_1280x720.jpg` | FIXED: FixLog 24 |
| PT-015 | MINOR | Redocking needs about ±1 m and ±10° precision with no cue, and only arms 10 m out. | `DockingPort.cs:14-16` | Drive back to the pool. | CR-20. | A docking-assist capture from below with guide lamps (amber → green). | Code review | FIXED: FixLog 47 |
| PT-016 | MINOR | Pausing doesn't pause (co-op host), and the pause menu has no controls or audio settings and no head-bob/accessibility options. | `PauseView` | Escape. | — | Pause freezes time in solo play. Add Controls (sensitivity, invert, bindings), Audio, and Comfort (head bob, shake, FOV, CRT effects) pages. | `station_pause_menu.jpg` | FIXED: FixLog 28 |
| PT-017 | MINOR | The hull at 0% has no consequence, and death and downed states are never triggered. | `SubmarineVessel.cs:346`, `DiverController.Kill/Revive` | Ram things until the hull reads 0. | CR-18. | Hull breach states: below 25% amber and leaks, at 0% flooding and forced evacuation to the airlock. | Code review | FIXED: FixLog 46 |
| PT-018 | POLISH | Diver walk 1.6 m/s, sprint 3.2 m/s in lead boots. Stops in 0.24 s after a 0.14 m slide. The previous session's feel numbers are confirmed (PlayMode feel test). | `DiverController` | — | — | Keep. Slightly heavier start (0.22 s → 0.3 s) and a camera dip on the first step. | Pass 1 feel test | SUPERSEDED: D-18 (walk 1.08, trot 2.0 m/s) |

**What works (gameplay):** walking inside the sub while it turns, climbs and accelerates is smooth (4.54 m in 3 s, peak local speed 1.60 m/s, no jitter). Terminals open, block movement, close with Escape and re-lock the cursor. Interaction prompts appear for every station service. Once the sub is out, the helm controls work: W 12 m in 5 s, A -18° yaw, Ctrl and Space change depth, L and Q toggle.

---

## 2. Level placement, props and doors (Known Problems 1 and 6)

The static scan flagged 30 floating objects, 32 floating mesh islands, 5 interpenetrations and 3 door-fit problems. Each MAJOR finding below was confirmed against a render.

| ID | Sev | Problem | Location | Root cause | Proposed fix | Evidence | Status |
|---|---|---|---|---|---|---|---|
| LV-001 | MAJOR | **Toolbox floating in mid-air** beside the workbench, 0.95 m above the grating. | `SceneBuilder.cs:505` `P("SM_Prop_Toolbox", new Vector3(-10.4f, 0.95f, -9.2f) …)` | Hand-typed position about 0.3 m past the bench's front edge (bench at -11.3, rotated 90°). | Snap set-dressing to the support below at build time (raycast), and add a validator gate. | `scan_toolbox.jpg`, `static_scan.md` | FIXED: FixLog 13 |
| LV-002 | MAJOR | **Crate side handles float** 1.5 cm off the metal crate with no brackets: the "handle floating in mid-air". | `build_props.py` crate generator, `SM_Prop_Crate_Metal` island 4 | The handle bar is placed at x -0.66 (crate face at -0.60) with no mounting blocks. | Rebuild the crate with real brackets (the D2/D3 asset pass). The island validator stays. | `scan_crate_handle_side.jpg` | FIXED: FixLog 14 |
| LV-003 | MAJOR | **Station floodlights hang free** in the water, 0.3 m below the deck with no mount (×4). | `SceneBuilder.cs:558`, `SM_Kit_Floodlight` (island 0 = bracket not touching) | Placed at y -0.6 under a deck whose underside is at about -0.2, and the bracket island doesn't touch the lamp body. | Mount them on the exterior legs and deck beams with real brackets. | `scan_floodlight_under.jpg` | FIXED: FixLog 13 |
| LV-004 | MAJOR | **Ruin markers float** 2–3 m above the seabed (chapel) or over nothing (foundry and cathedral lie outside the 1 km² seabed). | `SceneBuilder.cs:717` `RuinMarker_*` | The visuals are fixed station-kit pieces at a hard-coded height; the seabed is only built near the station. | Snap to the terrain and extend it (or a far-LOD seabed) to the markers. Real ruin scenes come later; the markers become beacons on seabed outcrops. | `scan_ruin_chapel.jpg` | FIXED: FixLog 13, 35 |
| LV-005 | MINOR | **Wall lamp cages** sit 3 cm off the walls (×8); the backplate floats. | `SceneBuilder.cs:293-295` | Placed at x -11.97 / 7.97 against walls whose faces are at -12 / 8, with no wall plate depth. | A backplate that sinks 5 mm into the wall, plus a conduit; a validator gate. | `scan_lampcage_port.jpg` | FIXED: FixLog 13 |
| LV-006 | MINOR | **Gas-cylinder handwheels float** above the valve stems (no hub or spokes). | `build_props.py` gas tank, island 4 | A torus wheel with nothing connecting it to the stem. | A wheel with a hub and spokes. | `scan_gastank.jpg` | FIXED: FixLog 14 |
| LV-007 | MINOR | **Shelf stock floats.** 12 primitive boxes on the shelf don't touch the boards (5–20 mm). | `SM_Prop_Shelf` islands 8–26 | Items placed with an offset from the shelf surfaces. | Rebuild the shelf dressing (real props, snapped). | `scan_shelf.jpg` | FIXED: FixLog 14 |
| LV-008 | MINOR | **Sub hull top cap floats** 0.2 m above the hull (island 60, 0.41 m disc at local (0, 2.70, -3.6)). | `build_submarine.py` exterior | Cap placed at y 2.7 on a hull of radius 2.5. | Fixed in the hull rebuild (D2). | `static_scan.md`, `scan_sub_top.jpg` | FIXED: FixLog 14 |
| LV-009 | MINOR | **Interpenetration:** a chair driven into the table end, the scrap pile intersecting a crate (0.37 m), barrels touching. | `SceneBuilder.BuildClutter` | Hand-typed positions. | Re-place, with the validator's penetration gate. | `scan_table_chair.jpg`, `scan_barrels.jpg` | FIXED: FixLog 13 |
| LV-010 | MAJOR | **Engine-room door misaligned:** off-centre by 4.3 cm, a 4.0 cm gap on the latch side and 3.0 cm at the top (light leaks), with the frame overlapping 4.5 cm on the hinge side. The hinge axis sits in the plate centre, 13 cm from the leaf's outer bounds (the wheel), so the open leaf sweeps into the jamb. | `build_submarine.py:857-867` (`engine_door`, width 1.16 in a 1.2 m opening, pivot at x -0.6) | Door width and offset not derived from the opening; no fit check. | Build door and frame from one opening definition (leaf = opening + 2 × 3 cm overlap), hinge on the frame's hinge line, and run the door-fit validator in CI. | `static_scan.md` "Door fit", `door_engine_*.jpg` | FIXED: FixLog 14 |
| LV-011 | MINOR | **Airlock inner door gaps:** 2.0 cm on both sides and 1.5 cm at the top; light leaks around the closed leaf. Open, it slides into the open mid-deck instead of a wall pocket. | `build_submarine.py:848-855` | Leaf 1.46 m for a 1.5 m opening. | Overlapping leaf, a recessed track and a pocket. | `static_scan.md`, `door_Door_AirlockInner_open_a.jpg` | FIXED: FixLog 14 |
| LV-012 | MINOR | **Outer hatch** overlaps 10 cm all round (correct for an outward-sealing hatch), but its hinge pivot is 13 cm off the leaf bounds. It closes onto anyone in the doorway and during undock (PT-004). | `build_submarine.py:367` | — | Keep the overlap; interlock it with the doorway (won't close on a player); the undock sequence fixes the sweep. | `static_scan.md` | FIXED: FixLog 48 |
| LV-013 | MAJOR | **The station has no doors at all.** `WallPiece` has a branch for `SM_Kit_WallDoor_4x4` + `SM_Kit_BulkheadDoor` ("sealed corridors"), but it is shadowed by the porthole rule, so the hangar is a sealed box with no way out and doesn't read as part of a larger station. | `SceneBuilder.cs:335-357` | Dead branch: the porthole condition wins for `k == -1`. | Add two sealed bulkhead doors (to crew quarters and the pump room), properly framed, with emergency lamps and stencils. They give the room scale and a promise of more. | `static_scan.md` "Door" (none in the station) | FIXED: FixLog 13 |
| LV-014 | MINOR | 172 visible objects without colliders, mostly sub-preview and kit trim. Players can walk through the hangar's pillars (`SM_Kit_Pillar`, ×22, no collider) and pipe bundles. | Scene | `Place()` adds colliders only for walls and floors. | Give pillars, legs and large props simple colliders. Validator rule: anything > 0.6 m tall within walkable areas needs one. | `static_scan.md` "Collider" | FIXED: FixLog 13 |
| LV-015 | MINOR | The expedition board corner snags the player (`STUCK` at (-7.38, 15.61)). | Board, chalkboard, table cluster | Colliders fitted to bounds boxes leave a 0.3 m pocket. | Re-place, and make collision follow the walkable edge. | `playtest_edge.log` | FIXED: FixLog 50, 52 (one collider from leg to leg and back to the wall) |

---

## 3. Graphics and art (Known Problem 7)

Judged against the new target (`GraphicsResearch.md`): Subnautica, Alien: Isolation, TLOU2, Sea of Thieves (water), Uncharted 4, Metro Exodus. Hero shots are in `Screenshots/graphics_before_after/*_before.jpg`.

| ID | Sev | Problem | Evidence | Proposed fix | Status |
|---|---|---|---|---|---|
| GFX-001 | MAJOR | **No ocean surface.** `WaterWorld.oceanSurfaceY = 40`, but nothing renders there. From above (y 46) you see teal fog with floating card god rays. From below there is no Snell's window, no surface and no light. | `11_sea_surface_from_above_before`, `10_surface_from_below_before` | A Gerstner ocean on a camera-centred clipmap, with surface-from-below rendering (Snell's window and total internal reflection), sun shafts modulated by the surface (`WaterTechDecision.md`). | FIXED: FixLog 30 |
| GFX-002 | MAJOR | **The moon-pool water is a flat sheet:** dual scrolling normals, no displacement, no refraction, no reflections of the hangar lamps, a flat teal tint. | `06_moonpool_surface_from_deck_before` | Gerstner ripples plus detail normals, refraction from the opaque texture (Medium and up), box-projected probe reflections, contact foam, depth absorption, sheen from the lamps. | FIXED: FixLog 31 |
| GFX-003 | MAJOR | **The waterline crossing is a broken white band** across the screen. | `09_waterline_crossing_before` | A per-pixel waterline with a meniscus line, a thin water film or droplets, and the correct underwater view below the line. | FIXED: FixLog 30 |
| GFX-004 | MAJOR | **Open water is a flat navy void.** No per-channel absorption (red never dies first), no volumetric scattering, the station is invisible at 40 m, floodlights don't cut through the murk, no silhouettes. | `01_station_approach_underwater_before`, `08_deep_dark_water_before` | Per-channel Beer–Lambert absorption, light-only-where-lit backscatter, volumetric lamp beams (High) or better fake cones (Low), beam-lit marine snow, faint silhouettes and bioluminescence. | FIXED: FixLog 30 (water), 56 (the station seen from the sea: marker lamps, lit portholes, flood beams, strobes) |
| GFX-005 | MAJOR | **The headlight cones are flat geometric triangles** with hard edges and no scatter falloff. The sub's exterior is an unlit silhouette. | `07_underwater_headlights_side_before` | Soft-intersection cones with a forward-scatter phase term (Low), raymarched shadowed volumetrics (High), lit particles in the beam. | FIXED: FixLog 32 |
| GFX-006 | MAJOR | **Materials are procedural noise:** large repeating rust blotches, the same riveted plate on every surface, plastic-looking paint, no wetness, no grime gradients, no decals, no edge wear story. | Hangar and corridor shots | CC0 scanned PBR sets (Poly Haven and ambientCG; corroded and painted steel, grating, concrete, rubber, wood, fabric), trim sheets, URP decals (rust streaks, stencils, puddles), wet floors near the pool. | FIXED: FixLog 15, 33 |
| GFX-007 | MAJOR | **Low-poly faceting** on every round form: hull rings, gauge bezels, pump body, lamp shades, hatch wheels. | `03_sub_exterior_docked_before`, `station_FuelPump_approach.jpg` | Mesh rebuilds with real bevels and segment counts sized to screen size, plus baked or authored normal detail (ART). | FIXED: FixLog 33 (sub), 34 and 50 (props, kit), 59 and 62 (interior, gauges) |
| GFX-008 | MINOR | **Bloom blow-out:** the cockpit console's brass rail still blooms into a white bar across the view out (the Pass 2 fix only reduced it). | `04_cockpit_seated_before` | Rough the brass rail, a shaded cockpit lamp, ACES grading with a bloom threshold above 1. | FIXED: FixLog 36 (the rail now reads as lit brass, `04_cockpit_seated_d1`) |
| GFX-009 | MINOR | **Light shafts are card meshes** visible as discrete parallel stripes. | `11_sea_surface_from_above_before` | Volumetric main light through the caustics on High; soft noise-modulated shafts on Low. | FIXED: FixLog 32 |
| GFX-010 | MINOR | **Tonemapping and grading:** a teal-orange look with lifted blacks and no cinematic contrast. Exposure is flat between the hangar and the abyss. | All shots | ACES (or Neutral) with per-zone grading, dithering and grain (see `GraphicsResearch.md` §6). | FIXED: FixLog 36 |

### Art and asset consistency (summary; full table in `AssetAudit.md`)

| ID | Sev | Problem | Status |
|---|---|---|---|
| ART-001 | MAJOR | Every hero asset is far under the realistic budget: sub exterior 15.7k (target 150–300k), fuel pump 1.9k (5–25k), salvage counter 1.3k, workbench 1.2k, expedition board 576, cockpit 4.0k. The kit floor is 28 tris and the wall 270. | FIXED: FixLog 33, 34, 50, 59 (sub exterior 34k at LOD0 by design, D-61) |
| ART-002 | MAJOR | Primitive set dressing: the crane is a pole with a crossbar, the shelf stock is coloured cubes, the workbench grinder is a teal lump, barrels are smooth cylinders, crates are boxes with straps. | FIXED: FixLog 34, 50 (props), 59, 60 (interior dressing, lettered placards) |
| ART-003 | MAJOR | The player (SCAPH, Tripo-generated) is 10.2k tris with one 2K albedo. No normal, roughness or metal maps; lighting is painted into the albedo; the brass helmet has the same smoothness as the canvas. | FIXED: FixLog 16 |
| ART-004 | MAJOR | Style clash: the Orthoceras-inspired "steampunk" brass and verdigris palette (old style guide) vs the requested grounded, realistic and oppressive look. The teal sail and brass rings read as a toy. | FIXED: FixLog 33 and the Hadal Industrial `StyleGuide.md` |
| ART-005 | MINOR | No LODs on 13 of 17 kit meshes and on all 85 rocks; no lightmap UV2 on the sub. | FIXED: FixLog 40 (rock LODs), 51 (kit LODs); the sub is dynamic and probe-lit, so it needs no lightmap UV2 |
| ART-006 | MINOR | Gauge dials are flat printed textures under chunky 16-sided bezels; the needles are thick bars. | FIXED: FixLog 62 |

---

## 4. Animation (Known Problem 2)

The player only sees their own body in first person (PT-010), but co-op partners see the full diver all the time. Numbers come from `AnimationValidator` (`Logs/animation_gates_before.md`); the bar is set in `AnimationResearch.md`.

| ID | Sev | Problem | Evidence | Root cause | Proposed fix | Status |
|---|---|---|---|---|---|---|
| AN-001 | MAJOR | **Foot sliding.** Planted-foot drift (mean / p95): Walk_F 27 / 39 cm/s, Walk_B 21 / 29, Walk_L and Walk_R 14 / 17, Run_F 61 / 101 cm/s. Gate: < 3 / 8 cm/s. | `animation_gates_before.md` | The procedural solver's heel and toe roll moves the contact point, and the authored stride speed in `SK_Diver_clips.json` doesn't equal the planted foot's real backward speed. | Re-author locomotion with exact foot-lock: compute the stride from the stance foot, lock contacts, and re-derive the speed metadata from the animation. Foot IK at runtime. | FIXED: FixLog 16, 17 (in game ≤ 1.8 cm/s mean, ≤ 1.4 cm drift per contact) |
| AN-002 | MAJOR | **Loop seams.** Velocity discontinuity at the loop point: Walk_F 74 °/s, Walk_B 73, Walk_L/R 33, Run_F 200, Sit_Pilot 164, Swim_Forward 86 (gate < 30). | Same | Curves are keyed so that pose matches at the seam but slope does not. | Cyclic curve fitting (matching tangents) at export; re-run the gate. | FIXED: FixLog 16 (seam kinks 0–13 °/s) |
| AN-003 | MAJOR | **Playback mismatch.** The game walks at 1.6 m/s on a 1.2 m/s clip (1.33×: 2.42 steps/s vs ~2.04 natural). Strafe runs 1.52× (3.05 steps/s vs ~1.84). Sprint 1.10×. | `animation_gates_before.md` in-game table | Controller speeds and clip speeds were tuned separately. | Author clips at the game speeds: a lead-boot walk at 1.6 m/s with about 1.9 steps/s and a 0.84 m stride, a strafe at 1.28 m/s, a sprint at 3.2 m/s. Lower `MotionSpeed` clamps to 0.85–1.15. | FIXED: FixLog 19 (every gait plays at 1.00×) |
| AN-004 | MAJOR | **No starts, stops, turns or pivots.** The body yaws rigidly with the mouse, so turning in place spins the planted feet. Idle → walk is a 0.12 s parameter damp only. | Code (`DiverController.Look` sets `transform.rotation = yaw` every frame) | — | Body yaw lags the camera with a turn-in-place threshold (about 70°) and stepping turn clips. Start and stop clips (0.3–0.5 s) chosen by direction and speed. Lean into acceleration and turns. | FIXED: FixLog 18 (turn steps, body yaw lag), 42 (3.6 m/s² push-off), 53 (inertia lean); dedicated start and stop clips split off as AN-009 |
| AN-005 | MAJOR | **No IK anywhere:** feet float or clip on the gangway grating and steps, and seated hands only match a baked lever position. | Code (no Animation Rigging package; `SetApplyFootIK` off) | — | Add `com.unity.animation.rigging`: two-bone foot IK with pelvis offset, hand IK to the throttle and ballast levers and to interactables, head look-at. | FIXED: FixLog 17, 22 (foot lock, helm and reach hand IK with grip, head look-at) |
| AN-006 | MINOR | Jitter: Flinch 2.9 mm, Run_F 2.5 mm, Jump_Start 1.7 mm (gate < 1.5 mm); Jump_Start hips jerk 434 m/s³ (gate < 400). | `animation_gates_before.md` | Procedural noise and spring terms without filtering. | Filter the key curves; re-time the jump anticipation. | FIXED: FixLog 16 (jitter ≤ 0.6%, jerk within the gates) |
| AN-007 | MINOR | Missing set: crouch, ladder, hatch step-through, carry poses (scrap floats in the hands-up PickUp end pose), stumble on hull hits (only one Flinch), hurt, idle variants, seated driving sway. | `AC_Diver` | — | Add clips for the gameplay that exists now: carry one- and two-handed, stumble, seated sway (additive from the sub's acceleration), idle breaths and looks. | PARTIAL: FixLog 16 (knockback, downed, revive, climb, grip), 42 (carry), 54 (idle looks and gauge check); crouch, ladder, hatch step-through and a stumble set still open |
| AN-008 | MINOR | First-person camera: head bob and sway are camera-only. The seat transitions blend the camera over 0.45 s with no body motion behind them. | `CameraRig` | — | Tie bob to foot contact events, add landing dips, a "reduce motion" option, and body-driven sit and stand transitions. | FIXED: FixLog 20 (comfort settings page in Pass C) |
| AN-009 | MINOR | No dedicated start and stop clips: walking off and stopping are the blend's push-off (3.6 m/s²) plus the inertia lean and the belt lamp's follow-through (split from AN-004). | `diver` bot `walk_start_*`, `walk_stop_*` | The source set has steady gaits and turns only. | Author start and stop clips per direction and choose them by speed and angle (D-62). | OPEN |

---

## 5. UI and UX (Known Problem 5)

The full critique, the red-flag list and the redesign are in `UIRedesign.md`. Captures: `Screenshots/before/ui_*_{1280x720,1920x1080,2560x1440,2560x1080}.jpg`.

| ID | Sev | Problem | Proposed fix | Status |
|---|---|---|---|---|
| UI-001 | MAJOR | **Generic template look.** One translucent near-black box with a thin brass border and title/flavour/rule/body/footer for every terminal and the pause menu. Unity's default runtime font in one weight. Teal outline "INSTALL" buttons and teal progress bars. Nothing in the world produces this UI. | Diegetic CRT terminals the camera locks onto, a thermal receipt printer, stamped plates and label tape (`UIRedesign.md`). | FIXED: FixLog 25, 28 (`UIRedesign.md`) |
| UI-002 | MAJOR | **The HUD duplicates the dashboard.** At the helm a screen-space panel repeats depth, speed, fuel and hull next to physical gauges that show the same values, plus a permanent key-hint list. | Remove it. The gauges are the HUD; hints become label tags on the controls, shown once and on demand. | FIXED: FixLog 26 |
| UI-003 | MAJOR | **720p legibility:** captions are 13 px at 1080p, which becomes about 9 px at 1280×720 (`ScaleWithScreenSize`, match 0.5); flavour text 15 → 10 px. Unreadable on the target laptop screens. | Minimum 24 px body at 1080p for screen text (16 px at 720p); CRT text rendered at an integer scale. | FIXED: FixLog 23 |
| UI-004 | MAJOR | **Prompts:** a generic keycap plus pill, E-only (wrong on gamepad and after rebinding), shown for everything including floors near interactables. | Label-tape tag with a verb, object and device glyph, shown only within 2 m after an 80 ms dwell. | FIXED: FixLog 24 |
| UI-005 | MINOR | **Money is always on screen** (bottom-left) while walking, which breaks immersion and isn't needed outside terminals. | Funds only on terminals and receipts, and on a chalk tally in the station office. | FIXED: FixLog 24 |
| UI-006 | MINOR | **The course box** (top-right "COURSE / THE SUNKEN CHAPEL ▲ 419 m") is a generic waypoint widget. | A course needle on the dashboard compass plus a bearing card; nothing on screen. | FIXED: FixLog 26 (course bug on the dash scope, D-28) |
| UI-007 | MINOR | **No feedback on buy:** the money changes and a toast appears, but nothing physical happens (no receipt, no pump motion or sound). | Pump hose and meter motion, a printed receipt, a relay clunk. | FIXED: FixLog 25 (receipt, relay, pump sound; no counter wheels) |
| UI-008 | MINOR | **Controller navigation in terminals is untested;** a hidden focused button can be submitted after closing (CR-28). | Focus management and gamepad navigation in the new terminals. | FIXED: FixLog 25 (pad and keyboard focus in terminals; untested on a real pad) |

---

## 6. Logic, systems and code quality

Every code-review finding is listed here with its ID. The full reasoning was recorded during the review and is summarised in each row.

| ID | Sev | Finding | Status |
|---|---|---|---|
| CR-01 | BLOCKER | The helm stand pose is in a sealed pocket (= PT-001). | FIXED: FixLog 1 |
| CR-02 | BLOCKER | The helm ignores input while docked; the lever is inside the console's collision (= PT-002). | FIXED: FixLog 2 |
| CR-03 | MAJOR | Moon-pool lip collision (= PT-003). | FIXED: FixLog 3 |
| CR-04 | MAJOR | Undock lurch from the hatch sweep (= PT-004). | FIXED: FixLog 3 |
| CR-05 | MAJOR | Fuel soft-lock (= PT-005). | FIXED: FixLog 5 |
| CR-06 | MAJOR | E stand-and-resit in the same frame (= PT-009). | FIXED: FixLog 4 |
| CR-07 | MAJOR | Duplicate door/seat colliders in the proxy shadow the interactable copy (airlock door showed no prompt when open; seat prompt flickers). | FIXED: FixLog 8 |
| CR-08 | MAJOR | Dock scrap respawns, so money is infinite (= PT-007). | FIXED: FixLog 6 |
| CR-09 | MAJOR | Gamepad look about 12× too fast (= PT-011). | FIXED: FixLog 4 |
| CR-10 | MAJOR | Gamepad B = descend + drop (= PT-011). | FIXED: FixLog 4 |
| CR-11 | MAJOR | Public socket for solo play (= PT-012). | FIXED: FixLog 7 |
| CR-12 | MINOR | The interior fall-through net never fires; `ShouldExit` ejects through walls. | FIXED: FixLog 8 |
| CR-13 | MINOR | Late joiners don't see the pilot seated; owner-only fields read on the server or other peers. | FIXED: FixLog 44 (co-op untested) |
| CR-14 | MINOR | The server trusts client positions (sit, sell and buy from anywhere). | FIXED: FixLog 44 |
| CR-15 | MINOR | The engine hum `Play()`s on a disabled source every frame: **794 warnings in 25 s** in the hero run. | FIXED: FixLog 10 |
| CR-16 | MINOR | Save loss on a newer-version or locked file; reply after save. | FIXED: FixLog 43 |
| CR-17 | MINOR | Carried scrap and the at-sea state aren't saved; the `expeditionStarted` lock is never cleared. | FIXED: FixLog 6 |
| CR-18 | MINOR | Hull 0 and death have no consequence (= PT-017). | FIXED: FixLog 46 |
| CR-19 | MINOR | Pitch recovery scaled by rudder authority (about 5 s time constant). | FIXED: FixLog 3 |
| CR-20 | MINOR | Redock precision with no guidance (= PT-015). | FIXED: FixLog 47 |
| CR-21 | MINOR | ThreatDirector plays dread cues inside the hangar (sitting in the docked sub counts as exposed). | FIXED: FixLog 10 |
| CR-22 | MINOR | Supplies can be bought but nothing uses them. | FIXED: FixLog 45 |
| CR-23 | MINOR | Every transaction sends the full save as JSON to all clients. | WON'T FIX: D-47 (about 250 bytes per transaction) |
| CR-24 | POLISH | Economy rounding (four +25 L buys cost more than one 100 L buy) and misleading messages. | FIXED: FixLog 45 |
| CR-25 | POLISH | `SubmarineStats` allocations and inconsistent caps (0.8 vs 0.9). | FIXED: FixLog 49 |
| CR-26 | POLISH | Interior proxy transforms rewritten every frame. | FIXED: FixLog 49 |
| CR-27 | POLISH | Keyboard-only glyphs; Escape read directly; course arrow style rewritten every frame. | FIXED: FixLog 24 (glyphs; the course arrow left with the old HUD); Escape stays a system key (D-51) |
| CR-28 | POLISH | A hidden terminal can keep focus. | FIXED: FixLog 25 (a terminal ends its focus when it is disabled) |
| CR-29 | POLISH | The ledge climb leaves a stale Jump trigger, so a phantom jump plays later. | FIXED: FixLog 10 |
| CR-30 | POLISH | Doors swing into or close onto players. | FIXED: FixLog 14 |
| CR-31 | POLISH | The static `nextSlot` for interior proxies is never reset. | FIXED: FixLog 10 |
| CR-32 | POLISH | Tuning hard-coded on components; layout numbers hand-copied from Blender scripts. | OPEN |
| CR-33 | POLISH | Intel Arc treated as integrated (put on Low). | FIXED: FixLog 10 |
| CR-34 | POLISH | Tests and the demo bypass every broken path (why the blockers shipped). | FIXED: FixLog 0, A10 (`InputDrivenPlaytests` run the bot scenarios as PlayMode tests) |
| CR-35 | POLISH | Capture tools disable persistence too late. | FIXED: FixLog 10 |
| CR-36 | POLISH | Legacy team scripts compile into Assembly-CSharp (a second `IInteractable`, `Player`); four legacy scenes in Build Settings include the CC BY-NC Orthoceras model. | PARTIAL: FixLog 45 (the build ships the station only; the legacy scripts still compile, D-50) |
| CR-37 | POLISH | Both action maps always enabled (the root of the E and B conflicts). | FIXED: FixLog 4 |

**Architecture limits** (for more maps, difficulties, monsters and multiplayer):

- **One submarine everywhere.** `SubmarineVessel.Main` and single fuel/hull values.
- **Maps aren't scenes yet.** `MapDefinition.sceneName` is unused, and ruins are markers in the station scene.
- **Difficulty is locked for the whole save.**
- **No damage, health or AI pipeline**, and no server-owned threat schedule.
- **Movement is owner-authoritative** with no validation, and save state is replicated as JSON over RPC.
- **Layout numbers are hand-copied from Blender scripts** instead of exported anchors, which is the root cause of PT-001.

---

## 7. Audio

Judged from the data (`Art/AudioSource/loudness.json`, the mixer, `AudioAssets`) and the code. Not judged by ear: there was no listening tool in this session.

| ID | Sev | Problem | Proposed fix | Status |
|---|---|---|---|---|
| AU-001 | MAJOR | **Every sound is synthesized** with numpy (modal metal hits, FM groans, noise-band drips). Synthetic impacts and footsteps read as "procedural" next to recorded foley, and nothing is recorded. | Layer CC0 recorded material (Kenney impact and footstep packs, CC0 field recordings) under the synthesis. Footsteps get per-surface sets (grating, plate, wet deck, water) with 6–8 variations. | FIXED: FixLog 41 |
| AU-002 | MINOR | **No acoustic spaces:** reverb is baked into some clips; the hangar, the sub and open water have no reverb zones or snapshots. | Reverb per space through mixer snapshots (hangar: long metallic; sub: short boxy; water: low-passed, long). | FIXED: FixLog 41 |
| AU-003 | MINOR | **Disabled-source warning spam** (CR-15), 794 per 25 s. | Fix the source enable logic. | FIXED: FixLog 10 (= CR-15) |
| AU-004 | MINOR | **No breathing or helmet sounds**, no suit or gear rustle; footsteps run on a distance timer, not on foot contacts. | Breathing loops (calm, exert, fear) inside the helmet, gear rustle on movement, footsteps from animation contact events. | FIXED: FixLog 41 (footsteps from foot contacts since FixLog 20) |
| AU-005 | POLISH | Threat cues play inside the hangar (CR-21). | Gate them on exposure. | FIXED: FixLog 10 (= CR-21) |

---

## 8. Performance

Baseline from the Pass 2 development build (`Logs/perf_before.md`, 1920×1080, RTX 4070 SUPER):

| Tier | GPU ms (worst view) | CPU main ms | Frame ms p95 | SetPass | Draws | Tris | GC B/frame |
|---|---|---|---|---|---|---|---|
| Low | 0.67 (dock) | 1.18 | 1.78 | 47–83 | 434–931 | 88k–166k | 177–189 |
| Medium | 0.78 (dock) | 1.29 | 1.73 | 45–80 | 440–931 | 95k–167k | 181–192 |
| High | 1.41 (interior) | 1.34 | 2.23 | 61–99 | 852–1,799 | 195k–328k | 212–231 |

Estimated on the target hardware with the throughput ratios in `PerfReport.md`: Low on Iris Xe about 7.4 ms GPU, Medium on a GTX 1650 about 4.7 ms, High on an RTX 3060 about 2.7 ms. **These are estimates, not measurements.** No target laptop was available.

| ID | Sev | Finding | Status |
|---|---|---|---|
| PF-001 | INFO | Every tier has large headroom. The graphics overhaul can spend about 6–8 ms on Low (Iris Xe estimate) and 10+ ms on Medium and High before missing 16.6 ms. | — |
| PF-002 | MINOR | The 177–231 B/frame GC measured by the counter includes 32 B/frame from the EventSystem and capture overhead; project code is 0 B in the profiled runs. Keep it that way through the redesign. | FIXED: FixLog 61 (project code 0 B/frame; Unity's EventSystem makes 224 B/frame for the seven CRT panels, PerfReport) |
| PF-003 | MINOR | High submits up to 1,799 draw calls (SRP Batcher) in open water. The SRP Batcher handles this, but the asset upgrade must add LODs, merge static kit and instance rocks. | PARTIAL: rock and kit LODs (FixLog 40, 51); 1.1-2.7k SRP-batched draws cost 0.5-0.7 ms of render thread here and bind no tier (PerfReport, playtest E4); static batching is the next lever |
| PF-004 | MINOR | No real laptop measurement exists. `-perfcapture` must be run on an Iris Xe and a GTX 1650 laptop (see "Needs your attention"). | OPEN: needs the real laptops (PerfReport, Manual steps) |

---

## What actually works (don't break it)

- **The moving-interior solution.** Walking inside a manoeuvring sub is smooth and stable (proxy-space capsule). Keep the architecture; fix the layout data it depends on.
- **Server-authoritative economy** in pure C# with EditMode tests. Exact-price buys, insufficient funds, partial fills and selling nothing are all handled.
- **Terminal input blocking and cursor management** (open, walk-blocked, Escape, re-lock all pass).
- **Data-driven audio mix** (loudness-measured targets) and pooled one-shots.
- **The procedural pipeline itself** (generator scripts, reproducible assets, no license exposure), and the station's written voice: the notices, Marta's rates, the memorial and the log page. The writing is good.
- **Performance hygiene:** no per-frame allocations or lookups in project code.

---

## After the pass: owner feedback (2026-10-09)

Two requests after the report was delivered, handled on the same branch (FixLog 69–75, DecisionLog D-65–D-72):

| ID | Severity | Issue | Status |
|---|---|---|---|
| NV-001 | MAJOR | **The ocean was too hard to navigate.** Six causes: the course row was out of sight while driving (N-1); there was no depth guidance for ruins 101–631 m down (N-2); the course turned home *over* a deep ruin (N-3); the steering cue was a small triangle (N-4); there was nothing to follow in the murk (N-5); and there was no warning before terrain (N-6). Research and design: `NavigationResearch.md`. | FIXED: FixLog 70–75 (course up top, steering arc and turn marks, target depth, echo sounder and proximity ticks, the ruin's transponder and the station's bell on the hydrophone, route lights, home only at the ruin). `nav` bot and PlayMode test |
| AN-010 | MINOR | **The first-person arms showed all the time**; the owner wants them only while the player does something with their hands (a door, a lever, a pick-up). | FIXED: FixLog 69. Hidden by default; shown for interacts, pick-ups and the ledge climb, while holding scrap and with the hands on the helm levers (D-65). `doors` and `nav` bots |
