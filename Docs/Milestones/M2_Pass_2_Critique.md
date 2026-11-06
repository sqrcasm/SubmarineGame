# Milestone 2, Pass 2 Critique

The second review of the chapel dive, after pass 1 (commits `bda7b2c`…`2022619`). It covers the same ground as pass 1
(the brief's edge cases, then the feel, the look and mood, the animation, performance, level design, the economy,
multiplayer safety and the code), with fresh eyes on what pass 1 changed.

**Four sources of evidence:**
- **My own look at pass 1's hero shots and frame strips**, frame by frame, zoomed in where something looked wrong.
- **A second independent reviewer**, given only the brief and `git diff a917c65..2022619`. It was asked for
  regressions in pass 1's own changes and for anything still open in the milestone's runtime code. It made no edits.
  Its findings are marked †, and I checked each against the code before accepting it. It found no BLOCKER or MAJOR.
- **A new bot scenario, `chapelquit`**, for the one edge case pass 1 covered only by reading: quit and reload.
- **Renders of the chapel's figures** from Blender, from four sides, before and after
  ([kneeling](M2_Screenshots/pass_2/figure_kneeling_before_after.jpg),
  [standing](M2_Screenshots/pass_2/figure_standing_before_after.jpg)).

Severity follows D-08. No BLOCKER or MAJOR was found, so there is no third pass.

## Summary

| ID | Area | Severity | Issue | Fixed |
|---|---|---|---|---|
| R2-1 † | Correctness | MINOR | One long hold of C acted twice: kept down through the anchor's lift, it dropped the anchor again at the same quay, or fired the tow on a dry tank | Pass 2 |
| R2-2 † | Multiplayer | MINOR | A pilot who left the helm during the lift (or whose game dropped) left a diver outside with a sealed, empty boat, free of the quay | Pass 2 (D-122) |
| R2-3 † | Correctness | MINOR | The anchor could be dropped during the breach alarm, and the alarm's tow then cut it | Pass 2 |
| R2-4 † | Tests | MINOR | Several of the edge-case scenario's checks couldn't fail | Pass 2 |
| P2-2 | Look | MINOR | The kneeling figure read as a cairn of two stones | Pass 2 |
| P2-3 | Look | MINOR (pre-existing) | Marine snow drawn as lit squares near a lamp | Pass 2 |
| P2-6 | Animation | MINOR | No gate on turning in place with a heavy piece | Pass 2 |
| P2-7 | Economy | MINOR (D-106) | A quit at sea is a free trip home: about 95 L from the chapel | Recorded; recommended to the owner |
| P2-5 | Edge case | — | Quit and reload had only been reasoned about | Verified on real input |
| P2-1 | Feel | POLISH | The first-person carry shot missed the eagle | Pass 2 (the shot) |
| P2-4 | Look | POLISH | Hero shots that showed only the dark (the approach, the seabed walk) or lost the lit hatch (the moored boat) | Pass 2 |
| R2-5 † | Readability, multiplayer | POLISH | The hatch's words at the collar, the engine-dead toast there, the lights a bare toggle, the docking and breach states server-only, the seabed script's comments | Pass 2 |
| R2-6 † | Tooling | POLISH | The bridge's stuck-run cleanup could discard an untitled scene | Pass 2 |
| P2-8 | Look | POLISH (pre-existing) | The hull's mesh decals use the snow's old blend | Recorded |
| P1-6 | Look | POLISH | The helmet lamp burns out brass at arm's length, in first person too | Still recorded |

What held, from the reviewer's trace of pass 1's changes †:
- **The sender checks (D-120)** block no legitimate caller: the seated pilot (seating parents the diver, and the
  parent change reaches the server before the request), a crewmate at the cabin's lever or switch, and the host's demo
  capture and bots.
