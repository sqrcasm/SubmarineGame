# Milestone 2, Pass 1 Critique

The first review of the chapel dive, after the first version (commits `df67e6b`…`ebf638b`). The brief asks each pass
to cover a list of edge cases (airlock spam, the hatch while unmoored or under way, lifting the anchor with a diver
outside, the shelf edge or leaving sight of the boat, getting stuck on geometry or in the hatch, dropping scrap outside,
quit and reload in each state, docking with loot left in the ruin) and the feel, the look and mood, the animation,
performance, level design, the economy, multiplayer safety and the code.

**Four sources of evidence:**
- **My own read** of what the milestone changed, against the brief's list.
- **A separate reviewer**, given only the brief and `git diff 31a39f2..ebf638b`, asked for failing scenarios with a
  file:line each. It made no edits. Its findings are marked †, and I checked each one against the code before
  accepting it. It found two of the three MAJORs.
- **A new bot scenario, `chapeledge`** (`PlaytestBot.ChapelEdge.cs`), which plays the edge cases on real input. The
  boat is placed beside the quay instead of sailed there (the `chapel` scenario sails it). Where getting stuck is the
  finding, its nav assists are off.
- **Measurements:** the perf capture's allocation profile, a slope map of the seabed around the site (faces steeper
  than the boots' 50° limit), and Blender's signed volume of the bell.

Severity follows D-08.

## Summary

| ID | Area | Severity | Issue | Fixed |
|---|---|---|---|---|
| P1-1 | Level design | **MAJOR** | A diver who steps off the quay into the berth has no way back up | Pass 1 (D-119) |
| R1-1 † | Correctness, multiplayer | **MAJOR** | With a dry tank at the collar, the held C fired the tow: the boat went home with the hatch open, and a diver outside was left with no warning | Pass 1 |
| R1-2 † | Correctness | **MAJOR** | Scrap set down facing the boat went through its hull into the berth | Pass 1 |
| P1-2 (also R1-7 †) | Multiplayer | MINOR | The boat's RPCs trusted any peer: anchor, tow, sonar, undock, lights | Pass 1 (D-120) |
| P1-3 (also R1-4b †) | Correctness | MINOR (half pre-existing) | A helm warning's acknowledgement never expired: leaving divers outside, and (since milestone 1) launching short of fuel | Pass 1 (D-121) |
| R1-4a † | Correctness | MINOR | Crew in the station counted as divers outside | Pass 1 |
| R1-5 † | Multiplayer, input | MINOR | Door presses were bare toggles: two presses at once opened a door and shut it again | Pass 1 |
| P1-4 (also R1-6 †) | Performance | MINOR | The valve's tag made a string every frame while the water moved | Pass 1 |
| P1-5 | Look | MINOR | The bell was inside out | Pass 1 |
| R1-7 † | Multiplayer | MINOR | The server didn't check drops for divers aboard, and refused anchors silently | Pass 1 |
| R1-3 † (rest) | Level design | MINOR | A cliff band 30–100 m south-east of the site, where it blends into the seabed | Recorded |
| R1-8 † | Correctness | MINOR (pre-existing) | Carried pieces vanish on a quit or a disconnect | Recorded (milestones 6–7) |
| P1-6 | Look | POLISH | From in front, the helmet lamp burns out the carried brass | Recorded |
| R1-9 † | Readability, code | POLISH | Wrong messages, stale docs, a duplicated window rule, no reason while sealing, footstep names read every step | Pass 1 |
| P1-7 | Edge case | — | Leaving sight of the boat: nothing tethers a diver | Recorded (milestone 3's hose) |
| P1-8 | Look | POLISH | The scene scan's MINOR islands in the chapel (65; 28 of them the path's loose stones) | Recorded |

What held, under the brief's list:
- **Airlock spam.** Eight presses of the valve in a second, under way: the water went one way and back, and both doors
  stayed shut (`chapeledge`). The reviewer found no ordering of valve, door and lever presses from different peers
  that opens both doors at sea †. A moving door counts as open, and the valve's press carries the phase its sender
  saw (D-96).
- **The hatch while unmoored or under way:** sealed, with "The outer hatch stays sealed while under way." (probe).
  While the anchor drops, seals or lifts it is refused too †.
