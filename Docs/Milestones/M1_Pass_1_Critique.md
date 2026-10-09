# Milestone 1, Pass 1 Critique

Review of the first version of the quota cycle (commits `2445b43`…`1df6195`). It is written assuming the first
version is worse than it looks.

**Evidence used:**
- a re-read of the whole diff;
- the new balance simulation (`Assets/Tests/EditMode/BalanceSimulation.cs`, on the real `Assets/Data`);
- twelve screenshots of the real terminals, slips and dash, captured by the `quota` and `recovery` bots:
  `Docs/Milestones/M1_Screenshots/pass1_before/`;
- the bot logs.

Severity follows D-08: BLOCKER = the loop can't be completed; MAJOR = clearly broken or far below the bar; MINOR =
noticeable; POLISH = small.

## Summary

| ID | Area | Severity | Issue | Fixed in |
|---|---|---|---|---|
| C-1 | Correctness | **BLOCKER** | A docked crew with a dry tank and no money can never reach the audit | Pass 1 |
| C-2 | Correctness | MAJOR | The difficulty can change mid-contract, so sales and quota follow different rules | Pass 1 |
| M-1 | Multiplayer | MAJOR | Sale (and every other) slip prints only on the seller's machine | Pass 1 |
| B-1 | Balance | MAJOR | Q3 doesn't need the foundry: chapel-only crews make it 97% of the time | Pass 1 |
| R-1 | Readability | MAJOR | The board can't show which destination is plotted (column overflow) | Pass 1 |
| B-3 | Balance | MAJOR (finding) | Solo and duo crews can't absorb a botched dive; the duo multiplier is out of line | Recorded for M2/M6 |
| C-3 | Correctness | MINOR | Firing leaves dropped scrap on the deck and doesn't put the dock stash back | Pass 1 |
| R-3 | Readability | MINOR | The cost of selling to Marta isn't stated at the moment of choosing | Pass 1 |
| R-4 | Readability | MINOR | The audit warning ignores scrap in divers' hands | Pass 1 |
| Q-2 | Code | MINOR | The tow fee is a money rule outside the economy, with numbers in code | Pass 1 |
| R-2 | Readability | MINOR | The board's idle screen can't be read from across the hangar | Pass 2 |
| B-2 | Balance | MINOR (finding) | §7's "Tanks I with the Economizer" route to the foundry is 6 L short | Doc note |
| B-4 | Balance | MINOR (finding) | Holding scrap is nearly free until the hold is at risk on every tow | Recorded for M7 |
| M-2 | Multiplayer | MINOR (known) | A crew that grows after the first launch keeps the smaller quota | Recorded for M6 |
| M-3 | Multiplayer | MINOR (known) | Co-op untested on two machines | Recorded |
| C-5 | Correctness | POLISH | The audit slip's crew number differs on each peer | Pass 1 |
| R-5 | Readability | POLISH | The termination notice looks like any other slip | Pass 2 |
| R-6 | Readability | POLISH | Nothing marks the moment audit day starts | Pass 2 |
| R-7 | Readability | POLISH | During a dive the board still says `DIVES LEFT 3` | Pass 2 |
| Q-3 | Code | POLISH | The rate-as-percent text is built in three places | Pass 1 |

## Correctness and edge cases

**C-1, BLOCKER: a stranded crew can never reach the audit.**
- **Evidence.** `SubmarineVessel.CanUndock` refuses a launch with an empty tank, and `EconomyService.BuyFuel`
  refuses under 0.5 L of money. Docked, dry, broke and with nothing to sell, no dive can start, so no dive can end,
  the cycle never reaches audit day, and the contract never closes. That is a soft lock.
- **How it's reached.** A fuel tow costs `min(money, max(60, money/4))`, so a crew with under $60 is towed home with
  $0 and a dry tank. With the hold empty (or flooded by a breach), it's stuck.
