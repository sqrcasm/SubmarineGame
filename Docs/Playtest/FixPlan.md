# Fix Plan

Ordered implementation plan for the issues in `PlaytestReport.md`. Effort: **S** < 2 h, **M** half a day, **L** a day or more.
Every fix group is committed separately on `fix/playtest-pass` with the issue IDs in the message. After each group:
compile with zero errors, re-run the bot scenario that reproduces it, check the console, and take an after shot.

Legend: `[ ]` open, `[x]` done (commit noted), `[~]` partial, `[-]` dropped (reason in `DecisionLog.md`).

## Pass A: blockers and broken systems

Dependency: the cockpit layout change (A1) is done in the Blender generator, so the D2 hull and interior rebuild starts from a walkable layout.

- [x] **A1 (L) Walkable cockpit and a safe helm exit** (PT-001, CR-01, CR-32). *Done: FixLog 1, `850daca`.*
  - Redesign the cockpit floor plan in `build_submarine.py`:
    - widen the B1 bulkhead door;
    - move the seat and console forward so there is a walk-around strip;
    - put the throttle and ballast at seated reach;
    - add the clamp-release lever beside the seat.
  - Export `Anchor_HelmStand` and use it instead of the hand-typed constant.
  - `DiverController`:
    - restore the pre-sit pose when it is free (capsule check in proxy space);
    - otherwise use the anchor;
    - otherwise use a validated candidate ring;
    - never place the capsule overlapping collision.
  - PlayMode regression test: sit, stand, walk out of the cockpit, repeat 5×.
- [x] **A2 (M) Undock from the helm, with feedback** (PT-002, CR-02). *Done: FixLog 2, `850daca`.*
  - New `Submarine/ReleaseClamps` action: hold Q for 0.6 s, with a ring on the dashboard.
  - The lever beside the seat is targetable. The console collision is fitted to the desk.
  - While clamped, throttle input lights the CLAMPED lamp, plays a buzz and shows a one-line tag.
  - The throttle lever and engine spool respond even while clamped (no thrust).
  - `CanUndock` reasons are shown on the dashboard.
- [x] **A3 (M) Scripted launch and recovery** (PT-003, PT-004, CR-03, CR-04, CR-19). *Done: FixLog 3, `850daca`.*
  - On release: hatch interlock (refuse while it is open, or auto-close it and wait).
  - The sub stays kinematic and the cradle lowers it about 9 m clear of the pool over about 5 s, with chains, hydraulics and lamps.
  - Hand over to physics with a "clear of the pool" lamp.
  - `maxDepenetrationVelocity` cap; door leaves on a layer that doesn't hit world statics.
  - Pitch restoring torque independent of speed.
  - Redock: a capture zone below the pool with guide lamps, and the reverse kinematic lift.
- [x] **A4 (S) One input context at a time** (PT-009, PT-011, CR-06, CR-09, CR-10, CR-37). *Done: FixLog 4, `850daca` (gamepad untested on hardware).*
  - Enable only the map for the current mode.
  - Interaction skips the frame the seat changes.
  - Gamepad look scaled once (deadzone and curve); rebind gamepad Drop.
- [x] **A5 (S) Fuel soft-lock** (PT-005, CR-05). *Done: FixLog 5, `850daca`.*
  - Starting fuel 140 L.
  - Undock warns when below the round-trip estimate.
  - An emergency tow beacon at sea (paid on return, recovers the sub to the cradle).
- [x] **A6 (S) Economy exploit and saves** (PT-007, CR-08, CR-16, CR-17). *Done: FixLog 6, `850daca`; CR-16 save hardening in FixLog 43.*
  - Persist collected dock-scrap IDs.
  - Back up the save before overwriting a newer or corrupt file; catch IOExceptions.
  - Clear `expeditionStarted` on redock.
- [x] **A7 (S) Solo networking** (PT-012, CR-11). Bind loopback for solo play; show an on-screen error if hosting fails. *Done: FixLog 7, `850daca`.*
- [x] **A8 (S) Proxy interaction resolution** (PT-013, CR-07, CR-12). *Done: FixLog 8, `850daca`.*
  - Nearest *linked* hit wins (RaycastNonAlloc).
  - Interaction copies inflated 2 cm.
  - Interior exit only through an active entry zone; otherwise snap back to the last valid pose.
- [x] **A9 (S) Warning spam and small correctness** (CR-15, CR-21, CR-29, CR-31, CR-33, CR-35). *Done: FixLog 10, `850daca`.*
- [x] **A10 (S) Input-driven regression tests.** Turn the bot's helm and boarding checks into PlayMode tests (no debug teleports on the tested path), so this class of bug fails CI (CR-34). *Done: `InputDrivenPlaytests.cs` wraps the bot scenarios, `850daca`.*

## Pass B: placement, alignment and collisions