- **The tow waiting for the anchor (R1-1)** leaves no soft lock for a crewed dry boat: dropping ends within 12 s,
  sealing ends once the doorway clears (dead or despawned divers don't block it), the lift takes 2.4 s, and then the
  beacon is offered. The dash's moored page agrees with the helm on every peer.
- **The drop rule (R1-2)** puts the piece on ground or at the feet everywhere traced: at the station facing the docked
  hull or the pool's edge, on slopes, on stairs, swimming, mid-hop, at the bell's hole and on the landing stage.
- **The door press (R1-5)** loses no legitimate press: one dropped as stale is always one the server already
  satisfied or overrode.
- **The berth's ramps (D-119)** are continuous where the quay's term ends and at each ramp's end, with no pocket at
  the quay's end faces.
- **The rest of pass 1**: the bell's materials match its reversed profile; the valve's tags, the footstep cache and
  the divers-outside count allocate nothing per frame.

## Correctness and multiplayer

**R2-1 †, MINOR: one long hold of C acted twice.**
- **Scenario.** Moored, the pilot holds C to lift the anchor and keeps holding; nothing on the dash says when to let
  go.
  - With fuel, about 3.6 s in (0.6 s to act, the hatch sealing, 2.4 s of lift, 0.6 s more), the same hold drops the
    anchor again at the same quay: the boat is exactly on the moored pose at speed 0, inside the window.
  - With a dry tank (reachable at a collar since pass 1's fix of R1-1), the same hold fires the tow beacon 1.8 s after
    the anchor is up, and the fee is charged without a hold of its own.
- **Cause** (`PilotSeat.TickAnchor`). The latch re-armed whenever the anchor was running, even with C still down. The
  launch and the cradle's winch had the same gap.
- **Fix.** `HoldLatch` (`Core/Sub/HoldLatch.cs`): a hold acts once, and a hold kept down while the boat is busy (the
  anchor running, the cradle lowering or winching in) is spent until C is let go. EditMode
  `HoldLatch_ActsOncePerHold_AndAHoldKeptThroughAManoeuvreWaitsForRelease`.
- **The test that hid it.** The edge scenario held C for exactly 2 s. It now holds C for 8 s, through the whole lift.

**R2-2 †, MINOR: a lift with nobody at the helm.**
- **Scenario (co-op).** The host is out on the quay. Remote pilot B gets the "a diver is outside" warning, holds again
  and lifts. B's game drops while the hatch seals or the anchor comes up.
- **What happened.** The server finished the lift anyway, so the boat went free, empty and sealed.
  - The host couldn't open the hatch: it opens only moored.
  - The host couldn't drop the anchor or fire the tow: the helm's controls need the seat (D-120).
  - Nothing at the station recalls a boat, so only a quit and reload got them home, for the dive and anything in hand.
- **Fix (D-122).** The anchor comes up only with someone at the helm. Left alone while the hatch seals or the anchor
  comes up, it stays down and the boat stays moored, so the diver outside can open the hatch again.
- **Verified.** The edge scenario stands up from the helm while the lift seals the hatch, and the anchor stays down.

**R2-3 †, MINOR: the anchor in the breach alarm.**
- **The flaw.** `CanDropAnchor` didn't count the breach as busy. A boat that breached on the approach could drop
  anchor in the 4 s alarm, and at its end the breach tow cut the anchor. With the 3.5 s shortest winch, an airlock
  flooded under way and a crewmate at the hatch, the hatch could be opening as the boat was teleported home.
- **Fix.** `MooringRules` refuses a drop in the alarm ("Hull breached. The tow is coming."), with a test.
- A moored boat can't breach (its collisions are ignored while the collar holds it), so this was the only path.

**R2-5 †, POLISH:**
- **The hatch's words.** At the quay while the anchor runs, the hatch said "The outer hatch stays sealed while under
  way." It now says the anchor is running (`AirlockContext.AtCollar`, with a test).
- **The engine-dead toast.** A tank that runs dry while moored said "Engines dead, drifting." while the collar held the
  boat. It now says to lift the anchor, then fire the tow beacon.
- **The lights.** They were a bare toggle, so the pilot's L and the cabin's switch pressed together cancelled out. A
  press now carries what its sender saw, as the doors' presses have since pass 1.
- **Server-only states.** `docking` and `breached` lived only on the server.
  - A remote pilot was offered the tow beacon during the breach alarm and during the tow's own winch, and the server
    ignored it.
  - Every peer's dash showed FIRE TOW BEACON while being towed.
  - Both are replicated now, and the dash's emergency page waits out the winch. This predates the milestone, but pass 1
    edited the rule.
- **The berth's comments.** `build_seabed.py` overstated the ramps. The berth runs 2 m past each end of the quay (not a
  metre). Its floor rises about 19° on average, 28° at the steepest (not 24°), and tops out on the shelf's east slope
  1–2.5 m below the terrace: a 32° bank that a diver walks up. D-119 carries a correction note.
- **Kept:** a stale door press is dropped without a word while the lever still clunks. A stale press is always one the
  door has already satisfied (someone else moved it the way the presser wanted), so there is nothing to say.

**R2-6 †, POLISH (editor tooling).** `CancelStuckRuns` reopened the first build scene whenever the active scene's path
was empty, which would discard an untitled scene without a prompt. It now looks for the Test Framework's own scene by
name.

## Edge cases

**P2-5: quit and reload, on real input.**
- **Why.** Pass 1 reasoned that nothing the milestone adds is saved. The new scenario, `chapelquit`, checks it in
  three states:
  - under way at the helm;
  - halfway through the lockout at the collar, the water coming in;
  - moored with the airlock flooded and the hatch open, the diver on the quay with a piece in hand and one in the hold.
- **The quit** is the in-process one the PlayMode tests use between tests. The network shuts down (the session saves
  as it despawns, as on a quit to the desktop), the scene loads again, and a new solo session loads the save.
- **Each reload resumes as D-73, D-97 and D-106 say:**
  - the boat is in the cradle, and the dive is over and counted (3 → 2 → 1 → 0, audit day after the third);
  - there is no fee with fuel in the tank, and the tank holds what it held at sea;
  - the hold is kept, and the hands are empty (R1-8);
  - the airlock is as every expedition starts: dry, the hatch shut, the inner door open;
  - nothing lies at sea;
  - the toast says "Last session ended at sea. Back in the cradle. The dive counts.";
  - the next launch rolls the ruin again (15 pieces).
- **In the PlayMode suite** persistence is off, so a reload there starts a new expedition and only the reset is
  checked. The bot runs use the real save, and the owner's save was put back after each.

**R2-4 †, MINOR: edge-case checks that couldn't fail.** The reviewer read `chapeledge` for checks that pass while the
thing they name is broken:
- **Airlock spam.**
  - *Was:* under way the hatch refuses whatever the valve does, and no door was pressed, so "both doors stay shut"
    couldn't fail.
  - *Now, under way:* the valve and the hatch's lever are pressed in turn, and the hatch must never move.
  - *Now, moored, where the hatch may open:* the valve, the inner door's handle and the hatch's lever are pressed in
    turn twelve times in about five seconds, and the doors must never both be open.
- **The shelf's lip.** The depth reached was logged but not checked. It must now be at least 3 m.
- **The drops.**
  - The check was skipped when the roll left no light piece in the nave. The bot now lays one.
  - The quay's edge exercises the ground test, not the line-of-sight test. A second drop now faces the rood screen, in
    a bay still standing: a step ahead is over the chancel's floor behind 15 cm of wood, so only the line-of-sight test
    keeps the piece in the nave. (A 0.9 m stone wall wouldn't do: the point a step ahead is inside it, and the ground
    test already refuses. My first spot was the screen's fallen end bay, where the piece rightly went through.)
- **R1-1's state.** The scenario reproduced only the solo case, which the critique already called safe. It now puts a
  crewmate at the helm with the hatch open on the flooded airlock, empties the tank and holds C. The anchor must come up
  only after the hatch is shut and sealed, and no tow may fire.
- **The doorway.** The header claimed the hatch's doorway when it shuts, but nobody stood in it. Now the bot stands in
  the doorway and works the hatch's lever. The press is refused with "Someone is in the hatchway." and the hatch stays
  open; clear of the doorway, the same press shuts it. (Only the boat's own closes, the anchor's and the launch's seal,
  wait for the doorway to clear. My first version of this check expected the press to wait too.)
- **Not covered here:** the bot is the host, so the server's checks on other peers' requests (D-120, the stale door
  press) never run in a bot scenario. They are covered by reading and by the rules' tests. A two-machine session
  (milestone 6) is where they get exercised.

## Look and mood

**P2-2, MINOR: the kneeling figure read as a cairn.**
- **Evidence.** Pass 1's nave shot (04) has the figure before the rood screen, the mood piece of the nave, seen from
  behind: a stone cone with a ball on it, both capped in lime-green growth.
  - Renders of the mesh from four sides show why
    ([before and after](M2_Screenshots/pass_2/figure_kneeling_before_after.jpg)). The robe was one turned shape from
    the floor to flat shoulders, the hood a sphere, with growth on the shoulders and the hood's crown. From behind,
    nothing read as a person.
  - The face's black hollow sat inside the hood, so the hood's front showed through it as a grey hexagon.
- **Fix** (`build_chapel.py`, `figure` and `cowl`):
  - kneeling, the robe pools forward over the knees, the back bows 8° from the hips, a cowl falls down the back from
    the hood, and the soles show behind the hem, heels up;
  - the growth caps are gone (a crown patch alone read as a skullcap), and silt marks the hem;
  - the standing figure gets the cowl and the silted hem;
  - the face's hollow stands just proud of the hood;
  - the kneeling figure's collider is 0.16 m deeper, for the soles.
- **Cost.** The standing figure goes from 520 to 580 triangles and the kneeling one from 488 to 764. Seven are placed:
  +1,068 triangles.
- **Verified.** Pass 2's nave shot shows a hooded figure kneeling in prayer, hands joined, before the rood screen.

**P2-3, MINOR (pre-existing since the graphics passes): marine snow drawn as lit squares.**
- **Evidence.** Zoomed, pass 1's crypt and porch shots show flakes near the lamp as a soft dot inside a lit square.
- **Cause.** The snow uses URP's lit particle shader in its alpha mode with *preserve specular* on, the default.
  - URP then blends `One, OneMinusSrcAlpha` and multiplies only the diffuse by alpha in the shader
    (`_ALPHAPREMULTIPLY_ON`). The flake's specular and its fog cover the whole quad (`BaseShaderGUI.cs`,
    `ParticlesLitForwardPass.hlsl`).
  - The texture's alpha is fine: 0 at the corners.
- **Fix.** Straight alpha: preserve specular off, `SrcAlpha, OneMinusSrcAlpha`, the keyword off, in `LookBuilder`
  and in the material.
- **Verified.** No square in pass 2's crypt or porch shots.
- **P2-8, POLISH, recorded.** The hull's mesh decals (`M_Decal_Grime`) use the same blend with a little gloss. No square
  shows in any shot; it belongs to a look pass on the boat.

**P2-4, POLISH: hero shots that showed only the dark.**
- **The approach (01)** was taken from far out, where the hull is lost in the water. It is now taken from the quay by
  the collar's mast, with the boat alongside.
- **The seabed walk (05)** was first person toward the porch, 11 m off, with nothing lit in between. It is now taken
  from behind the diver's shoulder, the diver looking down the path into the lamp's pool, the porch beyond.
- **The moored boat (02)** lost its lit hatch in pass 2's first run. The view was still pitched down at the eagle from
  the first-person shot, so the lamp lit the ground. The bot now levels the view and looks at the hatch first.

**P1-6 (pass 1), still recorded.**
- The helmet lamp burns the brass eagle out at arm's length, in first person too (pass 2's shot 08).
- Moving the lamp's origin back would soften the near field. But the lamp casts no shadows, so it would then light the
  back of the diver's own helmet for everyone else.