- **The simulation shows how often.** Solo crews that botch a dive fall into the same spiral in about half of all
  runs.
- **Fix.** Docked with a dry tank, the board offers `SCRUB THE NEXT DIVE`, which takes two presses. The Company logs
  the dive with nothing to show for it, and the last one opens audit day as usual, so the contract always ends.
  Server-checked: docked, no dive under way, not audit day, tank dry. EditMode tests cover it.

**C-2, MAJOR: the difficulty can change mid-contract.**
- **Evidence.** CR-17 lets the difficulty change whenever the sub is docked, and `QuotaTests` even asserts it after a
  dive. A crew can sign the quota on Diver (×1), switch to Salvager on audit day, and sell the hold at its ×1.2
  scrap multiplier. The audit then compares sales made under different rules from the quota.
- **Fix.** The difficulty is part of the contract. It can change only while the quota isn't fixed (before the cycle's
  first launch), and is locked from then until the audit closes. The board says so. This supersedes CR-17's
  "changeable between dives".

**C-3, MINOR: firing leaves loose scrap and doesn't put the stash back.**
- **Evidence.** `ServerRepossessCarried` empties the divers' hands. Scrap dropped on the deck survives, though, and
  the dock stash (`collectedSpawns` is now empty) returns only at the next session. A crew about to be fired can
  drop its scrap, close the audit short, pick it up and sell it.
- **Fix.** On firing, despawn every loose scrap pickup and respawn the station's stash. The new crew then starts
  exactly as a new expedition does.

**C-5, POLISH: the audit slip's crew number differs on each peer.**
- **Evidence.** `ReceiptHeader` prints `4471 + LocalClientId`, so "the same slip" reads `CREW 4471` on the host and
  `CREW 4472` on a client.
- **Fix.** The audit is the whole crew's, so print the host's number on every peer.

**Checked and correct, no change:**

| Case | Evidence |
|---|---|
| Selling nothing | `NothingToDo`, and the option is disabled (`SellingNothing_ChangesNothing`) |
| Selling after the audit closes | Cycle 2 at Marta's rate (`Audit_Met_…`, `quota` bot "after the audit Marta buys again") |
| A tow on the last dive | The `recovery` bot's breach tow is its third dive: audit day, launch refused |
| Reloading mid-cycle, on audit day, and mid-dive | `ContractFields_SurviveASaveOnAuditDay`, `Resume_EndsADiveThatWasUnderWayWhenSaved` |
| An exact quota hit | Met, no overtime (`Audit_ExactQuota_IsMet_WithNoOvertime`) |
| The reset after firing | Field for field equal to a new expedition: hold, upgrades, stores, money, contract and the divers' hands (`Audit_Missed_…`, `quota` bot) |

## Multiplayer safety

**M-1, MAJOR: slips print only on the seller's machine.**
- **Evidence.** The audit slip is broadcast, but every other slip is printed by the requesting client's own copy of
  the terminal (`StationTerminal.OnResult`), so a crewmate beside the exchange sees nothing feed out. The brief asks
  that clients see the same receipts.
- **Fix.** The server builds each paid transaction's slip and sends it to every peer, and each peer's terminal of that
  kind prints it. The slip carries the label, the amounts and the balance, the rate and the quota progress for a
  sale, and the requester's crew number. The requester's terminal no longer prints its own.

**M-2, MINOR (known, D-74): a crew that grows after the first launch keeps the smaller quota.** Raising it mid-cycle
would punish a friend who drops in. Left for milestone 6 (co-op), when real crew hauls exist.

**M-3, MINOR (known): co-op is untested on two machines**, as in the playtest pass (PlaytestReport, risk 4). The crew
sizing, the late joiner's snapshot and the broadcast slips are covered by the solo bot (one peer) and by code review
only.