- [x] **B1 (S) Gangway clear** (PT-006): move the bollards to the pool corners; validator rule for walkway clearance. *Done: FixLog 13, `f142483`.*
- [x] **B2 (M) Snap set-dressing to supports** (LV-001, LV-005, LV-009, LV-015): a builder helper that raycasts each prop to its support (floor, table, bench, wall) and applies a contact offset. Re-place the toolbox, mugs, wall lamps, chairs, scrap pile, barrels and expedition corner. *Done: FixLog 13, `f142483`.*
- [x] **B3 (M) Floating mesh parts at the source** (LV-002, LV-003, LV-006, LV-007, LV-008): crate handle brackets, floodlight mounts on the legs, a gas wheel hub, shelf stock placement, the hull cap. Fixed in generators, re-exported, validator clean. *Done: FixLog 14, `f142483`.*
- [x] **B4 (M) Doors fit their frames** (LV-010, LV-011, LV-012, CR-30): build leaf and frame from one opening definition, hinge on the frame line, 3 cm overlap, a recessed track for the sliding door, a doorway interlock (won't close on a player). Add `DoorFitTests` (EditMode) using `SceneValidator.CheckDoorFit`. *Done: FixLog 14, `f142483`.*
- [x] **B5 (S) Station doors and colliders** (LV-013, LV-014): two sealed bulkhead doors in the hangar walls (fixing the dead branch), colliders on pillars, legs and large props. *Done: FixLog 13, `f142483`.*
- [x] **B6 (S) Ruin markers** (LV-004): snap to terrain; extend a far seabed under the markers. *Done: FixLog 13 (snapped to the terrain), 35 (far seabed under every marker).*
- [x] **B7 (S) Validation suite in CI:** `SceneValidatorTests` (EditMode) fail on any MAJOR floating object or island, door fit, walkway block or pink material. *Done: `Assets/Tests/EditMode/ValidationTests.cs` runs the scene scan (fails on any BLOCKER or MAJOR) and the animation gates (fails on any failing clip); the playtest scenarios are PlayMode tests (`InputDrivenPlaytests`).*

## Pass B2: player animation, AAA workstream (after D2's player upgrade, or re-run its checks after D2)

- [x] **B2.1 (M) Research and bar** (`AnimationResearch.md`, done by the research agent) and the quantitative gates (`AnimationValidator`, baseline done). *Done.*
- [x] **B2.2 (L) Source set:** evaluate the free CC0 or commercial-use library (Quaternius Universal Animation Library if it can be downloaded without a login), retarget it onto the diver Humanoid, and fill gaps with hand-keyed clips in Blender (lead-boot gait at the game speeds, seated, levers, carry). *Done: Quaternius UAL 1+2 (CC0) plus generated clips (D-16, D-20), FixLog 16.*
- [~] **B2.3 (L) Animator rebuild:** *Partial: 8-way locomotion, turns, upper-body and finger-grip layers, Humanoid foot/hand/look IK (`DiverIK`); additive breathing with exertion and fear (FixLog 42); carry (42); idle variations (54). Start, stop and pivot clips and the seated sub-sway additive are not built (AN-009, D-62).*
  - base locomotion with directional blend and start/stop/pivot;
  - turn-in-place;
  - upper-body mask layer (interact, carry);
  - additive layer (breathing, fear, sub sway);
  - Animation Rigging layer (foot IK with pelvis, hand IK on controls and carried items, head look-at).
- [x] **B2.4 (M) Feel:** body yaw lag and turn steps, lean, speed-matched playback, footsteps from contact events, camera bob from contacts, a reduce-motion option. *Done: FixLog 18–20 (reduce-motion scales in PlayerPrefs; the settings page comes with C5).*
- [x] **B2.5 (M) First-person arms** (PT-010): an arms mesh from the upgraded diver, FP idle/walk/interact/carry, and the body rendering shadow-only for the owner. *Done: FixLog 21 (the arms mesh plays the body's own clips).*
- [x] **B2.6 (L) Review loops** (4–8): gates, filmstrips and AnimationReview scoring, logged in `AnimationLoopLog.md`. *Done: 8 loops, `AnimationLoopLog.md`, `AnimationReview.md` (overall 8.1).*

## Pass C: UI redesign (after `UIResearch.md`, done)

- [x] **C1 (M) `UIRedesign.md`:** critique, red flags, art direction, Figma (or the HTML mockup fallback). *Done: `UIRedesign.md`; Figma kit + S1–S3, HTML for all (D-24).*
- [x] **C2 (S) Fonts:** Barlow Condensed and VT323 (OFL, from google/fonts), SDF assets, credits. *Done: FixLog 23, `Credits.md`.*
- [x] **C3 (L) Diegetic terminals:** world-space CRT screens rendered to a RenderTexture; the camera eases onto the terminal; VT323 type-on, scanlines and boot; a thermal receipt printer for transactions; stamped plates and label tape; physical feedback (pump meter, relays). *Done: FixLog 25 (D-25, D-26). The pump's counter wheels are not modelled; the receipt, relay and pump sound carry the sale.*
- [x] **C4 (M) HUD minimisation:** reticle dot, label-tape interaction tags with device glyphs, no money or sub panel on screen, the dashboard as the HUD (dashboard CRT checklist, CLAMPED/CLEAR lamps), and an Assist toggle that mirrors critical values. *Done: FixLog 24, 26 (D-28 to D-30).*
- [x] **C5 (S) Pause and settings:** stamped-plate menu; comfort, controls and audio pages; real pause in solo play. *Done: FixLog 28.*
- [x] **C6 (S) Fidelity check:** mockup vs Unity side by side at 1280×720, 1920×1080, 2560×1440 and 21:9 (`Screenshots/ui_compare/`). *Done: FixLog 29, `UIRedesign.md` §5.*

## Pass D: graphics and atmosphere (realistic AAA target)

- [x] **D0 (M) Style guide rewrite** (`StyleGuide.md`: realistic, physically based, oppressive), `WaterTechDecision.md`, CC0 material sourcing (Poly Haven, ambientCG) and `Credits.md`. *Done: CC0 material library and credits (FixLog 15), the Hadal Industrial `StyleGuide.md` (FixLog 33, exterior lights added in pass E), `WaterTechDecision.md` (pass D1).*
- [x] **D1 (L) Water:** *Done: FixLog 30–32. Raymarched volumetric lamps on High were not added: improved cones carry the look on every tier (`WaterTechDecision.md`).*
  - Gerstner moon pool and sea-surface clipmap;
  - refraction (Medium and up), reflections, foam, SSS;
  - underwater per-channel absorption pass;
  - waterline with meniscus;
  - Snell's window;
  - caustics depth fade;
  - beam-lit marine snow;
  - lamp volumetrics (High raymarch; Low and Medium improved cones).
- [x] **D2 (L) Submarine and player assets** (the 3D ASSET REFINEMENT steps): *Done: FixLog 16 (HD diver, originals in `Assets/Legacy`), 33 (exterior), 59, 60, 62 (interior, placards, gauges).*
  - hull rebuild (plating, seams, rivets, hatch rings, thrusters, ballast tanks, masts, lamp housings, rails, growth and corrosion) with LODs and PBR;
  - interior and cockpit detail;
  - upgraded diver (HD helmet, suit materials, details) with originals kept in `Assets/Legacy`.
- [x] **D3 (L) Station and props:** kit rebuild (bevels, panels, pipes, beams, grating), PBR plus decals, hero props (pump, salvage counter, workbench, terminal, board, crane), clutter rebuild, marine growth outside, LODs. *Done: FixLog 34, 35, 40, 50, 51 (props, far seabed, rocks, kit, LODs), 56 (exterior lights). Marine growth on the station's outside was not added.*
- [x] **D4 (M) Lighting and post:** per-zone colour temperatures, cookies, reflection probes, ACES with grading, SSAO per tier, bloom threshold, dithering and grain, exposure per space. *Done: FixLog 36 (per-band grade, ACES, SSAO on Medium and High, grain, dithering), 56 (exterior lamps and strobes), 57 (emissives restored).*
- [x] **D5 (S) Per-tier perf validation** after each sub-pass (`-perfcapture`), recorded in `PerfReport.md`. *Done: editor hero stats after each sub-pass; player `-perfcapture` per tier at the end of pass E (`PerfReport.md`).*

## Pass E: polish, logic, cleanup, performance

- [x] **E1 (M) Audio:** *Done: FixLog 41 (CC0 recorded layers, reverb per space, breathing loops with exertion and fear, contact-driven footsteps per surface).*
  - CC0 recorded layers (footsteps per surface, impacts);
  - reverb snapshots per space;
  - breathing and gear;
  - contact-driven footsteps.
- [~] **E2 (S) Remaining code findings:** CR-13, CR-14, CR-22 to CR-28, CR-32, CR-36 (quarantine the legacy scripts and remove the legacy scenes from Build Settings). *Partial: FixLog 43–49 (CR-13, CR-14, CR-16, CR-22 to CR-26), CR-36 partly (D-50). CR-32 (tuning on components) left open as POLISH.*
- [x] **E3 (S) Onboarding:** launch-checklist clipboard and dashboard lamps (PT-008), contextual tags. *Done: FixLog 38 (pre-dive checklist board), 47 (the way home), 24 (contextual tags).*
- [x] **E4 (S) Final perf pass,** LOD distances and GC check; update `PerfReport.md`. *Done: FixLog 51 (kit LODs), 61 (per-frame allocations), `PerfReport.md` (playtest E4).*

## Phase C loops

After each full pass: re-run `helm`, `station`, `doors`, `edge`, `ui` and `hero`, plus the validators, the animation gates, PlayMode and EditMode tests and the perf capture. Update `PlaytestReport.md` statuses and scores. Loop until there are no BLOCKER or MAJOR issues and every category is at 7 or above (Graphics and Atmosphere 8, 3D assets 8, Animation 8.5 overall). At least 2 full loops, at most 6.
