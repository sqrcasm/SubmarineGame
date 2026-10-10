# Milestone 1: The Quota Cycle

Running log for milestone 1 of [`GameplayLoop.md`](../GameplayLoop.md) §14: quota, dives left, Marta's cut, the
audit, overtime, firing and the board display. Written as the work happened, newest entries at the bottom of each
section. Branch `feature/quota-cycle`, from `fix/playtest-pass@7b5fa4f`. Decisions are D-73 onward in
[`DecisionLog.md`](../Playtest/DecisionLog.md); fixes from the improvement passes are FixLog rows 78 onward.

**Scope** (from the owner's brief, 2026-10-09): quota state in `ExpeditionState` with a save migration; data-driven
quota math (Q1 $1,000, ×1.5 rounded to $50, difficulty and crew-size multipliers); a dive is a launch that ends docked
or towed, three per cycle; Marta pays 65% off audit day, the Company 100% on it, stacked on the difficulty's scrap
multiplier, and every sale counts toward the quota at the price paid; the audit closes at the expedition board,
launches are refused until it does, met pays 20% of the overshoot and opens the next cycle, missed fires the crew
(termination notice, then a full reset). The display is diegetic only. **Out of scope:** air, ruins, monsters,
conditions, the wanted list, the Crews board.

## 1. Starting point

- **Working tree.** `git status` showed `Docs/DevLog.md` modified (the proposal's DevLog entry) and
  `Docs/GameplayLoop.md` untracked. As the owner asked, I didn't touch them and asked first. The owner chose
  "commit them for me, separately", so they went in as `e729b43 Docs: gameplay loop proposal` on the new branch,
  before any milestone work.
- **Editor.** Unity 6000.5.9f1 was open on the project (project lock), so everything ran through the `AgentBridge`
  (`Temp/AgentBridge`), not batch mode.
- **Baseline.** EditMode 27/27 pass (`run_161322_423`) before any change.
- **Data that differs from the design doc.** §8 says the start is "$600 and 35% fuel". The real
  `GameConfig.asset` and `DataAssetBuilder` start at **70%** (140 L), raised by D-13 in the playtest pass because 70 L
  couldn't make the chapel round trip. The simulation in the improvement passes uses the real 70%.

## 2. Design as built (first version)

**The rules live in `SubGame.Core`**, and the server is the only one that runs them. Clients only read the state and
ask by RPC.

- **The contract fields** (`ExpeditionState` v2): `cycle`, `quotaTarget`, `quotaCrew`, `quotaFixed`, `soldThisCycle`,
  `divesLeft`, `auditDay`. They ride in the same JSON snapshot every client already gets, so a late joiner receives
  the current cycle with the rest of the ledger.
- **The quota** is a pure function, `Contract.Quota(config, cycle, difficulty, crew)`.
  - The base chain starts at Q1 and multiplies by the growth, rounded to the step at every cycle: 1,000, 1,500,
    2,250, 3,400, 5,100.
  - Then the difficulty multiplier and the crew-size multiplier (solo, two, three or more) apply, and the result is
    rounded to the step again, never below one step.
  - The arithmetic is `decimal`, because 1,275 (cycle 2 for two) sits exactly on a $50 midpoint and float noise would
    round it either way depending on the multiplier.
- **Today's rate** is `Contract.SaleRate`: Marta's 65% (the broker's cut is the rest), or the Company's 100% on audit
  day. It is multiplied with the difficulty's scrap multiplier per piece, and halves round up.
  - `SellScrap` adds the price paid to `money`, `totalEarned` and `soldThisCycle`.
- **A dive** is used when it ends, in `EconomyService.EndDive`, called from `GameSession.ServerEndExpedition`, which
  runs when the cradle's winch finishes. A recovery, a fuel tow and a breach tow all end there.
  - The launch (`BeginDive`) fixes the quota and marks the dive under way.
  - After the last dive `auditDay` is set.
- **The quota follows the crew** (`SetCrew`, on client connect and disconnect) and the difficulty until the cycle's
  first launch fixes it. The host starts the session alone, so a quota fixed when the cycle opened would give every
  co-op crew the solo quota for cycle 1.
- **On load**, `EconomyService.Resume` does two things:
  - It opens cycle 1 for a ledger without a contract (a new one, or a migrated version-1 save).
  - It ends a dive that was under way when the game closed. The sub always respawns in the cradle, so quitting at sea
    is the same as coming home, and the dive is used.
- **The audit** (`CloseAudit`) is refused off audit day.
  - **Met:** overtime is 20% of the overshoot (paid as money; it doesn't count toward the next quota), and the next
    cycle opens with its quota sized for the crew at the board.
  - **Missed:** the ledger is overwritten in place with `ExpeditionState.CreateNew` (through JSON, so no field can be
    missed), and the server also takes what the divers are carrying.
- **Launching on audit day** is refused in `SubmarineVessel.CanUndock`. That runs on the server in `UndockRpc`, and
  it's also what the helm hold and the clamp lever ask. The check comes before the fuel check, because fuel wouldn't
  help.

**What the player sees** (all diegetic; nothing new on the screen):

| Where | What |
|---|---|
| Expedition board, top two rows (so the idle screen shows them across the hangar) | `QUOTA 0600.00   SOLD 0000.00` (green with `MET` once met); `DIVES LEFT 3   TODAY MARTA PAYS 65%`. On audit day: `AUDIT DAY. TODAY THE COMPANY PAYS 100%` and option 1, `CLOSE THE AUDIT ... SHORT 0150.00` or `QUOTA MET` |
| Salvage exchange | `MARTA PAYS 65% OF VALUE. HER CUT 35%.` / `THE COMPANY PAYS 100% ON AUDIT DAY.`; every piece in hand and the hold priced in two columns, `MARTA` and `COMPANY`. On audit day, only the Company's |
| Sale slip | Adds `MARTA'S RATE 65%` (or `COMPANY RATE`), `SOLD THIS CYCLE` and `QUOTA` |
| Audit slip (every peer's board printer) | Quota, sold, overtime, `QUOTA MET`, the next quota and dives. A miss prints the `NOTICE OF TERMINATION`, with the shortfall and `VESSEL, STORES AND CARGO REVERT TO THE COMPANY` |
| Helm dash, docked on audit day | `AUDIT DAY. SEE THE BOARD.` in place of `HOLD C RELEASE CLAMPS`; holding C buzzes `Audit day: close the audit at the expedition board` |
| Pre-dive checklist | Step 1, `PLOT A COURSE AT THE EXPEDITION BOARD`, opens again on audit day, so its NEXT lamp blinks toward the board |

## 3. What was built, file by file

**Core (`SubGame.Core`)**

- `Core/Economy/Contract.cs` (new): the pure terms.
  - `BaseQuota`, `CrewMultiplier`, `Quota` and `Price`.
  - `SaleRate` and `Overtime`.
  - `StartCycle`, which opens a cycle on the ledger.
- `Core/Economy/EconomyService.cs`:
  - Selling: `SaleRate`, `PriceOf`, `QuoteScrap(scrap, rate)`, and `SellScrap` at today's rate counting toward the
    quota.
  - The contract: `OpenContract`, `Resume`, `SetCrew`, `BeginDive`, `EndDive` and `CloseAudit`.
  - `SetDifficulty` resizes an unfixed quota.
  - The `AuditResult` struct.
- `Core/Session/ExpeditionState.cs`: version 2 and the seven contract fields. `CreateNew(config, crew)` opens cycle 1.
- `Core/Save/SaveSystem.cs`: the v1 → v2 migration (`MigrateToContract`). It clears the contract to "none" and drops a
  dive under way from before the contract.
- `Core/Data/GameConfig.cs`: the contract terms as data, plus `EditorSetupContract`.
  - `firstQuota`, `quotaGrowth`, `quotaStep`, `divesPerCycle`, `crewQuotaMultipliers`.
  - `brokerRate`, `companyRate`, `overtimeRate`.
- `Core/Data/DifficultyDefinition.cs`: `quotaMultiplier`.

**Data**

- `Tools/Editor/Builders/DataAssetBuilder.cs` sets the contract and the difficulty quota multipliers: Salvager ×0.85,
  Diver ×1, Abyssal ×1.2.
- It was re-run through the bridge (`exec SubGame.EditorTools.DataAssetBuilder.Build`). The `.asset` diffs are only
  the new fields and two difficulty descriptions.

**Game (Assembly-CSharp)**

- `Session/GameSession.cs`:
  - `CrewSize`; `Resume` on spawn; `SetCrew` on connect and disconnect.
  - `ServerBeginExpedition` and `ServerEndExpedition` call `BeginDive` and `EndDive`.
  - `RequestCloseAudit` → `CloseAuditRpc` (server, at the board), then `AuditClosedRpc` to every peer.
  - `ServerRepossessCarried`.
  - The host's "start over" sizes the new ledger for the crew.
- `Ship/SubmarineVessel.cs`: the audit-day refusal in `CanUndock`.
- `Ship/HelmDisplay.cs`: the launch page's audit-day row.
- `Station/LaunchChecklist.cs`: step 1 opens again on audit day.
- `Station/TerminalPages.cs`: the board's contract rows and the audit option; the exchange's two-column prices
  (`PriceRow`, `PriceHeads`).
- `Station/StationTerminal.cs`:
  - `Confirm` (the two-press close) and `OnAuditClosed` (the slip and the status line on every peer).
  - The shared `ReceiptHeader`; the sale slip's rate and quota lines; `PageText` and `Printer` for the bot.
- `Station/ReceiptPrinter.cs`: `LastLines`, for the bot.

**Tests and tools**

- `Tests/EditMode/QuotaTests.cs` (new, 22 tests), covering:
  - the quota chain, both multipliers, the midpoint, the data-driven terms and overtime;
  - the new cycle, crew sizing and difficulty sizing;
  - the dive counter and the audit-day launch refusal;
  - both rates, the stacking with difficulty, and selling nothing;
  - the audit refused, met, exact and missed (field-for-field reset), and the next quota sized for the crew;
  - reloading mid-dive and on audit day, and the v1 migration.
- `Tests/EditMode/TestData.cs`: the contract terms set explicitly, and Hard at quota ×1.25.
- `Tests/EditMode/EconomyTests.cs`: two price assertions updated on purpose, now off audit day at 65%:
  - `SellScrap` 100 → 65.
  - Hard scrap 75 → 49; the old 75 is now asserted on audit day.
- `Tests/PlayMode/StationSceneTests.cs`: the sale is now 3 × 26 = 78, not 3 × 40, and `soldThisCycle` is checked.
- `Tools/Playtest/PlaytestBot.cs`:
  - The `recovery` scenario now ends on audit day. It checks that the dash says so, that holding C is refused with
    the reason, the board's screen, and the checklist lamp.
  - New `quota` scenario: a whole contract on the real terminals, cycle 1 met, then cycle 2 closed short and fired.
- `Tests/PlayMode/InputDrivenPlaytests.cs`: wraps the new scenario.

## 4. Problems hit and how they were solved

- **The doc's starting fuel is out of date.** §8 says 35%, but the data is 70% (D-13). Logged in §1; the simulation
  uses the real data.
- **The quota can't be fixed when the cycle opens.** The host's session spawns before anyone else connects, so a
  quota fixed at cycle start would size every co-op crew's first quota for one player. The fix is to follow the crew
  until the first launch (D-74).
- **Midpoint rounding.** 1,500 × 0.85 = 1,275 is exactly between 1,250 and 1,300. `0.85f` is 0.8500000238, so float
  math rounds it up, and the double `0.85` rounds it down. Prices hit the same problem: `0.65f` × 50 = 32.4999988.
  The fix is to do all contract arithmetic in `decimal` from the typed value (`(decimal)0.85f` is exactly 0.85), with
  halves rounding up. A test pins the 1,275 case (D-75, D-76).
- **The migration needs the data.** `SaveSystem` has no `GameConfig`, and the quota needs one. The migration clears
  the contract to "none" (cycle 0), and `EconomyService.Resume` opens cycle 1 once the session has the data and the
  crew size. A test covers the pair (D-79).
- **Firing has to reset a state that three things hold**: the session, its economy, and the quote service. Swapping
  the object would mean re-pointing all three, and missing one leaves a stale ledger. The fix is
  `JsonUtility.FromJsonOverwrite` from `CreateNew`. A test compares the result with a new expedition's JSON, field
  for field.
- **Method named like the type.** A `TerminalPages.Contract(...)` method would have shadowed `SubGame.Core.Contract`
  inside that class. Renamed to `ContractRows` before it compiled.
- **The validator logs.** Each EditMode run rewrites `Docs/Playtest/Logs/static_scan.md` and `animation_gates.md`
  with a new timestamp and nothing else. They're restored before each commit, so the history isn't noise.
- **A bug that showed only through timing (pass 3).**
  - The first pass 3 run of `quota` passed every check but logged one exception, from the receipt printer (P3-3).
  - It needed two slips at one terminal 32–57 s apart. The new board check had moved the bot's timing into that
    window; earlier runs had missed it by luck.
  - The regression check doesn't rely on luck. The bot waits until the first slip drops by itself, then prints the
    next one.
- **The app was closed mid-pass (pass 3).** The editor went with it. I reopened it on the project, waited for the
  bridge's domain reload, and carried on. The owner's save was already restored at the end of pass 2, so nothing was
  left half-done. On that restart the editor rewrote four TextMesh Pro font assets
  (`Assets/Resources/Fonts/*SDF.asset`). They aren't part of this work, so they are left uncommitted for the owner.

## 5. Tried and reverted

- **The first foundry plan in the simulation never refitted.** It bought Aux Tanks I and the Economizer I, the route
  §7 names, but with 9 minutes on site at idle and a 5% reserve the trip needs 286 L against the refit's 280 L. Every
  "foundry" run silently stayed at the chapel, and its numbers matched the chapel-only row exactly, which is how it
  showed. The plan was replaced with a search for the cheapest refit that really reaches the foundry (Aux Tanks II,
  $950), and the shortfall went into the critique as B-2.
- **The simulation first carried a copy of the tow rule.** It was removed once the rule moved into
  `EconomyService.ChargeTow` (Q-2).
- **Growth ×1.75** was the first candidate that met "Q3 needs the foundry" (9% chapel-only). It was rejected for ×1.8
  (1%), because the hauls are modelled and ×1.75 sits on the line.
- **R-1, first attempt.** Narrowing the destination columns to 40 still didn't show the plotted course's `<`. The
  real cause was `CrtPage.AddOption` cutting every amount-less label three columns early. My first change to
  `AddOption` also shortened options *with* an amount by one column; I caught that before compiling and reverted it,
  so only amount-less options changed.
- **Pass 3's first difficulty check.**
  - I first wrote the bot check as "after cycle 1's first sale, the board says the difficulty is set". That was pass
    2's rule, now on screen, and it passed.
  - The reviewer then showed that the rule traps a new crew (R3-1), and D-102 opened a new ledger's first contract
    until the launch.
  - The check was turned around (in cycle 1 the difficulty is still open), and the "set" check moved to cycle 2,
    after its first purchase.

## 6. Test runs

| When | Suite | Result | Notes |
|---|---|---|---|
| Baseline, before any change | EditMode | 27/27 pass | `run_161322_423` |
| First version | Compile | 0 errors | Two warnings, both pre-existing in the team's code (`MonsterSpawner`, `Player`) |
| First version | EditMode | **49/49 pass** | `run_162820_497`: 27 existing plus 22 in `QuotaTests` |
| First version | PlayMode | **11/11 pass** | `run_163209_543`, 461 s: 5 `StationSceneTests` and 6 input-driven scenarios (helm, recovery, doors, pad, nav, quota) |
| First version | Bot scenarios outside the PlayMode suite | station, edge, ui, diver, views, hero: **0 failed, 0 errors** each | Run through the bridge (`runbot.sh`), with a fresh save each run; the owner's save was backed up first and restored after, SHA-1 `f91e597b…` |

| Pass 1, critique evidence | EditMode, `BalanceSimulation` only | 3/4 pass | `run_165453_839`: Target 2 failed (Q3 chapel-only 96.9%); the first foundry plan never refitted (§5) |
| Pass 1, critique evidence | `BalanceSimulation`, reworked, plus the sweeps | 4/5 pass | `run_165720_857`, `run_165920_878`: Target 2 still fails on the shipped data (the point of the critique); the sweeps found ×1.8 |
| Pass 1, critique evidence | `quota` and `recovery` bots with screenshots | 0 failed each | `M1_Screenshots/pass1_before` (12 images) |
| Pass 1, after the fixes | Compile | 0 errors | Same two pre-existing warnings |
| Pass 1, after the fixes | EditMode | **57/57 pass** | `run_171550_889`: 49 + 5 simulation + 3 new contract tests (scrub ×2, tow) |
| Pass 1, after the fixes | `quota` bot | 0 failed (41 checks) | Twice: the first run showed the plotted `<` still missing (§5), the second after the `AddOption` fix |
| Pass 1, after the fixes | PlayMode | **11/11 pass** | `run_172055_872`, 467 s |
| Pass 1, after the fixes | Bot scenarios outside the PlayMode suite | station, edge, ui, diver, views, hero: **0 failed, 0 errors** each | Owner's save restored afterwards, SHA-1 `f91e597b…` |

| Pass 2 | EditMode | 56 pass, 2 skipped (explicit) | `run_174339_158`: my own pass 2 items in; the suite back to 9.2 s from 37 s |
| Pass 2 | EditMode, the crew sweep by name | 1/1 | `run_174401_974`, 13.6 s: explicit tests still run when named |
| Pass 2 | PlayMode, mid-pass | 11/11 | `run_174738_455`, while the independent review ran |
| Pass 2 | Bots outside the PlayMode suite, mid-pass | 0 failed, 0 errors each | station, edge, ui, diver, views, hero |
| Pass 2, after the review's fixes | Compile | 0 errors | — |
| Pass 2, after the review's fixes | EditMode | **61/61 pass, plus 2 explicit** | `run_180813_338`, 8.9 s |
| Pass 2, after the review's fixes | `quota` bot | 0 failed (48 checks) | Adds the double tap, the stale sale, the stale upgrade and NEW EXPEDITION's cleanup |
| Pass 2, after the review's fixes | PlayMode | **11/11 pass** | `run_181100_121`, 467 s |
| Pass 2, after the review's fixes | Bots outside the PlayMode suite | station, edge, ui, diver, views, hero: **0 failed, 0 errors** each | The owner's save restored, SHA-1 `f91e597b…` |

| Pass 3, after P3-1 and P3-2 | Compile, EditMode | 0 errors; 62/62 pass, plus 2 explicit | `run_211815_205`, after the editor was reopened; the balance report matches pass 2 row for row |
| Pass 3, critique evidence | `quota` bot | 0 failed, **1 error** | Every check passed; the error log caught `ReceiptPrinter.TearOff` (P3-3) |
| Pass 3, after the review's fixes | Compile | 0 errors | Same two pre-existing warnings |
| Pass 3, after the review's fixes | EditMode | **62/62 pass, plus 2 explicit** | `run_213335_352`; again on the final code, `run_214830_053`, 12.6 s |
| Pass 3, after the review's fixes | `quota` bot | 0 failed, 0 errors (57 checks, then 59) | The second run adds NEW EXPEDITION through the pause menu |
| Pass 3, after the review's fixes | PlayMode | **11/11 pass** | `run_213850_040`, 497 s |
| Pass 3, after the review's fixes | Bots outside the PlayMode suite | station, edge, ui, views, hero: **0 failed, 0 errors**. diver: **5, then 2, then 1 failed**, 0 errors | `diver`'s failures were frame-timing gates, a different set each run, while Counter-Strike 2 ran on the machine (about 1.8 cores; the editor got 31 fps). Pass 3 touches no diver code. The owner's save restored, SHA-1 `f91e597b…` |

Bot checks added in the first version, and what they showed:

- **`quota`** (34 checks, all pass).
  - At spawn the board read `QUOTA 0600.00   SOLD 0000.00` / `DIVES LEFT 3   TODAY MARTA PAYS 65%`.
  - A Storm Lantern (value 48) priced `0031.00  0048.00` and sold for $31 at Marta's rate. The slip read
    `MARTA'S RATE 65%` and `SOLD THIS CYCLE 0031.00`.
  - Three dives, then audit day: the board read `CLOSE THE AUDIT .... SHORT 0569.00`, and the clamps refused
    (`Audit day: close the audit at the expedition board`).
  - The hold (six pieces) sold for $600 at 100%. The audit closed met: $631 against $600, overtime $6, cycle 2
    opened at $900.
  - Cycle 2: three dives and nothing sold. The first press warned (`SHORT 0900.00. SELECT AGAIN TO CLOSE.`), and the
    second fired the crew.
  - After firing: $600, no upgrades, stores, hold or carried scrap; cycle 1 at $600. The slip printed
    `NOTICE OF TERMINATION`, and the new crew can launch.
- **`recovery`** (6 new checks, all pass). The run's recovery, fuel tow and breach tow are its three dives, so it ends
  on audit day.
  - The dash shows `AUDIT DAY. SEE THE BOARD.`
  - Holding C leaves the clamps on, and the dash says `Audit day: close the audit at the expedition board`.
  - The board calls the audit, and the checklist's NEXT lamp is back on step 1.

## 7. Improvement passes

### Pass 1

[Critique](M1_Pass_1_Critique.md): 1 BLOCKER, 4 MAJOR to fix, 1 MAJOR finding to record, then MINOR and POLISH.

**How it was judged:**
- a re-read of the whole diff;
- a new balance simulation (`BalanceSimulation.cs`: 2,000 seeded runs per crew on the real data, with the real rules
  and §8's hauls);
- twelve screenshots of the real terminals, slips and dash, from the `quota` and `recovery` bots
  (`M1_Screenshots/pass1_before`). I looked at each one before writing the readability section.

**What changed:**

| ID | Severity | Before | After |
|---|---|---|---|
| C-1 | BLOCKER | A docked crew with a dry tank and no money can never reach the audit | The board offers to scrub the next dive (two presses) |
| C-2 | MAJOR | The difficulty changes between dives (CR-17), so a crew can sign on Diver and sell under Salvager | Set from the first launch until the audit |
| M-1 | MAJOR | Only the buyer's copy of a terminal prints a slip | The server sends every paid slip to every peer |
| B-1 | MAJOR | A chapel-only crew of three makes Q3 in 97% of runs | Growth ×1.8: chapel-only 1.4%, foundry 100%, Q2 chapel 100%, Q1 with a botch 100% |
| R-1 | MAJOR | The plotted course's `<`, `RISK` and the third star are cut off | All visible (root cause in `CrtPage.AddOption`) |
| C-3 | MINOR | Dropped scrap survives a firing | Loose scrap despawned, stash put back |
| R-3 | MINOR | The sell options show only today's price | `MARTA KEEPS 0017.00 OF 0048.00.` |
| R-4 | MINOR | The audit warning counts only the hold | Counts hands too |
| Q-2 | MINOR | The tow fee in code, copied by the simulation | `EconomyService.ChargeTow` and data |
| C-5, Q-3 | POLISH | Per-peer crew number on the audit slip; three percent formatters | Host's number; one formatter |

**Recorded, not changed:**
- **B-3:** small crews and fuel; duo ×0.7 recommended (D-92).
- **B-4:** the hold at risk on every tow, milestone 7.
- **B-2:** §7's refit note.
- **M-2, M-3:** co-op.
- **R-2, R-5, R-6, R-7:** pass 2.

**Re-verification:** compile 0 errors; EditMode 57/57; PlayMode 11/11; all 12 bot scenarios 0 failed, 0 errors (table
in §6).

### Pass 2

[Critique](M1_Pass_2_Critique.md). This time I added a second pair of eyes: a separate reviewer given only the brief
and the diff, with instructions to find failing scenarios. It found **one MAJOR** I had missed and six MINOR. My own
re-read found the scrub race, the slow suite and the screenshot side effect; the reviewer found the scrub race
independently.

**What changed:**

| ID | Severity | Before | After |
|---|---|---|---|
| R2-1 † | **MAJOR** | A double-click on a short audit fires the crew (about 150 ms) | The confirming press must come 0.5–4 s after the arming one; any option repeated within 0.3 s is ignored |
| P2-1 | MINOR | Two crew members scrubbing at once lose two dives | Requests carry the count they saw; stale ones are refused |
| R2-2 † | MINOR | The difficulty is free between an audit and the launch, while money moves | Fixed by the cycle's first sale, purchase, repair, launch or scrub |
| R2-3 † | MINOR | NEW EXPEDITION keeps hands and loose scrap | Shares the firing start-over |
| R2-4 † | MINOR | Quitting at sea is a free tow and dodges a breach's flood | Charged and flooded on load; the breach rule is in Core, as data |
| R2-5 † | MINOR | A Company-rate sale can land at 65% after the audit closes | Refused when the rate changed; a met audit with pieces unsold takes two presses |
| R2-6 †, R2-7 † | MINOR | No reach check on the difficulty; a double upgrade buy | Reach check; requests carry the level seen |
| P2-2 | MINOR | The contract unreadable at 3 m | Double-size idle screens on the board and the exchange |
| P2-3, P2-4 | MINOR | EditMode 37 s; screenshots written on every test run | 8.9 s (explicit sweeps); screenshots opt-in |
| P2-5, P2-6, P2-7, R2-10 † | POLISH | No audit-day cue; `DIVES LEFT` during a dive; plain termination notice; silent difficulty reset | `AUDIT DUE` slip and bell; `DIVE 1/3 AT SEA`; RUST notice; the difficulty on the slip |
| R2-8 †, R2-9 †, P2-8 | POLISH | Stale comments, an unused parameter, an inferred row | Cleaned |

**Re-verification:**
- Compile 0 errors.
- EditMode 61/61, plus 2 explicit sweeps (8.9 s).
- PlayMode 11/11.
- All 12 bot scenarios 0 failed, 0 errors (`quota` 48 checks).
- Balance unchanged.

**Open after pass 2:** no BLOCKER or MAJOR defect. The one MAJOR *finding* still open, B-3 (small crews and fuel),
needs the owner's call (see §8).

### Pass 3

[Critique](M1_Pass_3_Critique.md).
- **Why a third pass.** The brief asks for one if anything MAJOR is still open. No MAJOR defect was, but B-3 was, and
  nobody but me had reviewed pass 2's own fixes.
- **The reviewer.** As in pass 2, a separate reviewer got only the brief and pass 2's diff. It found both bugs from my
  re-read independently (P3-1, P3-2), plus seven more (one MINOR, two pre-existing MINOR, four POLISH). It also
  showed that D-95 rested on a false premise (R3-1).
- **The MAJOR.** It came from neither review: the `quota` bot's error log caught it (P3-3).

**What changed:**

| ID | Severity | Before | After |
|---|---|---|---|
| P3-3 | **MAJOR** | A print 32–57 s after the previous one at a terminal throws; the slip, and after an audit the alarm and status line, are lost | The timed-out slip is forgotten once it drops; the bot prints in that window on purpose and logs 0 errors |
| P3-1 (also †) | MINOR | A host who quits during the tow's winch pays the tow twice | A dive pays for one tow (`towPaid`) |
| P3-2 (also †), R3-1 † | MINOR | The board offers keys the server refuses; a new crew's first fuel locks the difficulty for an hour | The board asks the server's rule; a new ledger's first contract stays open until its launch (D-102) |
| R3-4 † | MINOR | A crewmate's difficulty change reprices a sale or purchase in flight | Requests carry the price they were shown (D-103) |
| R3-3 †, R3-5 † | MINOR (pre-existing) | The beacon in a breach alarm tows twice; a double-click on NEW EXPEDITION wipes the ledger | No beacon during a breach (D-104); NEW EXPEDITION takes the terminals' 0.5 s gap |
| R3-6 †, R3-7 †, R3-8 † | POLISH | `PROCESSING_` after a too-early press; a cut warning; a silent reload charge; two breach thresholds | Warning kept; `PCS UNSOLD`; a toast (D-105); one `BreachedHull` |
| R3-9 †, P3-4 | POLISH | A forgotten screenshot tag writes into `Docs/` forever; stale comments | The tag lasts one run; comments fixed |

**Recorded, not changed:** P3-5. Quitting at sea with any fuel is a free trip home, however far out (D-106,
milestone 7).

**Files changed in pass 3:**
- **Core.** `ExpeditionState` gains `towPaid`. In `EconomyService`, `ChargeTow` charges once per dive,
  `DifficultyFixed` follows D-102, and `BreachedHull` is new.
- **Session.** `GameSession`: price-carrying requests with `RefuseRepriced` and `RefuseStaleSale`, and the resume
  toast.
- **Ship.** `SubmarineVessel`: the beacon is refused during a breach, the breach tow is skipped when a cradle already
  has the sub, and the shared threshold is used.
- **Station.** `TerminalPages`: the board's difficulty, the prices the requests carry, the shorter warning.
  `StationTerminal`: the warning is kept on a too-early press. `ReceiptPrinter`: `TearOffCurrent`.
- **UI.** `PauseView`: NEW EXPEDITION's gap.
- **Tools and tests.**
  - `DemoCapture` passes the pump price.
  - `PlaytestBot`: the one-run tag, `HangingSlip`, and nine new `quota` checks (59 in all). The NEW EXPEDITION check
    now goes through the pause menu with real keys.
  - `QuotaTests`: one new test, one rewritten for D-102, and one at the shared breach threshold.

**Re-verification:**
- Compile 0 errors.
- EditMode 62/62, plus 2 explicit sweeps.
- PlayMode 11/11.
- `quota` bot 0 failed, 0 errors (59 checks).
- `station`, `edge`, `ui`, `views` and `hero`: 0 failed, 0 errors.
- **`diver` did not pass.** In three runs it failed different frame-timing gates each time: foot-slide drift spikes,
  and a 51 ms pose change against a 50 ms gate at 31 fps. It logged 0 errors. Counter-Strike 2 was running throughout
  (about 1.8 cores), and pass 3 touches no diver code. It needs a re-run on an idle machine (details in the
  critique).
- Balance unchanged. The owner's save restored, same SHA-1.

**Open after pass 3:** no BLOCKER or MAJOR defect. B-3 is still a MAJOR balance *finding* and the owner's call. The
rest is in §8.

## 8. Open for later milestones

Nothing here blocks milestone 1. Each item names where it belongs.

| Item | What's open | Where |
|---|---|---|
| **B-3** (MAJOR finding) | Solo and duo crews can't absorb a botched dive (Q1 with one botch: 49% solo, 54% duo), because fuel is a fixed cost per dive. The simulation recommends duo ×0.7 (a pair's chapel makes Q2 98% of the time, against 60% at ×0.85). The brief's ×0.6/×0.85/×1 are kept (D-92); this is the owner's decision. Recorded in GameplayLoop §15. | Owner's call, with the fuel price at milestone 2 and real crew hauls at milestone 6 |
| **Fuel price** | §15's open decision. The simulation says it's what decides small crews' margins (B-3). | Milestone 2 |
| **B-4, D-85** | The hold is lost only on a breach tow. Until a fuel tow forfeits it too (§6.6), holding scrap for audit day carries little risk. | Milestone 7 |
| **P3-5, D-106** | Quitting at sea with any fuel left is a free trip home, however far out. | Milestone 7 |
| **M-2, D-74** | A crew that grows after the cycle's first launch keeps the smaller quota. | Milestone 6 |
| **M-3** | Co-op is untested on two machines. Crew sizing, the late joiner's snapshot, the broadcast slips, and the stale-request refusals are covered by the solo bot (one peer) and by code review. | Milestone 6 |
| **B-2** | §7's foundry refit note is now corrected in GameplayLoop. The upgrade costs themselves get tuned when the foundry exists. | Milestone 8 |
| **Hauls** | The simulation's hauls are §8's guesses (about $60 a piece, 12–15 pieces a good chapel dive). Re-run `BalanceSimulation` with real spawn tables once the chapel exists. | Milestone 2 |
| **Crews board, wanted list, conditions** | Out of scope for milestone 1, as the brief says. Firing has a notice slip but no name on the Crews board yet. | Later |