**Checked and correct:**
- **Every rule runs on the server.** That covers the sell RPCs, the dive counter (the vessel's server-side dock and
  tow), `CloseAuditRpc` behind `RefuseAway`, and `CanUndock` re-checked in `UndockRpc`.
- **A late joiner gets the contract.** The fields ride in the same JSON snapshot, so it arrives with the rest.
- **Two players closing the audit at once is safe.** The second one is told there's no audit until the last dive.

## Economy balance

Every number below comes from `BalanceSimulation`.
- **What's real:** the data in `Assets/Data` (fuel $2/L and the burn model, repairs $4/point, the item value ranges,
  the contract, the upgrades), run through the real `EconomyService`, `Contract`, `FuelModel` and `SubmarineStats`.
- **What's modelled,** because no ruin exists until milestone 2:
  - the hauls, from §8's anchors: 12–15 commons plus an idol half the time for a crew of three at the chapel, and
    ×2.25 values at the foundry;
  - 12/9 minutes on site at the idle burn (§6.1);
  - 8/12 hull points of knocks per dive;
  - a 5% fuel reserve.
- **The crew's strategy:** hold scrap and sell to Marta only to pay for fuel or a badly damaged hull, sell the rest
  on audit day, and (for the foundry plan) buy the cheapest refit that reaches it once cash allows.
- **Runs:** 2,000 seeded runs per row, six cycles.

**Today's numbers:**

| | |
|---|---|
| Quotas (solo / two / three) | Q1 600 / 850 / 1,000; Q2 900 / 1,300 / 1,500; Q3 1,350 / 1,900 / 2,250; Q4 2,050 / 2,900 / 3,400 |
| Trip fuel | Chapel 146 L ($293), foundry 310 L ($619); tank 200 L; start $600 and 140 L |

| Crew (all dives good unless stated) | Q1 | Q2 | Q3 | Q4 | Q5 | Cycles passed | Q1 sold / quota | Q3 sold / quota |
|---|---|---|---|---|---|---|---|---|
| three, chapel only | 100% | 100% | **97%** | 0% | 0% | 2.97 | 2,665 / 1,000 | 2,715 / 2,250 |
| three, foundry refit | 100% | 100% | 100% | 100% | 97% | 4.97 | 2,665 / 1,000 | 6,107 / 2,250 |
| three, foundry refit, one botch a cycle | 100% | 86% | 79% | 73% | 1% | 3.40 | 1,680 / 1,000 | 3,707 / 2,250 |
| two, chapel only | 100% | 95% | 9% | 0% | 0% | 2.04 | 1,550 / 850 | 1,601 / 1,900 |
| two, foundry refit | 100% | 95% | 95% | 90% | 7% | 3.86 | 1,550 / 850 | 3,346 / 1,900 |
| solo, chapel only | 100% | 100% | 51% | 0% | 0% | 2.51 | 1,287 / 600 | 1,354 / 1,350 |
| solo, foundry refit | 100% | 96% | 72% | 67% | 27% | 3.61 | 1,287 / 600 | 2,164 / 1,350 |
| three, foundry refit, Salvager | 100% | 100% | 100% | 100% | 100% | 5.89 | 3,257 / 850 | 7,329 / 1,900 |
| three, foundry refit, Abyssal | 100% | 99% | 99% | 99% | 3% | 4.00 | 2,146 / 1,200 | 4,956 / 2,700 |

**Target 1, "Q1 is makeable with one botched chapel dive": met.** A crew of three makes Q1 in 100% of runs with
dive 1, 2 or 3 botched (median sold $1,650, $1,680 and $1,769).

**B-1, MAJOR: Target 2, "Q3 needs the foundry", misses.**
- **Evidence.** Chapel-only crews of three make Q3 ($2,250) in **97%** of runs, with a median of $2,715 sold.
- **Cause.** Audit-day sales become cash, so from cycle 2 the crew pays for fuel without selling to Marta. Three good
  chapel dives gross about $2,700 at the Company rate, which is more than Q3. §8's haul figures and its ×1.5 curve
  contradict each other.