- Left for a look pass with rendering layers.

## Feel and animation

**P2-1, POLISH: the first-person carry shot.**
- Pass 1's shot 08 showed the path but no eagle and no arms. The chapel bot now logs where the carried piece is on
  screen.
- Carrying, the eagle sits at the centre of the view, 0.79 m off, with the first-person arms drawn. Looked at (60°
  down), it fills the lower frame in both hands.
- Pass 1's shot was aimed wrong; nothing was missing in the game. When the diver looks ahead, the piece is below the
  frame, as a load held at the chest is.

**P2-6, MINOR: no gate on turning in place with a heavy piece.**
- Pass 1 gated the walk with the eagle, and the station's diver bot gates the turn in place empty-handed. A turn under
  the carry and grip layers was never measured.
- The chapel bot now turns 100° in place with the eagle and measures the slide on the ball, as the station's gate does.
- Result: mean 0.4 cm/s, worst contact 0.1 cm. The body steps round after the view, ending 2.4° off it (30° allowed).

## Economy

**P2-7, MINOR, recorded: D-106's free trip home is worth more at the chapel.**
- **The rule.** A quit at sea with fuel left resumes in the cradle with no charge (D-97, D-106). In the station's own
  waters that saved little. From the chapel it saves the trip home.
- **The numbers.**
  - In the chapel bot's dive the boat burns 103 L between reaching the collar and docking. About 7 L of that is the
    idle while moored, so the trip home is about 95 L and three minutes: $143 at the recommended $1.50/L, $190 at
    today's $2.
  - A solo crew's chapel haul is $602 and its dive burns 169 L. At $1.50/L a dive clears about $348, and a quit at the
    ruin adds $143 to it (+41%). At $2/L it clears $264, and a quit adds $190 (+72%).
