using System;
using System.Collections.Generic;
using UnityEngine;

namespace SubGame.Core
{
    public enum TransactionStatus
    {
        Ok,
        InsufficientFunds,
        NothingToDo,
        MaxLevel,
        Invalid,
        Locked
    }

    public readonly struct TransactionResult
    {
        public readonly TransactionStatus Status;
        /// <summary>Signed change to money (negative when spending).</summary>
        public readonly int MoneyDelta;
        /// <summary>Quantity actually traded (liters, items, levels or hull points).</summary>
        public readonly float Amount;
        public readonly string Message;

        public bool Success => Status == TransactionStatus.Ok;

        public TransactionResult(TransactionStatus status, int moneyDelta, float amount, string message)
        {
            Status = status;
            MoneyDelta = moneyDelta;
            Amount = amount;
            Message = message;
        }

        public static TransactionResult Fail(TransactionStatus status, string message) => new TransactionResult(status, 0, 0f, message);
    }

    /// <summary>
    /// All money-moving rules of the rest station, applied to an <see cref="ExpeditionState"/>. Pure C# so the same
    /// rules run on the server, in tests and in any future offline simulation. Never touches scene objects.
    /// </summary>
    public sealed class EconomyService
    {
        private readonly GameConfig config;
        private readonly ExpeditionState state;

        public EconomyService(GameConfig config, ExpeditionState state)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            this.state = state ?? throw new ArgumentNullException(nameof(state));
        }

        public ExpeditionState State => state;
        public GameConfig Config => config;

        public DifficultyDefinition Difficulty => config.FindDifficulty(state.difficultyId) ?? config.DefaultDifficulty;
        private float FuelCostMultiplier => Difficulty != null ? Difficulty.FuelCostMultiplier : 1f;
        private float ScrapValueMultiplier => Difficulty != null ? Difficulty.ScrapValueMultiplier : 1f;
        private float UpgradeCostMultiplier => Difficulty != null ? Difficulty.UpgradeCostMultiplier : 1f;

        public SubmarineStats CurrentStats => SubmarineStats.Compute(config.SubmarineStats, state, config);

        // ---------- Fuel ----------

        public float FuelPricePerLiter => config.FuelPricePerLiter * FuelCostMultiplier;

        /// <summary>What the pump will charge for these litres now (whole money, after the carried remainder).</summary>
        public int QuoteFuel(float liters) => Mathf.Max(0, Mathf.RoundToInt(Mathf.Max(0f, liters) * FuelPricePerLiter + state.fuelCostCarry));

        /// <summary>
        /// Buys up to <paramref name="liters"/>, limited by tank space and by what the crew can afford.
        /// Partial fills are allowed so "fill up" with too little money still pumps what it can.
        /// </summary>
        public TransactionResult BuyFuel(float liters)
        {
            float capacity = CurrentStats.fuelCapacity;
            float space = Mathf.Max(0f, capacity - state.subFuel);
            float wanted = Mathf.Min(Mathf.Max(0f, liters), space);
            if (wanted < 0.01f) return TransactionResult.Fail(TransactionStatus.NothingToDo, "Tank is already full.");

            float affordable = state.money / Mathf.Max(0.0001f, FuelPricePerLiter);
            float bought = Mathf.Min(wanted, affordable);
            if (bought < 0.5f) return TransactionResult.Fail(TransactionStatus.InsufficientFunds, "Not enough money for fuel.");

            // Round to whole money and carry the remainder to the next sale (CR-24: rounding each sale up made split
            // fills dearer than one big one).
            float exact = bought * FuelPricePerLiter + state.fuelCostCarry;
            int cost = Mathf.Clamp(Mathf.RoundToInt(exact), 0, state.money);
            state.fuelCostCarry = Mathf.Clamp(exact - cost, -0.5f, 0.5f);
            state.money -= cost;
            state.subFuel = Mathf.Min(capacity, state.subFuel + bought);
            state.difficultyFixed = true;
            return new TransactionResult(TransactionStatus.Ok, -cost, bought, $"Pumped {bought:0} L for {config.FormatMoney(cost)}.");
        }