- **The sweep** (first quota × growth, crew of three, `Report_QuotaCurveSweep`):

| Q1 | Growth | Q2 / Q3 / Q4 | Q1 with a botch (worst) | Q2 chapel | Q3 chapel only | Q3 foundry | Q4 foundry |
|---|---|---|---|---|---|---|---|
| 1,000 | 1.5 | 1,500 / 2,250 / 3,400 | 100% | 100% | 97% | 100% | 100% |
| 1,000 | 1.6 | 1,600 / 2,550 / 4,100 | 100% | 100% | 75% | 100% | 100% |
| 1,000 | 1.7 | 1,700 / 2,900 / 4,950 | 100% | 100% | 24% | 100% | 98% |
| 1,000 | 1.75 | 1,750 / 3,050 / 5,350 | 100% | 100% | 9% | 100% | 92% |
| 1,000 | **1.8** | **1,800 / 3,250 / 5,850** | **100%** | **100%** | **1%** | **100%** | **69%** |
| 1,100 | 1.7 | 1,850 / 3,150 / 5,350 | 100% | 100% | 4% | 100% | 92% |
| 1,200 | 1.6 | 1,900 / 3,050 / 4,900 | 99% | 100% | 9% | 100% | 99% |

- **Fix: growth ×1.5 → ×1.8, with Q1 kept at $1,000.**
  - Q1 stays the forgiving first contract.
  - The chapel still carries Q2 (100%).
  - Q3 needs the foundry with margin: chapel-only 1%, foundry 100%.
  - 1.75 meets the target at 9%, too close to the line for modelled hauls. If milestone 2's real chapel hauls come in
    10% richer, 1.75 breaks and 1.8 holds.

**B-2, MINOR (data finding): §7's foundry refit is short.** "Aux Tanks I with the Economizer" gives 280 L. The trip
with 9 minutes on site and a 5% reserve needs 286 L. The cheapest refit that actually reaches the foundry is Aux Tanks
II ($950). Noted in §7; no data change, because the upgrades are tuned when the foundry exists (milestone 8).

**B-3, MAJOR (finding, recorded, not changed): small crews can't absorb a botch.**
- **Why.** Fuel costs the same per dive at any crew size. Solo and duo crews (modelled at 0.5× and 0.6× of a three's
  haul, because both send one diver; §5) fall into a fuel spiral after a botched dive. Q1 with one botch is met only
  **49%** (solo) and **54%** (two) of the time.
- **The quota multiplier can't fix it.** Solo stays at 49% at ×0.5, ×0.55 and ×0.6 (`Report_CrewSweep`).
- **The duo multiplier is also out of line with a one-diver haul.** With growth 1.8, a duo's chapel makes Q2 only 60%
  of the time; ×0.7 restores it to 98% (and Q3 at the foundry to 95%).
- **Not changed,** because the crew hauls are guesses until hoses and tenders exist (milestone 6), and the fuel price
  is §15's decision for milestone 2.
- **Recommendations:** duo ×0.7, and decide the fuel price with small crews in view.

**B-4, MINOR (finding): holding scrap is nearly free.** Once a crew has banked one audit's cash, nothing pushes it to
sell to Marta: the only threat to the hold is a breach tow. The "sell early or hold" tension needs the hold to be lost
on every tow (§6.6, milestone 7, D-85). Recorded for milestone 7.

## Readability

Judged from the twelve captures in `pass1_before/` and the bot's screen dumps.

**Can a new player tell the quota, the dives left and today's rate from the board alone? Yes, at the terminal.** The
first two rows, `QUOTA 0600.00   SOLD 0031.00` (green with `MET` once met) and `DIVES LEFT 3   TODAY MARTA PAYS 65%`,
are the first thing on the page (`05_board_audit_day_met.jpg`). On audit day the amber
`AUDIT DAY. TODAY THE COMPANY PAYS 100%` and option 1, `CLOSE THE AUDIT`, are unmissable.

