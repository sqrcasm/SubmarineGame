# Milestone 3, Pass 2 Critique

The second review of the air banks, after pass 1 (commits `abfca9a`…`db4ff7d`). It covers the same ground as pass 1
(the scope's edge cases, then the feel, the look, performance, the economy, multiplayer safety and the code), with fresh
eyes on what pass 1 and the owner's decisions changed.

**Four sources of evidence:**
- **My own look at pass 1's shots**, zoomed in where something looked wrong, and the wrist gauge as everyone else sees
  it: pass 1 had judged the strap only in first person.
- **A second independent reviewer**, given the scope, the pass 1 critique and `git diff 523e2b9` of pass 1's code (the
  working tree, before it was committed). It was asked for regressions in pass 1's own changes and for anything still
  open in the milestone's runtime code. It made no edits. Its findings are marked †, and I checked each against the code
  before accepting it. It found no BLOCKER or MAJOR.
- **Two new quit states in `chapelquit`**, for the resume paths pass 2 changed: in the cradle's grip, and deep in a stale
  cabin at empty. `airedge` gains a launch below the reserve.
- **Third-person shots of the wrist gauge** from the `wrist` bot: raised, arm down, and along the forearm.

Severity follows D-08. No BLOCKER or MAJOR was found, so there is no third pass.

## Summary

| ID | Area | Severity | Issue | Fixed |
|---|---|---|---|---|
| R2-1 † | Economy | MINOR (new in pass 1) | A session closed while the cradle's winch drew her in was charged the trip home from the ruin, and towed if the tank was short of it | Pass 2 |
| R2-2 † | Correctness | MINOR | The bottle drained the stale cabin's harm six times faster than the cabin filled it, so a dip into the flooded airlock still bought minutes | Pass 2 |
| R2-3 † | Multiplayer | MINOR | A crewmate at the board could re-plot the course while the boat was out | Pass 2 |
| R2-4 † | Economy | MINOR | Pass 1's limit on a quit at zero air almost never applied: the crew's stale time wasn't saved | Pass 2 |
| R2-5 † | Tests | MINOR | Checks that couldn't fail, or didn't test their fix | Pass 2 (one recorded) |
| R2-6 † | Readability | POLISH | A broke crew's tow said it had sailed home | Pass 2 |
| R2-7 † | Feel | POLISH | A launch below the reserve never sounded the recall, and the horn's minute carried over from the last dive | Pass 2 |
| P2-1 | Look | — | The strap had only been judged in first person | Verified (the shots); the band's ends at the forearm's flanks recorded, POLISH |

What held, from the reviewer's trace of pass 1's changes †:
- **`IsDead`'s readers.** The interactor, the breathing audio and the air effects run only for the owner, and on the
  host the owner's flag and the server's breath turn true in the same tick. The animator reads the owner's own flags for
  the owner and the replicated ones for everyone else. The helm, the doorway's interlock and the divers-outside count
  now see a remote body, on the host and on a client pilot. A revived remote diver reads as down on the server for one
  round trip, which only delays a crewmate taking the helm.
- **Letting go of the helm at a blackout** works whichever message reaches the client first; the dying pilot's late
  stand-up request can't unseat a new pilot, and their late input and beacon requests are refused.
- **The tow shutting the hatch.** The beacon needs the anchor up and a breach can't happen at a collar, so the tow's
  other callers always find the hatch shut. A close waits while a living diver stands in the doorway, and the whole
  crew's tow can't fire with a living diver aboard or in the water.
- **Waking at the launch** runs only from `BeginLaunch`, which needs the boat docked, so never during the tow's winch,
  and it can't double up with the wake in the cradle.
- **The banks-empty word** is said once per dive: one flag covers the crossing and the launch at empty, it resets only
  in the cradle, and it waits out the lowering.
- **The stale clock** can't stick: everyone breathes the station's air once she is docked.
- **`SailHome`'s edges:** a paid tow, a dry tank and a breach skip it; an unknown map id is replaced before the resume;
  zero speed or distance return early; the banks never go below zero; a version 2 save is charged full and then the
  trip's air drawn; and the boat spawns with the fuel and air after the trip.
