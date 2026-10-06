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
            return new TransactionResult(TransactionStatus.Ok, -cost, bought, $"Pumped {bought:0} L for {config.FormatMoney(cost)}.");
        }

        // ---------- Scrap ----------

        public int QuoteScrap(IReadOnlyList<ScrapRecord> scrap)
        {
            int total = 0;
            for (int i = 0; i < scrap.Count; i++) total += Mathf.RoundToInt(scrap[i].value * ScrapValueMultiplier);
            return total;
        }

        /// <summary>Credits the crew for the given scrap. The caller removes the items from wherever they were carried.</summary>
        public TransactionResult SellScrap(IReadOnlyList<ScrapRecord> scrap)
        {
            if (scrap == null || scrap.Count == 0) return TransactionResult.Fail(TransactionStatus.NothingToDo, "No scrap to sell.");
            int total = QuoteScrap(scrap);
            state.money += total;
            state.totalEarned += total;
            return new TransactionResult(TransactionStatus.Ok, total, scrap.Count,
                $"Sold {scrap.Count} item{(scrap.Count == 1 ? "" : "s")} for {config.FormatMoney(total)}.");
        }

        // ---------- Supplies ----------

        public TransactionResult BuySupply(ItemDefinition item, int count = 1)
        {
            if (item == null || count <= 0 || item.Category != ItemCategory.Supply)
                return TransactionResult.Fail(TransactionStatus.Invalid, "That isn't for sale.");
            int cost = item.BuyPrice * count;
            if (cost > state.money) return TransactionResult.Fail(TransactionStatus.InsufficientFunds, $"Need {config.FormatMoney(cost)}.");
            state.money -= cost;
            state.AddStores(item.Id, count);
            return new TransactionResult(TransactionStatus.Ok, -cost, count, $"Bought {count}x {item.DisplayName}.");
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
            SubmarineStats after = CurrentStats;

            // Extra tank capacity arrives empty; extra hull plating arrives undamaged.
            if (after.maxHull > before.maxHull) state.subHull += after.maxHull - before.maxHull;
            state.subFuel = Mathf.Min(state.subFuel, after.fuelCapacity);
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
            return new TransactionResult(TransactionStatus.Ok, -cost, repaired, $"Patched {repaired:0} hull points for {config.FormatMoney(cost)}.");
        }

        // ---------- Expedition setup ----------

        public TransactionResult SetDifficulty(DifficultyDefinition difficulty)
        {
            if (difficulty == null) return TransactionResult.Fail(TransactionStatus.Invalid, "Unknown difficulty.");
            if (state.expeditionStarted) return TransactionResult.Fail(TransactionStatus.Locked, "Difficulty is locked once the expedition has launched.");
            state.difficultyId = difficulty.Id;
            return new TransactionResult(TransactionStatus.Ok, 0, 0f, $"Difficulty set to {difficulty.DisplayName}.");
        }

        public TransactionResult SelectMap(MapDefinition map)
        {
            if (map == null) return TransactionResult.Fail(TransactionStatus.Invalid, "Unknown destination.");
            if (!map.Unlocked) return TransactionResult.Fail(TransactionStatus.Locked, $"{map.DisplayName} has not been charted yet.");
            state.selectedMapId = map.Id;
            return new TransactionResult(TransactionStatus.Ok, 0, 0f, $"Course plotted for {map.DisplayName}.");
        }
    }
}
