# Animation Loop Log (Pass B2)

Every review loop of the player-animation workstream, in order.

**What each loop measures**

- **Authored gates.** `AnimationValidator` samples every clip on the Humanoid avatar at 120 Hz. Results are in
  `Logs/animation_gates.md`, and the gates are defined in its header.
- **In-game review.** The `diver` scenario of `PlaytestBot`:
  - it drives the real input and measures the planted feet on the final, IK-corrected pose;
  - a sample counts while the clip's stance curve says the foot is planted;
  - it reports drift per contact from ball touchdown to lift-off;
  - results are in `Logs/playtest_diver.log`.
- **Filmstrips.** Clip filmstrips are rendered in Blender and in-game contact sheets are taken by the bot, all in
  `Screenshots/animation/`.

**In-game gates** (`AnimationResearch.md` §6):

| Gait | Mean slide | Drift per contact |
|---|---|---|
| Walking | ≤ 3 cm/s | ≤ 1.2 cm (research target 1 cm) |
| Trot and turn in place | ≤ 5 cm/s | ≤ 2 cm |

Frames over 10 cm/s are reported but not gated.

## Summary

| Loop | Focus | Authored gates (failing / clips) | In-game walk forward: mean, p95 (cm/s); drift mean / max (cm) |
|---|---|---|---|
| 0 | Baseline: the old procedural diver (`Logs/animation_gates_before.md`) | 5 / 17; slides 14–61 cm/s | Not measurable: no foot IK, and the body yawed rigidly with the mouse |
| 1 | HD diver plus the Quaternius UAL source set, first import | 12 / 26 | 8.1, 30.1; not yet measured |
| 2 | Pivot-locked turn steps, debug clips to separate clip error from the Humanoid round trip | 11 / 26 | 5.1, 23.8 |
| 3 | IK gated on calibration, compression off, wrapped loop padding, stable knee hinge | 10 / 26 | 4.5, 17.6 |
| 4 | 60 Hz keys, three-point sole contact model | 8 / 26, then 7 / 26 | 4.3–4.5, ≈ 18 |
| 5 | Validator metric fixes, then clip fixes against the corrected gates | 5 → 2 → 1 / 26 | 3.7, 16.4 |
| 6 | Runtime foot-lock rewrite | 0 / 26 | 1.4, 3.6; 0.6 / 1.0 |
| 7 | Turn overshoot, suit re-bake, full in-game pass | 0 / 26 | 1.4, 3.6; 0.6 / 1.1. Diagonal fails intermittently (drift max 7.8–11.3 cm) |
| 8 | Diagonals, foot-cleanup rework, Idle-matched turns, ball-joint pin, hand grip | 0 / 31 | **0.8–0.9, 3.6; 0.1–0.2 / 0.2–0.3**; every gait passes on two consecutive runs |
| C1 | Phase C retest after passes D and E (push-off 3.6 m/s², lean, breathing, belt lamp, carry, idle variations, IK allocations) | 0 / 33 | 0.8, 2.7; 0.2 / 0.2; every gait and the idle check pass |
| C2 | Final retest (scrap pickups rebuilt; no animation changes) | 0 / 33 | 0.7, 2.7; 0.1 / 0.2; every gait and the idle check pass |
| C3 | Arm skin weights (FixLog 68); no clip changes | 0 / 33 | 0.7, 2.6; 0.1 / 0.2; every gait and the idle check pass |

## Loop 1: HD diver and source set

- **Source set.** Quaternius Universal Animation Library 1 and 2 (CC0), downloaded through itch.io's anonymous free
  flow (`Art/AnimSource/Quaternius`).
  - Both packs are retargeted onto the HD diver's UE-named skeleton in Blender (`build_diver_hd.py`, stage `anim`).
  - They are restyled for the lead-boot gait: wider stance, 2–3° forward lean, damped arm swing.
- **Clips.** 26 clips built, covering locomotion, turns, air, actions, death and revive, sit, swim and climb.
- **Import.** Humanoid import with an explicit bone map; per-clip settings come from `SK_DiverHD_clips.json`.
- **Found:**
  - the walk skids at heel strike, and the toes go through the floor at push-off;
  - the first import ignored the clip settings (a second import pass applied them);
  - the suit rendered white because the smoothness alpha in the MAS map was discarded.
