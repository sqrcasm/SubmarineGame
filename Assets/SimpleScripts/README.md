# Sub Three: simple scripts

Ten short scripts that show how Sub Three's systems work, written to be read and explained. The game doesn't use them;
the real scripts live in `Assets/Scripts`.

- **Their own assembly.** They live in `Assets/SimpleScripts` and compile into their own assembly, `SubThreeSimple`
  (`SubThreeSimple.asmdef`).
- **No effect on the game.** Nothing in the game references that assembly, and none of the scripts is in a scene.
- **No clashes.** Everything is in the `SubThreeSimple` namespace, so nothing clashes with the real classes.

The assembly definition lists the packages they use: Input System, Netcode, Unity Transport, Services Core,
Authentication, Multiplayer Services (for Relay), TextMeshPro and uGUI. All ten compile cleanly against exactly those.
They haven't been set up in a scene or played.

## The ten scripts

| Script | What it is |
|---|---|
| `GameManager` | The run itself. It holds the numbers, the difficulty, the quota contract, the end of each dive (docking or being towed), the checklist and saving. |
| `Shop` | Everything the station sells or buys: fuel, air, patch kits, flares, upgrades, repairs, and buying your salvage. |
| `Terminal` | A screen with a numbered menu. Each option runs whatever you hook up to it in the Inspector. |
| `Submarine` | The boat: the helm seat, driving, fuel, headlights, launching, mooring and docking, hull damage, the cargo hold, and the sonar and depth instruments. |
| `Airlock` | Flooding and draining, and the two doors that can't both be open. |
| `Diver` | A player: walking, looking, picking things up, carrying, flares, the helmet lamp, and blacking out. |
| `AirSupply` | The crew's shared air, the recall horn, and what happens to each diver when the air runs out. |
| `Chapel` | The monster: the stone figures that only move when no light is on them. |
| `Interactable` | Anything you can press E on: a button, a lever, a seat, a terminal, or a piece of salvage. |
| `CoopConnection` | Hosting and joining an online game with a join code. |

## How a dive flows through them

1. **At the station** you use `Terminal`s:
   - The expedition board's options call `GameManager.PlotCourse` and `SetDifficulty`.
   - The pump's and shops' options call `Shop` methods such as `BuyFuel(25)`, `FillAirBanks`, `BuyFlareBundle` and `BuyUpgrade(2)`.
   - A terminal with `showChecklist` on shows the pre-dive checklist.
2. **You launch.**
   - Pressing E on the helm seat (an `Interactable`) calls `Submarine.Sit`.
   - Holding C for a second releases the clamps. The boat is now out of the cradle, so `AirSupply` starts draining air.
3. **The voyage.**
   - W/S drive, A/D turn, Space/Ctrl rise and sink, L the headlights. Every second of thrust burns fuel.
   - The sonar pings faster as you close on the plotted ruin.
   - The depth tick speeds up near the seabed.
4. **You moor** by holding C near the ruin's mooring collar. That also starts the chapel's clock.
5. **You lock out** through the `Airlock`. The valve only works with both doors shut, the inner door only opens when
   the room is dry, and the outer hatch only when it's full.
6. **In the chapel** the `Diver` walks slowly in lead boots and picks up salvage with E.
   - The `Chapel` wakes its figures after a few minutes, and they come for you whenever no lamp or flare is on them.
   - F strikes a flare.
7. **The air runs down.** At 25%, `AirSupply` sounds the recall horn.
8. **You go home.** Holding C near the station's cradle calls `GameManager.EndDive`, which docks the boat, counts the
   dive and wakes anyone who blacked out. You sell at a shop terminal. After the third dive comes audit day.

## What's inside each one

### GameManager
- **`RunData`** is every number the run keeps: money, fuel, air, hull, stores, the contract, upgrade levels and the
  cargo hold. Saving is just writing it to a JSON file (`Save` / `Load`).
- **The run starts** with $600, 140 of 200 L of fuel, and full air (120 m³).
- **Difficulty** is three presets of multipliers:

  | Preset | Fuel | Scrap value | Monsters | Hull damage | Upgrades | Quota |
  |---|---|---|---|---|---|---|
  | Salvager | ×0.8 | ×1.2 | ×0.6 | ×0.7 | ×0.85 | ×0.85 |
  | Diver | ×1 | ×1 | ×1 | ×1 | ×1 | ×1 |
  | Abyssal | ×1.35 | ×0.85 | ×1.6 | ×1.4 | ×1.2 | ×1.2 |

