# Milestone 4, Pass 2 Critique

The second review of the Congregation, after pass 1 ([`M4_Pass_1_Critique.md`](M4_Pass_1_Critique.md)): did pass 1's
fixes do what they say, did they break anything, and what is still open.

**Five sources of evidence:**
- **My own read** of pass 1's diff, its bot logs and its retest.
- **A new independent reviewer**, given pass 1's diff, the critique, the decisions D-143 to D-153 and the design, asked for
  failing scenarios with a file:line each, and for any claim in the critique or the milestone log that the code
  contradicts. It made no edits. Its findings are marked †, and I checked each one against the code (and, for the
  rood screen, against the screen's geometry) before accepting it.
- **A third independent reviewer**, given this pass's own fixes once they had passed their sweep (below, "Found by the last
  review"). Its findings are marked ‡.
- **Pass 1's retest:** the full sweep of 18 bot scenarios, the reruns, and the bug the `cooplag` rerun found
  (M4_Congregation.md §4).
- **Measurements:** the line from the bot's lamp to the figure behind the screen, the two figures' gap in the shove
  check, and Netcode's own `NetworkTransform` source for the co-op position bug.

Severity follows D-08.

## Summary

| ID | Area | Severity | Issue | Fixed |
|---|---|---|---|---|
| R2-1 † | Trust | MINOR | Pass 1's clamp (R1-6) is bypassed: a crewmate's drawn lamp eases toward the unclamped pitch and the server tests that beam too; the replicated yaw (new in pass 1) is never checked against the body, so a modified client can point its rule-beam behind it while its lamp faces forward on every screen | Pass 2 |
| R2-2 † | Rule | MINOR | The wake's clock counts only time moored: a pilot who lifts the anchor once the divers are out (allowed with a second hold) stops it, and the figures sleep while the divers loot | Pass 2 |
| R2-3 † | Rule | MINOR | Pass 1's four-a-second test (P1-3) lets a pose change or a turn show in a crewmate's own beam: a figure not yet tested since their lamp landed on it takes the server's new pose at once, and a turn alone never triggers a test | Pass 2 |
| R2-4 † | Trust | POLISH | The bell's new RPC has no sender check: any client can ring it on every machine | Pass 2 |
| R2-5 † | Tests | MINOR | Two of pass 1's R1-8 fixes still can't fail: the co-op client's HELDMOVE measures a drawing pinned to a constant (it can never move), and the solo watcher's "drawn" beam is the owner's own, so it repeats the server's decision | Pass 2 |
| R2-6 † | Tests | MINOR | The shove check (R1-3) never brings the figures into contact: the unlit one stopped 0.7 m from the held one (they touch at 0.6), so it would pass the first version too | Pass 2 |
| R2-7 † | Tests | MINOR | The screen check (R1-1) looks through the screen's fallen bay, not its tracery: the bot's line of sight crosses the screen at x −1.85, where the end bay has fallen, so it would pass the old collider too | Pass 2 |
| P2-1 | Tests | MINOR | P1-2's fear breathing has only been code-reviewed | Pass 2 |
| P2-2 | Performance | MINOR | The server's step has not been measured with figures awake (the capture's views have none) | Pass 2 |
| P2-3 | Network | MINOR | The co-op position bug's residue: a diver who stops while a crewmate's copy is still sliding can be left a few centimetres behind (up to about half a metre at a sprint), if the last update carries the height alone | Pass 2 |
| P2-5 | Look | MINOR | Pass 1's shot 01 doesn't show its figure: it was caught by the fallen truss, behind the right-hand pews, and from the diver's eyes only a dim hood shows above them | Pass 2 |
| P2-6 | Look | MINOR | Close up (shot 02) the figures read as built of blocks: their stone is the chapel's scanned slate masonry, whose mortar courses wrap the robe and the hood, where a statue is carved from one stone | Recorded |
| R2-8 † | Performance | POLISH | All seven figures run their idle light test on the same frame, four times a second | Pass 2 |
| R2-9 † | Rule | POLISH | A figure can take a diver over waist-high stone: across the screen's dado (0.83 m apart, inside its 0.9 m reach) or over the crypt well's balustrade from the top of the stair | Accepted (D-156) |

