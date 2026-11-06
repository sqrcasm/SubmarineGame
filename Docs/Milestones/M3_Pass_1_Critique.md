# Milestone 3, Pass 1 Critique

The first review of the air banks, after the first version (commits `5a1ef79`…`74cb8fa`) and the owner's three decisions
(D-134 to D-136). There was no separate brief for this milestone (M3_AirBanks.md, "Scope"), so the edge cases come from
the scope: the recall horn with and without divers out; zero in every place a diver can be (the water, the airlock
mid-cycle, the cabin, the helm, the station's pool); the bottle and the stale cabin; blackouts in the airlock, at the
helm and while carrying; the whole crew's tow; quit and reload at low air and at zero; the pump at its edges; the launch
warning and the checklist; and multiplayer trust. Then the feel, the look, performance, the economy and the code.

**Four sources of evidence:**
- **My own read** of what the milestone changed, and of the first version's shots, zoomed in where something looked
  wrong.
- **An independent reviewer**, given the scope, GameplayLoop §6.1 and §6.6 and `git diff 4f97b6a..74cb8fa` of the code,
  asked for failing scenarios with a file:line each. It made no edits. Its findings are marked †, and I checked each one
  against the code before accepting it. It found the one MAJOR, which I had reached from the other side while tracing
  the hatch.
- **A new bot scenario, `airedge`** (`PlaytestBot.AirEdge.cs`), which plays the edge cases on real input, with its
  PlayMode test. The boat is placed beside the quay instead of sailed there (the `air` scenario sails it). Its first run
  found P1-1.
- **Measurements:** the sleeve's cross-section under the wrist gauge's strap, baked from the skinned arms in the reading
  pose (a new report in the `wrist` bot), and the balance simulation on the owner's decisions.

Severity follows D-08.

## Summary

| ID | Area | Severity | Issue | Fixed |
|---|---|---|---|---|
| R1-1 † | Multiplayer | **MAJOR** | The server never knew a remote diver had blacked out: a body in the hatchway held the hatch open, and the pilot could neither seal it nor leave the quay | Pass 1 |
| P1-1 (also R1-3 †) | Correctness | MINOR | The whole crew's tow took a moored boat home with the hatch open; in the cradle the flooded airlock never drained and the inner door stayed locked | Pass 1 |
| R1-2 † | Correctness | MINOR | Any breath from the bottle reset the stale cabin's clock: a dip into the flooded airlock bought a fresh 90 s of grace, as often as the bottle allowed | Pass 1 |
| R1-4 † | Economy | MINOR | A quit at zero air was a free rescue | Pass 1, with D-134 (rest recorded) |
| P1-2 | Look | MINOR | The wrist gauge's strap was buried in the sleeve, and the case sat off the forearm's ridge | Pass 1 |
| R1-5 † | Multiplayer | MINOR | Where a diver breathes is the client's claim; any peer could send another diver's blackout or waking | Pass 1 (the RPCs); recorded (the classification, milestone 6) |
| R1-6 † | Tests | MINOR | Bot checks that couldn't fail: the horn's minute, the lamp at empty, the receipt | Pass 1 |
| R1-7 † | UI | POLISH | The Assist mirror's AIR stayed amber at empty | Pass 1 |
| R1-8 † | Readability | POLISH | Drowning in the flooded airlock was told the cabin's air gave out | Pass 1 |
| R1-9 † | Readability | POLISH | The launch warnings were cut on the dash's two rows ("…HOLD C AGAIN TO") | Pass 1 |
| R1-10 † | Feel | POLISH | A launch at empty went to sea without a word | Pass 1 (the cabin's release lever recorded) |
| R1-11 † | Correctness | POLISH | A relaunch within 3 s of docking took a blacked-out crewmate through the next dive still down | Pass 1 |
| P1-3 | Look | POLISH | The stale cabin's shot, 20 s in, showed hardly any narrowing | Pass 1 (the shot) |
| P1-4 | Look | POLISH (pre-existing) | Close up, the first-person sleeve shows dark tears | Recorded |
| P1-5 | Edge cases | — | The milestone's edge cases had been played only through the `air` scenario's two dives | Verified on real input (`airedge`) |
| P1-6 | Multiplayer | — | Two-machine co-op is still untested | Recorded (milestone 6) |

What held, under the scope's list (the reviewer's trace † and `airedge`):
- **The horn.** A crossing is reported only on a fall, and the pump is refused at sea, so nothing re-arms it †. With the
  diver aboard and nobody in the water, the three blasts are heard and the horn doesn't repeat in 65 s (`airedge`).
  The repeat counts only time with someone in the water below the reserve, and pauses when the last diver is back †.
- **Zero by place.** The pool, the swim column and anything while the boat is docked count as station air. In the
  airlock the cabin-or-water switch follows the chest's level, and seated at the helm counts as the cabin †. At empty,
  flooding the airlock put the diver on the bottle and draining it put them back in the stale cabin (`airedge`).
- **The bottle.** It doesn't refill aboard at zero, a part-used bottle keeps its level (43.5 s of 60 after a dip), and it
  refills aboard as soon as the banks hold air (`airedge`, †).
- **The pilot's blackout.** The seat is let go and the input zeroed, the throttle eases to 0 and the depth hold stays on.
  At Sealing or Lifting the anchor stays down (D-122) †. At the helm under way the pilot blacked out, let go of the seat,
  and the tow came (`airedge`).
- **Carried pieces.** Aboard (the airlock included) they go to the hold; outside they fall to the bottom and are cleared
  at docking †. Blacked out on the quay, the piece lay at the diver's feet, 0.04 m below them (`airedge`).
- **Two blackouts at once, or the pilot last:** the tow fires once and charges once (`docking`, `towPaid`) †.
- **The pump.** The sender, the terminal, the dock and the price are checked; it clamps to the banks' space and caps a
  partial charge at the money; the rounding carry, the double-press guard and the difficulty's price hold †. Full banks
  offer no charge; with $20 the charge to 200 bar bought 23.5 m³ and nothing more (`airedge`).
- **The launch and the checklist.** All seven lamps are serialized, and the fuel and air second holds chain within
  their 8 s windows †. At empty the air step is open and the launch takes the second hold (`airedge`).
- **Replication.** `netBreath` is server-written, and late joiners get the banks' level and each diver's breath and
  flags †.
- **The save.** Version 2 → 3 marks the banks unknown and the resume charges them full; `ResetToNew` and `Clone` carry
  the new fields †.
- **Per frame:** no new allocations †.

## Correctness and multiplayer

**R1-1 †, MAJOR: the server never knew a remote diver had blacked out.**
- **Scenario (co-op).** A client's diver drowns on the doorstep or in the outer half of the flooded airlock. The host,
  at the helm, holds C to lift the anchor.
  - The hatch never shuts, so the anchor waits at Sealing ("KEEP THE DOORWAY CLEAR"). Standing up drops it back to
    Moored (D-122), and there is no other way off the quay.
  - A third diver who reaches the flooded airlock can't drain it either: the valve needs the hatch shut.
  - Only the pilot's own stale-cabin blackout, at most 210 s later, ends it, through the tow and its fee.
- **Cause.** `DiverController.IsDead` was the owner's local flag, set by `Kill()` on the owner's machine only. The
  doorway's interlock (`SubDoor.Obstructed`), the helm's seat request and the divers-outside count all asked it on the
  server, so a remote crewmate's body counted as a diver standing there. Before this milestone nothing killed a diver,
  so nothing showed it. I reached it from the hatch's side, tracing P1-1, before the reviewer's report came in.
- **Fix.**
  - `IsDead` is true on every peer: the owner's flag, the replicated flags for everyone else, and on the server its own
    copy of the breath.
  - The server lets go of the helm itself when a seated diver blacks out (`PilotSeat.ServerVacateFor`), instead of
    waiting for the owner's stand-up request.
- **Verified:** by reading, and in `airedge` for the host (the pilot's blackout lets go of the seat). The bots run as the
  host, so a remote body in the doorway is exercised only in a two-machine session (milestone 6).

**P1-1 (also R1-3 †), MINOR: the whole crew's tow took the boat home with the hatch open.**
- **Evidence.** `airedge`'s first run: a blackout on the quay with the hatch open on the flooded airlock. The tow
  brought her home "the airlock Flooded, the hatch open", and 20 s in the cradle later the airlock was still flooded.
- **Cause.** `ServerTow` cut the anchor and left the hatch as it was. Milestone 2's rule is that the boat never moves
  with the sea door open (D-110): lifting the anchor seals first, and the tow beacon waits for the anchor (pass 1,
  R1-1). The whole crew's tow (D-127) was the one way round it. In the cradle the station's pumps drain a flooded
  airlock only behind a shut hatch, so the next crew found the inner door locked ("The airlock is flooded. Drain it
  first.") until someone shut the hatch by hand.
- **Fix.** The tow shuts the outer hatch as it takes the line. Nobody standing is left at sea to be in the doorway, and
  after R1-1 bodies don't hold it open.
- **Verified** (`airedge`): the tow shut the hatch, the airlock drained in the cradle, and the inner door may open.

**R1-2 †, MINOR: the bottle reset the stale cabin's clock.**
- **The flaw.** A diver in the water at empty breathes from the bottle, and that step cleared the stale timer. At zero a
  pilot could sail 85 s, flood the airlock past their chest, drain it again and come back to a fresh 90 s of grace, for a
  second or two of bottle each time.
- **Fix.** On the bottle the stale clock waits; only fresh air (the station, or banks with air) clears it. The bottle's
  clean air still eases distress, as before.
- EditMode `Breath_InTheWaterWithAir_DoesNotRechargeTheBottle_AndTheBottleDoesNotResetTheStaleCabin` (it asserted the
  reset before).

**R1-5 †, MINOR: the client's claims.**
- **Blackout and waking.** `BlackoutRpc` and `ReviveRpc` went to the diver's owner from any peer, so a modified client
  could down a crewmate on their own screen, with no waking from the server. Both now answer only the server.
- **Where a diver breathes** comes from the owner's flags (lead boots) and parenting, and the depth from the owner's
  position. A modified client could claim the station's air at the ruin. The server has the position and `WaterWorld`
  and could class divers itself. That belongs with the two-machine session (milestone 6), where the other client claims
  (D-120's checks) are exercised: recorded.

**R1-11 †, POLISH: a relaunch within 3 s of docking.** Waking waits 3 s in the cradle. A pilot who launched inside that
window took a blacked-out crewmate through the next dive still down. Everyone still down now wakes as the boat leaves the
cradle.

## Economy

**The owner's decisions, applied** ("make whatever decision you recommend").
- **D-135: fuel $1.50/L** (it was $2). A one-diver chapel haul spends 34% on fuel (46% at $2). A solo crew that botches a
  dive every cycle makes Q2 at the chapel 42% of the time, against 8% at $2.
- **D-136: solo and pair quotas ×0.65** (they were ×0.6 and ×0.85). Both send one diver and haul $641 at the chapel.
  - Solo: Q3 at the chapel alone 7% (target at most 10%; 38% at ×0.6), Q4 with the foundry 99%.
  - A pair at ×0.65 is measured the same (a new row in `Report_AirModelAndCrewSweep`).
  - The intended crew is unchanged: $908 a dive, Q1 with a botch 100%, Q3 at the chapel alone 0.3%.
- **D-134: a session that closed at sea sails home from the plotted ruin when it resumes** (it replaces D-106).
  - The trip's fuel at the planned cruise (66 L from the chapel) and the boat's air for its minutes (9.3 m³) are
    burned.
  - A tank that can't cover it runs dry on the way, and the tow brings her the rest for its fee. A tow already paid for
    isn't sailed as well.
  - The toast says what the trip burned: "Last session ended at sea. Sailed home: 66 L of fuel and 16 bar of air. The
    dive counts."
  - EditMode: the trip home, running dry on the way, and a paid tow not sailed again. On real input, `chapelquit` and
    `airedge` check the tank and the banks after each reload.

**R1-4 †, MINOR: a quit at zero air was a free rescue.**
- **The flaw.** The crew's breathing isn't saved, and the resume charged the tow only for a dry tank or a breach. A crew
  in a stale cabin at zero, or a diver on the bottle, could quit and come back in the cradle with everyone breathing and
  no fee.
- **Fix, with D-134.** The resumed boat gets only as far as her crew can breathe: the banks, then the stale cabin's 90 s
  of grace and 120 s of harm. A trip home longer than that ends in the whole crew's blackout on the way, and the tow ("The
  air gave out on the way home: towed, fee $X"). EditMode
  `Resume_AtSeaWithTheBanksEmpty_SailsHomeInAStaleCabin_ButNoFurtherThanTheCabinAllows`.
  - From the chapel the trip home at the planned cruise is 93 s, inside the 210 s, so a crew at zero sails home, as it
    would have. From the foundry (211 s) it would not.
- **Recorded:**
  - The stale time already spent isn't saved, so the resume starts the crew's stale clock fresh, in their favour.
  - The save is written on every transaction and on a quit, not every second at sea, so a killed process (not a quit)
    resumes from the last save's fuel and air. Fuel has done the same since milestone 1. Both belong with what a quit at
    sea costs, milestone 7.

## Look and feel

**P1-2, MINOR (known from the first version): the wrist gauge's strap.**
- **Evidence.** The first version's wrist shot showed the brass case on the cuff and no strap. A new report in the
  `wrist` bot bakes the first-person arms in the reading pose and measures the sleeve's distance from the strap's axis
  around the band.
  - On the thumb side the sleeve stood 9–13 mm outside the 52 mm strap (model units, drawn at 1.25×), so the band was
    buried in the cloth.
  - On the little finger's side it fell to 29–46 mm, so the case's outer edge overhung the forearm.
  - The cause: the gauge sat on the back of the hand's line, and the forearm's ridge is off it toward the thumb.
- **Fix.** The smallest circle round the sleeve's cross-section under the band's arc is 53.9 mm, centred 12.5 mm toward
  the thumb (model units).
  - The strap is now 55.5 mm (`build_wrist_gauge.py`, re-exported; 962 triangles, as before).
  - The gauge sits 15.6 mm toward the thumb and 6.9 mm further out (`DiverWristGauge.thumbward`, `cuffRadius`, in the
    prefab).
- **Verified.** The `wrist` bot's new check: the sleeve reaches 53.9 mm under the band, the strap 55.5. The pass 1 shot
  shows the leather band under the case and down the forearm's flank; the dial still reads upright, 26° off the eye.

**P1-3, POLISH: the stale cabin's shot.** At 20 s, the first version's shot showed hardly any narrowing: the headache is
mild by design for its first minute and a half. The `air` bot now also takes the shot halfway through the harm
(`03b_stale_cabin_harm`), where the narrowing and the greying show.

**P1-4, POLISH (pre-existing): the first-person sleeve's dark tears.** Close up, the canvas sleeve of the first-person
arms has dark, ragged patches, in the first version's wrist shot and in pass 1's alike. They are the arms model's own,
from before this milestone. Recorded for an art pass on the diver's arms.

**R1-7 †, R1-8 †, R1-9 †, R1-10 †, POLISH:**
- **The Assist mirror's AIR** was coloured only when its rounded reading changed. The reading reaches 0 while there is
  still air, so at empty it stayed amber. It is keyed on the reading and its alarm state together now.
- **The blackout's words** are chosen by how the air ran out, which the server sends with the blackout. A diver who
  drowned in the flooded airlock, inside the boat, was told "The cabin's air gave out".
- **The launch warnings** wrapped past the dash's two rows of 26 with three-digit readings. They read "Air 150 bar, need
  197. Hold C again to launch." and "Fuel 140 L, trip 133 L. Hold C again to launch." now; the fuel one has been cut
  since milestone 1.
- **A launch at empty** said nothing, because the banks never cross a line at sea. The banks-empty word is said once she
  is out of the cradle (`airedge`). *Recorded:* the cabin's red release lever launches without the fuel or air warning,
  as it has since milestone 1.

## Tests

**R1-6 †, MINOR: bot checks that couldn't fail** (`air`):
- *The horn a minute later*: the gap was only logged, so a horn that sounded again at once passed. It must be within 5 s
  of the minute, and one blast.
- *The dash at empty*: every page has "AIR" on it, and the lamp is lit at the reserve too. It must say EMPTY, and the
  lamp must blink (its level swing over 1.5 s).
- *The receipt*: the fuel's slip, printed a few seconds before, still hung there. The check reads this charge's own
  slip ("COMPRESSED AIR …").

**P1-5: the edge cases on real input.** `airedge` plays, in about five minutes:
- the pump at its edges;
- a launch at empty, the wrist key refused at the helm, the word out of the cradle;
- the airlock flooded and drained at empty, the bottle kept and not refilled;
- the recall heard aboard with nobody out, no repeat, and the bottle refilled when the banks hold air;
- a blackout on the quay with a piece in hand (the wrist key refused carrying and blacked out), the piece at the feet,
  the tow shutting the hatch, the airlock drained in the cradle, waking, the sea cleared;
- a blackout at the helm under way;
- a quit at empty on the bottle and the reload: the trip home burned, the banks still empty, a fresh breath, the
  checklist's air step open.
Its PlayMode test is `Air_EdgeCases_PumpLaunchAirlockRecallBlackoutsAndQuit_ThroughRealInput`.

**P1-6: two-machine co-op is still untested.** The bots run as the host. R1-1's and R1-5's paths, the tow counting only
the crew at sea, the recall subtitle's reach and the server's sender checks are covered by reading and the rules' tests
until milestone 6's two-machine session.

## Performance

- Pass 1 adds no geometry: the strap's triangle count is unchanged (962).
- `IsDead` reads a replicated byte. `ServerWakeTheDown` runs once per launch, and the banks-empty word once per dive.
- The strap-fit report bakes the skinned meshes, but only in the `wrist` and `air` bots' raised-wrist checks.
- The milestone's capture (M3_AirBanks.md §7) stands; the final capture is taken at the end of the milestone.

## Re-verification

- **Compile:** 0 errors (the two warnings predate the milestone).
- **EditMode: 96/96 + 5 explicit** (`run_082859_488`), the three new tests and the two rewritten included. The scene
  scan's test is among them: BLOCKER 0, MAJOR 0. The balance sweeps on the decided data: `run_080050_262` and
  `run_085347_890`.
- **PlayMode: 15/16** (`run_085542_083`, 2,991 s), the new `Air_EdgeCases_…` included.
  - The one failure was milestone 1's contract test, 18 checks on its own setup. Its audit hold was $600, sized to the
    old solo quota; at ×0.65 the quota is $650, so the crew was $19 short of an audit it should meet, and every later
    check followed from that.
  - The hold is now sized to the quota, and `quota` passed alone, 0 failed.
- **On real input, 0 failed, 0 errors:**
  - `air`, with the tightened checks: the receipt read "COMPRESSED AIR 140 BAR"; the horn sounded again 60 s later,
    once; the lamp at empty swung 0.42–1.00; the strap check passed on the quay too.
  - `airedge`, second run (the first found P1-1).
  - `wrist`, three runs: the strap measured before, its cross-section saved, then after the refit.
  - `chapelquit`: "Sailed home: 66 L of fuel and 16 bar of air" after each reload, the tank and the banks less the
    trip.
    - Its first run failed 5 checks in its third state: the scenario never refuelled, and after two trips home the
      third launch went out on 6 L. The game was right (she ran dry on the way and was towed).
    - The scenario now fills the tank before each launch.
  - `quota`.
- **Not run in pass 1:** station, edge, ui, views, hero, doors, diver, helm, chapel and chapeledge. All but
  `chapeledge`'s and `chapel`'s bot runs are covered by the PlayMode suite above, and every bot runs on the final code
  after pass 2.
- The owner's save was restored after every run, same SHA-1.

**Open after pass 1:** no BLOCKER or MAJOR. Recorded: the classification of where a diver breathes (R1-5, milestone 6),
the resume's fresh stale clock and a killed process's last save (R1-4, milestone 7), the cabin's release lever (R1-10),
the sleeve's tears (P1-4), and two-machine co-op (P1-6).
