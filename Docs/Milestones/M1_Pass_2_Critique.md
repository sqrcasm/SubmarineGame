# Milestone 1, Pass 2 Critique

The second review of the quota cycle, after pass 1 (commits `bbd8f04`…`d348fd3`). As before, it assumes the work is
worse than it looks.

**Two independent sources of evidence:**
- **My own re-read** of everything pass 1 changed, with the pass 1 screenshots, test timings and the bot logs.
- **A separate reviewer** given only the brief and `git diff 39340dc..HEAD`, asked to hunt for correctness,
  multiplayer and runtime problems with a file:line and a failing scenario for each. It made no edits. Its findings
  are marked †, and I checked each against the code before accepting it.

Severity follows D-08.

## Summary

| ID | Area | Severity | Issue | Fixed |
|---|---|---|---|---|
| R2-1 † | Multiplayer / input | **MAJOR** | A double-click on `CLOSE THE AUDIT` arms and confirms in about 150 ms and fires the crew | Pass 2 |
| P2-1 (also †) | Multiplayer | MINOR | Two crew members scrubbing at once lose two dives | Pass 2 |
| R2-2 † | Correctness | MINOR | Between an audit and the next launch, the difficulty can be switched for cheaper fuel and refits | Pass 2 |
| R2-3 † | Correctness | MINOR | The host's NEW EXPEDITION skips the firing cleanup: hands and loose scrap survive | Pass 2 |
| R2-4 † | Correctness | MINOR | Quitting at sea is a free tow, and quitting in a breach's alarm keeps the hold | Pass 2 |
| R2-5 † | Multiplayer | MINOR | A sale priced at the Company rate can land at 65% after a crewmate closes the audit | Pass 2 |
| R2-6 † | Multiplayer | MINOR | `DifficultyRpc` has no terminal-reach check, and the difficulty now sizes the quota | Pass 2 |
| R2-7 † | Multiplayer | MINOR (pre-existing) | A double press on an upgrade buys two tiers before the snapshot arrives | Pass 2 |
| P2-2 | Readability | MINOR | The contract can't be read from across the hangar (pass 1 R-2) | Pass 2 |
| P2-3 | Code | MINOR | Two exploratory sweeps made the EditMode suite 7× slower | Pass 2 |
| P2-4 | Code | MINOR | The milestone screenshots were written into `Docs/` on every test run | Pass 2 |
| P2-5 | Readability | POLISH | Nothing marks the moment audit day starts (pass 1 R-6) | Pass 2 |
| P2-6 | Readability | POLISH | During a dive the board still says `DIVES LEFT 3` (pass 1 R-7) | Pass 2 |
| P2-7 | Readability | POLISH | The termination notice looks like any other slip (pass 1 R-5) | Pass 2 |
| R2-8 † | Code | POLISH | Misleading comments (×1.5 numbers; `quotaFixed` "at the first launch" only) | Pass 2 |
| R2-9 † | Code | POLISH | The `terminal` parameter unused on four pages since pass 1 | Pass 2 |
| R2-10 † | Readability | POLISH | Firing resets the difficulty without saying so | Pass 2 |
| P2-8 | Code | POLISH | The board inferred "the audit or the scrub took a row" from the key counter | Pass 2 |

What the reviewer checked and found sound:
- the quota arithmetic (midpoints, the step floor, the crew clamp, the overflow cap, per-piece prices, overtime);
- the dive counter, the server-side launch refusal and the hatch timing;
- the firing reset;
- the version 1 → 2 migration, a save on audit day, and a save made mid-dive;
- late joiners and leavers;
- RPC ordering, event unsubscription, null guards before the first snapshot;
- no per-frame allocation.

## Correctness and multiplayer

**R2-1 †, MAJOR: a double-click fires the crew.**
- **Evidence.** `StationTerminal.Confirm` had no minimum gap between the arming press and the confirming one, and every
  mouse click runs a row. A double-click, or a quick double-tap of 1, E or the pad's A, on a short `CLOSE THE AUDIT`
  armed and confirmed about 150 ms apart. The whole ledger was wiped.
- **Fix.** The confirming press must come 0.5–4 s after the arming one. Every terminal also ignores the same option
  run again within 0.3 s, which stops double-click purchases too (D-94).
- **Verified.** The `quota` bot taps twice a few frames apart on a short audit: the board only warns and the crew
  isn't fired. A third press 0.7 s later closes it.

**P2-1, MINOR: two crew members scrubbing at once lose two dives** (also found †).
- **Evidence.** The confirmation is local to each machine, so two crew members each pressing twice send two scrubs. A
  second-order version: the armed state survived a re-render, so a scrub landing between my two presses made my
  second press confirm against the new count.