No BLOCKER and no MAJOR. Pass 1's own retest found the co-op position bug (the host had a crewmate 271 m from where they
stood); it is a pass 1 fix, logged in M4_Congregation.md §4 and FixLog row 176. The last review of this pass's own fixes
found six MINORs and four POLISH items, R2-10 ‡ to R2-19 ‡ (below): nine fixed in this pass, one recorded. The final
verification found two MINORs, P2-7 and P2-8, both fixed.

## Findings

### R2-1 † The look's bounds (MINOR)

- **Evidence.** `DiverController.LateUpdate` eases a crewmate's pivot toward `LookPitch(netLook.Value)` unclamped;
  `LampRayDrawn` returns the lamp's own forward from that pivot, and `CongregationFigure.LitByAnyone` tests it as well
  as the raw beam (D-151). A pitch of 180° turns the drawn beam behind the diver. The yaw half of the look, added in
  pass 1, is read raw by `LampRay`: the rule-beam can point anywhere while the body, and the lamp as drawn on every
  screen, face forward. Pass 1's critique, D-151 and the log say the look is clamped "wherever it is read": it isn't.
- **Fix.** One clamped pitch for both the raw beam and the drawn pivot. The raw beam's yaw is held within 60° of the
  body's facing (the body's own yaw on that peer is interpolated, a tenth of a second or so behind the look); a seated
  diver's within the seat's look range (D-155). Positions stay the owner's claim (D-137). The last review found an honest
  fast turn could pass 60° (R2-14): the slack is 90°.

### R2-2 † The wake's clock (MINOR)

- **Evidence.** `ChapelCongregation.Update` adds time only while `boat.IsMoored`. The helm lifts the anchor with a diver
  outside on a second hold ("A diver is outside. Hold C again to leave."), and a pilot can hover off the quay and moor
  again to let them in. D-149 says "minutes after the anchor goes down", and §6.2 counts time on site, not time moored.
- **Fix.** The clock starts the first time the boat moors at the ruin and runs until she is home, anchor up or down
  (D-154).

### R2-3 † The client's test and the server's changes (MINOR)

- **Evidence.** Since pass 1, on every peer but the server a still figure is tested four times a second
  (`CongregationFigure.LateUpdate`), and a frame without a test counts as unlit. `OnPoseChanged` applies the server's new
  pose at once whenever the figure isn't drawn held, and the root's rotation (the server turns a figure toward its quarry)
  never triggers a test: `rootMoved` compares positions only. A crewmate whose lamp lands on a kneeler just as the other
  light holding it goes, before their look reaches the server, can watch it stand up or turn in their own beam. Before
  pass 1 their every-frame test held it first. The code's comment ("held before the server's copy can start it moving")
  is true only when the latency is longer than the quarter second.
- **Fix.** A peer shows no change from the server (a pose, a turn, a step) before it has tested the figure that frame:
  a change of pose or rotation triggers the test as movement does, and the pose is applied in LateUpdate after it, never
  from the variable's callback. The test asks whether a light reaches the figure where it is drawn or where the server
  now has it, so it is never shown moving into a light either; a hold that begins with a change keeps what this peer drew
  the frame before.

### R2-4 † The bell's RPC (POLISH)

- **Fix.** It answers only the server, as the game's other server-to-everyone RPCs do.

### R2-5 † Two checks that still can't fail (MINOR)

- **Evidence.**
  - `CoopClient` logs HELDMOVE when a figure drawn held moved between two frames. A held figure's drawing is set to the
    same `heldPosition` every frame and pass 1 measures after that, so it can never move; it also never looked at poses or
    turns, which is where R2-3 shows.
  - The solo watcher's "independent" drawn beam: its only diver is the owner, whose drawn beam is its raw beam, and it
    uses the game's own samples and holds. It checks the server's step obeys its own decision, a useful check of the step
    and the pin (R1-3), but not the drawn beam.
- **Fix.** The co-op client works out on its own, every frame, whether a light on its machine reaches each figure as drawn
  there, and logs HELDMOVE when a figure lit on two frames in a row moved, turned or changed pose between them. That is
  the property a crewmate sees, and it fails on R2-3. The solo watcher is described as what it is.

### R2-6 † The shove check (MINOR)

- **Evidence.** `PlaytestBot.CongregationEdge`, section 7, logged "the back one came 1.8 m and stands 0.7 m from the
  front one". The capsules (0.3 m) touch at 0.6 m, and the lamp's reach held the back one before it got there.