- **The tightened `air` checks** can fail, and the new EditMode tests' numbers check out against the test data.
- **The data** (`GameConfig.asset`, the field defaults, `DataAssetBuilder`) agree on $1.50 and {0.65, 0.65, 1}.

## Economy and correctness

**R2-1 †, MINOR (new in pass 1): a quit in the cradle's grip.**
- **Scenario.** Home from the chapel with 54 L left, the boat is in the cradle's winch for its 6–12 s when the session
  closes. The dive is still under way in the save (only the winch's end clears it), so the resume sailed her home from
  the ruin: 66 L asked of a 54 L tank, so she "ran dry on the way" and was towed for a quarter of the funds. Before D-134
  this was free.
- **Fix.** When the cradle takes her, the ledger marks her home (`ExpeditionState.homeWinch`) and the save is written at
  once. A resume in that state has no trip to sail and nothing to pay, and says "Back in the cradle". A tow's winch still
  reads as a tow, charged once.
- **Verified.** EditMode `Resume_InTheCradlesGrip_IsHome_WithNoTripAndNoFee`; `chapelquit`'s new fourth state quits
  while the winch draws her in.

**R2-4 †, MINOR: pass 1's limit on a quit at zero air almost never applied.**
- **The flaw.** Pass 1 let the resumed crew breathe the banks and then a fresh 210 s of stale cabin. The chapel's trip
  home is 93 s, so it never applied there, and at the foundry (211 s) 0.11 m³ in the banks cleared it. A crew three
  minutes into the stale cabin, or a diver drowning outside, could still quit and come home free.
- **Fix.** The boat writes, every step at sea, how long the crew still standing could breathe once the banks are empty,
  the longest of them (`DiverBreath.SecondsLeft`: in the water the bottle first, then the stale cabin's grace and harm
  left; drowning, what the meter has left). The save carries it (`crewAirLeft`), and the resume sails her only as far as
  that and the banks allow.
- **Verified.** EditMode `Resume_DeepInAStaleCabin_IsTowedWhenTheTripOutlastsTheCrew` and
  `Breath_SecondsLeft_IsWhatTheDiverCouldStillBreatheAtEmpty`; `chapelquit`'s fifth state, three minutes into a stale
  cabin at the chapel: "The air gave out on the way home: towed".
- **Still recorded:** a killed process (not a quit) resumes from the last save, as fuel always has (milestone 7).

**R2-2 †, MINOR: the bottle drained the stale cabin's harm.**
- **The arithmetic.** The distress meter drained in 20 s on the bottle and fills in 120 s in a stale cabin, so each
  second on the bottle bought back six of harm. After pass 1's R1-2 a dip no longer reset the grace, but 20 s of bottle
  in the flooded airlock still bought two minutes, up to six on one bottle.
- **Fix.** On the bottle the harm waits, as the stale clock does; only fresh air drains it.
- EditMode `Breath_TheBottleDoesNotDrainTheStaleCabinsHarm`.

**R2-3 †, MINOR (co-op): the course re-plotted at sea.** The board offered its destinations while the boat was out,
and `SelectMap` didn't ask. A crewmate in the station could re-plot the chapel while she was at the foundry, which
switched her guidance at sea and what a resume would charge. The course now stands until she is home: the server
refuses ("The boat is out. Her course stands until she's home.") and the board doesn't offer it. EditMode
`SelectMap_WhileADiveIsUnderWay_IsRefused`.

**R2-6 †, POLISH: a broke crew's tow.** The resume's toast read the tow off the money taken, and the tow never takes more
than the crew has. A crew with nothing left read "Sailed home". The resume now says whether she was towed
(`ResumeTowed`), and the toast is worded from that. EditMode `Resume_ABrokeCrewsTow_IsStillATow`.

**R2-7 †, POLISH: a launch below the reserve.**
- The three blasts came only from a crossing at sea, so a boat launched below the reserve (the second hold) never sounded
  them. Once she is out of the cradle she now sounds them once.
- The horn's minute was never reset in the cradle, so the first single blast came anywhere from 0 to 60 s after a diver
  went in, depending on the last dive. It starts over in the cradle.
- `airedge`: launched at 40 bar, the three blasts once she is out, and not again with nobody in the water.

## Tests

**R2-5 †, MINOR: checks that couldn't fail.**
- *The stale clock across the airlock dip* (`airedge`) was logged, not checked. It is checked now: it waited, not reset.
- *The strap fit* skipped its check without a word when no arms vertex fell under the band. It checks that the arms were
  measured.
- *The breath after a reload at empty* ("breathing free with a full bottle") couldn't fail: a new session always spawns
  a fresh diver. It is logged now. "The banks are still empty" stays: it fails if the resume refills them.
- *A possible flake:* `airedge`'s sixth step launched on the starting tank against a round trip of nearly the same, so a
  slow run would have met both warnings and never launched. It fills the tank first.
- *Reloads in the PlayMode suite:* persistence is off there, so the trip home's checks run only in the bot runs with a
  save. That is by design (milestone 2, pass 2), and the bot runs carry them.
- *Recorded:* `airedge`'s "lets go of the seat" passes on the host with or without the server letting go itself (R1-1's
  `ServerVacateFor`), because the host's own stand-up comes first. A remote pilot's release needs the two-machine session
  (milestone 6).