- `chapelquit` confirms the rule works as D-97 and D-106 say: no fee, the dive used, the tank as it was.
- **Recommendation.** D-106 put the fix in milestone 7, so it stays. The cost is now measured, and it goes to the owner
  as a recommendation (GameplayLoop §15): on a resume at sea, burn the fuel for the trip home from the plotted ruin, and
  tow if the tank can't cover it. `selectedMapId` is already saved, so nothing new is written at sea.

## Performance

- Pass 2 adds 1,068 triangles (the figures), two replicated booleans, and a blend-state change on the snow (no cost).
- The hold latch is a value type and allocates nothing.
- The final capture is in M2_Chapel.md §7.

## Re-verification

- **Compile:** 0 errors.
- **EditMode: 79/79 + 4 explicit** (`run_084724_302`), with the new hold-latch test and the two extended ones. Scene
  scan BLOCKER 0, MAJOR 0; the chapel's MINOR islands unchanged at 65 (the new figures add none).
- **PlayMode: 14/14** (`run_102328_031`, 1,983 s), with the new
  `Chapel_QuitAndReload_UnderWayLockoutAndOutside_ThroughRealInput`.
  - The first full run (`run_092837_767`) was 13/14. The edge-case test failed two checks on the bot's own walking:
    after the drop facing the rood screen the piece lay at the diver's feet, below what the view can look down to, and
    with nothing picked up the quay's drop found nothing.
  - The bot now steps back before picking the piece up again, and the test passed on its own (`run_100948_093`).