- **Fix.** The request carries the dives-left count its sender saw, and the server refuses a stale one. The
  confirmation is keyed on that count (and the audit's on its cycle), so a changed board asks again (D-96).

**R2-2 †, MINOR: the difficulty window.**
- **Evidence.** From an audit until the next launch the difficulty was free, but every purchase and sale in that window
  was priced by it. A crew could switch to Salvager, buy fuel and refits and sell leftovers, then switch back.
- **No gain from it today.** Every Salvager parameter is the easier one, so a crew would simply stay on Salvager. But
  the contract's sales and quota would follow different rules.
- **Fix.** The difficulty is fixed by the cycle's first sale, purchase, repair, launch or scrub (`difficultyFixed`).
  The quota still waits for the launch, so a crew that is still gathering is sized right (D-95, including the
  trade-off).

**R2-3 †, MINOR: NEW EXPEDITION skipped the firing cleanup.**
- **Evidence.** `ResetRpc` replaced the ledger without emptying the divers' hands, taking loose scrap or restoring the
  stash. A crew about to be fired could start over instead and keep what it held.
- **Fix.** Firing and NEW EXPEDITION share one start-over: `ExpeditionState.ResetToNew` in place, then
  `ServerClearCrewWorld`.

**R2-4 †, MINOR: quitting at sea is a free tow.**
- **Evidence.** `Resume` brought the sub home without charging the tow, even with a dry tank. Quitting during a breach's
  4-second alarm kept the hold the flood would have taken.
- **Fix.** Resuming a dive that could only have come home on the tow (dry tank or breached hull) charges it, and a
  breach floods the hold. The breach rule moved into `EconomyService.Breach`, with the 10% patch as data (D-97).

**R2-5 †, MINOR: a stale-rate sale.**
- **Evidence.** The sell requests carried nothing about what the seller saw. If one crew member closed the audit while
  another was selling the hold at the Company price, the hold was paid Marta's 65% and counted toward the next cycle.
- **Fix.** Sale requests carry the cycle and audit day the seller saw, and the server refuses a sale whose rate has
  changed, before anything leaves the hands or the hold. Closing a met audit with pieces unsold now takes a second
  press, because it drops them to Marta's rate.

**R2-6 †, MINOR:** `DifficultyRpc` now has the board's reach check, as `SelectMapRpc` does.

**R2-7 †, MINOR (pre-existing): a double upgrade purchase.** Upgrade requests carry the level the buyer saw, so a stale
second press buys nothing. The repeat guard (R2-1) also catches the double-click itself.

## Readability

**P2-2, MINOR: the contract can't be read from across the hangar.**
- **Evidence:** `pass1_before/01_board_idle_3m.jpg`, about 6 px a character at 3 m.
- **Fix.** The board's and the exchange's idle screens show the contract in double-size type
  (`CrtPage.AddLarge`, sized by `CrtDisplay`):
  - **Board:** `QUOTA`, `SOLD` (green with `MET`), `DIVES LEFT` and today's rate. On audit day: `AUDIT DAY`,
    `COMPANY PAYS 100%` and `STEP UP TO CLOSE THE AUDIT`.
  - **Exchange:** `TODAY MARTA 65%` over `AUDIT DAY 100%`.
- **After:** `pass2_after/01_board_idle_3m.jpg` and `01b_exchange_idle_3m.jpg`, legible at 3 m.

**P2-5, POLISH:** when the last dive is in (docked, towed or scrubbed), every peer's board prints an `AUDIT DUE` slip
(quota, sold, short, `REPORT TO THIS BOARD.`), and the register bell rings at the board.

**P2-6, POLISH:** during a dive both boards say `DIVE 1/3 AT SEA`.

**P2-7, POLISH, and R2-10 †:** the termination notice prints in RUST, paper's danger ink. The slip ends with the new
ledger's difficulty (`DIFFICULTY  DIVER`), so a crew that chose another sees it was reset (`pass2_after/10_termination_slip.jpg`).

## Code quality

- **P2-3, MINOR: the EditMode suite got 7× slower.** It went from 5.2 s to 37.2 s, almost all of it the two tuning
  sweeps. They are now `[Explicit]` and run by name (13.6 s for the crew sweep alone); the suite is back to 8.9 s
  (D-100).
- **P2-4, MINOR:** `MilestoneShot` writes only when `subgame.m1tag` is set, and the pref is cleared at the end.
- **R2-8 †, R2-9 †, P2-8, POLISH:**
  - The comments are corrected (the shipped ×1.8 chain; a scrub fixes the quota too).
  - The unused `terminal` parameter is gone from four pages.
  - `ContractRows` returns whether it took a row.

## Economy balance

No change in pass 2. The targets hold on the shipped data (`run_180813_338`, the same numbers as pass 1): Q1 with any
one dive botched 100%, Q2 at the chapel 100%, Q3 chapel only 1.4%, Q3 with the foundry 100%.

Recorded for later milestones, unchanged:
- **B-3:** small crews and fuel; duo ×0.7 recommended (D-92).
- **B-4:** the hold at risk on every tow (milestone 7).

One observation to carry forward: a crew of three that botches one dive in every cycle makes Q2 61% and Q3 53% of the
time.

## After the fixes (re-verified)

FixLog rows 90–103; decisions D-94 to D-100.

| Check | Result |
|---|---|
| Compile | 0 errors |
| EditMode | **61/61 pass**, plus 2 explicit sweeps, 8.9 s (`run_180813_338`). New since pass 1: the stale scrub, the difficulty fixed by the first money, three resume-at-sea cases, the breach rule |
| PlayMode | **11/11 pass** (`run_181100_121`) |
| Bot scenarios | All 12 report 0 failed, 0 errors. `quota` has 48 checks, adding the double tap, the stale sale, the stale upgrade, NEW EXPEDITION's cleanup, the audit-due slip, the dive at sea and the idle screens |
| Balance | Unchanged |

**What's still open after pass 2:** no BLOCKER or MAJOR defect. One MAJOR *finding* stays open, B-3 (small crews and
fuel). It needs the owner's decision (the crew multipliers were the brief's numbers, D-92) and real hauls from
milestones 2 and 6. Everything else is recorded for a later milestone: B-4, M-2, M-3, and B-2 (a doc note).