        // ---------- Air (milestone 3) ----------

        /// <summary>Pump No. 2's price per cubic metre of free air. The difficulty's fuel multiplier applies: both are what
        /// the boat takes on at the pump.</summary>
        public float AirPricePerCubicMetre => config.AirPricePerCubicMetre * FuelCostMultiplier;

        /// <summary>What the pump will charge for this much air now (whole money, after the carried remainder).</summary>
        public int QuoteAir(float cubicMetres) => Mathf.Max(0, Mathf.RoundToInt(Mathf.Max(0f, cubicMetres) * AirPricePerCubicMetre + state.airCostCarry));

        /// <summary>
        /// Charges the banks with up to <paramref name="cubicMetres"/>, limited by their capacity and by what the crew can
        /// afford: a partial charge with too little money pumps what it can, as fuel does.
        /// </summary>
        public TransactionResult BuyAir(float cubicMetres)
        {
            float capacity = CurrentStats.airCapacity;
            float space = Mathf.Max(0f, capacity - state.subAir);
            float wanted = Mathf.Min(Mathf.Max(0f, cubicMetres), space);
            if (wanted < 0.05f) return TransactionResult.Fail(TransactionStatus.NothingToDo, "The banks are already charged.");

            float price = Mathf.Max(0.0001f, AirPricePerCubicMetre);
            float bought = Mathf.Min(wanted, state.money / price);
            if (bought < 0.5f) return TransactionResult.Fail(TransactionStatus.InsufficientFunds, "Not enough money for air.");

            float exact = bought * price + state.airCostCarry;
            int cost = Mathf.Clamp(Mathf.RoundToInt(exact), 0, state.money);
            state.airCostCarry = Mathf.Clamp(exact - cost, -0.5f, 0.5f);
            state.money -= cost;
            state.subAir = Mathf.Min(capacity, state.subAir + bought);
            state.difficultyFixed = true;
            float bar = AirModel.Bar(state.subAir, capacity);
            return new TransactionResult(TransactionStatus.Ok, -cost, bought, $"Banks charged to {bar:0} bar for {config.FormatMoney(cost)}.");
        }

        // ---------- Scrap ----------

        /// <summary>What the salvage exchange pays today: Marta's rate (her broker's cut taken), or the Company's on
        /// audit day.</summary>
        public float SaleRate => Contract.SaleRate(config, state);

        /// <summary>What one piece of this value sells for at the given rate, the difficulty's scrap multiplier included.</summary>
        public int PriceOf(int value, float rate) => Contract.Price(value, ScrapValueMultiplier, rate);

        /// <summary>What the scrap sells for today.</summary>
        public int QuoteScrap(IReadOnlyList<ScrapRecord> scrap) => QuoteScrap(scrap, SaleRate);

        public int QuoteScrap(IReadOnlyList<ScrapRecord> scrap, float rate)
        {
            int total = 0;
            for (int i = 0; i < scrap.Count; i++) total += PriceOf(scrap[i].value, rate);
            return total;
        }

        /// <summary>Credits the crew for the given scrap at today's rate. The sale counts toward the quota at the price
        /// paid. The caller removes the items from wherever they were carried.</summary>
        public TransactionResult SellScrap(IReadOnlyList<ScrapRecord> scrap)
        {
            if (scrap == null || scrap.Count == 0) return TransactionResult.Fail(TransactionStatus.NothingToDo, "No scrap to sell.");
            int total = QuoteScrap(scrap);
            state.money += total;
            state.totalEarned += total;
            state.soldThisCycle += total;
            state.difficultyFixed = true;
            return new TransactionResult(TransactionStatus.Ok, total, scrap.Count,
                $"Sold {scrap.Count} item{(scrap.Count == 1 ? "" : "s")} to {(state.auditDay ? "the Company" : "Marta")} for {config.FormatMoney(total)}.");
        }

        // ---------- Supplies ----------