- **Fix.** Both figures stand in the aisle between the pews: the front one where the lamp's reach just takes it, the back
  one set against it from behind (0.55 m, inside their 0.6 m), beyond the reach. The check needs contact while the back
  one is unlit, and the front one still. The contact is the test's start, on purpose (the crowd pushes overlapping figures
  apart, which is what shoved a held one). The last review found the log claimed more (R2-13), and the final verification
  that the back one can edge round the held one into the lamp's reach (P2-7).

### R2-7 † The screen check (MINOR)

- **Evidence.** The screen is turned 180° in the chapel, so its fallen end bay lies at chapel x −2.6 to −1.65. The bot
  stood at C(−2.6, 18.4) and the figure at C(−1.2, 22.4): the line between crosses the screen at x ≈ −1.85, through the
  fallen bay. The bot's own log said "its knees in sight". Under the old collider the line was just as open.
- **Fix.** The diver stands in front of the standing bay, at x −1.2, looking at the figure as it is placed. The check
  requires every line the lamp has to the figure's samples, where nothing blocks it, to cross the screen inside that bay's
  open tracery (between its posts, above the dado): the old collider closed exactly that. The flare's "holds out to its
  light's own reach" check read `HoldRadius`, which returns the light's own range; it is worded as what it checks, the
  light's 8 m, and the hold at 7.2 m is the behaviour.

### P2-1 The fear breathing (MINOR)

- **Fix.** The `congregation` bot checks the cue: while the figure comes for the diver unlit within 7 m, the dread cue
  fires (`ThreatDirector.LastCueTime`), and the breathing's own reading of it rises.

### P2-2 The server's step, measured (MINOR)

- **Fix.** Profiler markers on the server's step and on a peer's drawing test (`Congregation.Step`, `Congregation.Draw`),
  and a measurement in `congregationedge`: all six spots on the walking mesh live and awake, the diver in the nave, 240
  frames.

### P2-3 A diver's copy after a stop (MINOR)

- **Evidence.** The same Netcode path as the 271 m bug: an update that carries only some axes fills the rest from the
  slide in flight. When a diver stops, a crewmate's copy (and the server's) is still sliding toward the last position for
  a tenth of a second; if the capsule's settling sends the height alone in that time, the rest stops where the slide was.
  At the lead boots' 0.62 m/s that is a few centimetres; at a sprint in the station, up to about half a metre, until the
  diver moves again.
- **Fix.** When a diver comes to rest, the owner sends its transform once as a teleport, a third of a second after it
  stopped (the same resend as a jump's). The last review found the same Netcode path leaves an axis short while the
  diver moves on (R2-11, recorded), and that the resend went out mid-turn (R2-12).

### P2-5 Shot 01 (MINOR)

- **Fix.** Shot 01 with the diver's lamp the only light on the figure (the free camera's own lights are removed): first
  over the diver's shoulder, raised 0.8 m, which still showed only its hood over four pew backs; then from partway to the
  figure (3.4 m from it, on the diver's side), a metre above its chest, raised further while anything static stands
  between the camera and one of its samples.

### P2-6 Carved from one stone (MINOR)

- **Evidence.** `build_chapel.py` gives the figures `M_Chapel_Slate`, the scanned masonry of the chapel's walls (a 2 m
  tile): close up its mortar courses run round the robe and over the hood. Milestone 2's review accepted the figures'
  shapes with it, but a statue is carved, not laid.
- **Recorded.** The fix is a stone texture without courses, and the project has none: its stone is all masonry or paving,
  and `M_Env_Rock` reads as raw seabed rock. A carved-stone scan would be a new CC0 download (`Art/TextureSource/CC0`),
  which waits for the owner's go-ahead.

### R2-8 † The idle tests in step (POLISH)

- **Fix.** Each figure's idle test starts at its own offset in the quarter second.

### R2-9 † Reaching over waist-high stone (POLISH)

- **Evidence.** `CongregationRules.CanTake` has no line of sight: a figure in the chancel can take a diver across the
  screen's dado, and one on the crypt stair a diver above the well's balustrade.
- **Decision.** Accepted (D-156): it reaches over stone no higher than a diver's waist, as hands would. Walls are 0.9 to
  1.0 m thick and the chancel's floor is 3.5 m above the crypt (the take reaches 1.5 m up or down), so it never takes
  through a wall or a floor.

## Found by the last review (‡)

