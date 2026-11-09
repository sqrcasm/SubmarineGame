# Milestone 3: Air Banks and Recall

Running log for milestone 3 of [`GameplayLoop.md`](../GameplayLoop.md) §14: the boat's air banks as the dive's clock,
the recall horn at the reserve line, what happens at zero, and air on the pre-dive checklist. Written as the work
happened, newest entries at the bottom of each section. Branch `feature/air-banks`, from `feature/chapel-dive@4f97b6a`.
Decisions are D-123 to D-136 in [`DecisionLog.md`](../Playtest/DecisionLog.md); the improvement passes' fixes are
FixLog rows 135–154. **Done** 2026-11-06, after two improvement passes (§9). The follow-up of 2026-11-09 fixed what the
passes had recorded ([`M3_FollowUp.md`](M3_FollowUp.md): D-137 to D-142, FixLog rows 155–162).

**Scope.** There was no separate brief for this milestone. The owner's request was "read the documents and start on the
next milestone", so the scope comes from the documents:
- GameplayLoop §14, row 3: **done when** the horn sounds at 25%, zero behaves as specified, and the checklist
  includes air;
- §6.1, the air banks;
- §10, where each new value lives;
- §6.6 and §9 where they touch air.

In scope:
- **The banks.** One bank, server-authoritative and in the save, drawn by the boat at sea and by each diver in the
  water, more the deeper they are.
- **Readouts.** A gauge on the dash with the reserve lamp on it, and the bank's pressure on the dash CRT and the
  Assist mirror.
- **The recall horn** at the reserve line (25%).
- **Zero, as §6.1 specifies.**
  - Divers in the water go on their bail-out bottles (60 s).
  - The crew aboard gets a CO₂ headache: the vision narrows and the breathing gets loud. After 90 s it starts doing
    harm.
  - The boat can still sail.
- **Charging the banks at the station** for about $100 a full charge (pump No. 2).
- **The checklist's air step**, and the launch warning for low air.
- **The bail-out bottle's wrist gauge**, raised with a hold key (§10).

Out of scope, and why:
- **Hoses, reels, hose length and the phone** (milestone 6 by §14). Until then every diver in the water breathes
  from the banks wherever they walk (D-125).
- **The tender's air panel** by the airlock (milestone 6, with the tender).
- **The emergency ballast blow's 15%.** The game has no emergency blow yet; it belongs with breaches (milestone 5).
- **Death, bodies, suit fees and spectating** (milestone 7). Zero air needs some end state, so a minimal blackout is
  built (D-127).
- **The Stir, monsters and conditions.**

## 1. Starting point

- **Working tree.** `git status` showed the same uncommitted owner changes as at milestone 2's start: the four TextMesh
  Pro font assets, `PlayerBuilder.cs` modified, and `Art/VideoSource/`, `DemoVideo.cs` and a `_Recovery` scene
  untracked. They are left alone, as before: never staged, discarded or folded in. They compile with the project, so
  every compile and test run below includes them.
- **Editor.** Unity 6000.5.9f1 was open on the project (pid 3168, project lock), so everything runs through the
  `AgentBridge`.
- **What exists.**
  - The boat burns fuel on the server and replicates it.
  - The dash has four needle gauges (depth, fuel, hull, speed), four annunciator lamps and the CRT.
  - The pre-dive checklist board has six steps.
  - The pump terminal sells diesel only.
  - The diver has three breathing loops (calm, exertion, fear) and an idle wrist-gauge glance (`Idle_Gauge`). D-29
    noted that no wrist gauge exists.
  - Nobody has health. `DiverController.Kill()` exists, but nothing calls it.
  - The balance simulation stands in for air with a fixed 12 minutes on site for every crew.

## 2. Design (first version)

### 2.1 The model, and why it isn't per person

§6.1 lists three drains: the crew aboard breathing, each diver on a hose (more at depth), and the emergency blow. Its
targets are for the intended crew of three (two out): about 12 minutes on site at the chapel and about 9 at the foundry.

Read literally, as a draw per person aboard plus a draw per diver, the model can't hold §8's balance. A solo diver has
nobody aboard and is the only one drawing, so they always get at least twice the intended crew's time. Diver-minutes
per dive then come out the same as a crew of three, so the solo haul does too, at a 0.6 quota.

**D-123.** The banks feed two things:
- *the boat's air*, a steady draw whenever she is away from the cradle, whoever is aboard (the cabin's renewal: "the
  crew's breathing");
- *each diver in the water*, a draw that grows with the absolute pressure, 1 + depth / 10 m: real physics, "as real
  divers do".

Solved on the two targets:

| | Value |
|---|---|
| Bank, base | 120 m³ of free air, shown as 200 bar |
| The boat at sea | 6.0 m³/min |
| A diver in the water | 29 L/min at the surface (a diver at rest), × (1 + depth / 10 m): 0.32 m³/min at the chapel, 0.78 at the foundry |
| Reserve line | 25% (50 bar) |