        public TransactionResult BuySupply(ItemDefinition item, int count = 1)
        {
            if (item == null || count <= 0 || item.Category != ItemCategory.Supply)
                return TransactionResult.Fail(TransactionStatus.Invalid, "That isn't for sale.");
            int cost = item.BuyPrice * count;
            if (cost > state.money) return TransactionResult.Fail(TransactionStatus.InsufficientFunds, $"Need {config.FormatMoney(cost)}.");
            state.money -= cost;
            // A pack puts its units in the stores (milestone 4: a bundle is six flares, each drawn into a diver's pouch).
            int units = count * item.UnitsPerPurchase;
            state.AddStores(item.Id, units);
            state.difficultyFixed = true;
            string what = item.UnitsPerPurchase > 1 && !string.IsNullOrEmpty(item.UnitLabel) ? $" ({units} {item.UnitLabel})" : string.Empty;
            return new TransactionResult(TransactionStatus.Ok, -cost, count, $"Bought {count}x {item.DisplayName}{what}.");
        }

        // ---------- Upgrades ----------

        public int GetUpgradeLevel(UpgradeDefinition upgrade) => upgrade != null ? state.GetUpgradeLevel(upgrade.Id) : 0;

        public int QuoteUpgrade(UpgradeDefinition upgrade)
        {
            if (upgrade == null) return -1;
            int baseCost = upgrade.GetNextCost(GetUpgradeLevel(upgrade));
            return baseCost < 0 ? -1 : Mathf.RoundToInt(baseCost * UpgradeCostMultiplier);
        }

        public TransactionResult BuyUpgrade(UpgradeDefinition upgrade)
        {
            if (upgrade == null) return TransactionResult.Fail(TransactionStatus.Invalid, "Unknown upgrade.");
            int level = GetUpgradeLevel(upgrade);
            if (level >= upgrade.MaxLevel) return TransactionResult.Fail(TransactionStatus.MaxLevel, $"{upgrade.DisplayName} is fully upgraded.");
            int cost = QuoteUpgrade(upgrade);
            if (cost > state.money) return TransactionResult.Fail(TransactionStatus.InsufficientFunds, $"Need {config.FormatMoney(cost)}.");

            SubmarineStats before = CurrentStats;
            state.money -= cost;
            state.SetUpgradeLevel(upgrade.Id, level + 1);
            state.difficultyFixed = true;
            SubmarineStats after = CurrentStats;

            // Extra tank capacity arrives empty; extra hull plating arrives undamaged; extra air flasks arrive empty.
            if (after.maxHull > before.maxHull) state.subHull += after.maxHull - before.maxHull;
            state.subFuel = Mathf.Min(state.subFuel, after.fuelCapacity);
            state.subAir = Mathf.Min(state.subAir, after.airCapacity);
            return new TransactionResult(TransactionStatus.Ok, -cost, level + 1, $"{upgrade.DisplayName} upgraded to Mk {level + 1}.");
        }

        // ---------- Repairs ----------

        public int QuoteRepair()
        {
            float missing = Mathf.Max(0f, CurrentStats.maxHull - state.subHull);
            return Mathf.CeilToInt(missing * config.RepairPricePerHullPoint);
        }

        public TransactionResult RepairHull()
        {
            float max = CurrentStats.maxHull;
            float missing = Mathf.Max(0f, max - state.subHull);
            if (missing < 0.5f) return TransactionResult.Fail(TransactionStatus.NothingToDo, "Hull is already sound.");
            float affordable = state.money / Mathf.Max(0.0001f, config.RepairPricePerHullPoint);
            float repaired = Mathf.Min(missing, affordable);
            if (repaired < 0.5f) return TransactionResult.Fail(TransactionStatus.InsufficientFunds, "Not enough money for repairs.");
            int cost = Mathf.Min(state.money, Mathf.CeilToInt(repaired * config.RepairPricePerHullPoint));
            state.money -= cost;
            state.subHull = Mathf.Min(max, state.subHull + repaired);
            state.difficultyFixed = true;
            return new TransactionResult(TransactionStatus.Ok, -cost, repaired, $"Patched {repaired:0} hull points for {config.FormatMoney(cost)}.");
        }

        // ---------- Expedition setup ----------