Once the fixes above passed their sweep, a third independent reviewer (‡) was given this pass's own diff, this critique
and D-154 to D-156, and asked to break them: failing scenarios with a file:line each, no edits. It found no BLOCKER and no
MAJOR. I checked each finding against the code (the first also against Unity's `Quaternion.Angle`, the second against
Netcode's `NetworkTransform` source) before accepting it.

| ID | Area | Severity | Issue | Fixed |
|---|---|---|---|---|
| R2-10 ‡ | Rule | MINOR | R2-3's test missed slow turns: `Quaternion.Angle` reads 0 under about 0.16°, and the check compared each frame with the one before, so a figure turning under about 10° a second (at 60 fps) was drawn turning in a light for up to a quarter second, a few degrees | Pass 2 |
| R2-11 ‡ | Network | MINOR | P2-3 covers stops only: with interpolation and parent switching both on, Netcode fills an axis an update leaves out from the slide in flight, so an axis that stops changing while the diver moves on (landing from a hop, turning onto a straight path) stays short on every other machine, the server's copy included, until it changes again or the diver stops (by the reviewer's estimate 0.1–0.15 m of a seabed hop's height, about 0.4 m of a jump's in the station) | Recorded (milestone 6) |
| R2-12 ‡ | Network | MINOR | P2-3's resend went out while a diver stood turning: a teleport clears a peer's turn smoothing, so the body snapped by its lag, 20–30° in a fast turn | Pass 2 |
| R2-13 ‡ | Tests | MINOR | The shove check's contact was its own setup: the back figure starts 0.55 m behind, inside the 0.6 m, so the log's "came within" and "pressed on" claimed more than it measured | Pass 2 |
| R2-14 ‡ | Trust | MINOR | An honest fast turn could pass R2-1's 60°: a peer draws the body 0.1–0.16 s behind the look, so a turn faster than 375–600° a second had the rule's beam trail the view for a few hundredths of a second, where D-155 said such turns stay inside | Pass 2 |
| R2-15 ‡ | Tests | MINOR | P2-1's fear check could pass without the figure: the chapel's ambient cues set the same time, about one run in eight inside the check's window; and if the fear never led, its dwell let the figure take the diver | Pass 2 |
| R2-16 ‡ | Tests | POLISH | The co-op watcher called the game's own light test, compared frames pairwise with looser thresholds than the figure's, named every figure alike, and its check passed on any figure's lines | Pass 2 |
| R2-17 ‡ | Performance | POLISH | R2-8's stagger collapsed: each idle test was rescheduled from the frame's time, so one long frame put every figure back in step | Pass 2 |
| R2-18 ‡ | Trust | POLISH | The seated slack read the seated flag the owner writes, where the seat itself is set on every peer from the server's occupancy | Pass 2 |
| R2-19 ‡ | Performance | POLISH | A peer's drawing test was marked (P2-2) but never measured | Pass 2 |