- **Result.** In game, walk forward measured 8.1 cm/s mean and 30.1 cm/s p95.

## Loop 2: turn steps and diagnostics

- **Turns.** The visual body now lags the camera yaw. A stepping turn clip pivots on the planted foot, and its yaw
  reaches the body through `OnAnimatorMove`.
- **Diagnostics.** The `DIVER_DEBUG_CLIPS` raw and cleaned walk variants showed that most of the slide came from the
  Humanoid round trip and interpolation between keys, not from the source.
- **Result.** Walk 5.1 / 23.8 cm/s.

## Loop 3: import fidelity

- **Calibration.** Foot IK stays off until the sole points are calibrated. Before this fix, the weights ramped up
  before the calibration frame and it never ran.
- **Import settings.**
  - Animation compression off and curve resampling off.
  - Loops are written with two wrapped frames on each side, and Unity imports only the inner range, so the tangents at
    the seam see real neighbours.
  - Loop Pose is off, because it warped the cleaned feet.
- **Knee hinge.** The leg IK takes its knee hinge from the thigh, not from the hip-knee-ankle triangle, which is
  undefined for a straight leg.
- **Result.** Walk 4.5 / 17.6 cm/s.

## Loop 4: keys and contacts

- **Key rate.** Clips are keyed at 60 Hz. Interpolation between 30 Hz keys let planted feet drift.
- **Contact model.** A three-point sole model (heel, ball, toe tip) with the floor at 0 and a toe clamp. The two-point
  model gave false swing contacts.
- **Result.** Walk ≈ 4.3 / 18 cm/s.

## Loop 5: measuring the right thing

The validator's own metrics were wrong in places, and were fixed before more clip work:

- **Jitter.** It was a residual, which flagged fast but smooth motion. It is now the spectral share of joint-rotation
  power above 10 Hz:
  - computed on integrated rotation increments;
  - with a Hann window, so loop leakage doesn't count;
  - with rotation-vector wrap handled.
- **Seams.** The seam gate measures the velocity kink *beyond* the clip's own neighbouring steps.
- **Cadence.** It comes from the clip metadata; it was double-counted.
- **Calibration.** The sole calibration uses Idle at t = 0, not the prefab's default pose (feet pitched 20°).

One mid-loop run showed 23 failures from a metric bug; it was fixed in the same loop. After that came the clip fixes:

- the trot's ankle drop at lift-off became a heel-off pivot;
- arm swing moved to bone-local axes, which removed the twist;
- Swim got smoothing.

**Result:** walk 3.7 / 16.4 cm/s.

## Loop 6: runtime foot lock

`DiverIK` was rewritten:

- **Lock order.** At heel strike the heel locks. When the ball touches down, heel and ball lock as one rigid set,
  because separate per-point locks fought each other.
- **Pull weights.** Soft weights `exp(-h / 6 mm)`, and only the heel and ball pull. The toe tip rides the bending toes
  bone.
- **Release.** The lock releases if the pull exceeds 22 cm.
- **Stance windows.** These are the clips' FootL/FootR curves: heel or ball within 1.5 cm of the floor.
- **Floor probe.** A raycast under the foot, with a 3° threshold before any slope tilt. A sphere cast catching tile
  edges had swung the planted ball.

There was a transitional regression (6.8 / 44 cm/s) while the lock order was wrong.

**Result:** walk **1.4 / 3.6 cm/s**, drift 2.3 / 3.1 cm, then 0.6 / 1.0 cm. All 26 authored clips pass.

## Loop 7: turn and suit

- **Turn.** The turn step overshot (−31.5°). It now waits for the yaw rate to fall below 50°/s, steps after 65° (or
  25° once settled for 0.75 s), and scales the clip yaw to the remaining offset. The offset after a step is −2.2°.
- **Suit.** The canvas was re-baked darker.
- **Full pass:**
  - walk 1.4 cm/s, drift 0.6 / 1.1 cm;
  - back 2.4 cm/s;
  - side 0.2 cm/s;
  - trot 2.8 cm/s;
  - turn 4.6 cm/s.
- **Open.** The diagonal (W+A) failed on some runs, with drift max 7.8 and 11.3 cm.

## Loop 8: diagonals, cleanup, turns, contact model, grip

