# Milestone 1, Pass 3 Critique

The third review of the quota cycle, after pass 2 (commits `6d80b54`…`e96f947`). The brief asks for a third pass if
anything MAJOR is still open after pass 2. No MAJOR *defect* was open, but B-3 (a MAJOR balance finding) was, and the
pass 2 fixes themselves had not been reviewed by anyone but me. So this pass reviews them.

**Three sources of evidence:**
- **My own re-read** of everything pass 2 changed, with the save points and the tow's timing traced through
  `SubmarineVessel` and `GameSession`.
- **A separate reviewer** given only the brief and `git diff d348fd3..e96f947`, asked for failing scenarios with a
  file:line each. It made no edits. Its findings are marked †, and I checked each against the code before accepting
  it. It found my two bugs independently, plus seven more (one MINOR, two pre-existing MINOR, four POLISH). It also
  showed that one of pass 2's decisions rested on a false premise (R3-1).
- **The `quota` bot's error log.** The first pass 3 run passed every check but logged one exception. That exception
  became the pass's one MAJOR finding (P3-3).

Severity follows D-08.

## Summary

| ID | Area | Severity | Issue | Fixed |
|---|---|---|---|---|
| P3-3 | Correctness / readability | **MAJOR** (pre-existing, surfaced here) | A print 32–57 s after the previous one at the same terminal throws, and the new slip never prints. The audit's own slip goes missing that way | Pass 3 |
| P3-1 (also †) | Correctness | MINOR | A host who quits during the tow's winch is charged the tow again on load | Pass 3 |
| P3-2 (also †) | Readability | MINOR | After the first purchase the board still offers the difficulty keys, and the server refuses them | Pass 3 |
| R3-1 † | Design | MINOR | D-95's stated mitigation is false: nothing sends a new crew to the board before it buys fuel | Pass 3 (D-102) |
| R3-4 † | Multiplayer | MINOR | A crewmate's difficulty change can reprice a sale or purchase in flight | Pass 3 (D-103) |
| R3-3 † | Correctness | MINOR (pre-existing) | Firing the tow beacon during a breach's alarm tows twice | Pass 3 |
| R3-5 † | Input | MINOR (pre-existing) | A double-click on the pause menu's NEW EXPEDITION wipes the ledger | Pass 3 |
| P3-5 | Correctness | MINOR | Quitting at sea with a little fuel, far from home, is still a free trip home | Recorded (D-106) |
| R3-6 † | Readability | POLISH | A too-early confirming press leaves `PROCESSING_` on the screen | Pass 3 |
| R3-7 † | Readability | POLISH | The unsold-pieces warning loses its last character | Pass 3 |
| R3-8 † | Readability / code | POLISH | A reload that charges a tow or floods the hold says nothing; two breach thresholds | Pass 3 |
| R3-9 † | Code | POLISH | Nothing clears the screenshot tag, so a forgotten tag writes into `Docs/` on every run | Pass 3 |
| P3-4 | Code | POLISH | Two comments still describe pass 1's difficulty rule | Pass 3 |

What the reviewer checked and found sound:
- every stale-request check runs before anything changes (hands, hold, level, dive count), and the scrub and audit
  confirmations re-arm when the count or cycle changes;
- `difficultyFixed` is set on every money path, the launch and the scrub, and cleared by `StartCycle`, `CreateNew` and
  the save migration;
- `ResetToNew`: nothing caches the state or its lists, and clients get a fresh snapshot;
- the `AUDIT DUE` slip prints for a dock, a tow and a scrub, after the save, in the order snapshot, reply, slip;
- the double-size rows (bounds, row counts, the quota at the $1,000,000,000 cap) and the 26-column slips;
- the breach rule's move into Core, the resume order, test data isolation, and no new per-frame allocations.

## Correctness and multiplayer

**P3-3, MAJOR: the next print after a timed-out slip throws, and the slip never prints.**
- **Evidence.** The first pass 3 run of the `quota` bot passed every check but logged one exception:
  `NullReferenceException` at `ReceiptPrinter.TearOff`, after `Can't add component 'Rigidbody' to Receipt because
  such a component is already added`.
- **Cause.** A slip hangs for 30 s, then tears off and is destroyed 25 s later. The timed-out slip stayed `current`, so
  the next print in those 25 s tore it off a second time. The second `AddComponent<Rigidbody>` returned null, and
  `Print` threw before it fed the new slip.
- **Why it matters here.** The code is pass C's, but this milestone put it on the main path. The board prints
  `AUDIT DUE` when the last dive docks. A crew that sells the hold and closes the audit 32–57 s later lost the audit
  slip itself, with the alarm or bell and the status line that follow it in `OnAuditClosed`. Any terminal used twice
  that far apart lost its second slip the same way.
