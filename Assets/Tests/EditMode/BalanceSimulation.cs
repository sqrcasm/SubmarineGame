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
    /// The economy balance check (GameplayLoop §8), from milestone 1. Crews run through quota cycles on the real tuning
    /// data in Assets/Data (fuel price and burn, repairs, scrap values, the contract, the upgrades) with the real rules
    /// (EconomyService, Contract, FuelModel, SubmarineStats). Since milestone 2 the chapel's hauls are the real ruin: its
    /// spawn table rolled over its loot points as the server rolls it (RuinLoot), carried home in trips timed from the
    /// chapel bot's run (lead-boot pace, the airlock's cycle, the weight carried) within the air banks' time on site
    /// (milestone 3: AirModel, for the divers each crew sends). The foundry
    /// has no ruin yet, so it is the same dive at its value band. Seeded: every run prints the same numbers, as
    /// "[AGENT] balance" lines. The asserts are §8's two targets plus §3's "the chapel alone carries the first two quotas".
    /// </summary>
    public class BalanceSimulation
    {
        // ---- The haul model (milestone 2): the chapel's real table on its real points, carried in timed trips.
        /// <summary>The chapel's loot points by depth tier (ChapelBuilder: 6 at the porch and the nave's west end; 9 in the
        /// nave's east end, the cloister and the garth; 8 in the chancel, the vestry and the passage, one of them the heavy
        /// point by the lectern; 6 in the crypt).</summary>
        private static readonly int[] ChapelPointsPerTier = { 6, 9, 8, 6 };
        /// <summary>Walking metres from the outer hatch to a piece of each tier, along the chapel bot's routes (the quay and
        /// the path are 21 m; then the nave, the chancel steps, the crypt stair).</summary>
        private static readonly float[] HatchToTier = { 25f, 40f, 49f, 56f };
        /// <summary>Lead-boot pace with empty hands, m/s, as the chapel bot measured it (walk 1.08 x 0.574).</summary>
        private const float BootPace = 0.61f;
        /// <summary>Each trip's fixed cost, seconds, from the chapel bot's run: lock out (shut the inner door, flood 12 s,
        /// open the hatch), lock in (shut it, drain 10 s, open the door), the walk between the airlock and the hold, stowing.</summary>
        private const float TripOverheadSeconds = 45f;
        /// <summary>Each piece beyond the first on a trip: the metres between loot points, and the reach to pick it up.</summary>
        private const float PerExtraPieceMetres = 6f, PickUpSeconds = 3f;
        /// <summary>§8: foundry hauls "about 2-2.5x the chapel's", modelled as a value band on the same dive.</summary>
        private const double FoundryValueBand = 2.25;
        /// <summary>Divers out by crew size (GameplayLoop §5: solo dives alone, a pair sends one with a tender, three send
        /// two, four send three), each with the same time on site. Co-op hauls are measured in milestone 6.</summary>
        private static readonly int[] DiversOut = { 1, 1, 2, 3 };
        /// <summary>Milestone 3: the time on site is the air banks' (AirModel, D-123), from full banks until the recall horn,
        /// for the divers the crew sends. Divers on the chapel's quay and in its rooms are about 101 m down (the terrace at
        /// y -61); the foundry is the map's 260 m. (Milestone 2 stood in for air with 12 minutes for every crew.)</summary>
        private const float ChapelDepth = 101f;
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
            private readonly List<LootDrop> drops = new List<LootDrop>();
            private readonly UpgradeDefinition tanks, economizer;
            private readonly int size;
            private readonly System.Random rng;
            public readonly ExpeditionState State;
            public readonly EconomyService Economy;
            public int Botches;
            /// <summary>Milestone 4, pass 1 (P1-6): at the chapel, once the Congregation wakes, this share of the divers' time
            /// goes to holding figures (glancing back, waiting on a flare) instead of salvage...</summary>
            public float CongregationTax;
            /// <summary>...and each diver out is taken with this chance, at a random moment after the wake. A crew whose every
            /// diver out is taken is towed home (D-146); what was stowed before stays in the hold (the forfeit is milestone 7's).</summary>
            public float TakeChance;
            public int Takes, CrewTows;
            private readonly DifficultyDefinition difficulty;

            public Crew(GameConfig cfg, int size, DifficultyDefinition difficulty, int seed)
            {
                this.cfg = cfg;
                this.size = size;
                rng = new System.Random(seed);
                this.difficulty = difficulty;
                chapel = cfg.FindMap("map_chapel");
                foundry = cfg.FindMap("map_foundry");
                tanks = cfg.FindUpgrade("upg_tanks");
                economizer = cfg.FindUpgrade("upg_economizer");
                State = ExpeditionState.CreateNew(cfg, size);
                Economy = new EconomyService(cfg, State);
                Assert.IsTrue(Economy.SetDifficulty(difficulty).Success);
            }

            public MapDefinition Chapel => chapel;
            public MapDefinition Foundry => foundry;

            /// <summary>The divers this crew sends out (GameplayLoop §5).</summary>
            public int Divers => DiversOut[Math.Clamp(size - 1, 0, DiversOut.Length - 1)];

            private static float DepthOf(MapDefinition map) => map.Id == "map_chapel" ? ChapelDepth : map.MaxDepthMeters;

            /// <summary>Seconds on site from full banks until the recall horn, for this crew's divers (milestone 3).</summary>
            public float SiteSeconds(MapDefinition map, in SubmarineStats stats) =>
                AirModel.MinutesOnSite(cfg, stats, stats.airCapacity, stats.airCapacity, map.DistanceMeters, DepthOf(map), Divers) * 60f;

            /// <summary>What a dive leaves in the banks: the crew heads home at the horn, and the boat breathes the reserve
            /// down on the way.</summary>
            public float AirHome(MapDefinition map, in SubmarineStats stats) =>
                Mathf.Max(0f, AirModel.Reserve(cfg, stats.airCapacity) - AirModel.BoatDraw(cfg, true) * AirModel.CruiseSeconds(stats, map.DistanceMeters) / 60f);

            public float TripFuel(MapDefinition map, in SubmarineStats stats)
            {
                return FuelModel.RoundTrip(cfg.SubmarineStats, stats, map.DistanceMeters) + FuelModel.BurnRate(cfg.SubmarineStats, stats, 0f, 0f) * SiteSeconds(map, stats);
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

            /// <summary>Cubic metres of air bought over the run (milestone 3), for the report.</summary>
            public float AirSpent;

            /// <summary>Hauls brought home, in pieces and full-price value, for the report.</summary>
            public readonly List<(int pieces, int value, int rolled, int ruinValue, bool heavy)> Hauls = new List<(int, int, int, int, bool)>();

            /// <param name="seconds">Time on site in the chapel's terms: the foundry dive is the chapel dive at its value band,
            /// so a short stay there is the same share of the chapel's time.</param>
            private void Haul(MapDefinition map, float seconds)
            {
                // The chapel as the server rolls it at the launch; the foundry the same dive (the chapel's ruin and time on
                // site) at its value band, as §8's "2-2.5x the chapel's haul" until the foundry has a ruin (milestone 8).
                RuinLoot.Roll(chapel, ChapelPoints, rng, drops);
                double band = map == foundry ? FoundryValueBand : 1.0;
                List<LootDrop> taken = PlanTrips(cfg, drops, Divers, seconds);
                int value = 0;
                foreach (LootDrop d in taken)
                {
                    int v = (int)Math.Round(d.Value * band);
                    value += v;
                    State.cargoHold.Add(new ScrapRecord(d.Item.Id, v));
                }

                Hauls.Add((taken.Count, value, drops.Count, (int)Math.Round(drops.Sum(d => d.Value) * band), taken.Any(d => d.Item.TwoHanded)));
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

                // Milestone 3: the banks charged full at pump No. 2, as the checklist asks (fuel first: it is the trip).
                float air = Economy.CurrentStats.airCapacity - State.subAir;
                if (air > 0.5f)
                {
                    RaiseCash(Economy.QuoteAir(air));
                    Economy.BuyAir(air);
                    AirSpent += air;
                }

                Assert.IsTrue(Economy.BeginDive().Success, "launch");
                // The crew heads home at the recall horn: the banks come back at the reserve less the trip home.
                State.subAir = Mathf.Min(State.subAir, AirHome(map, Economy.CurrentStats));
                // Milestone 3: a crew short of fuel for the whole air time stays as long as the tank allows (idling on site),
                // rather than not going. Short of the round trip and two minutes on site, it is a botched dive: dry at sea,
                // towed home. (Buying fuel for every minute of air left a broke crew one short dive from botching the next:
                // a $6 shortfall on a longer stay botched every later dive of the cycle.)
                SubmarineStats now = Economy.CurrentStats;
                float roundTrip = FuelModel.RoundTrip(cfg.SubmarineStats, now, map.DistanceMeters);
                float idle = Mathf.Max(1e-4f, FuelModel.BurnRate(cfg.SubmarineStats, now, 0f, 0f));
                float stay = Mathf.Min(SiteSeconds(map, now), (State.subFuel - roundTrip) / idle);
                if (botched || stay < 120f)
                {
                    Botches++;
                    State.subFuel = 0f;
                    State.subHull = Mathf.Max(1f, State.subHull - BotchedDamage);
                    Economy.ChargeTow();
                }
                else
                {
                    State.subFuel = Mathf.Max(0f, State.subFuel - roundTrip - idle * stay);
                    State.subHull = Mathf.Max(1f, State.subHull - (map == foundry ? FoundryDamage : ChapelDamage));
                    float salvage = map == chapel ? CongregationTime(stay) : stay;
                    Haul(map, salvage * SiteSeconds(chapel, now) / Mathf.Max(1f, SiteSeconds(map, now)));
                }

                Assert.IsTrue(Economy.EndDive().Success, "home");
                // Patch with cash on hand; sell for repairs only below 40 % hull.
                if (State.subHull < Economy.CurrentStats.maxHull * 0.4f) RaiseCash(Economy.QuoteRepair());
                Economy.RepairHull();
            }

            /// <summary>The divers' mean salvage time at the chapel with the Congregation (pass 1, P1-6): all of it until the
            /// figures wake (GameplayLoop §6.2's time on site to Uneasy), the taxed rest after, cut short for a diver taken.</summary>
            private float CongregationTime(float stay)
            {
                if (CongregationTax <= 0f && TakeChance <= 0f) return stay;
                float wake = 60f * CongregationRules.WakeMinutes(cfg.StirUneasy, cfg.StirPerMinute, chapel.ThreatLevel, difficulty.MonsterAggression);
                if (stay <= wake) return stay;
                float after = (stay - wake) * (1f - CongregationTax);
                float total = 0f;
                int taken = 0;
                for (int k = 0; k < Divers; k++)
                {
                    float mine = after;
                    if (rng.NextDouble() < TakeChance)
                    {
                        mine = (float)rng.NextDouble() * after;
                        taken++;
                    }

                    total += wake + mine;
                }

                Takes += taken;
                if (taken == Divers)
                {
                    CrewTows++;
                    Economy.ChargeTow();
                }

                return total / Divers;
            }

            /// <summary>Audit day: the hold goes at the Company rate, then the audit.</summary>
            public AuditResult Audit()
            {
                Economy.SellScrap(new List<ScrapRecord>(State.cargoHold));
                State.cargoHold.Clear();
                return Economy.CloseAudit(size);
            }
        }

        /// <summary>The chapel's loot points (tiers and the one heavy point), as ChapelBuilder lays them out.</summary>
        private static readonly List<LootPoint> ChapelPoints = Enumerable.Range(0, ChapelPointsPerTier.Length)
            .SelectMany(t => Enumerable.Range(0, ChapelPointsPerTier[t]).Select(i => new LootPoint(t, t == 2 && i == 0))).ToList();

        /// <summary>
        /// The divers' trips through a rolled ruin within the time on site (the air banks', milestone 3). The
        /// diver with the earliest clock goes next, on the trip with the best value per second that still ends in time:
        /// a heavy piece alone, or up to a hand's worth of the most valuable light pieces no deeper than some tier.
        /// </summary>
        private static List<LootDrop> PlanTrips(GameConfig cfg, List<LootDrop> drops, int divers, float seconds)
        {
            var left = new List<LootDrop>(drops);
            var taken = new List<LootDrop>();
            var clock = new float[divers];
            while (left.Count > 0)
            {
                int who = 0;
                for (int i = 1; i < divers; i++) if (clock[i] < clock[who]) who = i;
                (List<LootDrop> trip, float time) = BestTrip(cfg, left, seconds - clock[who]);
                if (trip == null) break;
                clock[who] += time;
                foreach (LootDrop d in trip)
                {
                    left.Remove(d);
                    taken.Add(d);
                }
            }

            return taken;
        }

        private static (List<LootDrop> trip, float seconds) BestTrip(GameConfig cfg, List<LootDrop> left, float budget)
        {
            List<LootDrop> best = null;
            float bestTime = 0f;
            double bestRate = 0.0;

            void Consider(List<LootDrop> trip)
            {
                while (trip.Count > 0)
                {
                    float t = TripSeconds(cfg, trip);
                    if (t <= budget)
                    {
                        double rate = trip.Sum(d => d.Value) / (double)t;
                        if (rate > bestRate)
                        {
                            best = trip;
                            bestTime = t;
                            bestRate = rate;
                        }

                        return;
                    }

                    trip = trip.Take(trip.Count - 1).ToList();   // fewer pieces to make the time left
                }
            }

            foreach (LootDrop heavy in left.Where(d => d.Item.TwoHanded)) Consider(new List<LootDrop> { heavy });
            for (int tier = 0; tier < ChapelPointsPerTier.Length; tier++)
            {
                int deepest = tier;
                Consider(left.Where(d => !d.Item.TwoHanded && ChapelPoints[d.Point].Tier <= deepest).OrderByDescending(d => d.Value).Take(cfg.CarrySlots).ToList());
            }

            return (best, bestTime);
        }

        /// <summary>One trip: out empty to its farthest piece, picking the rest up on the way, and back slowed by the whole
        /// load, plus the airlock's cycle and the hold.</summary>
        private static float TripSeconds(GameConfig cfg, IReadOnlyList<LootDrop> trip)
        {
            float far = trip.Max(d => HatchToTier[ChapelPoints[d.Point].Tier]);
            float kg = trip.Sum(d => d.Item.WeightKg);
            float loaded = BootPace * CarryModel.SpeedFactor(cfg, kg);
            return TripOverheadSeconds + far / BootPace + (trip.Count - 1) * (PerExtraPieceMetres / BootPace + PickUpSeconds) + trip.Count * PickUpSeconds +
                   far / loaded;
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
            public readonly List<(int pieces, int value, int rolled, int ruinValue, bool heavy)> ChapelHauls = new List<(int, int, int, int, bool)>();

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
        private static Batch Simulate(GameConfig cfg, string label, int size, DifficultyDefinition difficulty, Plan plan, Func<int, int, bool> botch,
            float congregationTax = 0f, float takeChance = 0f)
        {
            var batch = new Batch { Label = label };
            for (int run = 0; run < Runs; run++)
            {
                var crew = new Crew(cfg, size, difficulty, 1000 + run) { CongregationTax = congregationTax, TakeChance = takeChance };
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
                if (plan == Plan.ChapelOnly) batch.ChapelHauls.AddRange(crew.Hauls);
            }

            return batch;
        }

        private static void Row(Batch b)
        {
            Debug.Log($"[AGENT] balance | {b.Label} | {b.MetRate(1):P0} | {b.MetRate(2):P0} | {b.MetRate(3):P0} | {b.MetRate(4):P0} | {b.MetRate(5):P0} | " +
                      $"{b.MeanCyclesPassed:0.00} | {b.Median(1, r => r.Sold)}/{b.Median(1, r => r.Quota)} | {b.Median(3, r => r.Sold)}/{b.Median(3, r => r.Quota)} | {b.FoundryBy(3):P0} |");
        }

        // ------------------------------------------------------------------ the report and the targets

        /// <summary>The chapel's hauls by crew size against §8's "a good chapel dive grosses about $800-1,000 at full price,
        /// 12-15 pieces plus the odd idol" (the intended crew), on the real ruin and the timed trips.</summary>
        [Test]
        public void Report_ChapelHauls()
        {
            var probe = new Crew(config, 1, diver, 0);
            MapDefinition chapel = probe.Chapel;
            Debug.Log($"[AGENT] balance chapel ruin: {ChapelPoints.Count} points (tiers {string.Join("/", ChapelPointsPerTier)}), {chapel.LootCount.x}-{chapel.LootCount.y} pieces, " +
                      $"value band x{chapel.ValueBand.x:0.00}-{chapel.ValueBand.y:0.00}, guaranteed {string.Join(", ", chapel.GuaranteedLoot.Select(i => i.Id))}; " +
                      $"trips: pace {BootPace} m/s, overhead {TripOverheadSeconds} s, hatch to tier {string.Join("/", HatchToTier)} m; time on site from the air banks (milestone 3)");
            Debug.Log("[AGENT] balance | Crew (divers out) | min on site (air) | pieces home of rolled (mean) | haul at full price: mean, p10, p90 | share of the ruin | the eagle home |");
            for (int size = 1; size <= 4; size++)
            {
                var crew = new Crew(config, size, diver, 0);
                float minutes = crew.SiteSeconds(crew.Chapel, crew.Economy.CurrentStats) / 60f;
                Batch b = Simulate(config, "", size, diver, Plan.ChapelOnly, NoBotches);
                var h = b.ChapelHauls;
                List<int> values = h.Select(x => x.value).OrderBy(x => x).ToList();
                Debug.Log($"[AGENT] balance | {size} ({DiversOut[size - 1]}) | {minutes:0.0} | {h.Average(x => x.pieces):0.0} of {h.Average(x => x.rolled):0.0} | " +
                          $"${values.Average():0}, ${values[values.Count / 10]}, ${values[values.Count * 9 / 10]} | {h.Sum(x => x.value) / (double)h.Sum(x => x.ruinValue):P0} | " +
                          $"{h.Count(x => x.heavy) / (double)h.Count:P0} |");
            }
        }

        [Test]
        public void Report_TheEconomyOverSixCycles()
        {
            string quotas = string.Join("  ", Enumerable.Range(1, MaxCycles).Select(c =>
                $"Q{c} {Contract.Quota(config, c, diver, 1)}/{Contract.Quota(config, c, diver, 2)}/{Contract.Quota(config, c, diver, 3)}"));
            var probe = new Crew(config, 3, diver, 0);
            Debug.Log($"[AGENT] balance quotas (solo/two/three, Diver): {quotas}");
            SubmarineStats s3 = probe.Economy.CurrentStats;
            Debug.Log($"[AGENT] balance trip fuel with {probe.SiteSeconds(probe.Chapel, s3) / 60f:0.0}/{probe.SiteSeconds(probe.Foundry, s3) / 60f:0.0} min on site (air, three): chapel {probe.TripFuel(probe.Chapel):0} L " +
                      $"(${probe.Economy.QuoteFuel(probe.TripFuel(probe.Chapel))}), foundry {probe.TripFuel(probe.Foundry):0} L (${probe.Economy.QuoteFuel(probe.TripFuel(probe.Foundry))}); " +
                      $"tank {probe.Economy.CurrentStats.fuelCapacity:0} L; start ${probe.State.money} and {probe.State.subFuel:0} L");
            float airUsed = s3.airCapacity - probe.AirHome(probe.Chapel, s3);
            Debug.Log($"[AGENT] balance air: a chapel dive uses {airUsed:0} m3 of the {s3.airCapacity:0} (home at the reserve less the trip), " +
                      $"recharged for ${probe.Economy.QuoteAir(airUsed)}; the foundry {s3.airCapacity - probe.AirHome(probe.Foundry, s3):0} m3");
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

        /// <summary>§6.1's air targets on the tuned data (milestone 3, D-123): full banks give the intended crew (two out)
        /// about 12 minutes on site at the chapel and about 9 at the foundry, and a solo diver stays within about a minute
        /// of the intended crew (the bank isn't a solo diver's alone, or the solo haul would be the crew's).</summary>
        [Test]
        public void Target_Air_GivesTheIntendedCrewItsTimeOnSite()
        {
            var three = new Crew(config, 3, diver, 0);
            var solo = new Crew(config, 1, diver, 0);
            SubmarineStats s = three.Economy.CurrentStats;
            float chapel3 = three.SiteSeconds(three.Chapel, s) / 60f, foundry3 = three.SiteSeconds(three.Foundry, s) / 60f;
            float chapel1 = solo.SiteSeconds(solo.Chapel, s) / 60f, foundry1 = solo.SiteSeconds(solo.Foundry, s) / 60f;
            Debug.Log($"[AGENT] balance air: minutes on site, chapel/foundry: three {chapel3:0.0}/{foundry3:0.0}, solo {chapel1:0.0}/{foundry1:0.0}; " +
                      $"bank {s.airCapacity:0} m3, boat {config.AirBoatDraw} m3/min, diver {config.AirDiverDraw} m3/min x (1 + depth / {config.AirDepthScale} m)");
            Assert.That(chapel3, Is.InRange(11.5f, 12.5f), "about 12 minutes at the chapel");
            Assert.That(foundry3, Is.InRange(8.5f, 9.5f), "about 9 at the foundry");
            Assert.That(chapel1 - chapel3, Is.InRange(0f, 1.2f), "a solo diver within about a minute of the intended crew");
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

        /// <summary>
        /// Not a check (milestone 4, pass 1, P1-6): what the Congregation costs, for the owner. A share of the time after the
        /// figures wake (6.3 minutes into a chapel dive on Diver, §6.2) spent holding them instead of salvaging, and a chance
        /// per diver per chapel dive of being taken, swept against the targets. How skilled crews are decides where on the
        /// grid they sit; milestone 6's real sessions will say. Explicit.
        /// </summary>
        [Test, Explicit("A tuning report, a minute or two: run it by name"), Timeout(900000)]
        public void Report_CongregationCost()
        {
            var probe = new Crew(config, 3, diver, 0);
            float wake = CongregationRules.WakeMinutes(config.StirUneasy, config.StirPerMinute, probe.Chapel.ThreatLevel, diver.MonsterAggression);
            Debug.Log($"[AGENT] balance congregation: the figures wake {wake:0.0} min into a chapel dive (Diver); on site {probe.SiteSeconds(probe.Chapel, probe.Economy.CurrentStats) / 60f:0.0} min (three)");
            Debug.Log("[AGENT] balance | Crew, plan, tax after the wake, take chance per diver per dive | Q1 met | Q2 met | Q3 met | Q4 met | Q5 met | Cycles passed | Q1 sold/quota (median) | Q3 sold/quota (median) | Foundry by C3 |");
            foreach (int size in new[] { 1, 3 })
            {
                string who = size == 1 ? "solo" : "three";
                foreach ((float tax, float take) in new[] { (0f, 0f), (0.15f, 0f), (0.3f, 0f), (0.15f, 0.1f), (0.15f, 0.25f), (0.3f, 0.25f) })
                {
                    Row(Simulate(config, $"{who}, chapel only, {tax:P0}, {take:P0}", size, diver, Plan.ChapelOnly, NoBotches, tax, take));
                    Row(Simulate(config, $"{who}, foundry refit, {tax:P0}, {take:P0}", size, diver, Plan.Foundry, NoBotches, tax, take));
                }
            }
        }

        /// <summary>Not a check (milestone 3): the air model's shape, the solo and duo quota multipliers, and Air Flasks'
        /// extra capacity against the targets, on in-memory copies of the config and the hull's stats (the assets are never
        /// touched). The models: the first version (a 5 m3/min boat, divers 0.6 m3/min x (1 + depth / 155 m)) and the one
        /// built (real pressure: a 6 m3/min boat, divers 29 L/min x (1 + depth / 10 m)), both solved on §6.1's 12 and 9 minutes.
        /// Explicit.</summary>
        [Test, Explicit("A tuning report, a few minutes: run it by name"), Timeout(900000)]
        public void Report_AirModelAndCrewSweep()
        {
            var capacityField = typeof(SubmarineStatsDefinition).GetField("airCapacity", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var statsField = typeof(GameConfig).GetField("submarineStats", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(capacityField);
            Assert.IsNotNull(statsField);
            Debug.Log("[AGENT] balance air sweep | model | extra m3 | solo/two mult | crew | min on site chapel/foundry | haul | Q1 one botch, worst | Q2 chapel | Q3 chapel | Q3 foundry | Q4 foundry |");
            var models = new (string name, float boat, float diver, float scale)[] { ("first version", 5f, 0.6f, 155f), ("as built", config.AirBoatDraw, config.AirDiverDraw, config.AirDepthScale) };
            var rows = new (int model, float extra, float solo, float two, int size)[]
            {
                (0, 0f, 0.6f, 0.85f, 1), (0, 0f, 0.6f, 0.85f, 3),
                (1, 0f, 0.6f, 0.85f, 1), (1, 0f, 0.65f, 0.85f, 1), (1, 0f, 0.7f, 0.85f, 1), (1, 0f, 0.6f, 0.6f, 2), (1, 0f, 0.65f, 0.65f, 2), (1, 0f, 0.6f, 0.85f, 2), (1, 0f, 0.6f, 0.85f, 3),
                (1, 30f, 0.6f, 0.85f, 1), (1, 30f, 0.65f, 0.85f, 1), (1, 30f, 0.6f, 0.85f, 3), (1, 60f, 0.6f, 0.85f, 3),
            };
            foreach ((int m, float extra, float solo, float two, int size) in rows)
            {
                GameConfig copy = Object.Instantiate(config);
                SubmarineStatsDefinition hull = Object.Instantiate(config.SubmarineStats);
                try
                {
                    capacityField.SetValue(hull, config.SubmarineStats.AirCapacity + extra);
                    statsField.SetValue(copy, hull);
                    copy.EditorSetupAir(config.StartingAirFraction, config.AirPricePerCubicMetre, models[m].boat, models[m].diver, models[m].scale,
                        config.AirReserveFraction, config.RecallRepeatSeconds);
                    copy.EditorSetupContract(config.FirstQuota, config.QuotaGrowth, config.QuotaStep, config.DivesPerCycle, new[] { solo, two, 1f },
                        config.BrokerRate, config.CompanyRate, config.OvertimeRate);
                    double worstBotch = 1.0;
                    for (int dive = 1; dive <= copy.DivesPerCycle; dive++)
                    {
                        int botched = dive;
                        worstBotch = Math.Min(worstBotch, Simulate(copy, "", size, diver, Plan.ChapelOnly, (c, d) => c == 1 && d == botched).MetRate(1));
                    }

                    Batch chapelOnly = Simulate(copy, "", size, diver, Plan.ChapelOnly, NoBotches);
                    Batch withFoundry = Simulate(copy, "", size, diver, Plan.Foundry, NoBotches);
                    var probe = new Crew(copy, size, diver, 0);
                    SubmarineStats s = probe.Economy.CurrentStats;
                    Debug.Log($"[AGENT] balance air sweep | {models[m].name} | {extra:0} | {solo:0.00}/{two:0.00} | {size} | " +
                              $"{probe.SiteSeconds(probe.Chapel, s) / 60f:0.0}/{probe.SiteSeconds(probe.Foundry, s) / 60f:0.0} | ${chapelOnly.ChapelHauls.Average(h => h.value):0} | " +
                              $"{worstBotch:P0} | {chapelOnly.MetRate(2):P0} | {chapelOnly.MetRate(3):P0} | {withFoundry.MetRate(3):P0} | {withFoundry.MetRate(4):P0} |");
                }
                finally
                {
                    Object.DestroyImmediate(copy);
                    Object.DestroyImmediate(hull);
                }
            }
        }

        /// <summary>Not a check: every crew size against the targets for candidate curves and crew multipliers, on an
        /// in-memory copy of the config. Hauls by crew size come from the divers each sends out (<see cref="DiversOut"/>).
        /// Explicit (run it by name): it takes a while, and the suite shouldn't pay that on every run.</summary>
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

        /// <summary>Not a check: the chapel's value band against the targets, every crew size (milestone 2's tuning of
        /// the ruin). The band is set on the loaded map in memory and put back after; nothing is saved. Explicit.</summary>
        [Test, Explicit("A tuning report, about three minutes: run it by name"), Timeout(900000)]
        public void Report_ChapelValueBandSweep()
        {
            MapDefinition chapel = config.FindMap("map_chapel");
            Vector2 band0 = chapel.ValueBand;
            var table = chapel.Loot.ToList();
            var guaranteed = chapel.GuaranteedLoot.ToList();
            Debug.Log("[AGENT] balance band | chapel band | crew | haul mean (full price) | Q1 one botch, worst | Q2 chapel | Q3 chapel | Q3 foundry |");
            try
            {
                foreach (float mid in new[] { 0.7f, 0.75f, 0.8f, 0.85f, 0.9f, 1.05f })
                {
                    chapel.EditorSetupLoot(new Vector2(mid - 0.05f, mid + 0.05f), chapel.LootCount, table, guaranteed);
                    for (int size = 1; size <= 3; size++)
                    {
                        double worstBotch = 1.0;
                        for (int dive = 1; dive <= config.DivesPerCycle; dive++)
                        {
                            int botched = dive;
                            worstBotch = Math.Min(worstBotch, Simulate(config, "", size, diver, Plan.ChapelOnly, (c, d) => c == 1 && d == botched).MetRate(1));
                        }

                        Batch chapelOnly = Simulate(config, "", size, diver, Plan.ChapelOnly, NoBotches);
                        Batch withFoundry = Simulate(config, "", size, diver, Plan.Foundry, NoBotches);
                        Debug.Log($"[AGENT] balance band | x{mid - 0.05f:0.00}-{mid + 0.05f:0.00} | {size} | ${chapelOnly.ChapelHauls.Average(h => h.value):0} | {worstBotch:P0} | " +
                                  $"{chapelOnly.MetRate(2):P0} | {chapelOnly.MetRate(3):P0} | {withFoundry.MetRate(3):P0} |");
                    }
                }
            }
            finally
            {
                chapel.EditorSetupLoot(band0, chapel.LootCount, table, guaranteed);
            }
        }

        /// <summary>Not a check: the owner's two levers (§15, milestone 1's B-3) on the real hauls, on an in-memory copy
        /// of the config: the fuel price for every crew size, and the duo's quota multiplier. Explicit.</summary>
        [Test, Explicit("A tuning report, a few minutes: run it by name"), Timeout(900000)]
        public void Report_FuelPriceAndDuoSweep()
        {
            var priceField = typeof(GameConfig).GetField("fuelPricePerLiter", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Assert.IsNotNull(priceField);
            Debug.Log("[AGENT] balance levers | fuel $/L | duo mult | crew | fuel share of a chapel haul | Q1 one botch, worst | Q2 chapel | Q2 chapel, a botch every cycle | Q3 foundry | Q4 foundry |");
            foreach (float price in new[] { 1.25f, 1.5f, 2f })
            {
                foreach (float duo in new[] { 0.6f, 0.7f, 0.85f })
                {
                    GameConfig copy = Object.Instantiate(config);
                    try
                    {
                        priceField.SetValue(copy, price);
                        copy.EditorSetupContract(config.FirstQuota, config.QuotaGrowth, config.QuotaStep, config.DivesPerCycle,
                            new[] { config.CrewQuotaMultipliers[0], duo, config.CrewQuotaMultipliers[2] }, config.BrokerRate, config.CompanyRate, config.OvertimeRate);
                        for (int size = 1; size <= 3; size++)
                        {
                            if (size != 2 && duo != 0.85f) continue;   // the duo multiplier only moves a pair
                            double worstBotch = 1.0;
                            for (int dive = 1; dive <= copy.DivesPerCycle; dive++)
                            {
                                int botched = dive;
                                worstBotch = Math.Min(worstBotch, Simulate(copy, "", size, diver, Plan.ChapelOnly, (c, d) => c == 1 && d == botched).MetRate(1));
                            }

                            Batch chapelOnly = Simulate(copy, "", size, diver, Plan.ChapelOnly, NoBotches);
                            Batch botchy = Simulate(copy, "", size, diver, Plan.ChapelOnly, (c, d) => d == 2);
                            Batch withFoundry = Simulate(copy, "", size, diver, Plan.Foundry, NoBotches);
                            var probe = new Crew(copy, size, diver, 0);
                            double share = probe.Economy.QuoteFuel(probe.TripFuel(probe.Chapel)) / chapelOnly.ChapelHauls.Average(h => (double)h.value);
                            Debug.Log($"[AGENT] balance levers | {price:0.00} | {duo:0.00} | {size} | {share:P0} | {worstBotch:P0} | {chapelOnly.MetRate(2):P0} | " +
                                      $"{botchy.MetRate(2):P0} | {withFoundry.MetRate(3):P0} | {withFoundry.MetRate(4):P0} |");
                        }
                    }
                    finally
                    {
                        Object.DestroyImmediate(copy);
                    }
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