### Diagnosis

- **The diagonal.**
  - W+A moved the capsule 23° off forward at 0.83 m/s, because of the strafe ellipse.
  - The blend mixed the forward walk with the side step, which differs in speed, period (1.2 vs 0.9 s) and direction.
  - The blended stance foot slid sideways, about 23 cm/s against the body, and swivelled about the heel.
- **A knee pop the gates missed.** Dumping the leg muscles showed the knee snapping from 20° bent to straight in one
  frame (1,170°/s) at every heel strike, in Walk_F and in every clip derived from it.
  - Cause: the foot cleanup pulled the striking heel down to the floor, which moved the ankle out of reach, so the leg
    IK clamped straight.
  - It also pulled a swinging toe that skims the floor down into a toe scuff. In the diagonals a second cleanup pass
    then pinned that scuff as a fake stance, and the foot swung 60 cm sideways (Foot Up-Down muscle at 2.2× its
    limit).
- **The turn outliers.**
  - The generated turn stood in a symmetric stance while Idle stands staggered: the right boot was 30 cm apart. The
    0.15 s blends into and out of the turn dragged the planted feet.
  - The heel pin switched off and on in a single frame at both ends of the turn.
- **The remaining walk drift.** The lock pinned the sole point under the ball, but the foot rolls about the ball
  *joint*, about 1.5 cm higher, so the measured joint slid up to 0.75 cm through push-off.

### Changes

- **Eight walk directions.** `Walk_FL`, `Walk_FR`, `Walk_BL` and `Walk_BR` are the forward and back walks with the
  hips turned 45° and the chest kept forward (`diver_anim.turn_gait`), each cleaned at its own diagonal velocity.
- **Gait ring.** `DiverController.GaitSpeed` moves the capsule in the stick direction on the same ring the animation
  blends on:
  - forward and the diagonals at 1.08 m/s;
  - side 0.45 m/s;
  - back 0.93 m/s;
  - piecewise-linear in between.
  Every direction therefore plays its clip at 1.00×.
- **`cleanup_feet` rework:**
  - a sole point is planted only when it is near the floor *and* moving over the ground slower than 1.5 m/s (the
    source skids at up to 0.9 m/s, a swinging toe moves at 2–3 m/s);
  - points are lifted out of the floor but never pulled down to it;
  - a smoothed pelvis drop keeps every corrected ankle within reach;
  - legs are re-solved with soft IK (`leg_ik(..., soft=)`), so the knee eases out instead of snapping.
- **Idle-matched turns.** `gen_turn_idle` turns the Idle pose itself about the root. Each foot steps round to its own
  Idle spot rotated 90°, and the turn starts and ends exactly in the Idle stance (0 mm).
- **Heel-pin fade.** `DiverIK` fades the heel pin out and back in over 0.15 s around a turn, and while it is faded the
  pin follows the heel.
- **Ball-joint pin.** The ball pin is the ball joint (the roll pivot), not the sole point under it.
- **Hand grip.**
  - The `Grip` clip and the per-hand finger-only layers `GripL` and `GripR` close the hand as it reaches a control.
  - The hand IK targets the centre of the fist, not the wrist, so at the helm both fists close round the throttle
    and ballast knobs.
  - New bot captures: `helm_05c_seated_thirdperson`, `helm_08b_driving_thirdperson`.

### Results

**Authored gates.** 31 clips, 0 failing. Leg muscles stay inside their limits in every walk; Revive and Land have
small foot-twist and flex overshoots (see the review).

**In game**, two consecutive runs, 0 failures:

| Gait | Mean slide (cm/s) | p95 (cm/s) | Drift mean / max (cm) |
|---|---|---|---|
| Walk forward | 0.8–0.9 | 3.6 | 0.1–0.2 / 0.2–0.3 |
| Walk back | 1.5 | 5.7 | 0.3 / 0.5 |
| Side step | 0.2 | 0.4 | 0.0 / 0.1 |
| Diagonal | 0.7–0.8 | 2.6–2.8 | 0.2 / 0.2 |
| Diagonal back | 1.7 | 9.8–10.4 | 0.2 / 0.3 |
| Trot | 0.9 | 2.3 | 0.0 / 0.1 |
| Turn in place | 1.4–1.5 | — | 0.4 / 1.4 |