It found nothing in the clock's latch (it resets at every launch, at home and in the debug setup, and clients never run
it), the bell's sender check, the client's hold (no hold that can't release, no bad first frame) or the rest resend's
pace (once per stillness, waiting for a jump's resend instead of racing it). It noted that the screen check's knee line
clears the dado by 2 cm; a line the dado blocks is simply not seen, so that can't fail the check falsely.

- **R2-10, fixed.** A peer tests a figure whenever its root has moved 1 mm or turned 0.1° since this peer last tested
  it, so a slow turn adds up to a test; the yaw is compared in degrees, not through `Quaternion.Angle`.
- **R2-11, recorded.** `NetworkTransform.cs` line 3195 (Netcode 2.13): with `Interpolate` and
  `SwitchTransformSpaceWhenParented` on, an update's missing axes come from `m_PositionInterpolator.GetInterpolatedValue()`.
  Pass 1 resends after a jump (FixLog row 176) and pass 2 at rest (P2-3). The rest needs the divers' parent switch off
  (Netcode then teleports on a parent change, and the divers' transform space is set by hand on boarding; its unreliable
  deltas, whose periodic full frames would send every axis, can't be combined with the switch). That touches every co-op
  path, so it goes with milestone 6's two machines (GameplayLoop §13, risk 4).
- **R2-12, fixed.** A diver is at rest when neither their position nor their facing (half a degree) has changed for a
  third of a second.
- **R2-13, fixed in the wording.** The contact is the test's start, on purpose. The log says what it measures: how long
  the back one stood unlit against the held one. The check also needed the back one unlit for the whole 5 s, which was
  more than the test needs (P2-7).
- **R2-14, fixed.** The slack is 90° (D-155 corrected): turns up to about 600° a second stay inside it at the usual lag;
  a faster flick's beam trails its view for a few hundredths of a second, like latency, while the crewmate's own machine
  holds the figure at once; and with the cone's 31° the beam still never reaches behind the body.
- **R2-15, fixed.** The check counts the figure's own startles (`ThreatDirector.Startles`), and the bot turns its lamp on
  the figure before it waits for the breathing, so a slow fear can't cost the take that follows.
- **R2-16, fixed.** The co-op client uses the playtests' own light test (`CongregationWatch`, written apart from the
  game's, a hair inside the lamp's cone and reach, and shared with the solo watcher). It compares each figure with where
  it was drawn when its run of lit frames began (2 mm, 0.2°) and logs figures by their network id; the host's check reads
  its own figure's lines.
- **R2-17, fixed.** Each idle test keeps its own point in the quarter second, whatever the frame time.
- **R2-18, fixed.** The seated slack reads the seat.
- **R2-19, fixed.** The co-op client records `Congregation.Draw` over the session, and the `coop` bot logs and checks it.

## Found by the final verification

The full run on the last review's fixes (EditMode, the build, the capture and its allocation profile, the 18 bots,
PlayMode) found two more, both mine:

| ID | Area | Severity | Issue | Fixed |
|---|---|---|---|---|
| P2-7 | Tests | MINOR | R2-13's shove check asked more than the test needs. The back figure stood unlit against the held one for 1.2 s, then edged 0.50 m across the aisle, beside the one pew there that is turned and set back (the left of the row at 14.8 m), and came into the lamp's reach (its nearest sample 14.00 m off). The lamp held it too: that is the rule. But the check wanted it unlit for all 5 s, so `congregationedge` and its PlayMode test failed | Pass 2 |
| P2-8 | Performance | MINOR | Pass 1's pouch top-up (R1-2) allocated. The lambda that writes the pouch before the stores are committed made a closure and a delegate every half second the pouch wasn't full, stores or none: about 320 bytes a second, 0.7 B a frame in the capture's dock view at about 520 frames a second. Pass 1 took no allocation profile, and the capture's per-frame totals vary by more than that; the first version allocated nothing there | Pass 2 |

- **P2-7, fixed.** The contact counts only while the back one is unlit, as before, and must last 0.3 s. When a light holds
  the back one, the bot works out its nearest sample to the lamp's beams, which must be inside the reach. In the rerun
  it was lit at 1.2 s, 0.60 m from the held one and 0.50 m across the aisle, 14.00 m from the lamp (the reach is 14.00 m).
  The held one moved 0.0 mm throughout, which is what R1-3 is about. The aisle isn't "too narrow for one to pass the
  other", as R2-6's fix and the bot's comment had it: the back one went 0.5 m off its middle.
- **P2-8, fixed.** The delegate is made once, in `Awake`, and the pouch's count is still written before the commit.

## Performance

- Nothing drawn changed. A peer's drawing test now also runs on a frame the server moved, turned or re-posed a figure
  (R2-3, R2-10), each figure's idle test keeps its own point in the quarter second (R2-8, R2-17), and a diver who comes to
  rest resends their transform once (P2-3, R2-12). The pouch's top-up allocates nothing again (P2-8).
- **The server's step with every figure awake** (P2-2, the `Congregation.Step` marker in `congregationedge`): all six
  figures on the walking mesh live and awake, one diver in the nave: **0.046 ms a frame on average, 0.083 ms at worst**
  over 240 frames, four of the six still moving at the end, against a budget of 0.5 and 3 ms (the two earlier runs of
  pass 2: 0.044 and 0.073 ms, 0.043 and 0.088 ms).
- **A peer's drawing test** (R2-19, `Congregation.Draw` on the co-op client over the whole session): 0.001 ms a frame on
  average in both `coop` and `cooplag`, about one frame in five with a test; 0.64 and 0.45 ms at worst (the run before:
  0.43 and 0.44), inside the same budget. The client is a development build on the same machine as the editor's host, so
  its worst frame moves from run to run.
- **The capture** (PerfReport, "Milestone 4, final"), against pass 1:
  - GPU times within 0.05 ms in every view, triangles within 0.5k, and SetPass calls the same but for one more in
    "Chapel from the quay" on Medium and High;
  - frame times within 0.11 ms, the chapel's within 0.06. The CPU main time reads up to 0.13 ms higher in the station
    views, where pass 2 changed nothing that runs, and three captures of pass 2's code differ by as much;
  - allocations 254 B/frame on Low in the dock view: the engine's, and the dash page's 20 B.

## Re-verification

- **Compile:** 0 errors (the two warnings predate the milestone).
- **Before the last review:** EditMode 117/117 + 6 explicit (`run_155859_710`); all 18 bots at 0 failed, 0 errors, on a
  fresh development build; PlayMode **18/18** (`run_171325_534`, 3,383 s); the capture.
- **After the last review's fixes, the full run:** EditMode 117/117 (`run_181434_320`). 17 of 18 bots at 0 failed, and
  PlayMode 17/18 (`run_192842_170`, 3,385 s): `congregationedge` and its test failed P2-7's check. With P2-7 fixed, the
  bot had 0 failed, its PlayMode test passed alone (`run_203322_361`) and EditMode 117/117 (`run_203648_252`). The
  profile found P2-8.
- **On the final code, with P2-8 fixed, everything again:** EditMode 117/117 + 6 (`run_204021_093`); the development
  build, 0 errors; the capture, no errors in the player's log; the profile; 17 of the 18 bots at 0 failed, 0 errors;
  PlayMode **18/18** (`run_215518_539`, 3,385 s). The 18th bot, `diver`, failed one foot-slide gate: in a single 6 ms
  frame, as the walk handed over to the turn in place, a planted foot moved about 2.8 cm, and that contact drifted
  2.4 cm (the gate is 2). Its gates are frame-timing measurements, and it passed in both earlier full runs of pass 2's
  code. Run again alone on the idle machine, after the bot's comment fix (compile 0 errors), it passed with **0 failed,
  0 errors**, the turn's worst contact at 0.8 cm. The new and reworked checks on the final code:
  - **the screen (R2-7):** the lamp's three lines to the figure in the chancel cross the screen at x −1.16, 1.96, 1.67
    and 1.25 m up, inside the standing bay's tracery, and none elsewhere; it is held (0.0 cm in 2 s).
  - **the shove (R2-6, R2-13, P2-7):** the front figure 13.7 m from the lamp (the reach is 14.0 m); the back one stood
    unlit against it for 1.2 s of the 5, closest 0.55 m, then was lit at 1.2 s, 0.60 m from it and 0.50 m across the
    aisle, its nearest sample 14.00 m from the lamp, as in the rerun; the held one moved 0.0 mm.
  - **the fear (P2-1, R2-15):** coming on unlit within 7 m, the figure startled the diver 4 times, and the fear loop
    led.
  - **the clock (R2-2):** anchor up with a diver still out, the time on site ran on, 400.7 → 402.2 s (`cooplag`
    400.9 → 402.4).
  - **the co-op client's own test (R2-5, R2-3, R2-10, R2-16):** the remote's machine found a light on the figure
    (network id 11) by the playtests' own test and drew it held, and never drew a figure moving, turning or changing its
    pose in a light it saw, in `coop` and through the relay in `cooplag`.
  - **the look's bounds (R2-1, R2-14):** the bounds leave an honest look alone: the remote's lamp held the figure 8.5 m
    off (0.0 cm in 3 s), and found it again after looking away (0.0 cm in 2 s), in both runs.
  - **the step and the drawing test (P2-2, R2-19):** above.
- **Shots** in `M4_Screenshots/pass_2`, taken on the final code. 01: the figure caught by the fallen truss, whole from its
  hood to its knees over one pew back, its hollow face and clasped hands in the lamp (over the diver's shoulder only the
  hood showed). 02: caught reaching, bright in the beam. 03: from the side, the flare's red light on the figure as the
  diver walks away.
- **The last review (‡):** above.
- The owner's save was restored after every run, same SHA-1.

**Open after pass 2:** no BLOCKER or MAJOR. P2-6, the figures' masonry texture, waits for the owner's go-ahead on a new
download. R2-11, Netcode's partial-axis fill while a diver moves on, goes with milestone 6. Accepted: R2-9 (D-156).