- **`chapeledge`: 0 failed, 0 errors** on real input, every new check included:
  - the airlock spammed under way (the hatch never moved) and moored (never both doors open);
  - out of the berth in 46 s, and the shelf's lip 6.0 m down and back;
  - the drop facing the rood screen (at the feet, in the nave) and at the quay's edge facing the hull (0.04 m below the
    deck);
  - the bell's hole, and the hatch's doorway (refused, with the reason; clear of it, shut);
  - the stand-up mid-lift (the anchor stays down) and the dry tank with the hatch open, C held 8 s (the hatch shut before
    the anchor came up, the anchor up once, no tow);
  - the dock clearing 16 pieces.
- **`chapel`: 0 failed, 0 errors**, with the final pass 2 shots:
  - home in 179 s, 169.2 L for the dive, 0 impacts, 0 assists;
  - slide gates 0.8 (the walk), 0.6 (with the eagle) and 0.4 cm/s (turning with it);
  - the eagle at the view's centre in first person.
- **`chapelquit`: 0 failed, 0 errors** in all three states.
- **The other bots: 0 failed, 0 errors**, all first time: station, edge, ui, views, hero, doors and diver.
- The owner's save was restored after every run, same SHA-1.

**Open after pass 2:** no BLOCKER or MAJOR, so there is no third pass. Recorded: P2-7 (to the owner), P2-8, P1-6, and
from pass 1 R1-3, R1-8, P1-7 and P1-8.