- **The shelf's lip** north of the terrace: down 6 m of the 32° slope and back up in lead boots (probe).
- **The bell's hole** in the chancel floor: a diver who walks into it lands on the bell 3 m down, gets off it, goes
  round the crypt's pier and back up the stair (probe).
- **The hatch's doorway:** two round trips out and in through the open hatch, handed over both ways each time and
  never caught (probe). The interlock won't shut a door on someone standing in it.
- **Quit and reload in each state:** nothing the milestone added is saved (the anchor, the airlock, the doors, the
  ruin's roll), so a reload resumes as if the boat had come home (D-105). The hold survives, and the ruin rolls again
  at the next launch †. Hands are the exception (R1-8).
- **Docking with loot left in the ruin:** cleared, the piece dropped outside included (the chapel bot; the probe: 17
  pieces).
- **Late joiners** get the anchor, the airlock, the doors and the hands from replicated state †.

## Level design and the edges of the site

**P1-1, MAJOR: off the quay's edge into the berth, and no way back.**
- **Evidence.** In the probe's first run, on the first version's terrain, the diver walked off the quay's south end
  beside the boat and landed 8.4 m down. Walking back along the quay's face, it was stuck against the berth's wall after
  27 s: "the way back from the berth: not up … at (64.01, −69.40, 388.04)".
- **Cause** (`build_seabed.py`, `chapel_site`). Under the terrace's east edge the ground fell 7 m at once from
  z 368 to 454. That made an 86 m trench, longer than the quay's 32 m. Its ends were one 4 m grid cell each, 5.6–9 m
  high (55–66°). Its floor ran east down to the deep at 140 m.
  - Lead boots can't swim, the slope limit is 50°, and the step is 0.35 m.
  - The quay has no railing; its landing stage is at the edge.
  - The reviewer traced the only way out †: down to −100 m, north past z 454 and up the 32° slope. That is about
    200 m with 40 m of climbing, 6–10 minutes in the dark. It is not a hard soft lock, but no player would find it,
    so the dive ends there. The reviewer rated it MINOR; I rate it MAJOR for that reason.
- **Fix (D-119).** The berth runs the quay's length (z 398–434), and its floor climbs back to the terrace in a 16 m
  ramp past each end.
- **Verified.** Probe run 5: the diver walked off the same edge, along the quay's face and up the south ramp onto the
  terrace in 46 s. A slope map of the seabed shows the berth's banks are still steep beside the quay and along the
  ramps, as a quay's berth should be, but both ramp floors lead out.

**R1-3 † (the rest), MINOR: a cliff band south-east of the site.**
- **Evidence.** The slope map shows a strip of 51–73° faces along x 56–72 from z 296 to 360. That is where the site's
  east slope blends into the natural seabed: the blend's weight changes over just 6 m of drop.
- **Why it stays.** It is 30–100 m from anything a diver comes for. Its north end (z 368–384) is gentle, so a diver
  who falls there can walk out.
- **Tried and reverted.** Spreading the blend over 24 m of drop only moved the band 16–24 m east and made it longer
  (40 steep cells against 30).
- **Recorded.** A proper fix is a reworked site blend, when more ruins share the shelf.

**P1-7, leaving sight of the boat.** Nothing tethers a diver in lead boots: the whole seabed is walkable, and it
reaches the station's swim column, so a lost diver can walk the 400 m home †. Near the chapel the quay's beacon (30 m)
and the boat's lamps are the way back. With no air yet, being lost costs only time. Milestone 3's hose is the tether
the design calls for, so this is recorded there.

## Correctness and multiplayer

**R1-1 †, MAJOR: with a dry tank at the collar, the held C fired the tow.**
- **Scenario (co-op).** The boat is moored at the chapel, diver B is outside, the hatch is open and the airlock
  flooded.
  - The engine idles while moored (`ServerHoldAtCollar` burns at idle), so a long stay empties the tank.
  - The held C then fired the tow beacon before the anchor code ran (`PilotSeat.TickClamps` checked `CanCallTow`
    first), with no second hold for divers outside.
  - `ServerTow` cleared the mooring and teleported the boat home with the hatch open, against D-110's own reason ("the
    boat never moves with the sea door open"). B was left 100 m down.
  - The dash couldn't warn either: with no power the emergency page came before the moored page, which hides
    "DIVERS OUT".
- **Solo is safe:** the pilot is the only diver, and reaching the helm means the hatch was shut.
- **Fix.** `CanCallTow` is false while the collar holds the boat, so the held C lifts the anchor first (the hatch
  sealed, divers counted, the second hold), and the beacon comes once she is free. At a collar the dash shows the
  moored page first.
- **Verified.** The probe empties the tank while moored. The beacon isn't offered, holding C lifts the anchor and fires
  no tow, and once free of the collar the beacon is offered.

**R1-2 †, MAJOR: scrap set down facing the boat went into the berth.**
- **Cause.** `DropRpc` started its ray 0.8 m ahead of the diver and cast down against the world's static layer only.
  The boat is on the Submarine layer, so a diver at the quay's edge facing the hatch put the piece through the hull,
  or through the gap beside it, into the berth 7 m down. That is a natural thing to do: to leave the eagle for a
  crewmate, say.
- **Fix.** The piece goes a step ahead only when nothing is in the way there (the hull, a wall) and there is ground
  within a step below. Otherwise it goes down at the feet. The server now also refuses a drop from a diver aboard
  (R1-7).
- **Verified.** Probe: at the deck's edge 2 m from the landing stage, facing the hull, the piece lies 0.04 m below the
  deck. The first version of the fix only checked for the hull, and the piece still sank 5.2 m into the gap beside it.

**P1-2 (also R1-7 †), MINOR: the boat's RPCs trusted any peer.**
- **The flaw.** The anchor, the tow, the sonar, the undock and the lights took no sender, so a client could lift the
  anchor or fire the tow from anywhere. The helm's own input RPC already checked the seat.
- **Fix (D-120).** The helm's own controls answer only the seated pilot. The cabin's levers (the release lever, the
  lights) answer a diver aboard, as milestone 1 built them. The host may always ask, because the demo capture and the
  bots run on the server.
- When the server refuses an anchor, the reason now goes on the pilot's dash. Before, it only went to the log.

**P1-3 (also R1-4b †), MINOR, half pre-existing: a helm warning's acknowledgement never expired.**
- **The flaw.** Leaving divers outside (this milestone) and launching short of fuel (milestone 1) each took a second
  hold. Once warned, any later hold (minutes later, on another dive) went through without a word.
- **Fix (D-121).** A warning stands 8 s.

**R1-4a †, MINOR: crew in the station counted as divers outside.** Every diver not parented to the boat was counted,
so a crewmate who stayed home (or a late joiner, who spawns there) made every lift warn and the moored page show
"DIVERS OUT 1". Only divers in open water count now: underwater, outside an air pocket's column.

**R1-5 †, MINOR: door presses were bare toggles.**
- **The flaw.** Each airlock door has two triggers (the hatch's leaf and its lever; the inner door's leaf and its
  handle), so two crew pressing at once opened the door and shut it again. The interlock held.
- **Fix.** A press carries the state its sender saw, the server ignores a stale one, and a double press within 0.3 s
  counts once (D-94, D-96).

**R1-7 † (the rest), MINOR.** The server didn't check that a dropping diver was outside, so only the client stood
between scrap and the inside of the boat. It checks now.

**R1-8 †, MINOR, pre-existing: carried pieces vanish on a quit or a disconnect.**
- **The flaw.** Hands aren't saved. That is milestone 1's model (the hold is the safe place), but this milestone makes
  carrying at sea the core loop.
- **Recorded:**
  - for milestone 6: a disconnected diver's hands should drop where they stood, which needs a real two-machine
    session to test;
  - for milestone 7: death and loss decide what a quit at sea costs, and the resume message should name what was in
    hand.

## Performance

- **P1-4 (also R1-6 †), MINOR.** The valve's tag made a new string every frame while the water moved, and the
  interactor asks for it every frame while someone looks at the valve. Now there is one string per whole percent,
  made once.
- **Footsteps (R1-9 †)** read `Object.name` on every step (twice a second, not every frame). Each collider's surface
  is now cached.
- The first version's capture already caught and fixed `DiverStance`'s per-frame allocations (M2_Chapel.md §7).
- Pass 1 adds no geometry, lights or materials. The seabed's triangle count is unchanged (the ramps reshape it), so the
  milestone's capture stands.

## Look, feel and animation

**P1-5, MINOR: the bell was inside out.**
- **Evidence.** In the crypt shots the bell read as a black, glossy shape with pale bands floating on it. Blender's
  signed volume of its verdigris faces was −0.95 m³.
- **Cause.** Its lathe profile ran crown, outside, lip, inside. `blib.lathe`'s normals face the right of the
  traversal, so they pointed in, and the black inside showed through the culled outside.
- **Fix.** The profile is reversed: +0.97 m³, and the pass 1 crypt shot shows a green-bronze bell.

**P1-6, POLISH: the helmet lamp burns out the carried brass from in front.**
- **Evidence.** The first version's front three-quarter shot of the eagle was a white blob under the lamp. From behind
  it reads (pass 1 shot 07), and the side-on strip shows it held at the chest.
- **The first-person check.** The first-person shot (08) looked only 22° down, so the eagle is below the frame. It is
  retaken in pass 2, about 50° down.
- **Recorded** for a look pass that gives the lamp a softer near field. The hero shot is taken from behind.

**The slide gates and the strips.**
- The in-game slide gates hold after pass 1 (§Re-verification).
- Pass 1 adds a side-on strip of the diver carrying the eagle at 62% pace (`strip_carry_eagle_*`), lit for review, to
  go with the empty lead-boot strip.

**Mood.** Placing the glow (D-118) and moving the hero shots fixed the first version's empty nave:
- the kneeling figure before the rood screen, with the altar's crosses glowing beyond;
- the bell on its shoulder under its hole;
- the boat's beams coming up the berth.

## Code (R1-9 †, POLISH, all fixed in pass 1)

- **Messages:**
  - the inner door said "flooded" while the airlock was still flooding;
  - docked, the hatch said "Draining." in any wet phase, and the valve offered "Turn back to flood" where flooding is
    refused;
  - the dash showed "SEALING THE HATCH_" with no reason while it waited on someone in the doorway. It now adds "KEEP
    THE DOORWAY CLEAR".
- **Duplicated rules.** The dash's collar row had its own copy of the window's placement, height and heading tests. It
  now asks `MooringRules` for the fault and only words it, sharing `HeightExcess`. The window velocity's expression
  was in three places; it is now one property.
- **Docs and names.** The comments on `ServerClearSea` (it also runs at the launch) and `IsAnchoring` (it includes
  sealing) are corrected. `requiresDocked` is now only the outer hatch's fallback, and its tooltip says so. The
  moored warning ignored the pitch keys.

## Re-verification

- **Compile:** 0 errors.
- **EditMode: 78/78 + 4 explicit** (`run_062834_836`), the two new tests included. Scene scan BLOCKER 0, MAJOR 0.
- **PlayMode: 13/13** (`run_064123_507`, 1,879 s), the new
  `Chapel_EdgeCases_BerthShelfHatchDropTowAndDock_ThroughRealInput` included.
- **`chapeledge`: 0 failed, 0 errors** on real input:
  - the valve spammed under way and the hatch under way;
  - out of the berth in 46 s, and the shelf's lip;
  - the drop facing the hull (0.04 m below the deck);
  - the bell's hole and two round trips through the hatch;
  - the dry tank at the collar (no tow; the anchor lifts, then the beacon is offered);
  - the dock clearing 17 pieces.
- **`chapel`: 0 failed, 0 errors** on the new terrain:
  - out in 103 s on 66.2 L, home in 179 s, 169.1 L for the dive;
  - 0 impacts, 0 assists;
  - the slide gates 0.8 and 0.6 cm/s mean.
- **The other bots: 0 failed, 0 errors** (station, edge, ui, views, hero and doors).
  - `diver` failed one frame-timing gate on the first clean run (the turn in place's worst contact drifted 2.4 cm
    against the 2.0 cm gate) and passed on its re-run. Pass 1 changed only how its footsteps look up a surface.
  - The first batch ran beside a stuck PlayMode run and was repeated (M2_Chapel.md §4).
- The owner's save was restored after every run, same SHA-1.

**Open after pass 1:** no BLOCKER or MAJOR. Recorded: R1-3's cliff band, R1-8 (milestones 6–7), P1-6, P1-7
(milestone 3) and P1-8.