        /// <summary>
        /// True once the contract's difficulty is set: by the cycle's first launch or scrub and, from the second contract
        /// on, by its first sale, purchase or repair too (pass 2). A new ledger's first contract stays open until the
        /// launch (pass 3): its crew starts away from the board with a course already plotted, so nothing sends it there
        /// before it buys fuel. Every later contract opens at the board, where the crew has just closed the audit.
        /// </summary>
        public bool DifficultyFixed => state.quotaFixed || state.expeditionStarted || (state.difficultyFixed && state.cycle > 1);

        /// <summary>The difficulty is part of the contract: it can change until <see cref="DifficultyFixed"/>, and again once
        /// the audit opens the next cycle. (CR-17 had it change between any two dives, which let a crew sign a quota on one
        /// difficulty and sell under another's prices: pass 1, C-2. Pass 2 closed the window between the audit and the next
        /// launch, when a crew could switch for cheap fuel and refits and back.)</summary>
        public TransactionResult SetDifficulty(DifficultyDefinition difficulty)
        {
            if (difficulty == null) return TransactionResult.Fail(TransactionStatus.Invalid, "Unknown difficulty.");
            if (DifficultyFixed)
                return TransactionResult.Fail(TransactionStatus.Locked, "The difficulty is set for this contract until the audit.");
            state.difficultyId = difficulty.Id;
            ResizeQuota();
            return new TransactionResult(TransactionStatus.Ok, 0, 0f, $"Difficulty set to {difficulty.DisplayName}.");
        }

        public TransactionResult SelectMap(MapDefinition map)
        {
            if (map == null) return TransactionResult.Fail(TransactionStatus.Invalid, "Unknown destination.");
            if (!map.Unlocked) return TransactionResult.Fail(TransactionStatus.Locked, $"{map.DisplayName} has not been charted yet.");
            // The course is the boat's while she is out (milestone 3, pass 2, R2-3): a crewmate at the board re-plotting it
            // changed her guidance at sea and what a resume would charge for the trip home.
            if (state.expeditionStarted) return TransactionResult.Fail(TransactionStatus.Locked, "The boat is out. Her course stands until she's home.");
            state.selectedMapId = map.Id;
            return new TransactionResult(TransactionStatus.Ok, 0, 0f, $"Course plotted for {map.DisplayName}.");
        }

        // ---------- The contract (quota cycle, GameplayLoop §3) ----------

        /// <summary>Opens cycle 1 on a ledger with no contract yet (a new one, or a save from before the quota). True
        /// when it opened one.</summary>
        public bool OpenContract(int crew)
        {
            if (state.cycle >= 1) return false;
            Contract.StartCycle(config, state, 1, crew);
            return true;
        }

        /// <summary>
        /// A ledger the server has just loaded or created. Opens the contract if it has none, and ends a dive that was
        /// under way when it was saved: the sub always comes back in the cradle, and the dive is used. A sub that could
        /// only have come home on the tow (a dry tank, or a hull that had given way) is charged for it, and a breach floods
        /// the hold, as at sea (pass 2: quitting was a free tow), unless the line was already on and paid for when the
        /// session closed (pass 3). Otherwise she sails home from the plotted ruin (D-134). True when the state changed.
        /// </summary>
        public bool Resume(int crew)
        {
            ResumeFuelHome = ResumeAirHome = 0f;
            ResumeAirGaveOut = ResumeTowed = false;
            bool changed = OpenContract(crew);
            // A save from before the air banks (version 2) has no charge recorded: the banks are charged full (milestone 3).
            if (state.subAir < 0f)
            {
                state.subAir = CurrentStats.airCapacity;
                changed = true;
            }

            if (state.expeditionStarted)
            {
                bool breached = state.subHull <= BreachedHull, dry = state.subFuel <= FuelModel.DryTank;
                if (breached) Breach();
                // The line on (the tow paid) is a tow home, charged once (pass 3). In the cradle's grip she is home already
                // (pass 2, R2-1): no trip to sail, nothing more to pay.
                bool home = state.homeWinch && !breached;
                if (state.towPaid || (!home && (breached || dry)))
                {
                    ChargeTow();
                    ResumeTowed = true;
                }
                else if (!home)
                {
                    SailHome();
                }

                changed |= EndDive().Success;
            }

            changed |= SetCrew(crew);
            return changed;
        }

