using System;
using System.Collections.Generic;

namespace SubGame.Core
{
    /// <summary>
    /// The Company's terms (GameplayLoop §3): each cycle's quota, what a piece of scrap sells for, and the overtime paid
    /// at the audit. Pure functions of <see cref="GameConfig"/> and <see cref="DifficultyDefinition"/>, so the server,
    /// the terminals and the balance simulation agree on every number. The arithmetic is decimal: a quota of 1,275 or a
    /// price of 32.5 sits exactly on a rounding midpoint, and float noise would round it up for one multiplier and down
    /// for another.
    /// </summary>
    public static class Contract
    {
        /// <summary>The ledger stops growing here, so a very long run can't overflow it.</summary>
        public const int MaxQuota = 1_000_000_000;

        /// <summary>A cycle's quota before the multipliers: the first quota, then each one the last times the growth,
        /// rounded to the step at every cycle (the shipped data, x1.8 from 1,000: 1,000, 1,800, 3,250, 5,850...).</summary>
        public static int BaseQuota(GameConfig config, int cycle)
        {
            decimal quota = Math.Max(1, config.FirstQuota);
            for (int i = 1; i < cycle && quota < MaxQuota; i++) quota = RoundToStep(quota * Exact(config.QuotaGrowth), config.QuotaStep);
            return (int)Math.Min(quota, MaxQuota);
        }

        /// <summary>The crew-size multiplier: element 0 for a solo crew, and the last element for every larger crew.</summary>
        public static float CrewMultiplier(GameConfig config, int crew)
        {
            IReadOnlyList<float> multipliers = config.CrewQuotaMultipliers;
            if (multipliers == null || multipliers.Count == 0) return 1f;
            return multipliers[Math.Clamp(crew - 1, 0, multipliers.Count - 1)];
        }

        /// <summary>The quota the Company sets for this cycle, difficulty and crew size: the base quota times both
        /// multipliers, rounded to the step, never below one step.</summary>
        public static int Quota(GameConfig config, int cycle, DifficultyDefinition difficulty, int crew)
        {
            decimal scaled = BaseQuota(config, cycle) * Exact(difficulty != null ? difficulty.QuotaMultiplier : 1f) * Exact(CrewMultiplier(config, crew));
            return (int)Math.Clamp(RoundToStep(scaled, config.QuotaStep), Math.Max(1, config.QuotaStep), MaxQuota);
        }

        /// <summary>What one piece of scrap sells for: its value times the difficulty's scrap multiplier times the
        /// buyer's rate, to the nearest whole money (halves round up).</summary>
        public static int Price(int value, float scrapMultiplier, float rate)
        {
            return (int)Math.Round(value * Exact(scrapMultiplier) * Exact(rate), MidpointRounding.AwayFromZero);
        }

        /// <summary>The rate the salvage exchange pays today: the Company's on audit day, Marta's (the broker) on every
        /// other.</summary>
        public static float SaleRate(GameConfig config, ExpeditionState state) => state.auditDay ? config.CompanyRate : config.BrokerRate;

        /// <summary>Opens a cycle on the ledger: its quota for the crew and difficulty (not fixed until the first launch),
        /// nothing sold yet, every dive left.</summary>
        public static void StartCycle(GameConfig config, ExpeditionState state, int cycle, int crew)
        {
            DifficultyDefinition difficulty = config.FindDifficulty(state.difficultyId) ?? config.DefaultDifficulty;
            state.cycle = Math.Max(1, cycle);
            state.quotaCrew = Math.Max(1, crew);
            state.quotaTarget = Quota(config, state.cycle, difficulty, state.quotaCrew);
            state.quotaFixed = false;
            state.difficultyFixed = false;
            state.soldThisCycle = 0;
            state.divesLeft = Math.Max(1, config.DivesPerCycle);
            state.auditDay = false;
        }

        /// <summary>Overtime at the audit: the overtime rate on the sales above the quota, nothing when short.</summary>
        public static int Overtime(GameConfig config, int quota, int sold)
        {
            if (sold <= quota) return 0;
            return (int)Math.Round((sold - quota) * Exact(config.OvertimeRate), MidpointRounding.AwayFromZero);
        }

        private static decimal RoundToStep(decimal amount, int step)
        {
            step = Math.Max(1, step);
            return Math.Round(amount / step, MidpointRounding.AwayFromZero) * step;
        }

        /// <summary>A tuning value as the decimal it was typed as (0.85f is stored as 0.8500000238...; the decimal
        /// conversion keeps 7 significant digits, which gives back 0.85).</summary>
        private static decimal Exact(float value) => (decimal)value;
    }
}