On the planned cruise (FuelModel's 75% throttle), from full banks:

| Crew (divers out) | Chapel, min on site | Foundry, min on site |
|---|---|---|
| Solo or a pair (1) | 12.8 | 10.2 |
| Three (2) | 12.1 | 9.1 |
| Four (3) | 11.6 | 8.2 |

- *From the reserve line* the boat alone has 5 minutes, and the trip home from the chapel takes 2–3. So a crew that
  heeds the horn gets home with air to spare, and one that lingers a minute or two still does.
- *Divers count more the deeper they go.* Each one out takes 0.6 minutes off the chapel's time and 0.9 off the
  foundry's. The foundry is shorter for its depth and its longer trip ("more hands, more air burned", and "deep ruins
  give less time").
- *Revised in the first version.* The first model was a 5 m³/min boat and divers at 0.6 m³/min × (1 + depth / 155 m),
  stretched pressure:
  - It gave one diver out 13.7 minutes, 1.9 more than three.
  - The balance simulation then had a solo chapel-only crew making Q3 77% of the time (§8).
  - Real pressure solves the same two targets with the boat's draw largest, and cuts the solo edge to 0.7 minutes.

### 2.2 Who breathes what (D-125)

Each diver is classed by where they are, every tick, on the server:

| Where | Breathes | Draws on the banks | At zero |
|---|---|---|---|
| **Station:** in the station (its air or its pool), or anywhere while the boat is in the cradle | The station's air | No | Nothing |
| **Cabin:** aboard and dry, the boat away | The boat's air | Covered by the boat's draw | The cabin goes stale |
| **Water:** in open water, or in the flooded airlock, the boat away | The banks, through the helmet | 0.6 m³/min × (1 + depth/155) | The bail-out bottle |

There are no hoses before milestone 6, so a diver in the water breathes from the banks however far they walk.

### 2.3 Zero

The bank never goes below zero. When it gets there:

- **Divers in the water switch to their bail-out bottles: 60 s, at any depth.** After that they are drowning, and
  black out in 15 s. Back aboard and dry with no air in the banks, they are in the stale cabin.
- **The crew aboard breathes a stale cabin.**
  - For 90 s it is a headache: the vision narrows and the breathing gets loud.
  - Then it does harm: a distress meter fills over 120 s, the vision closes further and greys, the breathing
    labours.
  - Full, the diver blacks out (D-127).
  - The boat can still sail. From the chapel the trip home is about 3 minutes, against 3.5 minutes of air-starved
    cabin before blackout. A pilot who leaves at zero gets home; one who first waits for a diver to lock in may not.
- **Fresh air** (back at the station) clears the stale timer and drains the distress meter in 20 s. On the bottle both
  wait: the stale timer (pass 1, R1-2: it used to clear, so a dip into the flooded airlock bought a fresh 90 s of grace)
  and the harm (pass 2, R2-2: the bottle drained it six times faster than the cabin filled it).
- **The bottle recharges from the banks** when the diver is back aboard and dry with air in the banks, or at the
  station.

### 2.4 Blackout before milestone 7 (D-127)

- *When the distress meter fills* (drowning, or harm from a stale cabin), the diver collapses: `Kill()`, the view fades
  to black, and what they carried drops where they fell.
- *When every diver in the session is down while the boat is away,* the station's tow comes for her (§6.6: "Whole crew
  down: the tow beacon fires"). It charges the fee, cuts the anchor, shuts the outer hatch (pass 1: she came home with it
  open and the airlock flooded), and the dive counts.
- *Once the boat is in the cradle,* everyone who blacked out wakes in the station, and anyone still down wakes when she
  leaves it again (pass 1).
- *Every peer knows a diver is down*, the server included (pass 1, R1-1: only the owner's machine did, so a remote body
  in the hatchway held the hatch open). The server lets go of the helm for a pilot who blacks out.
- *Left for milestone 7:* bodies, suit fees, spectating and the hold's forfeit. A diver who blacks out while a
  crewmate still stands stays down until the boat docks.

### 2.5 The recall horn and the readouts

- **The horn.**
  - The boat sounds three long blasts when the banks cross the reserve line, or once she is out of the cradle if she
    launched below it (pass 2, R2-7).
  - It sounds one more blast each minute while anyone is still in the water below the reserve. The minute starts over
    in the cradle.
  - A subtitle says what it means.
  - It is heard through the water around the ruin, as well as aboard.
- **The air gauge** is a fifth dial on the dash: AIR BANKS, 0–200 bar, red below 50, in the inner slot beside the CRT
  on the pilot's left (D-128).
  - Its reserve lamp is a red jewel over the dial: steady below the reserve, blinking fast at zero.
- **The dash CRT.** Every page shows the bank.
  - The launch check sets the bank against what the dive needs, e.g. "AIR 200 BAR NEED 093 BAR". The need is the way
    out, three minutes on site for the divers the crew will send, and the reserve.
  - At sea the moored and emergency pages have an AIR row ("RESERVE", "AIR BANKS EMPTY"). The scope's and the card's
    top rows carry it beside the heading ("AIR 046", "AIR EMPTY").
- **The launch warning.** Launching with less than the dive needs asks for a second hold, as low fuel does (D-121's 8
  seconds).
- **The checklist** gets a seventh step, 3: CHARGE THE AIR BANKS AT PUMP No. 2.
- **Pump No. 2** charges the banks: priced per cubic metre, $0.85, so $102 for the base bank, and the difficulty's fuel
  multiplier applies to it as well.
- **The Assist mirror** adds AIR in bar, and the bottle's seconds while on it.

### 2.6 The bail-out bottle's wrist gauge

- A small brass gauge strapped over the back of the left cuff, placed at runtime from the hand's finger bones. Its
  dial reads as a watch does: 12 o'clock to the little finger's side, 3 o'clock to the hand.
- Holding X (pad: d-pad up) raises the forearm in `Idle_Gauge`'s own reading pose, so there is no new clip. The view
  glances down to it, and gives the view back on release (D-132).
- The needle reads the bottle: full (200 bar) until it is used, then down to empty over its 60 s.
- The owner sees it with the first-person arms; everyone else sees it always.
- *Pass 1:* the strap is fitted to the sleeve's measured cross-section (55.5 mm in model units, 15.6 mm toward the thumb
  from the back of the hand).

### 2.7 A session that closed at sea (the owner's D-134, and passes 1 and 2)

The resume always brings the boat back to the cradle and counts the dive (D-73). Since the owner's call it no longer
brings her home for free:
- *Under way or at the ruin,* she sails home from the plotted ruin at the planned cruise: the trip's fuel (66 L from the
  chapel) and the boat's air for its minutes (9.3 m³) are burned.
- *She gets only as far as her fuel goes and her crew can breathe:* the banks, then what the crew still standing had left
  of the stale cabin when the session closed, which the boat writes into the save every step at sea (pass 2). Short of
  home either way, the tow brings her the rest for its fee ("Ran dry on the way home…", "The air gave out on the way
  home…").
- *In the cradle's grip* (the winch drawing her in) she is home already: nothing to sail or pay (pass 2).
- *On the tow's line* (the whole crew down, or a dry tank or a breach at sea) she was towed, and the fee is charged once.
- *The course stands* while she is out: the board won't re-plot it (pass 2).
- *Not modelled:* the boat's position (the trip is always the ruin's), and a killed process, which resumes from the last
  save. The save is written on every transaction and on a quit, and when the cradle takes her.

## 3. What was built, file by file