- **Why the bot only caught it now.** Its timing moved. The pass 3 board check added a few seconds between the
  exchange's two slips, enough to land the second print in the window.
- **Fix.** `TearOffCurrent` drops the hanging slip once and forgets it.
- **Verified.** The `quota` bot now waits until Marta's slip has dropped by itself, then sells the hold, which lands
  in the old window every run, not by luck. It checks that the hold's slip feeds. The run logs 0 errors.

**P3-1, MINOR (also †): a tow paid at sea is charged again on load.**
- **Evidence.** `ServerTow` charges and saves the fee (`SubmarineVessel.cs:257`), then the winch takes about 6–12 s.
  The dive only ends when the winch docks the sub (`:506`).
- **Scenario.** A host who quits or crashes during the winch leaves a save with the dive under way and a dry tank. Pass
  2's resume rule (D-97) then charged the tow a second time.
- **Fix.** A dive pays for one tow. `ExpeditionState.towPaid` is set when the line goes on and cleared when the dive
  ends, and `ChargeTow` charges nothing a second time (D-101).
- **Verified.** EditMode `Resume_DuringTheTowsWinch_DoesNotChargeTheTowAgain`, through a real save and load.

**R3-1 †, MINOR: D-95's mitigation doesn't hold.**
- **Evidence.** D-95 accepted that a crew buying fuel before visiting the board would find its contract's difficulty
  set, because "the pre-dive checklist sends crews to the board first". It doesn't. A new ledger has a course plotted
  (`ExpeditionState.CreateNew`), so the checklist's first step is already lit and its NEXT lamp points at the fuel pump.
- **Scenario.** A new crew's first purchase locked the default difficulty for its first contract, about an hour of play.
  The only way out was the host's NEW EXPEDITION.
- **Fix (D-102).** A new ledger's first contract keeps the difficulty open until its first launch. From the second
  contract the first money moved still sets it (pass 2's rule). Each later contract opens at the board, where the crew
  has just closed the audit.
- **Why this is safe.**
  - With today's data no switch gains anything: Salvager is easier on every axis, and a crew that wants it would
    simply stay on it.
  - The race that a switch could still cause is closed by R3-4.

**P3-2, MINOR (also †): the board offered difficulty keys the server refused.** Pass 2 fixed the difficulty from the
first money moved, but the board still asked the old question (`quotaFixed || expeditionStarted`). It now asks the
economy's `DifficultyFixed`, the rule the server applies.

**R3-4 †, MINOR: the stale-price check missed the difficulty.**
- **Evidence.**
  - Pass 2's sale requests carried the cycle and audit day, and upgrade requests the level.
  - Prices also carry the difficulty's multipliers: scrap ×1.2/×1/×0.85, upgrades and fuel the other way.
- **Scenario.** A crewmate's difficulty change landing just before a sale paid it at the new difficulty's price, not
  the one on the screen. With D-102 that window is open for the whole of a new ledger's first contract.
- **Fix (D-103).** Each request carries the price it was shown, and the server refuses a changed one:
  - a sale carries its cycle and its total;
  - an upgrade carries its level and its cost;
  - fuel carries its price per litre.
  This covers every way a price can change, not only the ones pass 2 listed.
- **Verified.** The `quota` bot changes the difficulty between pricing the hold and selling it, and the sale is
  refused. It then changes the difficulty back before the launch, and the quota follows.

**R3-3 †, MINOR (pre-existing): a breach could be towed twice.**
- **Scenario.** With a dry tank, `CanCallTow` let the pilot fire the beacon during the breach's 4 s alarm. The breach's
  own tow then towed again, moving the sub back under the cradle and restarting the winch.
- **Fix.**
  - The beacon is refused during a breach.
  - The breach skips its tow when a cradle has already caught the sub (D-104).
  - P3-1's one-tow-per-dive rule also stops a second fee.

**R3-5 †, MINOR (pre-existing): NEW EXPEDITION on a double-click.**
- **Cause.** The pause menu acts on pointer-down, and the first click rebuilds the row as `CONFIRM: WIPE THE LEDGER`
  under the cursor. The second click confirmed it.
- **Fix.** The confirming press must come 0.5 s after the arming one, as at the terminals (D-94).

**P3-5, MINOR (recorded, not fixed): a free trip home from far out.**
- **The rule.** D-97 charges the tow on load only when the boat could not have come home: a dry tank or a breached
  hull. The test is the tank alone, not the distance.
- **Scenario.** A crew with 2 L left a kilometre out can quit and load in the cradle with its hold, saving the tow fee.
- **Why not now.** Doing better needs the sub's range or position in the save. This belongs with milestone 7, where
  the tow, the forfeit of the hold and the reset are built end to end (D-106).

## Readability

- **R3-6 † (POLISH).** A press 0.3–0.5 s after the arming one got past the repeat guard. `Run` wrote `PROCESSING_`,
  and `Confirm` returned without putting the warning back. The warning now stays up.
- **R3-7 † (POLISH).** `05 PIECES UNSOLD. SELECT AGAIN TO CLOSE.` is 40 characters on a 39-column status row, so the
  full stop was cut. It now reads `05 PCS UNSOLD. SELECT AGAIN TO CLOSE.`, using the slips' word for pieces.
- **R3-8 † (POLISH).** A reload that ended a dive said nothing about what it cost. It now shows one toast, the same
  channel the tow at sea uses (D-105):
  - `Last session ended at sea. Towed home: fee $150. The flooded hold lost 2 pieces. The dive counts.`
  - On audit day, it ends with `Audit day: close the audit at the board.` instead of `The dive counts.`

## Code quality

- **R3-8 †, the other half.** The vessel called the hull breached at ≤ 0.001 and `Resume` at ≤ 0. Both now use
  `EconomyService.BreachedHull`, beside the breach rule.
- **R3-9 †.** The bot reads `subgame.m1tag` once, at the start of a run, and clears it. A tag now covers one run, so a
  forgotten tag can't keep writing into `Docs/`. (The pass 2 critique said the pref "is cleared at the end"; that was
  a manual step, now it's the code's.)