**Is it obvious that selling to Marta early costs money? Mostly.** The exchange puts every piece in two columns,
`MARTA 0031.00` and `COMPANY 0048.00`, under `MARTA PAYS 65% OF VALUE. HER CUT 35%.` and
`THE COMPANY PAYS 100% ON AUDIT DAY.` (`02_exchange_marta_vs_company.jpg`). R-3 below states it at the moment of
selling.

**R-1, MAJOR: the board can't show which destination is plotted.**
- **Evidence** (`05_board_audit_day_met.jpg`): the destination column is 41 characters wide, so CRT row 40 cuts off
  the plotted course's `<`, the `RISK` header (`RIS`) and the foundry's third star.
- **Why it matters:** the plotted row is drawn dim because it's the disabled option, so a player reads the current
  course as unavailable.
- This layout predates the milestone, but the board is this milestone's screen.
- **Fix:** a 17-character name column (`THE SUNKEN CHAPEL` is 17), so every row, the header and the `<` fit in 40.

**R-2, MINOR: the board's idle screen can't be read from across the hangar.**
- **Evidence** (`01_board_idle_3m.jpg`): at 3 m the 40-column page is about 6 px a character.
- D-84's reason for the top rows ("the idle screen shows it to the hangar") holds only within about a metre. D-84 is
  corrected.
- **Fix (pass 2):** the board's idle page in double-size type, the contract only.

**R-3, MINOR: the cost of selling early isn't stated where the choice is made.** The sell options show only today's
price. **Fix:** a one-line detail on each, `HER CUT 0017.00. AUDIT DAY PAYS 0048.00.` There is room once the blank row
between the pieces and the hold is dropped.

**R-4, MINOR: the audit warning ignores scrap in hands.** `Sell the hold first` counts only the hold, but scrap in a
diver's hands also goes at Marta's rate after the audit. **Fix:** count every diver's pieces with the hold.

**R-5, POLISH: the termination notice looks like any other slip** (`10_termination_slip.jpg`). Paper's danger ink
(RUST, UIResearch §8.6) isn't used. Pass 2.

**R-6, POLISH: nothing marks the moment audit day starts.** The crew finds out at the board, the dash
(`12_dash_audit_day_refused.jpg`, clear) or the checklist lamp. **Fix (pass 2):** the board prints an `AUDIT DUE` slip
on every peer when the last dive docks.

**R-7, POLISH: during a dive the board still says `DIVES LEFT 3`,** because a dive is used when it ends. A crewmate at
the station may read that as three more after this one. **Fix (pass 2):** `DIVE 1 OF 3 AT SEA` while a dive is under
way.

## Code quality

- **Q-2, MINOR: the tow fee is a money rule outside the economy.** "A quarter of the funds, at least $60" sits in
  code in `GameSession.ServerChargeTow`, and the simulation had to copy it. **Fix:** `EconomyService.ChargeTow`, with
  `GameConfig.towFeeFraction` (0.25) and `towFeeMinimum` (60) set by the data builder. The session and the
  simulation both call it.
- **Q-3, POLISH: the rate-as-percent text is built in three places** (`TerminalPages.Percent` and twice in
  `StationTerminal`). **Fix:** one helper.
- **Checked and correct:**
  - **No per-frame allocation added.** The dash, checklist and `CanUndock` additions only read fields; page text is
    built only on state changes and input.
  - **The save migration** is explicit (`MigrateToContract`), versioned and tested.
  - **Every contract value is data** (`GameConfig`, `DifficultyDefinition`), set by `DataAssetBuilder`.
  - **The style matches** the surrounding code: comment density, `TransactionResult`-style result structs, events on
    `GameSession`.

## After the fixes (re-verified)