        /// <summary>The last <see cref="Resume"/> brought her home on the tow (pass 2, R2-6: the toast read the tow off the
        /// money taken, so a broke crew's tow said it had sailed home).</summary>
        public bool ResumeTowed { get; private set; }

        /// <summary>The cradle has her: the dock's winch is drawing her in (pass 2, R2-1). A session closed now resumes as
        /// home. Cleared when the dive ends.</summary>
        public void CradleHasHer()
        {
            if (state.expeditionStarted) state.homeWinch = true;
        }

        /// <summary>Litres of fuel the last <see cref="Resume"/> burned bringing the boat home (D-134); 0 when she wasn't
        /// at sea or the tow brought her.</summary>
        public float ResumeFuelHome { get; private set; }

        /// <summary>Cubic metres of air the boat drew on that trip home (D-134).</summary>
        public float ResumeAirHome { get; private set; }

        /// <summary>The last <see cref="Resume"/>'s trip home outlasted the air: the crew blacked out on the way and the tow
        /// brought her in (pass 1, R1-4).</summary>
        public bool ResumeAirGaveOut { get; private set; }

        /// <summary>
        /// A session closed at sea (D-134, the owner's call; D-106 had left it free): the boat sails home from the plotted
        /// ruin at the planned cruise, burning that trip's fuel and the boat's air for its minutes, as the crew would have
        /// sailing it. She gets as far as her fuel goes, and as far as her crew can breathe: the banks, then what the crew
        /// standing at sea had left of the stale cabin when the session closed (a quit at zero air was a free rescue, pass 1,
        /// R1-4; pass 2, R2-4: saved at sea, since a fresh stale clock let a crew deep in it come home free). Short of home
        /// either way, the tow brings her the rest for its fee. The boat's position isn't saved, so the trip is always the
        /// ruin's.
        /// </summary>
        private void SailHome()
        {
            ResumeAirGaveOut = false;
            MapDefinition map = config.FindMap(state.selectedMapId);
            if (map == null) return;
            SubmarineStats stats = CurrentStats;
            float trip = FuelModel.RoundTrip(config.SubmarineStats, stats, map.DistanceMeters) * 0.5f;
            float seconds = AirModel.CruiseSeconds(stats, map.DistanceMeters);
            if (trip <= 0f || seconds <= 0f) return;
            // The shares of the trip her fuel and her crew's air cover.
            float byFuel = state.subFuel - trip > FuelModel.DryTank ? 1f : Mathf.Clamp01(state.subFuel / trip);
            float draw = AirModel.BoatDraw(config, true) / 60f;
            float crew = state.crewAirLeft >= 0f ? state.crewAirLeft : config.StaleGraceSeconds + config.StaleHarmSeconds;
            float breathable = (draw > 0f ? state.subAir / draw : float.PositiveInfinity) + crew;
            float byAir = breathable >= seconds ? 1f : Mathf.Clamp01(breathable / seconds);
            float sailed = Mathf.Min(byFuel, byAir);
            ResumeFuelHome = Mathf.Min(state.subFuel, trip * sailed);
            state.subFuel = byFuel < 1f && byFuel <= byAir ? 0f : Mathf.Max(0f, state.subFuel - ResumeFuelHome);
            float air = draw * seconds * sailed;
            ResumeAirHome = Mathf.Min(state.subAir, air);
            state.subAir = Mathf.Max(0f, state.subAir - air);
            ResumeAirGaveOut = byAir < 1f && byAir < byFuel;
            if (sailed < 1f)
            {
                ChargeTow();
                ResumeTowed = true;
            }
        }

        /// <summary>At or below this the hull has given way. The submarine's breach check and <see cref="Resume"/> share it
        /// (pass 3: one checked 0.001, the other 0).</summary>
        public const float BreachedHull = 0.001f;