- **P3-4.** `ExpeditionState.difficultyFixed`'s comment listed only sales, purchases and launches. The board's comment
  still said the first launch fixes the difficulty. Both are corrected.

## Economy balance

No change in pass 3. The six-cycle report on the shipped data (`run_211815_205`) matches pass 2's row for row:

| Crew (2,000 runs each) | Q1 | Q2 | Q3 | Q4 |
|---|---|---|---|---|
| Three, chapel only | 100% | 100% | 1% | 0% |
| Three, foundry refit | 100% | 100% | 100% | 69% |
| Three, foundry refit, one botch every cycle | 100% | 61% | 53% | 0% |
| Solo, foundry refit | 100% | 88% | 50% | 5% |
| Two, foundry refit | 100% | 78% | 71% | 0% |

§8's targets hold: Q1 with any one dive botched 100%, Q2 at the chapel 100%, Q3 chapel only 1.4%, Q3 with the foundry
100%.

Still open, unchanged:
- **B-3 (MAJOR finding):** small crews and fuel, duo ×0.7 recommended (D-92). It needs the owner's decision.
- **B-4:** the hold at risk on every tow, milestone 7.

## After the fixes (re-verified)

FixLog rows 104–113; decisions D-101 to D-106.

| Check | Result |
|---|---|
| Compile | 0 errors (the same two pre-existing warnings) |
| EditMode | **62/62 pass**, plus 2 explicit sweeps (`run_214830_053`, final code, 12.6 s). New or changed: the tow paid during the winch (through a save and load), D-102's rule over two contracts, the breach resume at the shared threshold |
| `quota` bot | 0 failed, 0 errors, 59 checks. The first pass 3 run had 0 failed and **1 error**, which was P3-3 |
| PlayMode | **11/11 pass** (`run_213850_040`, 497 s) |
| Other bots | `station`, `edge`, `ui`, `views` and `hero`: 0 failed, 0 errors. **`diver` did not pass** (see below) |
| Balance | Unchanged (`run_211815_205`) |
| Owner's save | Restored, same SHA-1 (`f91e597b…`) |

**`diver` failed frame-timing gates with the machine under load.** It ran three times and failed different checks each
time, with 0 errors in every run:
- **Run 1:** five foot-slide gates, each tripped by a single contact's drift spike (up to 44 cm). Some windows got
  very few frames: `turn in place` had 6 frames, against 82–97 in the later runs.
- **Run 2:** two slide gates. `Side step` had one 23.6 cm spike, and `diagonal back` drifted 1.3 cm against a 1.2 cm
  gate.
- **Run 3:** every slide gate passed. "The diver answers W at once" failed because the pose changed in 51 ms against a
  50 ms gate: two frames at the 31 fps the editor was getting.

The cause is the machine, not the code:
- Counter-Strike 2 was running throughout, at about 1.8 cores.
- Pass 3 touches no diver, animation or input code.
- `diver` passed with 0 failures in passes 1 and 2.

It should be re-run on an idle machine before anyone reads its numbers. I stopped after three runs rather than keep
loading the machine while the game ran.

**What's still open after pass 3:** no BLOCKER or MAJOR defect. B-3 is still a MAJOR balance *finding*, and it's the
owner's call. Everything else open is recorded for a later milestone (milestone log §8).
