# Gameplay Loop

*Design proposal, 2026-10-09. It extends the concept in the original brief: crews dive from rest stations to salvage
ruins where monsters live, then sell the scrap for fuel and upgrades. References: Lethal Company and Barotrauma.
Nothing here is built yet unless the "Fits what's built" section says so. Numbers marked **(tune)** are starting
points, not decisions.*

Today the loop ends at the ruin marker: buy fuel, launch, follow the course to a beacon in open water, come home.
This document defines what happens at the ruin, and why a crew keeps diving.

## 1. The pitch

**Lethal Company's structure, with the ship replaced by a Barotrauma submarine.**

- **From Lethal Company:** a quota with a deadline, scrap runs into a hostile interior, selling, and getting fired.
- **From Barotrauma:** the vessel is a machine. It needs hands at its stations, it springs leaks, and its own noise
  draws monsters.

In Lethal Company the ship is a safe room. Here the boat is the second danger. Divers are hunted inside the ruin while
the crew aboard keeps the *Explorer* alive.

The glue is real hard-hat diving practice. The diver is a Mark V, and Mark V divers work tethered: air and a wired
phone run down one umbilical, and a **tender** stays aboard to manage both. That one job gives us Lethal Company's
terminal player and walkie-talkie, and Barotrauma's stations and radio, without inventing anything.

### Pillars of the loop

1. **Every dive is a bet.** The quota makes the crew choose between a safe haul and a greedy one, every time.
2. **Two dangers at once.** Something hunts the divers in the ruin while something works on the boat outside.
3. **One clock you can see.** Air is the time limit, and it sits on a gauge, not a timer.
4. **Noise is the enemy.** Pings, engines, lamps and dropped scrap wake things up. Going dark is how you hide.
5. **Talk or die.** Voice is limited by the equipment, so crews call readings to each other the way the UI rules
   already intend ([`UIResearch.md`](Playtest/UIResearch.md) §8, principle 3).
6. **Every number lives on equipment.** The loop adds new values (air, the Stir, hose out, quota). Each one gets a
   physical readout, following the dashboard-as-HUD rule.

## 2. Three nested loops

| Loop | Length | The question it asks |
|---|---|---|
| **Contract** | About an hour, 3 dives | Will we make quota, or get fired? |
| **Dive** | 15–20 min | How long do we stay, and what do we risk for the big piece? |
| **Moment to moment** | Seconds | Who watches the sonar, who patches the leak, who goes back for the body? |

## 3. Loop 1: the contract

- **The quota.** The Company sets a sales target for the next 3 dives. After the third dive the crew docks for
  **the audit**. Miss the quota and the Company repossesses the *Explorer*: the run is over. The crew's name goes up
  on the Crews notice board beside the *Perseverance*.
- **Selling.** Every sale counts toward the quota at the price actually paid.
  - **Old Marta** buys at the salvage exchange any time, minus her broker's cut. You get about **65%** **(tune)**.
    That's cash now for fuel, air and repairs.
  - **The Company rate (100%)** is paid only on audit day.
  - Scrap held for audit day rides in the cargo hold, and the hold is lost if the boat is towed. That is Lethal
    Company's "sell early or hold" tension, with a reason in the fiction.
- **Overtime.** Sales above the quota at the audit pay a bonus of about 20% of the overshoot **(tune)**.
- **Escalation.** Each new quota is about 1.8× the last **(tune)**. Milestone 1's balance simulation raised it from
  1.5×, under which the chapel alone carried Q3 (D-87). The chapel alone can carry the first two quotas. By the third,
  the crew needs the foundry, so they need the upgrades that reach it.