- **The contract.** The quota starts at $1,000 and is ×1.8 each contract, rounded to $50. Crews of one or two pay 65% of
  it. You get three dives.
  - `Sell` pays Marta's 65%, or 100% on audit day.
  - `CloseAudit` either pays a 20% bonus on everything over the quota and starts the next contract, or fires the
    crew: the whole run starts over.
- **`EndDive`** docks the boat, counts the dive and wakes everyone up. When it's a tow (the whole crew is down or the
  hull broke) it first takes 25% of your money, at least $60, and empties the cargo hold.

### Shop
- **Prices:** fuel $1.50 a litre, air $0.85 a cubic metre, patch kit $80, a flare bundle of 6 for $35, hull repairs $4
  a point.
- **The six upgrades** use the real game's prices. Hull Plating is $350 / $700 / $1,300 for +25 / +55 / +90 hull.
  The list must stay in the same order as `UpgradeType`.
- **`Bonus(type)`** is how the rest of the code asks what an upgrade gives. For example, the submarine's top speed uses
  `Bonus(UpgradeType.Engine)`.
- **Every method** sets `lastMessage`, such as "PAID $38" or "NOT ENOUGH MONEY", for the terminal to show.

### Submarine
- **Driving** uses a Rigidbody with gravity off.
- **Fuel** burns at 0.05 L a second idling, plus up to 0.55 more at full throttle. The Fuel Economizer cuts that.
  `RoundTripFuel` estimates the trip at three-quarter speed there and back.
- **Holding C** does whatever fits where you are: release the clamps, unmoor, dock at the cradle, or moor at the
  collar.
- **Bumps** do damage based on speed, the difficulty and the hull plating. Below 30% hull a patch kit is used
  automatically and gives back 25%. At zero the boat is towed home.
- **`StowCarried`** moves everything the diver carries into the cargo hold.

### Airlock
`water` goes from 0 (dry) to 1 (full) over `fillTime` seconds. `IsDry` and `IsFull` are the two states the doors care
about. The ready lamp lights when it's full.

### Diver
- **`InWater`** is true unless you're inside one of the `GameManager`'s dry rooms. The airlock counts as dry only while
  it's drained.
- **Speed:** 3.2 m/s on dry floors, 1.4 in lead boots, and slower the more you carry (1% per kg, down to half speed).
- **Carrying:** 4 slots. A two-handed piece needs empty hands and fills them. G drops the last piece.
- **Flares:** F strikes one, and it burns for 60 seconds. The pouch holds 4 and refills from the boat's stores
  whenever you're somewhere dry.
- **The helmet lamp** is a cone 14 m long and 62° wide, blocked by walls. `LampShinesOn` is what the monster checks.
- **X** raises the wrist gauge.

### AirSupply
- **Drain:** the boat uses 6 m³ of air a minute while it's out of the cradle. Each diver in the water adds 0.029 m³ a
  minute × (1 + depth ÷ 10), so working deeper burns air faster.
- **The recall horn:** at 25% it blasts three times, then once a minute while anyone is still in the water.
- **When the banks are empty:**
  - A diver in the water uses their 60-second bottle, then blacks out 15 seconds later.
  - A diver inside slowly runs out of fresh air and blacks out after two minutes.

### Chapel
- **Each launch** it picks 3 figures at random to be live.
- **The clock** starts at the first mooring. The figures wake after 375 seconds ÷ the difficulty's monster speed:
  6¼ minutes on Diver, about 10½ on Salvager, about 4 on Abyssal. The bell tolls.
- **The rule:** a live figure checks three points on its body (knees, chest, head) against every diver's lamp and every
  flare within 8 m.
  - If any is lit, it stops dead.
  - If not, it walks at 1.4 m/s toward the nearest diver inside the chapel, with a stone-grinding sound.
  - Within 0.9 m it grabs them, and they black out.

## What the simple versions leave out
- **Networking.** In the real game the host decides everything and every player's machine shows the same result. These
  run on one machine.
- **Smaller details:** dive planes (R/F), the route lights, the reaching pose, receipts, subtitles and the dash screens.
  The real scripts also handle many more edge cases.
- **Approximate numbers:** speeds and fuel burn are approximate. The money, quota, air, flare, monster and upgrade
  numbers match the real game.