        /// <summary>The hull gave way at sea (PT-017, D-49): the hold floods and is lost, and the station patches the hull to
        /// the breach patch before towing what's left home. Returns the pieces lost.</summary>
        public int Breach()
        {
            int lost = state.cargoHold.Count;
            state.cargoHold.Clear();
            state.subHull = Mathf.Max(state.subHull, CurrentStats.maxHull * config.BreachPatchFraction);
            return lost;
        }

        /// <summary>Sizes the quota to the crew until the cycle's first launch fixes it. True when the state changed.</summary>
        public bool SetCrew(int crew)
        {
            crew = Mathf.Max(1, crew);
            if (state.quotaFixed || state.cycle < 1 || crew == state.quotaCrew) return false;
            state.quotaCrew = crew;
            ResizeQuota();
            return true;
        }

        private void ResizeQuota()
        {
            if (state.quotaFixed || state.cycle < 1) return;
            state.quotaTarget = Contract.Quota(config, state.cycle, Difficulty, Mathf.Max(1, state.quotaCrew));
        }

        /// <summary>A launch. Refused on audit day; otherwise the cycle's quota is fixed and the dive is under way.</summary>
        public TransactionResult BeginDive()
        {
            if (state.auditDay) return TransactionResult.Fail(TransactionStatus.Locked, "Audit day: close the audit at the expedition board.");
            state.quotaFixed = true;
            state.difficultyFixed = true;
            state.expeditionStarted = true;
            state.towPaid = false;
            state.homeWinch = false;
            state.crewAirLeft = -1f;
            return new TransactionResult(TransactionStatus.Ok, 0, 0f, "Dive under way.");
        }

        /// <summary>The sub is back in the cradle, docked or towed home. The dive uses one of the cycle's dives; after
        /// the last one it is audit day.</summary>
        public TransactionResult EndDive()
        {
            if (!state.expeditionStarted) return TransactionResult.Fail(TransactionStatus.NothingToDo, "No dive under way.");
            state.expeditionStarted = false;
            state.towPaid = false;
            state.homeWinch = false;
            state.crewAirLeft = -1f;
            UseDive();
            return new TransactionResult(TransactionStatus.Ok, 0, 1f,
                state.auditDay ? "Last dive in. Audit day." : $"Dive logged. {state.divesLeft} before the audit.");
        }

        /// <summary>True when the crew can't launch for want of fuel: docked, no dive under way, a dry tank.</summary>
        public bool CanScrubDive => !state.auditDay && !state.expeditionStarted && state.subFuel <= FuelModel.DryTank;

        /// <summary>
        /// Writes off the next dive (Pass 1, C-1). A crew in the cradle with a dry tank and no money for fuel can't launch,
        /// so without this its cycle would never reach the audit. The Company counts the dive as made, with nothing to show
        /// for it; the last one opens audit day like any other.
        /// </summary>
        public TransactionResult ScrubDive() => ScrubDive(state.divesLeft);

        /// <summary>The scrub as a crew member asked for it at the board: <paramref name="seenDivesLeft"/> is the count on
        /// their screen. When it no longer matches, someone else's scrub got there first, and this one is refused rather
        /// than taking a second dive (Pass 2: two crew members each pressing twice would lose two dives).</summary>
        public TransactionResult ScrubDive(int seenDivesLeft)
        {
            if (state.auditDay) return TransactionResult.Fail(TransactionStatus.Locked, "Audit day: close the audit at the expedition board.");
            if (state.expeditionStarted) return TransactionResult.Fail(TransactionStatus.Locked, "A dive is under way.");
            if (state.subFuel > FuelModel.DryTank) return TransactionResult.Fail(TransactionStatus.Invalid, "The tank isn't dry: the dive can launch.");
            if (seenDivesLeft != state.divesLeft) return TransactionResult.Fail(TransactionStatus.NothingToDo, "That dive is already scrubbed.");
            UseDive();
            return new TransactionResult(TransactionStatus.Ok, 0, 1f,
                state.auditDay ? "Last dive scrubbed. Audit day." : $"Dive scrubbed. {state.divesLeft} before the audit.");
        }

