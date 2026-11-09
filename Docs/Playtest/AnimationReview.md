# Animation Review (Pass B2, rescored in Phase C)

The scored review of the player animation after the eighth and last B2 loop, rescored after passes D and E
(see [Phase C rescore](#phase-c-rescore)). The history is in
`AnimationLoopLog.md`; the bar is `AnimationResearch.md`.

**Character.** The HD diver (`Assets/Art/Characters/DiverHD`):

- a Mark V suit on a UE-named Humanoid skeleton;
- 31 clips;
- the controller `AC_DiverHD`, with these layers:
  - base locomotion, turns, air, sit, swim and death;
  - upper-body actions;
  - finger grip, one layer per hand;
- runtime IK in `DiverIK`: feet, look-at and hands.

The original diver is kept in `Assets/Legacy/Characters/Diver`.

## Scale

The same 0–10 scale as the playtest report, made explicit here:

| Score | Meaning |
|---|---|
| **10** | Best in class: The Last of Us Part II or Red Dead Redemption 2 in that category. |
| **9** | Shipped AAA quality: no defect visible even when you look for it. |
| **8** | Strong: no defect visible in normal play; a reviewer stepping frames finds small ones. |
| **7** | Good, with minor defects visible in normal play. |
| **5** | Works, with obvious defects. |
| **3** | Broken or placeholder. |

## Scores

| Category | Before | B2 | Phase C | Evidence and reasoning |
|---|---|---|---|---|
| Weight and momentum | 3 | 8 | **9** | See [Weight and momentum](#weight-and-momentum) and [Phase C](#phase-c-rescore). |
| Foot planting | 2 | 9 | **9** | See [Foot planting](#foot-planting). |
| Transitions | 2 | 8 | **8** | See [Transitions](#transitions). |
| Arcs and follow-through | 3 | 8 | **9** | See [Arcs and follow-through](#arcs-and-follow-through) and [Phase C](#phase-c-rescore). |
| Pose clarity | 4 | 8 | **8** | See [Pose clarity](#pose-clarity). |
| Hand contact | 2 | 8 | **8** | See [Hand contact](#hand-contact). |
| Consistency | 4 | 8 | **8** | See [Consistency](#consistency). |
| Responsiveness | 6 | 8 | **9** | See [Responsiveness](#responsiveness) and [Phase C](#phase-c-rescore). |
| Believability | 3 | 8 | **9** | See [Believability](#believability) and [Phase C](#phase-c-rescore). |
| **Overall** | **3.2** | **8.1** | **8.6** | Every category is at 8 or above and the mean is 8.56, above the brief's 8.5. |

## Phase C rescore

What changed after B2 (FixLog 42, 53, 54, 61) and how it was checked:

- **Weight and momentum, 8 → 9.**
  - The push-off is 3.6 m/s², inside the 2.5–4 m/s² design range; it was 4.5.
  - The chest pitches into the push-off (up to 6°) and settles back on a stop (4°). It is applied after the animator
    and IK, so the planted feet don't move.
  - Breathing deepens and quickens after a sprint, over about 6 s, and eases off over 25 s.
  - Left: the cadence is still about 5 % above the research's diver band.
- **Arcs and follow-through, 8 → 9.**
  - A belt lamp on a damped pendulum (water damping when wet) swings through every start, stop and turn, and
    settles when the diver stands. The `station` bot checks it: 3–65° while walking, under 8° settled.
  - With the lean, every speed change now has a visible follow-through.
  - Left: the air hose and the backpack are skinned rigid.
- **Responsiveness, 8 → 9.** Measured in the `diver` bot from the W key:
  - the capsule moves on the next frame (7–11 ms);
  - the first visible pose change (2 mm at a foot or the chest) comes at 23–26 ms;
  - the walk blend is past half at about 240 ms;
  - the editor runs at 165–200 fps.
- **Believability, 8 → 9.**
  - Additive breathing (chest, shoulders and neck) follows the helmet audio's breaths, with exertion and fear (a
    threat cue, or the hull under 35 % aboard) driving rate and depth.
  - After 10–18 s standing still, the diver looks around (`Idle_Look`) or reads the wrist gauge (`Idle_Gauge`). It
    alternates between them, and moving off fades either out. Checked in the `diver` bot: `idle_look_*`,
    `idle_gauge_00`.
  - Carried scrap sits in both hands (`station` bot: wrists within 7 cm of the grips).
- **Unchanged at 8:**
  - Transitions: no dedicated start and stop clips, AN-009 and D-62.
  - Pose clarity.
  - Hand contact: the carry is fixed, but the helm grip's palm alignment was reverted (D-53).
  - Consistency.
- **Foot planting stays 9.** The gates pass on consecutive runs. About one `diver` run in six records a 2.5 cm first
  contact when the turn-in-place test begins inside the trot-stop blend (gate 2 cm); D-55 logs it rather than
  loosening the gate.

### Weight and momentum

What earns the 8:

- A lead-boot gait: walk 1.08 m/s at 100 steps/min, back 0.93, side 0.45, trot 2.0. Every gait plays at 1.00×,
  stride-matched (`Logs/animation_gates.md`, game speed table).
- Wider stance, forward lean and damped arm swing.
- A pelvis dip on turns, and a pelvis drop wherever a planted leg would over-extend.
- Camera bob from foot contacts, lowest at heel strike, plus a critically damped landing dip.

Why not 9:

- The cadence is 5% above the research's 80–95 steps/min diver band.
- Acceleration (4.5 m/s²) is above the 2.5–4 m/s² design range.
- No start clip sells the mass on the first step.

### Foot planting

What earns the 9:

- In game, every gait stays well inside the gates on consecutive runs:
  - walk drift 0.1–0.2 / 0.2–0.3 cm per contact;
  - side step 0.0 / 0.1 cm;
  - diagonals 0.2 / 0.3 cm;
  - trot 0.0 / 0.1 cm;
  - turn 0.4 / 1.4 cm;
  - mean slide 0.2–1.8 cm/s.
- The authored clips slide ≤ 0.5 cm/s mean at the keys (walks and trot).
- A rigid heel-and-ball lock pivots on the ball joint.
- The floor probe is a raycast, done in proxy space inside the sub.

Closest to its gate: the backward walk's drift max reached 1.2 cm on one run of three (gate 1.2). The other runs gave
0.5 cm.

### Transitions

What earns the 8:

- An 8-way walk ring plus the trot.
- Turn steps that start and end exactly in the Idle stance.
- Interruptible transitions.
- Jump, fall and land.
- Sit enter and exit, swim, death, downed and revive.
- The heel pin fades in and out around turns instead of popping.

Why not 9:

- Starts and stops are blend-tree ramps from Idle. The IK keeps the feet planted, but there are no dedicated
  start, stop or pivot clips (AN-004, rest).
- There is no inertialization.
- Gamepad angles between the diagonal and side clips blend clips of different period, and are not measured (the
  bot uses the keyboard).

### Arcs and follow-through

What earns the 8:

- Motion-captured arcs from the source set.
- Arm swing on bone-local axes in the generated gaits, so it does not twist.
- Spine counter-rotation in the diagonals and turns.
- Smoothed impact clips: Knockback, Land and Jump.

Why not 9: there is no secondary motion on the air hose, backpack or harness.

### Pose clarity

What earns the 8:

- A readable silhouette: helmet, staggered ready stance, hips-turned diagonals.
- Distinct interact, heavy-interact and pick-up poses.

See `Screenshots/animation/clips_*.jpg`.

### Hand contact

What earns the 8:

- At the helm, both fists close round the throttle and ballast knobs: a finger-grip layer, plus IK on the centre of
  the fist (`after/helm_05c_seated_thirdperson.jpg`, `after/helm_08b_driving_thirdperson.jpg`).
- The interaction reach uses the nearer hand, with the same grip.

Why not 9:

- The hand rotation is not aligned to each control.
- The carry pose is unused, because there is no held-item system (AN-007).

### Consistency

What earns the 8:

- One source family, restyled to one gait.
- Generated clips use the same stance, IK solver and cleanup.
- One validator for all 31 clips.

### Responsiveness

What earns the 8:

- The capsule responds on the input frame.
- Blend damping 0.12 s.
- The turn step waits only for the yaw rate to settle.
- Actions interrupt locomotion.

Not measured: frame-accurate input-to-pose latency.

### Believability

What earns the 8: it reads as a heavy suit walking, turning and driving.

Why not 9:

- There is no breathing, exertion or fear layer: the research's additive layer is not built.
- There are no idle variations.

## Authored-clip gates

`Logs/animation_gates.md`: **31 clips, 0 failing.**

**Locomotion:**

| Clip | Speed (m/s) | Slide mean / p95 (cm/s) | Loop-seam velocity kink (°/s) | Jitter > 10 Hz |
|---|---|---|---|---|
| Walk_F | 1.08 | 0.4 / 1.3 | 0 | 0.0% |
| Walk_B | 0.93 | 0.4 / 1.1 | 7 | 0.0% |
| Walk_FL, FR, BL, BR | 1.08 / 0.93 | 0.4–0.5 / 1.2–1.3 | 0–7 | 0.0% |
| Walk_L, R | 0.45 | 0.1 / 0.2–1.1 | 0–2 | 0.1% |
| Trot_F | 2.00 | 0.3 / 1.0 | 13 | 0.0% |

**Impact one-shots** (hips jerk, gate 900 m/s³): Land 544, Knockback 679.

**Muscle limits.** Dumped with `AnimationValidator.DumpMuscles`. Every walk stays inside the Humanoid muscle limits
(max |muscle| ≤ 1.0), with no joint stepping more than 700°/s.

## In-game review

`Logs/playtest_diver.log`, from three runs after the last loop; all passed with 0 failures.

| Gait | Mean slide (cm/s) | Drift per contact, mean / max (cm) | Gate (mean; drift max) |
|---|---|---|---|
| Walk forward | 0.8–0.9 | 0.1–0.2 / 0.2–0.3 | 3; 1.2 |
| Walk backward | 1.5–1.8 | 0.3–0.5 / 0.5–1.2 | 3; 1.2 |
| Side step | 0.2 | 0.0 / 0.1 | 3; 1.2 |
| Diagonal, forward-left | 0.7–0.8 | 0.2 / 0.2 | 3; 1.2 |
| Diagonal, back-right | 1.7 | 0.2 / 0.3 | 3; 1.2 |
| Trot | 0.8–0.9 | 0.0 / 0.1 | 5; 2.0 |
| Turn in place, 90° | 1.3–1.5 | 0.4 / 1.3–1.4 | 5; 2.0 |

**Other checks:**

- The turn ends with the body −2.2° from the camera yaw.
- The helm scenario passes with 0 failures. The hands grip the levers while docked and while driving.

## Filmstrips and contact sheets

In `Screenshots/animation/`:

- `clips_locomotion.jpg`, `clips_diagonals.jpg`, `clips_turn_air.jpg`, `clips_actions.jpg`, `clips_states.jpg`:
  Blender renders of every clip, 6 frames each.
- `ingame_*.jpg`: the bot's in-game frames for each phase:
  - idle;
  - walk start, walk, walk stop, walk back;
  - side step;
  - diagonal, diagonal back;
  - trot;
  - turn;
  - jump.

The raw frames stay out of git.

## Known gaps (carried to Phase C)

| Issue | What is missing | Lifts | Phase C |
|---|---|---|---|
| AN-004 (rest) | Forward start and stop clips matched to a gentler acceleration (≤ 4 m/s²); a pivot clip for reversing | Transitions, Weight → 9 | Push-off 3.6 m/s² and the inertia lean done (Weight 9); start, stop and pivot clips not authored: AN-009, D-62 |
| B2.3 additive | Breathing at 14/min resting and up to 30/min after a trot, plus fear and sub-sway additives | Believability → 9 | Breathing with exertion and fear done (FixLog 42), plus idle variations (FixLog 54); the seated sub-sway additive is not built |
| AN-007 (rest) | Carry pose with hand IK on a held item; helm hand rotation aligned to each control | Hand contact → 9 | Carry done (FixLog 42); the palm-alignment attempt looked worse and was reverted (D-53) |
| — | Secondary motion on the air hose and harness | Arcs → 9 | A belt lamp on a pendulum (FixLog 53); the hose and harness stay rigid |
| D2 diver polish | Thin light spikes at the forearm and inner elbow when the arms reach forward (skin weights); a few back-of-suit vertices weighted to the upper arms; suit albedo reads cream under strong spot lights; stain blotches read as camouflage up close | Visual quality of the character | Weights and spikes fixed (FixLog 68: worst stretch 8.1x to 4.4x, no first-person slivers); the albedo notes are open |
| Revive, Land | Right foot twist 20% past the avatar's limit for 8 frames in Revive; foot flex 13% past its limit in Land's crouch | Minor: Unity clamps it | Open (clamped) |