## Look

**P2-1: the wrist gauge as everyone else sees it.**
- **Why.** Pass 1 fitted the strap to the first-person arms in the reading pose, and judged it there. A crewmate sees the
  body's own mesh, mostly with the arm at the side. The owner's gauge is hidden whenever their first-person arms are, so
  the bots' third-person view (the owner's body drawn for review) didn't show it either. It shows now when the owner's
  view is set to third person.
- **The shots** (`M3_Screenshots/pass_2`):
  - [raised, from in front](M3_Screenshots/pass_2/02c_wrist_gauge_raised_others_view.jpg): the leather band round the
    forearm's flank, the case on the far side, toward the diver's eye;
  - [arm down, face on](M3_Screenshots/pass_2/02d_wrist_gauge_arm_down_others_view.jpg): it reads as a watch on the
    forearm, the band above and below the case;
  - [along the forearm](M3_Screenshots/pass_2/02e_wrist_gauge_strap_others_view.jpg): the band wraps the sleeve with
    the case on top.
- **Verdict.** The strap reads in every view. Where the forearm narrows at its flanks, the band's ends stand a few
  millimetres proud of the sleeve, the cost of a rigid circle round an oval forearm, seen face on in the arm-down shot.
  Recorded, POLISH; a fitted band (an ellipse from the measured section) is the fix if it ever shows at play distance.
- The first-person shot is retaken in the station (`02b`): unchanged from pass 1.

## Performance

- Pass 2 adds one float and one bool to the save, a per-diver `SecondsLeft` (a few comparisons) in the server's breathing
  step, and one flag for the reserve's word. No geometry, lights or materials.
- The final capture is in M3_AirBanks.md §7.

## Re-verification

- **Compile:** 0 errors (the two warnings predate the milestone).
- **EditMode: 102/102 + 5 explicit** (`run_095633_384`), with the six new tests. Scene scan BLOCKER 0, MAJOR 0.
- **PlayMode: 16/16** (`run_100618_490`, 2,991 s), every test first time.
- **On real input, 0 failed, 0 errors, all first time:**
  - `airedge`, with the launch below the reserve and the stale clock checked across the dip;
  - `chapelquit`, in five states now, the cradle's grip and the stale cabin included;
  - `wrist`, with the third-person shots;
  - on the final code, every other scenario: station, edge, ui, views, hero, doors, diver, helm, chapel, chapeledge and
    air.
- **Perf:** the final capture, in a development player build, is in M3_AirBanks.md §7 and PerfReport ("Milestone 3,
  final").
- The owner's save was restored after every run, same SHA-1.

**Open after pass 2:** no BLOCKER or MAJOR, so there is no third pass. Recorded: the strap's ends at the forearm's flanks
(P2-1), a remote pilot's release of the helm (R2-5, milestone 6), and from pass 1 R1-5, R1-4's killed process, R1-10's
release lever, P1-4 and P1-6.