FixLog rows 78–89; decisions D-87 to D-93 and the correction to D-84. Screenshots:
`Docs/Milestones/M1_Screenshots/pass1_after/`.

| ID | Before | After | Evidence |
|---|---|---|---|
| C-1 | A dry, broke crew in the cradle is stuck forever | The board offers `SCRUB THE NEXT DIVE` (two presses), and the last scrub opens audit day | `ScrubDive_*` tests; `quota` bot scrubs cycle 2's last dive with a dry tank; `pass1_after/08a_board_scrub.jpg` |
| C-2 | The difficulty changes between dives | It's set from the first launch to the audit; the board says so and the keys are refused | `Difficulty_ResizesTheQuota_ThenIsSetForTheContract`; `quota` bot |
| M-1 | Only the buyer's copy of a terminal prints | The server sends every paid slip to every peer | `ui` and `quota` bots (one peer); two machines untested |
| C-3 | Dropped scrap survives a firing; the stash waits for the next session | Loose scrap despawned, stash put back | `quota` bot: 6 pieces after firing, all from the stash |
| C-5 | Each peer signs the audit slip with its own number | The host's number on every peer | `quota` bot slip `CREW 4471` |
| B-1 | Chapel-only Q3: **97%** | Chapel-only Q3: **1.4%**; foundry Q3 100%; Q2 chapel 100%; Q1 with a botch 100% | `BalanceSimulation` (`run_171550_889`) |
| R-1 | Plotted course invisible; `RIS`; foundry `**` | `THE SUNKEN CHAPEL 0420 140M  **  <`, foundry `***`, header `DIST DEPTH RISK` | `quota` bot dump; `pass1_after/08a_board_scrub.jpg` |
| R-3 | Only today's price on the sell option | `MARTA KEEPS 0017.00 OF 0048.00.` under the selected option | `pass1_after/02_exchange_marta_vs_company.jpg` |
| R-4 | Warning counts the hold only | Counts every diver's hands too | Code review |
| Q-2/Q-4 | Tow fee in code, copied by the simulation | `EconomyService.ChargeTow` with `towFeeFraction` and `towFeeMinimum` | `Tow_TakesAShareOfTheFunds_…` |
| Q-3 | Three percent formatters | One | Compile |

**The economy after the change (growth ×1.8):**

| Crew (2,000 runs) | Q1 | Q2 | Q3 | Q4 | Q5 | Cycles passed | Q3 sold / quota |
|---|---|---|---|---|---|---|---|
| three, chapel only | 100% | 100% | 1% | 0% | 0% | 2.01 | 2,715 / 3,250 |
| three, foundry refit | 100% | 100% | 100% | 69% | 0% | 3.69 | 6,107 / 3,250 |
| three, foundry refit, one botch a cycle | 100% | 61% | 53% | 0% | 0% | 2.14 | 3,833 / 3,250 |
| three, foundry refit, Salvager | 100% | 100% | 100% | 100% | 1% | 4.01 | 7,329 / 2,750 |
| three, foundry refit, Abyssal | 100% | 89% | 87% | 0% | 0% | 2.76 | 4,982 / 3,900 |
| two, foundry refit | 100% | 78% | 71% | 0% | 0% | 2.49 | 3,391 / 2,750 |
| solo, foundry refit | 100% | 88% | 50% | 5% | 0% | 2.44 | 2,154 / 1,950 |

**Still open after pass 1** (all MINOR or POLISH; no BLOCKER or MAJOR left among the fixable items):
- R-2 (the board unreadable from across the hangar), R-5 (the termination notice in RUST), R-6 (an `AUDIT DUE` slip),
  and R-7 (the board during a dive): pass 2.
- Recorded findings for later milestones: B-3 (small crews and fuel; duo ×0.7 recommended, D-92), B-4 (the hold at
  risk on every tow, milestone 7), M-2 and M-3 (co-op), and B-2 (§7's foundry refit, a doc note).