The turn ends with a body offset of −2.2°.

**Pass order.** This was the eighth loop, the maximum the brief allows for Pass B2. The remaining gaps are listed in
`AnimationReview.md` and are carried into the Phase C retest loops.

## Phase C, loop C1

The full retest after passes D and E: a clean content rebuild, then the authored gates and the `diver` bot.

**Changes since loop 8:**

| Change | FixLog |
|---|---|
| Push-off 4.5 → 3.6 m/s², stop 6 → 5 m/s² | 42 |
| Additive breathing synced to the helmet audio, with exertion and fear | 42 |
| Carry pose with both hands on the piece | 42 |
| Inertia lean after IK; belt-lamp pendulum | 53 |
| `Idle_Look` and `Idle_Gauge` | 54 |
| `DiverIK` scratch buffers (no per-frame allocation) | 61 |

**Authored gates:** 33 clips, 0 failing (the 31 earlier clips plus the two idle variations).

**In game**, `diver` bot, 0 failures:

| Gait | Mean slide (cm/s) | p95 (cm/s) | Drift mean / max (cm) |
|---|---|---|---|
| Walk forward | 0.8 | 2.7 | 0.2 / 0.2 |
| Walk back | 1.1 | 5.4 | 0.2 / 0.3 |
| Side step | 0.2 | 0.4 | 0.0 / 0.1 |
| Diagonal | 0.9 | 3.5 | 0.2 / 0.4 |
| Diagonal back | 0.7 | 3.4 | 0.2 / 0.3 |
| Trot | 0.2 | 1.1 | 0.3 / 0.8 |
| Turn in place | 1.0 | 0.9 | 0.2 / 0.8 |

- **Responsiveness.** From the W key, the capsule moves on frame 1 (6 ms) and the pose changes on frame 4 (24 ms). The
  walk blend is past half at 247 ms. The editor ran at 153 fps.
- **Idle variations.** Both play after standing still, hand back to the idle, and fade out within 0.7 s of walking
  off.
- **Turn-start flake.** In the runs before C1, about one in six turn tests recorded a 2.5 cm first contact when the
  turn began inside the trot-stop blend (gate 2 cm). C1 did not reproduce it: max 0.8 cm. D-55 logs it.

## Phase C, loop C2 (final)

No animation changes since C1. This loop confirms the result on a fresh content build. The authored gates pass on all
33 clips. The `diver` bot had 0 failures:

| Gait | Mean slide (cm/s) | p95 (cm/s) | Drift mean / max (cm) |
|---|---|---|---|
| Walk forward | 0.7 | 2.7 | 0.1 / 0.2 |
| Walk back | 1.0 | 5.0 | 0.2 / 0.3 |
| Side step | 0.2 | 0.4 | 0.0 / 0.1 |
| Diagonal | 0.8 | 3.6 | 0.2 / 0.3 |
| Diagonal back | 0.7 | 3.5 | 0.1 / 0.2 |
| Trot | 0.3 | 1.3 | 0.0 / 0.0 |
| Turn in place | 0.6 | 0.9 | 0.1 / 0.7 |

Responsiveness:
- The capsule moves on frame 1 (6 ms).
- The pose changes on frame 4 (23 ms).
- The walk blend is past half at 243 ms.
- The editor ran at 146 fps.

The idle variations pass. The `station` bot's carry check (with the rebuilt scrap): wrists 7 cm from the grips. The
belt lamp swings up to 57° while walking and settles at 3.8°.

## Phase C, loop C3 (final)

The diver's skin weights were rebuilt: shoulder and cross-limb errors cleaned, 4 bones per vertex, stray sleeve
vertices tucked, lined first-person sleeves (FixLog 68). The clips are bit-identical, so the authored gates are
unchanged (33/33).

The `diver` bot had 0 failures. Walk forward 0.7 / 2.6 cm/s (mean / p95), drift 0.1 / 0.2 cm. Every other gait is
within the C2 range; turn in place 0.5 / 1.1 cm/s. The capsule moves on frame 1 (5 ms), the pose changes on frame 4
(23 ms) and the walk blend is past half at 242 ms. The editor ran at 196 fps.

In the first-person carry view, the slivers that used to trail from the sleeves are gone (`after/station_scrap_carried.jpg`).