**Core (pure C#, `SubGame.Core`, tested alone)**
- `Core/Sub/Air.cs` (new):
  - `AirModel`: the draws (the boat's, a diver's by depth), the reserve line, bar on the gauge, what a fall crossed,
    the minutes on site, and what a dive needs at the launch;
  - `DiverBreath`: one diver's bottle, stale time and distress, stepped per tick, with the tunnel's narrowing and the
    breathing's labour, packed into 32 bits for the network;
  - `BreathSource` and `BreathMode`.
- `Core/Data/GameConfig.cs`: the air's tuning (the draws, the depth scale, the reserve, the horn's repeat, the price, the
  bottle, the stale cabin's grace and harm, drowning, recovery). `SubmarineStatsDefinition.cs`: the bank's base
  capacity (120 m³).
- `Core/Data/UpgradeDefinition.cs` and `Core/Sub/SubmarineStats.cs`: `SubStat.AirCapacity`, appended, so an upgrade can
  carry it.
- `Core/Session/ExpeditionState.cs`: `subAir` and `airCostCarry`, save version 3. `Core/Save/SaveSystem.cs`: version 2
  marks the banks unknown.
- `Core/Economy/EconomyService.cs`:
  - `BuyAir` and `QuoteAir`, partial charges with the rounding carried, as fuel does;
  - extra capacity arrives empty;
  - `Resume` charges unknown banks full.

**The boat**
- `Ship/SubmarineVessel.Air.cs` (new; `SubmarineVessel` is now partial). On the server, every physics step:
  - the banks' draw, and each diver classed and their breathing stepped;
  - the horn at the reserve line and each minute after while divers are out;
  - the banks-empty word;
  - a blackout, the whole crew's tow, and waking in the station once docked.

  Every peer gets the bank's level, `DiveAirNeed` and `LowAirForDive`.
- `Ship/HelmDisplay.cs`: AIR on every page (against NEED in the launch check, RESERVE and EMPTY at sea; without its
  unit where it shares a row, on the scope and in the card's header) and the reserve lamp.
- `Ship/SubInstruments.cs`: the AIR BANKS needle.
- `Ship/PilotSeat.cs`: the second hold for a launch short of air.

**The diver**
- `Player/DiverController.cs`: the replicated breath (server-written), the blackout and waking RPCs, the pace slowed
  by distress, and the wrist flag.
- `Player/DiverAirEffects.cs` (new, owner only): the tunnel and blackout volumes; the helmet's hiss cut off and the
  bottle's valve.
- `Player/DiverWristGauge.cs` (new): the gauge strapped on the left hand from the finger bones, its needle on the
  bottle.
- `Player/DiverAnimator.cs`: the wrist hold (Idle_Gauge at its reading frame) and the first-person arms with it. It
  reads the controller's wrist parameters once the Animator has initialised.
- `Player/DiverInput.cs`: `WristHeld`.
- `Audio/BreathingAudio.cs`: the bottle and laboured loops, by breath mode, louder as the air fails.
- `Cargo/PlayerInventory.cs`: `ServerDropAll` for a blackout.

**The station and the session**
- `Station/TerminalPages.cs`: pump No. 2's BANKS row, rate, and the two charge options (keys 5 and 6).
- `Session/GameSession.cs`: `RequestBuyAir` with its sender and price checks, the receipt, `ServerStow`, and the last
  tow's fee.
- `Station/LaunchChecklist.cs`: seven steps, the air step third.
- `UI/HudView.cs`: the Assist mirror's AIR and BOTTLE, its alarm states, and lead boots counting as in the water.

**Art, audio and input (generated)**
- `build_gauges.py -- air` (new mode): the AIR BANKS and BAIL-OUT dials on `T_Gauge_Air_BC` (D-130).
- `build_submarine.py`: the dash re-laid (D-128): three dial slots a side, the annunciators in a row over the CRT (which drops 6 cm),
  `Needle_Air`, and the `Lamp_AirReserve` jewel.
- `build_notices.py`: the checklist's seven steps on a 0.88 × 0.44 m plate.
- `build_wrist_gauge.py` (new): `SM_WristGauge`, a brass case on a leather strap with `Needle_Bottle`.
- `make_audio.py air` (new mode, its own seed): the recall horn (a diaphone's blast and grunt through the water), the
  helmet's air cut off, the bottle's valve, and the bottle and laboured breathing loops. `measure_loudness.py` added
  only the eight new clips.
- `make_input_actions.py`: `Player/Wrist` on X and the pad's d-pad up.

**Builders and tools**
- `MaterialLibraryBuilder.cs`: `M_Gauge_Air`.
- `DataAssetBuilder.cs`: the air's tuning in `GameConfig.asset`.
- `AudioAssets.cs`: the three sounds' mix targets, and the breathing loops wired.
- `AnimatorBuilder.cs`: `WristHold` in `Build`, with cuts into it from the two idle variations, and `UpgradeWrist`,
  which adds either in place (a rebuild recreates the controller with a new GUID).
- `PrefabBuilder.cs`:
  - the air needle and the reserve lamp wired;
  - `RebuildSubmarine`, the sub prefab alone;
  - `UpgradePlayerAir`, the breathing loops and the wrist gauge on the player prefab in place.
- `Tools/Playtest/PlaytestBot.Air.cs` (new): the `air` scenario. Its helpers are the chapel bot's way out, lockout and
  lock-in, as coroutines.

**Tests**
- `Tests/EditMode/AirTests.cs` (new), 13 tests:
  - the draws;
  - the reserve and empty crossings;
  - the minutes on site against §6.1's targets;
  - the dive's need;
  - the bottle and drowning;
  - the stale cabin's headache and harm;
  - recovery, and where the bottle recharges;
  - the 32-bit packing;
  - the pump's charges, split charges, and the difficulty's price;
  - new capacity arriving empty;
  - the version 2 save charged full on resume.
- `TestData.cs`: an Air Flasks upgrade for the tests. `QuotaTests.cs`: the version 1 migration expects the current
  version and charged banks.
- `Tests/PlayMode/InputDrivenPlaytests.cs`: the `air` scenario as a PlayMode test.

## 4. Problems hit and how they were solved

- **The model §6.1 describes can't hold §8's balance** (§2.1 above). Solved by D-123's steady boat draw, before any
  code.
- **The dash had no room a pilot could see.** Seated at 16:9 the four gauges' outer pair were off-screen, so a fifth
  dial outboard would never be read. The annunciators moved into a row over the CRT, freeing the inner slots (D-128).
  The first place tried for them is in §5.
- **The shared dial atlas.** Adding two dials to it meant re-exporting every prop mapped onto it. The air dials got
  their own texture (D-130).
- **The checklist's seventh row** wouldn't fit the 0.80 × 0.40 m plate without the jewels' bezels touching. The plate
  grew to 0.88 × 0.44 m, keeping the 2:1 of its two atlas cells so the lettering isn't stretched.
- **The animator controller can't be rebuilt in place.** `AnimatorBuilder.Build` deletes and recreates the asset, so
  its GUID would change and the player prefab's Animator would lose it. The wrist hold went in with an in-place
  upgrade, and the build was given the same state for later.
- **Prefab churn.** `BuildAll` rewrites the player, the scrap and the session. Two narrow entry points did the work
  instead:
  - `RebuildSubmarine` rebuilds the sub alone. Its network hash changes, as at milestone 2's rebuilds; the prefab list
    reads it from the prefab.
  - `UpgradePlayerAir` edits the player prefab in place; its hash is unchanged.
- **Re-exported notices.** `build_notices.py` re-exports every notice FBX, with a new timestamp in each. Only the
  checklist's changed; the six others were restored with `git checkout --`, as were the tracked `__pycache__` files the
  Blender runs touch.
- **The first air bot run** (`air`, run 1) passed everything on the clock: the draws matched the model, the horn and its
  repeat, the bottle, the stale cabin, the blackout, the tow and waking in the station. Two checks failed, and reading
  the run found three more problems:
  - *The pump's BANKS row* was 41 columns on a 40-column CRT: the unit was cut off (§5).
  - *The raised wrist gauge sat out of view.* Its face pointed at the eye (14° off), but 40° below the bottom of the
    screen: the reading pose brings the forearm up across the chest, well below a level view. Holding X now glances
    the view down to it (D-132).
  - *The scope's top row* read "AIR 000 BAR 120 M": the bank's unit ran into the sonar's range. It reads "AIR 046"
    there now (the dial carries the unit), and "AIR EMPTY" at zero.
  - *A co-op soft lock*, found reading the code during the run. The whole crew's tow counted a crewmate who had stayed
    in the station as standing, so a boat whose crew at sea had all blacked out would have waited there for good. Only
    the crew at sea counts now.
  - *The recall subtitle* reached a crewmate in the station, out of earshot and not on the boat's air. It goes to those
    aboard or in the water, as the banks-empty one does.
- **The balance simulation's own artifact** (D-133). With longer stays a broke solo crew was a few dollars short of a
  whole stay's fuel, so it botched every dive after a botched one.
- **The helm card's header lost its unit.** With the sonar off, "HELM  AIR 194 BAR" and "SONAR OFF" fill all 28 of
  the CRT's columns with no room for the gap between them, so the pad cut the left to "AIR 194 BA". The header reads
  "AIR 194" now, as the scope's top row does ("AIR EMPTY" at zero).
- **The seated shot showed every lamp lit.** The helm bot takes it 0.6 s after sitting, inside the dash's 1.2 s lamp
  test, so the annunciators and the reserve jewel all glowed at once. The milestone's dash shot is taken after the test.
- **The wrist key could wait for a fidget.** In the final PlayMode run the air test held X for 1.4 s on the quay and the
  forearm never came up, though four runs before it raised it.
  - The cause: the wrist hold was entered only from the action layer's empty state. A diver standing still plays idle
    variations on that layer (a look around, a glance at the gauge), and the raise waited for the one playing to run
    to 96% of its clip. The next run's bot measured 1.21 s on the quay, against 0.01 s in the station.
  - The fix: the two idle variations cut straight to the hold while X is held (0.2 s), added to the controller in place.
    In the final suite the forearm came up in 0.01 s on the quay.
  - Hardened on the way: `DiverAnimator` looked the wrist's parameters up on its first frame and cached the answer. An
    Animator that hadn't initialised would have listed none and left the wrist down for the session; the lookup now
    waits until it has.
  - The bot now waits up to 3 s for the raise and, when it doesn't come, logs everything the raise depends on.

## 5. Tried and reverted

- **Stretched pressure** (a 5 m³/min boat, divers 0.6 m³/min × (1 + depth / 155 m)): the first model, solved on §6.1's
  targets with a solo diver "within about two minutes". The balance simulation showed what two minutes buy. A solo
  crew hauled $680 a dive (milestone 2: $602) and made Q3 at the chapel alone 77% of the time. It was replaced by
  real pressure (D-123), which meets the same targets with the solo edge at 0.7 minutes.
- **The pump's BANKS row as "150/200 BAR"**: 41 columns on a 40-column CRT, so the unit was cut off. It reads "150 BAR"
  now; the gauge's full scale is always 200.
- **The annunciators in a row under the CRT**: the first re-layout. The PlayMode run's seated shot showed the row below
  the bottom of the pilot's view. It sits over the CRT now, which dropped 6 cm to make room, level with the sight line.
- **The reserve jewel in the emergency bulbs' red** (`M_Emit_Red`): its bright base colour read as lit under the
  cockpit lamp with the banks full and the emission at zero. It is dark red glass now (`M_Lamp_JewelRed`), like the
  checklist board's jewels, and only the emission lights it.

## 6. Test runs

| When | Suite | Result | Notes |
|---|---|---|---|
| Baseline | EditMode, PlayMode, bots | Milestone 2's final runs | Not re-run: the first core edits went in before a baseline was taken, and nothing had changed since milestone 2's final runs at `4f97b6a` (EditMode 79/79 plus 4 explicit, PlayMode 14/14, all ten bots 0 failed). |
| First version, the rules | Compile | 0 errors, 2 warnings | Both warnings predate this milestone (`MonsterSpawner` obsolete call, `Player.mass` unused). |
| First version, the rules | EditMode | **92/92 + 4 explicit** | `run_234623_779`, 57.5 s: the 13 new `AirTests` and the version 1 migration's new checks. |
| First version | `air` bot, run 1 | 2 failed, 0 errors | 741 s, two dives. Everything on the clock passed, on the first version's stretched model:<br>- the transit draw 4.99 m³/min (model 5.00) and 5.97 with a diver out at 100 m (5.99);<br>- the horn 9.6 s after 51 bar, and again 60 s later;<br>- the bottle at empty, and the stale cabin after lock-in, its harm from 90 s and the blackout at 210 s;<br>- the boat sailing at empty, the tow ($102), waking 9 s after docking, the dive counted;<br>- dive 2's bottle lasting 60 s and drowning blacking out 15 s after.<br>The failures were the pump's cut-off BANKS row and the raised wrist gauge sitting out of view (§4). |
| First version | EditMode | **93/93 + 4 explicit** | `run_003142_230`, 59 s: the balance simulation on the air (stretched model) and `Target_Air_GivesTheIntendedCrewItsTimeOnSite`. A solo chapel-only crew made Q3 77% of the time (§8). |
| First version | `Report_AirModelAndCrewSweep` | Report | `run_003449_752`, 172 s: the stretched model against real pressure, the solo and pair multipliers, Air Flasks. One anomaly (solo Q1 with a botch 0% with extra air) traced to the simulation's fuel plan and fixed (D-133). |
| First version | EditMode | **93/93 + 5 explicit** | `run_004133_143`, 60 s, on real pressure (D-123 revised): three 12.1/9.1 minutes, $908 a dive, Q3 needs the foundry (0.3% chapel only); solo Q3 chapel only 38%. |
| First version | `Report_AirModelAndCrewSweep` | Report | `run_004319_124`, 154 s: the as-built model's multipliers and Air Flasks (§8). |
| First version | `air` bot, run 2 | **0 failed, 0 errors** | 741 s, on real pressure with the fixes, the milestone shots taken (`M3_Screenshots/first_version`). The raised wrist gauge in view, 27° off the eye; the horn 9.1 s after 51 bar. The shot showed the dial upside down: in the reading pose the thumb is on the near side. |
| First version | `wrist` bot | **0 failed, 0 errors** | 7 s, the new short scenario: the forearm up, the dial upright (12 o'clock 0.79 up the screen) after the fix, the shot retaken (`02b`). One editor error outside the bot's window: the Project Auditor package re-saving its settings during the domain reload (the file unchanged). |
| First version | PlayMode | **15/15** | `run_010047_412`, 2,708 s: milestone 2's 14 and the new `Air_RecallBottleStaleCabinBlackoutAndTow_ThroughRealInput`. Its seated shot showed the annunciators' row, then under the CRT, below the pilot's view (§5). |
| First version | `helm` bot | **0 failed, 0 errors** | 113 s, after the dash re-layout: the launch page's AIR and NEED row (200 against 097 bar), the scope's "AIR 197", the checklist complete 133 m out. Reading the log found the sonar-off card's header cut ("HELM  AIR 194 BA"), fixed (§4). |
| First version | Bots: station, edge, ui, views, hero, diver | **0 failed, 0 errors** | 107, 62, 32, 8, 27 and 68 s, all first time. The owner's save was restored after every run (same SHA-1). The station and edge bots' "STUCK" lines near the expedition board are their own nav assist recovering: the scene's one change is the checklist board. |
| First version | `helm` bot, run 2 | **0 failed, 0 errors** | 112 s, after the header fix: "HELM  AIR 194    SONAR OFF". Its shots from after the lamp test are the milestone's dash shots (below). |
| First version | Player build, `-perfcapture` | **Built, captured** | A development build in 47 s (0 errors, 3 warnings), then 21 views across the three tiers with no errors in the player's log (§7). |
| First version | EditMode | **93/93 + 5 explicit** | `run_021501_537`, 59 s, after the header fix. |
| First version | PlayMode, run 2 | 14/15 | `run_021616_969`, 2,708 s. The air test failed two checks: holding X left the forearm down (the gauge 0.87 of a screen below the view), so the raised gauge wasn't in view either. Its other 70 checks passed, as did the other 14 tests. The scene scan: BLOCKER 0, MAJOR 0 (§4). |
| First version | `wrist` and `air` bots, again | **0 failed, 0 errors** | After the parameter fix and the bot's new wait: the forearm came up in 0.01 s in the station and in 1.21 s on the quay, the fidget's wait (§4). |
| First version, final | PlayMode, run 3 | **15/15** | `run_032137_097`, 2,704 s, after the idle variations' cut: on the quay the forearm came up in 0.01 s. The owner's save untouched (same SHA-1). |
| First version, final | EditMode | **93/93 + 5 explicit** | `run_040721_667`, 35 s, on the final code. |
| The owner's decisions | EditMode | **95/95 + 5 explicit** | `run_075924_565`, 66 s: the trip home on a resume (three tests, one of them rewritten). |
| The owner's decisions | Balance targets and sweeps | **6/6** | `run_080050_262`, 320 s, on fuel $1.50 and ×0.65: the targets hold; solo Q3 at the chapel alone 7%, Q4 99%; a solo crew botching a dive each cycle makes Q2 42% (8% at $2). |
| Pass 1 | `airedge` bot, run 1 | 1 failed, 0 errors | 288 s, the new scenario: the tow left the hatch open, and the airlock stayed flooded in the cradle (P1-1). |
| Pass 1 | `wrist` bot, three runs | **0 failed, 0 errors** | 7 s each: the strap measured (the sleeve up to 65 mm against the 52 mm strap on the thumb side), the cross-section saved, then refitted (53.9 against 55.5 mm). The pass 1 shot. |
| Pass 1 | EditMode | **96/96 + 5 explicit** | `run_082859_488`, 62 s, on pass 1's fixes. |
| Pass 1 | `air` bot | **0 failed, 0 errors** | 12 minutes, with the tightened checks and the pass 1 shots: the receipt, the horn again at 60 s with one blast, the lamp at empty 0.42–1.00, the stale cabin halfway through the harm (narrowing 0.64). |
| Pass 1 | `airedge` bot, run 2 | **0 failed, 0 errors** | After the tow's hatch fix: the hatch shut, the airlock dry in the cradle, the word at empty, the quit at empty ("Sailed home: 66 L of fuel."). |
| Pass 1 | `chapelquit` bot | 5 failed, then **0 failed, 0 errors** | The third state launched on 6 L after two trips home, and ran dry on the way (correctly). The scenario now fills the tank before each launch. |
| Pass 1 | `Report_AirModelAndCrewSweep` | Report | `run_085347_890`, 95 s: a pair at ×0.65 measures as solo does (7%, 99%). |
| Pass 1 | PlayMode | 15/16 | `run_085542_083`, 2,991 s. The contract test's audit hold was sized to the old $600 solo quota (18 failed checks, all from being $19 short). Sized to the quota, `quota` passed alone (0 failed). |
| Pass 2 | EditMode | **102/102 + 5 explicit** | `run_095633_384`, 63 s: the six new tests (the cradle's grip, the saved stale cabin, a broke crew's tow, the course at sea, the bottle and the harm, `SecondsLeft`). |
| Pass 2 | `wrist` bot | **0 failed, 0 errors** | With the pass 2 shots: the gauge raised from in front, arm down face on, and along the forearm. |
| Pass 2 | `airedge` bot | **0 failed, 0 errors** | The stale clock across the dip (26 s before, 37 after); launched at 40 bar, the three blasts once she was out and not again; the word at empty once. |
| Pass 2 | `chapelquit` bot | **0 failed, 0 errors** | Five states now: the three trips home ("Sailed home: 66 L of fuel and 16 bar of air"), the cradle's grip ("Back in the cradle", 200 L and 83.2 m³ before and after), and 198 s into a stale cabin with 12 s of air left ("The air gave out on the way home: towed, fee $60", 8.5 L of the 66 burned). |
| Pass 2 | PlayMode | **16/16** | `run_100618_490`, 2,991 s: every test, the contract test on its sized hold and the two air tests included. |
| Follow-up | EditMode | **103/103 + 5 explicit** | `run_003328_667`, 59 s: the new `Source_…` test (the server's classing). |
| Follow-up | `airedge` bot | **0 failed, 0 errors** | The sixth step launches from the red lever: "Air 40 bar, need 97. Pull the lever again to launch." on the first pull, the launch on the second. Every step on the server's own classing. |
| Follow-up | `chapelquit` bot | 1 failed, then **0 failed, 0 errors** | The sixth state, a killed process. The first run's check waited 22 s at sea, too little for the save to hold clearly less air than the launch's. At 41 s the save written 7 s before held 116.00 m³ (115.32 at the kill), and the resume read it: 106.67 = 116.00 − 9.33. The save: 0.03 ms on the main thread, 8.7 ms on its worker. |
| Follow-up | `coop` bot, three runs | 6, 1, then **0 failed** | The new two-process scenario. Run 1 placed the remote diver on the doorstep, past the entry zone, so its own game put it back in the cabin and the doorway's checks failed; the run also found the transport's `-ip` error. Run 2 placed it in the zone's outer half, and the lead boots walked it out onto the sill. Run 3, just inside the hull: 0 failed. |
| Follow-up | `wrist` bot, five runs | **0 failed, 0 errors** | After the tuck: the strap 0.8–1.0 mm off the gauntlet all round, but light patches on the bare rubber (the bake's occlusion), then cleared; the dial 46° off the eye on the forearm, then 24° with the 20° roll. The follow-up's shots. |
| Follow-up | Player build, `-perfcapture` | **Built, captured** | A development build in 35 s (0 errors), then the 21 views (§7). |
| Follow-up | EditMode | **103/103 + 5 explicit** | `run_012210_676`, 59 s, on the final code. |
| Follow-up | PlayMode | **16/16** | `run_012325_464`, 2,990 s, on the final code. |
| Follow-up | All 16 bots | **0 failed, 0 errors** | On the final code, each first time: `cooplag` (a 77–91 ms round trip through the relay, 62 of 2,793 datagrams dropped), `coop`, station, edge, ui, views, hero, doors, diver, helm, chapel, chapeledge, `chapelquit` (six states), air, `airedge` and `wrist`. The owner's save was restored after every run (same SHA-1). |

The milestone's shots, in [`M3_Screenshots/first_version`](M3_Screenshots/first_version):
- `01_recall_at_the_quay`: the recall subtitle at the reserve line, at the moored boat's open hatch (`air`);
- `02a`, `02b`: the raised wrist gauge before and after the dial fix (`air`, `wrist`);
- `03_stale_cabin`: the narrowing, 20 s into a stale cabin (`air`);
- `04_drowning`: nine seconds into drowning, six from the blackout (`air`);
- `05_dash_seated_docked`: the re-laid dash in the cradle, CLAMPED lit and the reserve jewel dark (`helm`, after
  the lamp test);
- `06_dash_scope_under_way`, `06b_dash_card_sonar_off`: AIR on the scope's top row and in the card's header (`helm`);
- `07_checklist_board`: the seven steps, the first three done (`helm`).

The passes' shots:
- [`M3_Screenshots/pass_1`](M3_Screenshots/pass_1): the recall, drowning and the stale cabin at 20 s again (`air`), the
  stale cabin halfway through the harm (`03b`), and the wrist gauge with its refitted strap on the bottle at the quay
  (`02`) and in the station (`02b`, `wrist`);
- [`M3_Screenshots/pass_2`](M3_Screenshots/pass_2): the wrist gauge as everyone else sees it, raised from in front
  (`02c`), arm down face on (`02d`) and along the forearm (`02e`), and the first-person shot again (`02b`, `wrist`).
- [`M3_Screenshots/followup`](M3_Screenshots/followup): the same four after the follow-up, with the sleeve tucked inside
  the rubber gauntlet and the strap round it (`wrist`).

## 7. Performance

The full tables are in [`PerfReport.md`](../PerfReport.md) ("Milestone 3"). They were measured in a development
player build on the RTX 4070 SUPER, with milestone 2's views:

| Tier | Station views: frame ms | GPU ms | SetPass | Triangles | Chapel views: frame ms |
|---|---|---|---|---|---|
| Low | 1.79–1.89 | 0.57–0.76 | 84–127 | 242–406k | 1.05–1.07 |
| Medium | 1.96–2.07 | 0.72–1.29 | 97–144 | 555–836k | 1.20–1.21 |
| High | 2.18–2.37 | 1.04–1.81 | 112–155 | 587–914k | 1.43–1.58 |

The new runtime work is small:
- per physics step, a loop over the divers and a few multiplications (`ServerBreathe`);
- per frame on the owner, one breath unpack and two volume weights (`DiverAirEffects`), two more audio sources'
  volumes (`BreathingAudio`), and one needle (`DiverWristGauge`);
- on the dash, one more needle and lamp.

What the capture shows:
- **Geometry.** The sub's model is 1,542 triangles larger (the dial and its bezel, the needle, the jewel) and the
  checklist board 641 (counted per object against `4f97b6a`'s models). The wrist gauge's 962 are drawn only while
  the arms are.
  - On Low the station's views draw 1.9–2.4k more triangles, and the open-water view 5.9k; SetPass calls are within
    two of milestone 2's everywhere.
- **Time.** Every view is 0.07–0.16 ms faster than milestone 2's final capture, the chapel's included, which this
  milestone didn't touch: the machine's spread, not a gain.
- **Allocations.** Profiled on Low in the dock view: 267 B/frame (milestone 2: 272). Unity's `EventSystem` and the
  dash page, as before; nothing from the new code.
- **Budgets on Low (worst view):** 127 SetPass calls of 400 and 406k triangles of 300–500k, both the station's.

**The final capture**, after both passes (PerfReport, "Milestone 3, final"), with the same build and views:

| Tier | Station views: frame ms | GPU ms | SetPass | Triangles | Chapel views: frame ms |
|---|---|---|---|---|---|
| Low | 1.77–1.86 | 0.61–0.84 | 84–127 | 242–406k | 1.08–1.10 |
| Medium | 1.96–2.10 | 0.81–1.32 | 97–144 | 555–837k | 1.23–1.25 |
| High | 2.13–2.34 | 1.03–1.88 | 112–155 | 587–914k | 1.45–1.58 |

- The passes drew nothing new: SetPass calls match the first version's in every view on Low (within one on Medium and
  High), draws are within one, and triangles within 0.3k on Low and High (0.6k on Medium). The times are inside the
  machine's spread.
- Allocations on Low in the dock view: 267 B/frame, as in the first version; nothing from project code.

**The follow-up's capture** (PerfReport, "Milestone 3, follow-up"), the same views on a fresh development build:
- SetPass calls and draws match the final capture in every view (within one), triangles within 0.4k (the tucked
  diver and the refitted gauge have the triangles they had). The times are inside the machine's spread.
- 272 B/frame on Low in the dock view: Unity's `EventSystem` (224) and the dash page (20), as before.
- The save written every 10 s at sea costs 0.03 ms on the main thread; the file is written on a worker (8.7 ms there),
  measured in `chapelquit`.

## 8. Balance

`BalanceSimulation` now takes the time on site from the air banks (`AirModel.MinutesOnSite`, for the divers each crew
sends) instead of milestone 2's fixed 12 minutes, and charges the banks before every dive at the pump's price.
- **What a dive leaves in the banks.** The crew heads home at the horn, so the banks come back at the reserve less the
  trip home: about 99 m³ used at the chapel ($84) and 111 m³ at the foundry.
- **A short stay instead of a cascade (D-133).** A crew short of fuel for the whole stay now stays as long as its tank
  allows; before, it botched the dive outright.
- **A new target:** `Target_Air_GivesTheIntendedCrewItsTimeOnSite` holds the tuned data to §6.1: 12.1 and 9.1 minutes
  for three, and solo within a minute of it.

**Hauls on the real ruin** (2,000 crews a row, chapel only, every dive good):

| Crew (divers out) | Min on site (air) | Pieces home of those rolled | Haul at full price (mean, p10, p90) | Milestone 2 (12 min for all) |
|---|---|---|---|---|
| Solo or a pair (1) | 12.8 | 8.6 of 15.5 | $641, $563, $725 | 8.1 pieces, $602 |
| Three (2) | 12.1 | 14.7 of 15.5 | $908, $801, $1,023 | 14.5 pieces, $903 |
| Four (3) | 11.6 | 15.5 of 15.5 | $938, $823, $1,060 | 15.5 pieces, $938 |

§8's targets for the intended crew all hold:
- $908 a dive, inside $800–1,000;
- Q1 with any one dive botched: 100%;
- the chapel alone carries Q2: 100%;
- Q3 needs the foundry: 0.3% at the chapel alone, 100% with the refit.

**The air model, the crew multipliers and Air Flasks, swept** (`Report_AirModelAndCrewSweep`, explicit):

| Model | Extra air | Solo / pair quota | Crew | Min on site, chapel/foundry | Haul | Q3 chapel only | Q4 with the foundry |
|---|---|---|---|---|---|---|---|
| First version | 0 | ×0.6 / ×0.85 | solo | 13.7 / 11.0 | $680 | 77% | 100% |
| First version | 0 | ×0.6 / ×0.85 | three | 11.8 / 8.8 | $895 | 0% | 72% |
| **As built** | 0 | ×0.6 / ×0.85 | solo | 12.8 / 10.2 | $641 | **38%** | 100% |
| As built | 0 | **×0.65** / ×0.85 | solo | 12.8 / 10.2 | $641 | **7%** | 99% |
| As built | 0 | ×0.7 / ×0.85 | solo | 12.8 / 10.2 | $641 | 0% | 81% |
| As built | 0 | ×0.6 / ×0.6 | pair | 12.8 / 10.2 | $641 | 38% | 100% |
| As built | 0 | ×0.6 / ×0.85 | pair | 12.8 / 10.2 | $641 | 0% | 1% |
| As built | 0 | ×0.6 / ×0.85 | three | 12.1 / 9.1 | $908 | 0% | 79% |
| As built | +30 m³ | ×0.6 / ×0.85 | solo | 16.3 / 13.5 | $766 | 100% | 100% |
| As built | +30 m³ | ×0.65 / ×0.85 | solo | 16.3 / 13.5 | $766 | 94% | 100% |
| As built | +30 m³ | ×0.6 / ×0.85 | three | 15.5 / 12.1 | $938 | 1% | 92% |

What this says:
- **The solo crew.** Real pressure still gives a solo diver 0.7 minutes more than the intended crew, so a chapel-only
  solo crew makes Q3 38% of the time (milestone 2: 11%, against the target of at most 10%).
- **The pair** hauls what a solo crew does (one diver out), as milestone 2 found.
- **Decided by the owner (D-136): solo and pair quotas ×0.65** (recommended in the first version; they were ×0.6 and
  ×0.85).
  - Solo at ×0.65: Q3 at the chapel alone 7%, and Q4 with the foundry 99%.
  - A pair at ×0.65 is the same crew on the same quota. This replaces milestone 2's ×0.6 recommendation for the pair:
    at ×0.6 a pair would make Q3 at the chapel alone 38% of the time, as solo does.
- **Air Flasks (D-131).** Even +30 m³ lets a small crew make Q3 at the chapel alone almost every time, so the upgrade
  isn't sold until it can be priced against the foundry.
- **Air's cost.** At about $84 a chapel dive, air is about 13% of a one-diver haul; fuel was 46% at $2.
  - **Decided by the owner (D-135): fuel $1.50/L.** Fuel is 34% of a one-diver haul and 24% of the intended crew's.
  - A solo crew that botches a dive every cycle makes Q2 at the chapel 42% of the time at $1.50, against 8% at $2 (both
    at the ×0.65 quota; `Report_FuelPriceAndDuoSweep`).

## 9. Improvement passes

### The owner's decisions

After the first version the owner said to make the decisions recommended and finish the milestone. Applied before
pass 1, in the data and the code:
- **D-135: fuel $1.50/L** (it was $2): `GameConfig.asset`, `DataAssetBuilder`.
- **D-136: solo and pair quotas ×0.65** (they were ×0.6 and ×0.85). D-92 is superseded.
- **D-134: a session that closed at sea sails home from the plotted ruin when it resumes** (`EconomyService.SailHome`;
  D-106 is superseded).
  - The trip's fuel at the planned cruise (66 L from the chapel) and the boat's air for its minutes (9.3 m³) are
    burned, and the toast says so.
  - A tank that can't cover it runs dry on the way, and the tow brings her the rest for its fee. A tow already paid
    for isn't sailed as well.
  - `chapelquit` now checks the tank and the banks less the trip after each reload.
- GameplayLoop §8 and §15 record all three as decided.

### Pass 1

The critique is [`M3_Pass_1_Critique.md`](M3_Pass_1_Critique.md): one MAJOR, six MINOR and six POLISH. It drew on:
- my own read and the first version's shots;
- an independent reviewer given the scope and the diff (it found the MAJOR, which I had reached from the hatch's side);
- a new bot scenario, `airedge`, that plays the edge cases on real input (its first run found P1-1);
- the sleeve's cross-section measured under the wrist gauge's strap, and the balance simulation on the decisions.

**Fixed:**
- **A remote diver's blackout (MAJOR).** Only the owner's machine knew it, so on the host a crewmate's body in the
  hatchway held the hatch open and the boat couldn't leave the quay. `IsDead` now holds on every peer, and the server
  lets go of the helm itself.
- **The whole crew's tow** took the boat from the quay with the hatch open, and in the cradle the flooded airlock never
  drained. The tow shuts the hatch.
- **The bottle reset the stale cabin's clock**, so a dip into the flooded airlock bought a fresh 90 s of grace. The
  clock waits on the bottle; only fresh air clears it.
- **A quit at zero air** was a free rescue. With D-134 the resumed boat gets only as far as her crew can breathe: the
  banks, then 210 s of stale cabin. Short of home, the tow.
- **The wrist gauge's strap** was buried in the sleeve. It is fitted to the measured cross-section: 55.5 mm (model units),
  the gauge 15.6 mm toward the thumb.
- **Client claims:** the blackout and waking RPCs answer only the server.
- **Bot checks that couldn't fail** (the horn's minute, the lamp at empty, the receipt) can now fail.
- **Polish:**
  - the Assist mirror's AIR is red at empty;
  - the blackout's words match how the air ran out;
  - the launch warnings fit the dash;
  - a launch at empty says so once at sea;
  - everyone still down wakes when the boat leaves the cradle.
- **The shots:** the stale cabin is also shot halfway through the harm, and the wrist gauge is retaken with its strap.

**Recorded:**
- where a diver breathes is still the client's claim (milestone 6);
- a killed process resumes from the last save's fuel and air, and the resume starts the stale clock fresh (milestone 7);
- the cabin's release lever launches without the fuel or air warning (since milestone 1);
- the first-person sleeve's dark tears (an art pass on the arms);
- two-machine co-op is still untested (milestone 6).

**New:**
- `PlaytestBot.AirEdge.cs` and its PlayMode test, `Air_EdgeCases_PumpLaunchAirlockRecallBlackoutsAndQuit`;
- `DiverController.DebugAdvanceBreath` (the bot's setup) and the `wrist` bot's strap fit;
- three EditMode tests and two rewritten;
- D-134 to D-136;
- FixLog 135–146.

### Pass 2

The critique is [`M3_Pass_2_Critique.md`](M3_Pass_2_Critique.md): no BLOCKER or MAJOR, five MINOR and two POLISH, so
there is no third pass. It drew on:
- my own look at pass 1's shots, and the wrist gauge as everyone else sees it;
- a second independent reviewer, given the scope, the pass 1 critique and pass 1's diff (it found no BLOCKER or MAJOR);
- two new quit states in `chapelquit` and a launch below the reserve in `airedge`;
- third-person shots of the wrist gauge, raised, arm down and along the forearm.

**Fixed:**
- **A quit in the cradle's grip** (new in pass 1) was charged the trip home, and towed if the tank was short of it.
  When the cradle takes her, the save marks her home (`homeWinch`), and a resume then has nothing to sail or pay.
- **Pass 1's limit on a quit at zero air** almost never applied: the resume started the crew's stale clock fresh. The
  boat now writes, every step at sea, how long the crew still standing could breathe once the banks are empty
  (`crewAirLeft`), and the resume sails her only that far past the banks.
- **The bottle drained the stale cabin's harm** six times faster than the cabin filled it. On the bottle the harm waits,
  as the stale clock does.
- **The course re-plotted at sea** by a crewmate at the board. It stands until she is home.
- **Tests:** the stale clock across the airlock dip is checked; the strap fit checks the arms were measured; a check that
  couldn't fail is a log line; `airedge` fills the tank before a launch that could have met both warnings.
- **Polish:** a broke crew's tow says it was towed; a launch below the reserve sounds the recall once she is out, and
  the horn's minute starts over in the cradle.

**Verified:**
- in `chapelquit`, a quit in the cradle's grip ("Back in the cradle", no trip, no fee) and three minutes into a stale cabin
  ("The air gave out on the way home: towed, fee $60", 8.5 L of the trip's 66 burned);
- in `airedge`, the launch below the reserve (three blasts once) and the stale clock across the dip (26 s before, 37 after);
- the strap in others' view: the band reads round the forearm.

**Recorded:**
- the band's ends stand a few millimetres proud at the forearm's flanks, seen face on with the arm down (POLISH);
- a remote pilot's release of the helm at a blackout needs the two-machine session (milestone 6).

**New:**
- `ExpeditionState.homeWinch` and `crewAirLeft` (in version 3, which hasn't shipped: a save without them reads "not home"
  and "unknown");
- `DiverBreath.SecondsLeft`;
- `chapelquit`'s two new states; third-person wrist shots in the `wrist` bot;
- six EditMode tests;
- FixLog 147–154.

### Follow-up (2026-11-09)

The owner asked for the recorded issues to be fixed. [`M3_FollowUp.md`](M3_FollowUp.md) has each one, its fix and its
evidence:
- **the release lever** asks the helm's fuel and air confirmations (R1-10);
- **a killed process** resumes from a save written every 10 s at sea, on a worker thread (R1-4);
- **where a diver breathes** is worked out by the server from the diver's position (R1-5);
- **the sleeve's dark tears** were the glove's rubber gauntlet showing through: the sleeve is tucked inside it, and the
  gauntlet's baked occlusion cleared (P1-4);
- **the strap** goes round the round gauntlet, the gauge on the forearm bone, centred on its axis (P2-1);
- **co-op** is tested on two processes, on loopback and with a home connection's latency and loss: the editor hosts and
  the development build joins as the second diver. Every remote-diver path passed, and the test found a Netcode
  transport error on every co-op client, fixed (P1-6, R2-5).

## 10. Open for later milestones

- **Milestone 5 (breaches, the Stir):**
  - the emergency ballast blow's 15% of the banks;
  - Air Flasks priced against the Stir or the foundry (D-131);
  - the dash's spare right-hand slot is the hydrophone's noise needle's (D-128).
- **Milestone 6 (hoses and co-op):**
  - the hose's reach and the reels' payout counters;
  - the tender's air panel by the airlock (§10's repeat of the gauge);
  - spare bottles at the supply locker (D-126);
  - co-op on two machines: the follow-up tested every co-op path of this milestone on two processes, over loopback and
    through a relay with a home connection's latency and loss (D-142);
  - the server checking the position each diver reports (its classing of where they breathe now rests on it, D-137).
- **Milestone 7 (death and loss):**
  - bodies, suit fees, spectating and the hold's forfeit, after D-127's blackout;
  - what a crew aboard should see while a crewmate lies down at sea;
  - what a quit at sea costs beyond D-134's trip home. (The crew's stale time is saved since pass 2, and a killed
    process loses at most 10 s since the follow-up.)
- **Small, recorded:** LOD2's decimated gauntlet is 1–3 mm off the strap (the far LOD only).
- **The foundry (milestone 8):** its own ruin and haul timings. Today the simulation's foundry dive is the chapel's at
  2.25×, with the chapel's time on site.
