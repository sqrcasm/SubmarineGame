using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SubGame.Core;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SubGame.Tests
{
    /// <summary>
    /// The economy balance check for milestone 1 (GameplayLoop §8). Crews run through quota cycles on the real tuning
    /// data in Assets/Data (fuel price and burn, repairs, scrap values, the contract, the upgrades) with the real rules
    /// (EconomyService, Contract, FuelModel, SubmarineStats). Only the hauls are modelled, from §8's own anchors, because
    /// no ruin exists until milestone 2. Seeded: every run prints the same numbers, as "[AGENT] balance" lines. The asserts
    /// are §8's two targets plus §3's "the chapel alone carries the first two quotas".
    /// </summary>
    public class BalanceSimulation
    {
        // ---- The haul model: assumptions until milestone 2 measures real dives (each is §8's figure or a stated guess).
        /// <summary>§8: "a good chapel dive ... 12-15 pieces plus the odd idol" for the intended crew (two divers out).</summary>
        private const int ChapelPiecesMin = 12, ChapelPiecesMax = 15;
        private const double ChapelIdolChance = 0.5;
        /// <summary>§8: foundry hauls "about 2-2.5x the chapel's", modelled as a value band on the same pieces.</summary>
        private const double FoundryValueBand = 2.25;
        /// <summary>Haul by crew size against the intended crew of three (GameplayLoop §5: solo dives alone, a pair sends
        /// one diver with a tender, three send two, four send two or three). A guess until co-op hauls are measured.</summary>
        private static readonly double[] CrewHaul = { 0.5, 0.6, 1.0, 1.3 };
        /// <summary>§6.1's air targets: about 12 min on site at the chapel, 9 at the foundry, at the idle burn.</summary>
        private const float ChapelSiteSeconds = 12f * 60f, FoundrySiteSeconds = 9f * 60f;
        /// <summary>Knocks per dive, in hull points (repairs are $4 a point).</summary>
        private const float ChapelDamage = 8f, FoundryDamage = 12f, BotchedDamage = 30f;
        /// <summary>Fuel bought for a trip: the round trip and the time on site, plus 5 % in reserve.</summary>
        private const float FuelMargin = 1.05f;
        private const int Runs = 2000;
        private const int MaxCycles = 6;

        private GameConfig config;
        private DifficultyDefinition diver;

        [OneTimeSetUp]
        public void Load()
        {
            config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Data/GameConfig.asset");
            Assert.IsNotNull(config, "Assets/Data/GameConfig.asset (run the DataAssetBuilder)");
            diver = config.FindDifficulty("diff_diver");
            Assert.IsNotNull(diver);
        }

        private enum Plan
        {
            /// <summary>Always the chapel, no refits.</summary>
            ChapelOnly,
            /// <summary>Buys the cheapest refit that reaches the foundry once the cash allows, then dives there.</summary>
            Foundry,
        }

        /// <summary>One crew's run on one config: the real ledger and rules, the modelled hauls.</summary>
        private sealed class Crew
        {
            private readonly GameConfig cfg;
            private readonly MapDefinition chapel, foundry;
            private readonly ItemDefinition idol;
            private readonly ItemDefinition[] commons;
            private readonly UpgradeDefinition tanks, economizer;
            private readonly int size;
            private readonly System.Random rng;
            public readonly ExpeditionState State;
            public readonly EconomyService Economy;
            public int Botches;

            public Crew(GameConfig cfg, int size, DifficultyDefinition difficulty, int seed)
            {
                this.cfg = cfg;
                this.size = size;
                rng = new System.Random(seed);
                chapel = cfg.FindMap("map_chapel");
                foundry = cfg.FindMap("map_foundry");
                idol = cfg.FindItem("scrap_idol");
                commons = cfg.Items.Where(i => i != null && i.Category == ItemCategory.Scrap && i != idol).ToArray();
                tanks = cfg.FindUpgrade("upg_tanks");
                economizer = cfg.FindUpgrade("upg_economizer");
                State = ExpeditionState.CreateNew(cfg, size);
                Economy = new EconomyService(cfg, State);
                Assert.IsTrue(Economy.SetDifficulty(difficulty).Success);
            }

            public MapDefinition Chapel => chapel;
            public MapDefinition Foundry => foundry;

            public float TripFuel(MapDefinition map, in SubmarineStats stats)
            {
                float site = map == foundry ? FoundrySiteSeconds : ChapelSiteSeconds;
                return FuelModel.RoundTrip(cfg.SubmarineStats, stats, map.DistanceMeters) + FuelModel.BurnRate(cfg.SubmarineStats, stats, 0f, 0f) * site;
            }

            public float TripFuel(MapDefinition map) => TripFuel(map, Economy.CurrentStats);

            private bool Reaches(MapDefinition map, in SubmarineStats stats) => stats.fuelCapacity >= TripFuel(map, stats) * FuelMargin;

            public bool CanReach(MapDefinition map) => Reaches(map, Economy.CurrentStats);

            /// <summary>Sells the cheapest pieces in the hold to whoever buys today until the cash covers the need.</summary>
            public void RaiseCash(int need)
            {
                List<ScrapRecord> hold = State.cargoHold;
                hold.Sort((a, b) => a.value.CompareTo(b.value));
                var sell = new List<ScrapRecord>();
                int cash = State.money;
                while (cash < need && hold.Count > 0)
                {
                    sell.Add(hold[0]);
                    cash += Economy.PriceOf(hold[0].value, Economy.SaleRate);
                    hold.RemoveAt(0);
                }

                if (sell.Count > 0) Economy.SellScrap(sell);
            }

            /// <summary>The cheapest set of Auxiliary Tanks and Economizer tiers that reaches the foundry (cost from the
            /// current levels), or -1 levels when none does.</summary>
            private (int tanks, int economizer, int cost) CheapestFoundryRefit()
            {
                (int, int, int) best = (-1, -1, int.MaxValue);
                ExpeditionState probe = State.Clone();
                int t0 = State.GetUpgradeLevel(tanks.Id), e0 = State.GetUpgradeLevel(economizer.Id);
                for (int t = t0; t <= tanks.MaxLevel; t++)
                {
                    for (int e = e0; e <= economizer.MaxLevel; e++)
                    {
                        probe.SetUpgradeLevel(tanks.Id, t);
                        probe.SetUpgradeLevel(economizer.Id, e);
                        if (!Reaches(foundry, SubmarineStats.Compute(cfg.SubmarineStats, probe, cfg))) continue;
                        int cost = 0;
                        for (int k = t0; k < t; k++) cost += tanks.GetNextCost(k);
                        for (int k = e0; k < e; k++) cost += economizer.GetNextCost(k);
                        cost = Mathf.RoundToInt(cost * Economy.Difficulty.UpgradeCostMultiplier);
                        if (cost < best.Item3) best = (t, e, cost);
                    }
                }

                return best;
            }

            public void MaybeRefit(Plan plan)
            {
                if (plan != Plan.Foundry || CanReach(foundry)) return;
                (int t, int e, int cost) = CheapestFoundryRefit();
                if (t < 0) return;
                // Cash on hand only: never sell to Marta for a refit, and keep the first foundry trip's fuel.
                if (State.money < cost + Economy.QuoteFuel(TripFuel(foundry) * FuelMargin)) return;
                while (State.GetUpgradeLevel(tanks.Id) < t) Assert.IsTrue(Economy.BuyUpgrade(tanks).Success);
                while (State.GetUpgradeLevel(economizer.Id) < e) Assert.IsTrue(Economy.BuyUpgrade(economizer).Success);
                Assert.IsTrue(CanReach(foundry), "the refit reaches the foundry");
            }

            private void Haul(MapDefinition map)
            {
                double crewHaul = CrewHaul[Math.Clamp(size - 1, 0, CrewHaul.Length - 1)];
                double band = map == foundry ? FoundryValueBand : 1.0;
                int pieces = (int)Math.Round(rng.Next(ChapelPiecesMin, ChapelPiecesMax + 1) * crewHaul);
                for (int i = 0; i < pieces; i++)
                {
                    ItemDefinition item = commons[rng.Next(commons.Length)];
                    State.cargoHold.Add(new ScrapRecord(item.Id, (int)Math.Round(item.RollValue(rng) * band)));
                }

                if (rng.NextDouble() < ChapelIdolChance * crewHaul)
                    State.cargoHold.Add(new ScrapRecord(idol.Id, (int)Math.Round(idol.RollValue(rng) * band)));
            }

            public void Dive(MapDefinition map, bool botched)
            {
                float trip = TripFuel(map);
                float want = Mathf.Min(Economy.CurrentStats.fuelCapacity, trip * FuelMargin);
                float missing = want - State.subFuel;
                if (missing > 0.5f)
                {
                    RaiseCash(Economy.QuoteFuel(missing));
                    Economy.BuyFuel(missing);
                }

                Assert.IsTrue(Economy.BeginDive().Success, "launch");
                // A dive the crew couldn't buy the fuel for is a botched dive too: dry at sea, towed home.
                if (botched || State.subFuel < trip)
                {
                    Botches++;
                    State.subFuel = 0f;
                    State.subHull = Mathf.Max(1f, State.subHull - BotchedDamage);
                    Economy.ChargeTow();
                }
                else
                {
                    State.subFuel -= trip;
                    State.subHull = Mathf.Max(1f, State.subHull - (map == foundry ? FoundryDamage : ChapelDamage));
                    Haul(map);
                }

                Assert.IsTrue(Economy.EndDive().Success, "home");
                // Patch with cash on hand; sell for repairs only below 40 % hull.
                if (State.subHull < Economy.CurrentStats.maxHull * 0.4f) RaiseCash(Economy.QuoteRepair());
                Economy.RepairHull();
            }

            /// <summary>Audit day: the hold goes at the Company rate, then the audit.</summary>
            public AuditResult Audit()
            {
                Economy.SellScrap(new List<ScrapRecord>(State.cargoHold));
                State.cargoHold.Clear();
                return Economy.CloseAudit(size);
            }
        }

        private struct CycleResult
        {
            public int Quota, Sold;
            public bool Met, Foundry;
        }

        private sealed class Batch
        {
            public string Label;
            public readonly List<List<CycleResult>> Runs = new List<List<CycleResult>>();

            /// <summary>Share of runs that met this cycle's quota (a run fired earlier never got there).</summary>
            public double MetRate(int cycle) => Runs.Count(r => r.Count >= cycle && r[cycle - 1].Met) / (double)Runs.Count;

            public int Median(int cycle, Func<CycleResult, int> pick)
            {
                List<int> v = Runs.Where(r => r.Count >= cycle).Select(r => pick(r[cycle - 1])).OrderBy(x => x).ToList();
                return v.Count == 0 ? 0 : v[v.Count / 2];
            }

            public double FoundryBy(int cycle) => Runs.Count(r => r.Take(cycle).Any(c => c.Foundry)) / (double)Runs.Count;
            public double MeanCyclesPassed => Runs.Average(r => r.Count(c => c.Met));
        }

        private static readonly Func<int, int, bool> NoBotches = (c, d) => false;

        /// <summary>Runs crews until fired or <see cref="MaxCycles"/>; <paramref name="botch"/> says which (cycle, dive)
        /// goes wrong.</summary>
        private static Batch Simulate(GameConfig cfg, string label, int size, DifficultyDefinition difficulty, Plan plan, Func<int, int, bool> botch)
        {
            var batch = new Batch { Label = label };
            for (int run = 0; run < Runs; run++)
            {
                var crew = new Crew(cfg, size, difficulty, 1000 + run);
                var cycles = new List<CycleResult>();
                for (int c = 1; c <= MaxCycles; c++)
                {
                    bool foundryUsed = false;
                    for (int d = 1; d <= cfg.DivesPerCycle; d++)
                    {
                        crew.MaybeRefit(plan);
                        MapDefinition map = plan == Plan.Foundry && crew.CanReach(crew.Foundry) ? crew.Foundry : crew.Chapel;
                        foundryUsed |= map == crew.Foundry;
                        crew.Dive(map, botch(c, d));
                    }

                    AuditResult audit = crew.Audit();
                    cycles.Add(new CycleResult { Quota = audit.Quota, Sold = audit.Sold, Met = audit.Met, Foundry = foundryUsed });
                    if (audit.Fired) break;
                }

                batch.Runs.Add(cycles);
            }

            return batch;
        }

        private static void Row(Batch b)
        {
            Debug.Log($"[AGENT] balance | {b.Label} | {b.MetRate(1):P0} | {b.MetRate(2):P0} | {b.MetRate(3):P0} | {b.MetRate(4):P0} | {b.MetRate(5):P0} | " +
                      $"{b.MeanCyclesPassed:0.00} | {b.Median(1, r => r.Sold)}/{b.Median(1, r => r.Quota)} | {b.Median(3, r => r.Sold)}/{b.Median(3, r => r.Quota)} | {b.FoundryBy(3):P0} |");
        }

        // ------------------------------------------------------------------ the report and the targets

        [Test]
        public void Report_TheEconomyOverSixCycles()
        {
            string quotas = string.Join("  ", Enumerable.Range(1, MaxCycles).Select(c =>
                $"Q{c} {Contract.Quota(config, c, diver, 1)}/{Contract.Quota(config, c, diver, 2)}/{Contract.Quota(config, c, diver, 3)}"));
            var probe = new Crew(config, 3, diver, 0);
            Debug.Log($"[AGENT] balance quotas (solo/two/three, Diver): {quotas}");
            Debug.Log($"[AGENT] balance trip fuel with {ChapelSiteSeconds / 60f:0}/{FoundrySiteSeconds / 60f:0} min on site: chapel {probe.TripFuel(probe.Chapel):0} L " +
                      $"(${probe.Economy.QuoteFuel(probe.TripFuel(probe.Chapel))}), foundry {probe.TripFuel(probe.Foundry):0} L (${probe.Economy.QuoteFuel(probe.TripFuel(probe.Foundry))}); " +
                      $"tank {probe.Economy.CurrentStats.fuelCapacity:0} L; start ${probe.State.money} and {probe.State.subFuel:0} L");
            Debug.Log("[AGENT] balance | Crew (2,000 runs, all dives good unless stated) | Q1 met | Q2 met | Q3 met | Q4 met | Q5 met | Cycles passed | Q1 sold/quota (median) | Q3 sold/quota (median) | Foundry by C3 |");
            for (int size = 1; size <= 3; size++)
            {
                string who = size == 1 ? "solo" : size == 2 ? "two" : "three";
                Row(Simulate(config, $"{who}, chapel only", size, diver, Plan.ChapelOnly, NoBotches));
                Row(Simulate(config, $"{who}, foundry refit", size, diver, Plan.Foundry, NoBotches));
                Row(Simulate(config, $"{who}, foundry refit, one botch every cycle", size, diver, Plan.Foundry, (c, d) => d == 2));
            }

            foreach (DifficultyDefinition d in config.Difficulties)
                if (d != diver) Row(Simulate(config, $"three, foundry refit, {d.DisplayName}", 3, d, Plan.Foundry, NoBotches));
        }

        [Test]
        public void Target_Q1_IsMakeable_WithOneBotchedChapelDive()
        {
            // §8: "a crew can botch one chapel dive and still make Q1": the intended crew, the botch on each dive in turn.
            for (int dive = 1; dive <= config.DivesPerCycle; dive++)
            {
                int botched = dive;
                Batch b = Simulate(config, $"three, chapel, botch dive {dive}", 3, diver, Plan.ChapelOnly, (c, d) => c == 1 && d == botched);
                Debug.Log($"[AGENT] balance Q1 with dive {dive} botched: met {b.MetRate(1):P1}, median sold {b.Median(1, r => r.Sold)} of {b.Median(1, r => r.Quota)}");
                Assert.GreaterOrEqual(b.MetRate(1), 0.95, $"Q1 with dive {dive} botched");
            }
        }

        [Test]
        public void Target_Q3_NeedsTheFoundry_AndTheChapelCarriesQ2()
        {
            // §8: "Q3 needs the foundry": a crew whose every chapel dive goes well shouldn't make it, and the refit should.
            // §3: "The chapel alone can carry the first two quotas."
            Batch chapelOnly = Simulate(config, "three, chapel only", 3, diver, Plan.ChapelOnly, NoBotches);
            Batch withFoundry = Simulate(config, "three, foundry refit", 3, diver, Plan.Foundry, NoBotches);
            Debug.Log($"[AGENT] balance Q2 chapel only met {chapelOnly.MetRate(2):P1}; Q3 chapel only met {chapelOnly.MetRate(3):P1} " +
                      $"(median sold {chapelOnly.Median(3, r => r.Sold)} of {chapelOnly.Median(3, r => r.Quota)}); with the foundry met {withFoundry.MetRate(3):P1} " +
                      $"(median sold {withFoundry.Median(3, r => r.Sold)}; at the foundry by cycle 3 in {withFoundry.FoundryBy(3):P0})");
            Assert.GreaterOrEqual(chapelOnly.MetRate(2), 0.90, "the chapel alone carries Q2");
            Assert.LessOrEqual(chapelOnly.MetRate(3), 0.10, "a chapel-only crew makes Q3");
            Assert.GreaterOrEqual(withFoundry.MetRate(3), 0.90, "the foundry refit doesn't carry Q3");
        }

        /// <summary>Not a check: every crew size against the targets for candidate curves and crew multipliers, on an
        /// in-memory copy of the config. Hauls by crew size are the guess in <see cref="CrewHaul"/>. Explicit (run it by
        /// name): it takes about 13 s, and the suite shouldn't pay that on every run.</summary>
        [Test, Explicit("A tuning report, about 13 s: run it by name")]
        public void Report_CrewSweep()
        {
            Debug.Log("[AGENT] balance crews | growth | solo/two mult | crew | Q1 Q2 Q3 | Q1 one botch, worst | Q2 chapel | Q3 chapel | Q3 foundry | Q4 foundry |");
            var candidates = new (float growth, float solo, float two)[]
            {
                (1.5f, 0.6f, 0.85f), (1.8f, 0.6f, 0.85f), (1.8f, 0.55f, 0.75f), (1.8f, 0.5f, 0.7f), (1.75f, 0.55f, 0.75f),
            };
            foreach ((float growth, float solo, float two) in candidates)
            {
                GameConfig copy = Object.Instantiate(config);
                try
                {
                    copy.EditorSetupContract(config.FirstQuota, growth, config.QuotaStep, config.DivesPerCycle, new[] { solo, two, 1f },
                        config.BrokerRate, config.CompanyRate, config.OvertimeRate);
                    for (int size = 1; size <= 3; size++)
                    {
                        double worstBotch = 1.0;
                        for (int dive = 1; dive <= copy.DivesPerCycle; dive++)
                        {
                            int botched = dive;
                            worstBotch = Math.Min(worstBotch, Simulate(copy, "", size, diver, Plan.ChapelOnly, (c, d) => c == 1 && d == botched).MetRate(1));
                        }

                        Batch chapelOnly = Simulate(copy, "", size, diver, Plan.ChapelOnly, NoBotches);
                        Batch withFoundry = Simulate(copy, "", size, diver, Plan.Foundry, NoBotches);
                        Debug.Log($"[AGENT] balance crews | {growth:0.00} | {solo:0.00}/{two:0.00} | {size} | " +
                                  $"{Contract.Quota(copy, 1, diver, size)} {Contract.Quota(copy, 2, diver, size)} {Contract.Quota(copy, 3, diver, size)} | " +
                                  $"{worstBotch:P0} | {chapelOnly.MetRate(2):P0} | {chapelOnly.MetRate(3):P0} | {withFoundry.MetRate(3):P0} | {withFoundry.MetRate(4):P0} |");
                    }
                }
                finally
                {
                    Object.DestroyImmediate(copy);
                }
            }
        }

        /// <summary>Not a check: the quota curve against the targets, on an in-memory copy of the config (the asset is
        /// never touched). Used to tune the first quota and the growth in the improvement passes. Explicit, like the crew
        /// sweep (about 20 s).</summary>
        [Test, Explicit("A tuning report, about 20 s: run it by name")]
        public void Report_QuotaCurveSweep()
        {
            Debug.Log("[AGENT] balance sweep | Q1 | growth | Q2/Q3/Q4 (three) | Q1 one botch, worst | Q2 chapel | Q3 chapel | Q3 foundry | Q4 foundry | Q5 foundry |");
            foreach (int first in new[] { 1000, 1100, 1200 })
            {
                foreach (float growth in new[] { 1.5f, 1.6f, 1.7f, 1.75f, 1.8f })
                {
                    GameConfig copy = Object.Instantiate(config);
                    try
                    {
                        copy.EditorSetupContract(first, growth, config.QuotaStep, config.DivesPerCycle, config.CrewQuotaMultipliers.ToArray(),
                            config.BrokerRate, config.CompanyRate, config.OvertimeRate);
                        double worstBotch = 1.0;
                        for (int dive = 1; dive <= copy.DivesPerCycle; dive++)
                        {
                            int botched = dive;
                            worstBotch = Math.Min(worstBotch, Simulate(copy, "", 3, diver, Plan.ChapelOnly, (c, d) => c == 1 && d == botched).MetRate(1));
                        }

                        Batch chapelOnly = Simulate(copy, "", 3, diver, Plan.ChapelOnly, NoBotches);
                        Batch withFoundry = Simulate(copy, "", 3, diver, Plan.Foundry, NoBotches);
                        Debug.Log($"[AGENT] balance sweep | {first} | {growth:0.00} | {Contract.Quota(copy, 2, diver, 3)}/{Contract.Quota(copy, 3, diver, 3)}/{Contract.Quota(copy, 4, diver, 3)} | " +
                                  $"{worstBotch:P0} | {chapelOnly.MetRate(2):P0} | {chapelOnly.MetRate(3):P0} | {withFoundry.MetRate(3):P0} | {withFoundry.MetRate(4):P0} | {withFoundry.MetRate(5):P0} |");
                    }
                    finally
                    {
                        Object.DestroyImmediate(copy);
                    }
                }
            }
        }
    }
}