        private void UseDive()
        {
            state.quotaFixed = true;
            state.difficultyFixed = true;
            state.divesLeft = Mathf.Max(0, state.divesLeft - 1);
            if (state.divesLeft == 0) state.auditDay = true;
        }

        /// <summary>The station's tow (CR-05, D-13): a share of the funds, at least the minimum, never more than the crew
        /// has. Returns the fee. A dive pays for one tow, when the line goes on: the winch takes another 6 to 12 s to dock
        /// the sub, and a session closed in that time is towed home again when it's loaded, but not charged again
        /// (pass 3).</summary>
        public int ChargeTow()
        {
            if (state.expeditionStarted && state.towPaid) return 0;
            int fee = Mathf.Min(state.money, Mathf.Max(config.TowFeeMinimum, Mathf.FloorToInt(state.money * config.TowFeeFraction)));
            state.money -= fee;
            state.towPaid = state.expeditionStarted;
            return fee;
        }

        /// <summary>
        /// Closes the audit at the expedition board (audit day only). Met: overtime on the sales above the quota, then
        /// the next cycle opens with its quota sized for this crew. Missed: the crew is fired and the ledger starts over
        /// as a new expedition: money, fuel, hull, upgrades, stores, hold and contract.
        /// </summary>
        public AuditResult CloseAudit(int crew)
        {
            if (!state.auditDay) return AuditResult.Refused($"No audit until the last dive is in ({state.divesLeft} left).");
            int cycle = state.cycle, quota = state.quotaTarget, sold = state.soldThisCycle;
            if (sold >= quota)
            {
                int overtime = Contract.Overtime(config, quota, sold);
                state.money += overtime;
                state.totalEarned += overtime;
                Contract.StartCycle(config, state, cycle + 1, crew);
                return AuditResult.Passed(cycle, quota, sold, overtime, state.quotaTarget, state.divesLeft,
                    overtime > 0 ? $"Quota met. Overtime {config.FormatMoney(overtime)}." : "Quota met.");
            }

            // Reset in place rather than swapped for a new object, so everything holding this state (the session, its
            // quote service) sees the new ledger.
            state.ResetToNew(config, crew);
            return AuditResult.Terminated(cycle, quota, sold, "Quota missed. Contract terminated.");
        }
    }

    /// <summary>What the Company decided at an audit: printed on the expedition board's slip on every peer.</summary>
    public readonly struct AuditResult
    {
        /// <summary>Ok when an audit closed; Locked when it isn't audit day.</summary>
        public readonly TransactionStatus Status;
        public readonly bool Met;
        public readonly int Cycle;
        public readonly int Quota;
        public readonly int Sold;
        public readonly int Overtime;
        /// <summary>The next cycle's quota and dives. 0 when the crew was fired: the new ledger's cycle 1 is a new
        /// contract, not this one's next.</summary>
        public readonly int NextQuota;
        public readonly int NextDives;
        public readonly string Message;

        public bool Closed => Status == TransactionStatus.Ok;
        public bool Fired => Closed && !Met;

        public AuditResult(TransactionStatus status, bool met, int cycle, int quota, int sold, int overtime, int nextQuota, int nextDives, string message)
        {
            Status = status;
            Met = met;
            Cycle = cycle;
            Quota = quota;
            Sold = sold;
            Overtime = overtime;
            NextQuota = nextQuota;
            NextDives = nextDives;
            Message = message;
        }

        public static AuditResult Refused(string message) => new AuditResult(TransactionStatus.Locked, false, 0, 0, 0, 0, 0, 0, message);

        public static AuditResult Passed(int cycle, int quota, int sold, int overtime, int nextQuota, int nextDives, string message) =>
            new AuditResult(TransactionStatus.Ok, true, cycle, quota, sold, overtime, nextQuota, nextDives, message);

        public static AuditResult Terminated(int cycle, int quota, int sold, string message) =>
            new AuditResult(TransactionStatus.Ok, false, cycle, quota, sold, 0, 0, 0, message);

        public TransactionResult ToTransaction() => new TransactionResult(Status, Overtime, 0f, Message);
    }
}