- **Conditions** (Lethal Company's weather). The expedition board posts each ruin's condition for the next dive:
  - **Clear:** no modifier.
  - **Turbid:** shorter visibility and sonar range.
  - **Strong current:** the moored boat drifts, holding position costs fuel, and loose hoses snag more.
  - **Thermal activity:** the boat runs hot, and the engine trips if pushed.
  - **Something nesting:** the Stir starts higher, and there is more scrap.
- **Demand** (Barotrauma's stores). Marta's chalkboard names one "wanted" scrap type each contract, at a bonus.

## 4. Loop 2: one dive

| Phase | Time | What happens |
|---|---|---|
| **Station** | 2–4 min | Read the board (quota, dives left, conditions). Sell to Marta or hold. Buy fuel, **air** and tools. Repair. Run the pre-dive checklist. |
| **Transit** | 2–4 min | Navigate by instruments (built). Active sonar is fast but loud; passive is slow but quiet. Optional wrecks along the route. |
| **Moor** | ~1 min | Find the ruin's old mooring collar, hold position against the current, drop anchor. Mooring frees the pilot. |
| **Lockout** | ~30 s | Divers enter the airlock, clip on hoses, flood it and open the outer hatch. The inner door stays shut. |
| **Salvage** | 8–12 min | Divers walk the seabed in lead boots to the ruin, go in and carry scrap back to the airlock. The crew aboard runs air, phone, sonar and pumps. The Stir climbs. |
| **Withdraw** | — | Air reaches the reserve line and the recall horn sounds. Leave with whoever is back, or wait and burn air. Lethal Company's midnight, as a tank. |
| **Return** | 2–4 min | A full hold and a hurt hull make every knock count. Homing bell and cradle approach (built). |
| **Dock** | 1–2 min | Rise into the cradle (built). Sell or hold. On the third dive, the audit. |

### An example dive (three players)

1. Ana flies the *Explorer* out with passive sonar only, because the Stir starts high under "Something nesting".
2. At the chapel she anchors and moves to the air panel as tender. Ben and Cy lock out.
3. In the nave, Ben keeps his lamp on the Congregation while Cy loads the vestry's brass. Cy runs out of hose, unclips,
   and does a 60-second run on his bail-out bottle for a compass.
4. Ana hears clicking on the hull: limpets. The forward compartment starts to flood. She can patch it or keep watching
   the sonar for the divers. She patches.
5. Ben's lamp cells die. Over the phone Ana can only hear him breathing hard.
6. The recall horn sounds. Cy is back with four pieces. Ben is not.
7. The hose goes slack, then taut. Does Cy go back in for the body and the suit fee, or does Ana take what they have?

## 5. Loop 3: roles

Roles are soft, as in Lethal Company: anyone can do anything, but every station needs someone on it.

- **Pilot:** transit, mooring, holding position against current, running silent, emergency blow.
- **Tender** (aboard during the lockout):
  - Pays out and hauls in hose, and watches each diver's air.
  - Calls sonar contacts over the phone.
  - Patches breaches and runs the bilge pump.
  - Keeps the inner airlock door shut and opens it for divers.
- **Divers:** find scrap, manage lamp cells and flares, move heavy pieces with lift bags, recover bodies.

| Crew | Typical split | Notes |
|---|---|---|
| 1 | Anchor, then dive alone | The hose pays out by itself. Nobody watches the sonar or the hull, so limpets go unnoticed. Hardest, like solo Lethal Company. Quota ×0.6 **(tune)**. |
| 2 | 1 aboard, 1 out | The pilot becomes the tender once anchored. Quota ×0.85 **(tune)**. |
| 3 | 1 aboard, 2 out | The intended crew. |
| 4 | 1–2 aboard, 2–3 out | More hands, more air burned. |

## 6. Systems

### 6.1 Air banks: the clock

- **One gauge, three drains:**
  - The crew aboard breathing.
  - Each diver on a hose. Divers breathe more the deeper they are, as real divers do, so deep ruins give less time.
  - Emergency ballast blow: about 15% of the banks per blow **(tune)**.
- **Targets (tune):** full banks give a 3-player crew (2 out) about **12 min** on site at the chapel and about
  **9 min** at the foundry. Transit uses only the crew's breathing.
- **The reserve line (25%)** sounds the recall horn.
- **At zero:**
  - The hoses stop, so divers go to their bail-out bottles (60 s).
  - The crew aboard gets a CO₂ headache: the vision narrows and the breathing gets loud. After 90 s they start
    taking damage.
  - The boat can still sail. Leaving is always possible, just late.
- **Refill:** the station charges by the percent, about $100 for a full fill **(tune)**. The Air Flasks upgrade adds
  capacity.

### 6.2 The Stir: noise drives escalation

A hidden 0–100 value per dive. It replaces Lethal Company's time-of-day spawning with Barotrauma's "noise draws
monsters". All rates are **(tune)**.

| Raises it | Lowers it |
|---|---|
| Time on site: +2/min × map threat × difficulty aggression | Going dark (lamps and engine off): −3/min |
| Active sonar ping: +6 | Nothing else. Stillness only stops the climb. |
| Engine above half throttle: +1 per 10 s | |
| Dropping heavy scrap: +3 | |
| Arc lamps at high tiers: +0.5/min per tier | |
| A live artifact aboard: +1/min | |
| Taking the ruin's heart: pinned at 100 for the rest of the dive | |

| Band | What wakes |
|---|---|
| **Calm (0–25)** | Ambient cues only (today's `ThreatDirector`). |
| **Uneasy (25–50)** | Ruin monsters start moving. |
| **Stirred (50–75)** | Limpets come for the hull. Ruin monsters get faster. |
| **Awake (75–100)** | The thing in the dark closes in. At 100 it makes a ramming pass. |

**Readout:** the hydrophone's ambient-noise needle on the dash. A better Hydrophone Array makes the needle steadier
and reacts sooner. It never shows a number.

### 6.3 Hoses and voice

- **Hose length** is the divers' reach: 40 m, then 70 m and 100 m with upgrades **(tune)**. Ruins put the best rooms
  just past the base length.
- **Bail-out bottle:** unclip for a 60-second run past the end of the hose. Clip back on or drown.
- **Hazards:** hoses snag on wreckage, a strong current fouls them, and some monsters cut them. A cut hose puts the
  diver on the bottle.
- **Voice:**
  - The wired phone on each hose is the only long-range voice.
  - Touching helmets lets two divers talk, as real divers do.
  - Air pockets in a ruin (`AirPocketVolume`) carry voice normally.
  - Dead players spectate. They hear each other but not the living (Lethal Company's rule).

### 6.4 Hull, breaches and flooding

- Hits breach one compartment, and it floods over time (Barotrauma).
- **Patch kits are applied by hand** at the breach. Today one is used automatically when the hull drops below a third.
  The bilge pump drains water, and the Bilge Pumps upgrade drains faster.
- **Boarding:** things come in through breaches or an open airlock. Keeping the inner airlock door shut is the
  tender's job, like closing the ship door in Lethal Company.
- A flooded compartment slows movement, shorts its lamps and is felt at the helm.

### 6.5 Salvage and carrying

- **4 carry slots** (`GameConfig.carrySlots`, the same count as Lethal Company). **Weight** (`ItemDefinition.Kg`)
  slows the diver.
- **Heavy pieces** take both hands and every slot. Lift bags float them up to the boat's winch.
- **Each ruin has a heart**, its big-ticket piece (Lethal Company's apparatus):
  - It is worth roughly a third of a good haul **(tune)**.
  - It needs the winch or lift bags.
  - Taking it pins the Stir at 100.
- **Live artifacts** (Barotrauma). Some scrap is active. The Verdigris Idol ("faintly warm") raises the Stir while it's
  aboard, unless it's stowed in the lead-lined locker (an upgrade).

### 6.6 Death and loss

| What happens | Consequence |
|---|---|
| **A diver dies** | They drop what they carry and spectate. Bring the body back and there's no charge. Leave it and the Company bills the suit and helmet: $150 × difficulty **(tune)**. Everyone is back for the next dive. |
| **Whole crew down, or the boat crippled** | The tow beacon fires (built, `PilotSeat`). The crew pays the tow fee (built: a quarter of funds, at least $60) and forfeits the hold. The dive still counts against the deadline. |
| **Quota missed at the audit** | Fired. The run resets in full. |

## 7. Ruins and threats

| Ruin | Distance / depth | Round-trip fuel* | Threat | Lives inside | Heart |
|---|---|---|---|---|---|
| **The Sunken Chapel** | 420 m / 101 m (on the shelf's lip; the shelf falls to 140 m) | ≈ 132 L ≈ $265 (169 L measured, below) | 2 | The Congregation | The bell |
| **Drowned Foundry** | 950 m / 260 m | ≈ 300 L ≈ $600. Needs Aux Tanks II. (Aux Tanks I with the Economizer makes the trip, but with 9 minutes on site and a 5% reserve it is 6 L short: milestone 1, B-2.) | 3 | The Stoker | The still-warm boiler core ("something keeps the boilers warm") |
| **Trench Cathedral** | 2,100 m / 640 m | ≈ 660 L. Needs Aux Tanks III with Economizer II, or a forward station. Also needs a crush-depth rating. | 5 | Later ("the hydrophones pick up singing") | Later |

\* From `FuelModel.RoundTrip` at Diver difficulty, $2/L, with no upgrades except where noted. **Measured at the chapel
(milestone 2):** the chapel bot sails out at full throttle in 103 s on 66 L, and its whole dive burns 169 L, about $338,
with 5–6 minutes moored at the idle burn and the trip home. A new crew's starting 140 L is not enough: the first job
is the pump, as the checklist says.

**The first ruins are hand-built.** Once the loop is proven, layouts get assembled from per-ruin Blender kits, like
Lethal Company's generated interiors. A ruin's structure stays fixed: mooring collar, seabed approach, entrance, rooms,
and the heart deepest in.

### Monsters: one rule each

Lethal Company's best monsters each teach one rule. Every monster here must have one rule a crew can learn and call out
over the phone.

| Threat | Where | Rule | Built on |
|---|---|---|---|
| **The Congregation** | Chapel | Moves only when no lamp is on it. Your lamp is your gaze; flares buy time. | Team's `GazeMonster` (look-to-freeze), with the look replaced by lamp cones |
| **The Stoker** | Foundry boiler rooms | Hunts by sound: walk slowly, don't drop heavy scrap. | Team's `RoamMonster` (patrol/chase NavMesh AI) |
| **Limpets** | Outside, on the hull | Latch on at Stirred and bore breaches. Scrape them off from the airlock, pump, keep the doors shut. | New (Barotrauma's crawlers) |
| **The thing in the dark** | Open water | At Awake it closes in, then rams. Kill the lamps and the engine and wait. | `ThreatDirector`'s silhouette passes |

## 8. Economy (starting points)

All figures are **(tune)**. They are sized from the current data (`DataAssetBuilder`, `FuelModel`).

- **Upkeep per chapel dive:** about $265 fuel, plus air (up to $100), plus repairs at $4 per hull point.
- **Target haul:** a good chapel dive grosses about $800–1,000 at full price, so it nets roughly $400–600. Common
  scrap averages about $60 a piece today, so that's 12–15 pieces plus the odd idol. Foundry hauls should run about
  2–2.5× the chapel's, to pay for the fuel.
- **Fuel price:** at $2/L, fuel takes about a third of a chapel haul. Keep that if fuel should be a real cost, or drop
  to about $1.25/L.
- **Quotas:** Q1 $1,000, then each one ×1.8 rounded to $50: $1,800, $3,250, $5,850 (D-87). The difficulty scales them
  (Salvager ×0.85, Abyssal ×1.2), and so does the crew (solo ×0.6, two ×0.85, three or more ×1).
  - Milestone 1's simulation (`BalanceSimulation`, 2,000 runs a row, a crew of three on these hauls): Q1 is met every
    time with any one chapel dive botched. The chapel alone makes Q2 every time and Q3 1.4% of the time; with the
    foundry refit, Q3 every time and Q4 69%.
  - Small crews can't absorb a botch: solo and duo crews make Q1 only about half the time after one (B-3). Fuel is a
    fixed cost per dive at any crew size, so this rides on the fuel price (§15).
- **Starting state** is unchanged: $600 and 70% fuel (140 L of 200; this doc said 35%, but the data has been 70% since
  D-13). The first job is still buying enough fuel for the chapel, which the checklist already teaches.
- **Scrap value per ruin:** `MapDefinition` has a value band, so deeper ruins roll higher on the same items and get
  ruin-specific pieces. The chapel's is ×0.8–0.9 (D-117).
- **Milestone 2's hauls, on the real ruin** (`BalanceSimulation`, 2,000 crews a row; the spawn table on the chapel's 29
  tiered points, carried home on the chapel bot's timings, 12 minutes on site):
  - the intended crew of three sends two divers and brings home 14.5 of 15.5 pieces, **$903** at full price (inside
    the $800–1,000 target);
  - solo, or a pair with one diver out and one tending, brings home 8.1 pieces, **$602**;
  - with one botched dive, Q1 is made 100% of the time solo and 98% as a pair (milestone 1's B-3 found about half);
  - Q3 still needs the foundry for any crew (a chapel-only crew of three: 0%).
- **The owner's two levers** (§15), swept on those hauls and recommended, not changed:
  - **fuel $1.50/L:** at $2 fuel takes 49% of a one-diver chapel haul, and a solo crew that botches a dive each cycle
    makes Q2 29% of the time; at $1.50 it is 37% and 86%;
  - **two-player quota ×0.6** (the same as solo): a pair sends one diver, so it hauls what a solo crew does. At ×0.85
    it never reaches Q4 even with the foundry refit (0%, against 99% solo); ×0.7 gives 44% and ×0.6 99%.

## 9. Progression

### Workshop upgrades

| Upgrade | Status | Role in the loop |
|---|---|---|
| Hull Plating | Built | Survives more mistakes. |
| Engine Overhaul | Built | Shorter transit, less air spent getting there. |
| Auxiliary Tanks | Built | Range: gates the foundry and the cathedral. |
| Fuel Economizer | Built | Range and cost. |
| Arc-Lamp Headlights | Built | Sees further, and now stirs more ("see it before it sees you"). |
| Hydrophone Array | Built | Sonar range, plus an earlier and steadier Stir needle. |
| Air Flasks | New | Air bank capacity: longer on site. |
| Long Hose | New | Diver reach: 40 → 70 → 100 m. |
| Bilge Pumps | New | Drains faster; auto-pump at tier II (helps solo crews). |
| Lead-Lined Locker | New | Holds live artifacts without raising the Stir. |
| Pressure Rating | New | Crush depth: gates the cathedral at 640 m. Needs a new `SubStat`. |
| Winch | New | Lifts hearts and heavy pieces without lift bags. |

### Supply locker (consumables)

| Item | Status | Use |
|---|---|---|
| Hull Patch Kit ($80) | Stocked | Now applied by hand. |
| Spare Lamp Cells ($45) | Defined, not stocked | Hand-lamp power, which is life in the chapel. |
| Flare Bundle ($35) | Defined, not stocked | Holds the Congregation and marks rooms and routes. |
| Bail-Out Bottle | New | 60 s off the hose. |
| Lift Bag | New | Floats a heavy piece to the winch. |
| Marker Pinger | New | Dropped at a spot, it answers on sonar ([`NavigationResearch.md`](Playtest/NavigationResearch.md)). |
| Shark Stick | New | Knocks off limpets and staggers the Stoker for a moment (Lethal Company's shovel). |
| Ration Crate | Defined, not stocked | Cut it, or make it the crew's breathing-rate buff. |

### Longer term

Barotrauma's biome progression gives a campaign beyond Lethal Company's endless quota. After enough audits, the
Company moves the crew to a deeper **forward station** (the brief's "multiple rest stations"). That station opens the
cathedral and its region.

## 10. Where the new values live

New readouts follow the UI rules: every value has one physical home, and warnings live on lamps, gauges and sound.

| Value | Home |
|---|---|
| Quota, dives left, rates, conditions | Expedition board; a Company teleprinter strip; receipts |
| Air banks | Gauge on the dash, repeated on the tender's air panel by the airlock |
| The Stir | Hydrophone ambient-noise needle on the dash |
| Hose out, per diver | Payout counter on each hose reel at the airlock |
| A diver's bail-out bottle | The wrist gauge (raised with a hold key); breathing audio |
| Flooding | Compartment lamps, water on the floor, the alarm bell |
| Limpets | Clicking on the hull audio; contacts on the sonar scope |
| Recall | The horn, and the reserve lamp on the air gauge |

The opt-in Assist mirror shows all of these as plain text.

## 11. What we take and leave

| | Take | Leave |
|---|---|---|
| **Lethal Company** | Quota and audit, 4 slots and weight, selling, scrap into a hostile interior, one-rule monsters, the apparatus moment, dead players spectating, body fees, firing | The slapstick. Its dark humour lives in the Company's voice, which fits "dread from implication". |
| **Barotrauma** | Stations that need hands, breaches and flooding, pumps, sonar noise drawing monsters, artifacts needing containment, store demand, depth gating | The reactor sim, wiring, fabrication trees, the medical system, job skills and traitors. |

## 12. Fits what's built

| Need | Exists | Change |
|---|---|---|
| Quota cycle | `ExpeditionState`, `EconomyService`, `SaveSystem` | Add quota target and progress, cycle index, dives left and audit day. Sale price depends on who buys; overtime; firing resets the state. Pure C#, so it gets EditMode tests like the current 27. |
| Difficulty | `DifficultyDefinition` | Add a quota multiplier. `MonsterAggression` becomes the Stir's growth rate. |
| Ruins | `MapDefinition` (distance, depth, threat, `sceneName`) | Add a scrap value band, a monster roster and a conditions pool. `sceneName` loads the ruin. |
| Destination | `RuinMarker` | Becomes the mooring collar and the ruin entrance. |
| Escalation | `ThreatDirector` (already scales by aggression, map threat and depth) | Grows into the Stir director. |
| Monsters | `GazeMonster`, `RoamMonster` (team code) | Become the Congregation (lamp cones as gaze) and the Stoker (hearing). |
| Carrying | `PlayerInventory` (4 slots), `ItemDefinition.Kg`, `CarryVisual` | Weight slows; heavies take every slot. |
| At-risk cargo | `CargoHold`, `ExpeditionState.cargoHold` | Held between dives, forfeit on tow. |
| Total loss | Tow beacon (`PilotSeat`), `GameSession.ServerChargeTow` | Also fires when the whole crew is down; the hold is forfeit. |
| Damage | `HullDamageModel`, automatic patch kit | Breaches per compartment, flooding, hand patching, pumps. |
| Tools | Flares, lamp cells, rations (defined, not stocked, CR-22) | Stock them; add the new tools. |
| Pre-dive | `LaunchChecklist`, expedition board | Add air and quota lines. |
| Talking spaces | `AirPocketVolume` | Air pockets in ruins carry voice. |
| Station story | Rates, Crews, Chalkboard and Missing notices | Marta's rates and wanted item; fired crews listed. |

## 13. Risks

1. **Leaving the boat at sea. Resolved (milestone 2).** The airlock's interlock (`AirlockModel`, run by the server)
   floods and drains it and never opens both doors at sea. The hatch's entry zone hands the diver between the interior
   and the sea at 100 m, both ways. The boat doesn't drift at anchor: the collar holds it still (D-110).
2. **Walking the seabed. Resolved for walking (milestone 2):** lead boots everywhere underwater outside an air
   pocket's column (D-109), at the clips' own pace so the feet stay planted. Hose drag is milestone 3's.
3. **Flooding inside the moving boat. Partly resolved (milestone 2):** the airlock's water renders in the boat's
   space and puts the diver in lead boots in the interior proxy. Compartment flooding from breaches is milestone 5's.
4. **Co-op is untested on two machines** (PlaytestReport). The tender role means nothing until it is tested.
5. **Voice.** Vivox is installed but not wired. The phone and helmet-to-helmet rules need voice routed per channel.
6. **Hose physics.** Start with a length check plus a cosmetic rope. Snagging comes later.

## 14. Build order

Prove the fun solo on the chapel before widening.

| # | Milestone | Done when |
|---|---|---|
| 1 | **Quota cycle:** quota, dives left, Marta's cut, audit, overtime, firing, board display | EditMode tests cover every rule; the board shows the quota. **Done** 2026-10-09 ([log](Milestones/M1_QuotaCycle.md)). |
| 2 | **The chapel, solo:** lockout at sea, seabed walking, a small hand-built chapel, scrap spawns, carry back, sell | A playtest-bot scenario completes a dive on real input. **Done** 2026-10-25 ([log](Milestones/M2_Chapel.md)). |
| 3 | **Air banks and recall** | The horn sounds at 25%. Zero behaves as specified. The checklist includes air. |
| 4 | **The Congregation** | It moves only outside lamp cones; flares hold it; a PlayMode test covers it. |
| 5 | **Breaches, flooding, the Stir, limpets** | The Stir bands trigger; a breach floods and can be patched and pumped. |
| 6 | **Hoses and phone, then co-op** | A real two-machine session completes a dive with a tender. |
| 7 | **Death, bodies, firing** | Fees, tow, forfeit and reset all work end to end. |
| 8 | **The foundry and the Stoker**, with the boiler core | Q3 is reachable. |

Later: conditions, the wanted list, kit-assembled ruin layouts, the cathedral and the forward station.

## 15. Open decisions

| Decision | Recommendation | Alternative |
|---|---|---|
| Hoses, or free-swimming air tanks? | **Hoses.** They are the game's identity: the tender, the phone, reach as an upgrade. | Tanks: less work, a more generic diver. |
| What survives firing? | **Nothing,** as in Lethal Company. Only the station remembers you (the Crews board). | Keep some upgrades: softer, but the quota loses its teeth. |
| How do sell rates work? | **Marta's flat cut, plus audit day at 100%.** Easy to read and fits the fiction. | Lethal Company's rate, rising day by day. |
| Hand-built or generated ruins? | **Hand-built first**, generated from kits once the loop is proven. | Generated from the start: more replay value, much slower to make fun. |
| Fuel price | **$1.50/L**, from milestone 2's real hauls (§8): fuel is 37% of a one-diver chapel haul, against 49% at $2, and a solo crew botching a dive each cycle makes Q2 86% of the time instead of 29%. $1.25 buys almost nothing more. Still $2 until the owner decides. | Keep $2: fuel stays a real cost, and small crews struggle. |
| Crew-size quota multipliers | **Two ×0.6**, the same as solo, from milestone 2's real hauls (§8): a pair sends one diver and hauls what a solo crew does, so at ×0.85 it never reaches Q4 even with the foundry (0%), at ×0.7 44%, at ×0.6 99%. Revisit when the tender role (milestone 6) lets a pair haul more. Still ×0.85 until the owner decides (D-92). | Keep solo ×0.6, two ×0.85, three ×1. |
| Quitting at sea | **Burn the fuel for the trip home from the plotted ruin** when a session resumes at sea, and tow for the fee if the tank can't cover it. Measured at the chapel (milestone 2, pass 2): a quit at the ruin saves about 95 L and three minutes, $143 at $1.50/L, 41% on top of a solo dive's profit (72% at $2). The plotted ruin is already in the save, so nothing new is written at sea. Free until the owner decides (D-106 put it in milestone 7). | Keep it free until milestone 7 (D-106): simpler, but quitting beats sailing home. |
