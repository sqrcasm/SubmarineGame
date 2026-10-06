using NUnit.Framework;
using SubGame.Core;

namespace SubGame.Tests
{
    public class UpgradeAndFuelTests
    {
        private TestData data;
        private ExpeditionState state;
        private EconomyService economy;

        [SetUp]
        public void SetUp()
        {
            data = new TestData(startingMoney: 5000);
            state = ExpeditionState.CreateNew(data.Config);
            economy = new EconomyService(data.Config, state);
        }

        [TearDown]
        public void TearDown() => data.Destroy();

        [Test]
        public void HullUpgrade_TiersReplaceEachOtherAndRaiseMaxHull()
        {
            Assert.IsTrue(economy.BuyUpgrade(data.Hull).Success);
            Assert.AreEqual(125f, economy.CurrentStats.maxHull, 0.001f);
            Assert.AreEqual(125f, state.subHull, 0.001f, "New plating arrives undamaged.");

            Assert.IsTrue(economy.BuyUpgrade(data.Hull).Success);
            Assert.AreEqual(160f, economy.CurrentStats.maxHull, 0.001f, "Tier 2 replaces tier 1 (+60, not +85).");
            Assert.AreEqual(5000 - 300 - 700, state.money);
            Assert.AreEqual(TransactionStatus.MaxLevel, economy.BuyUpgrade(data.Hull).Status);
        }

        [Test]
        public void Upgrade_FailsWithoutFunds_AndChangesNothing()
        {
            state.money = 100;
            var result = economy.BuyUpgrade(data.Hull);
            Assert.AreEqual(TransactionStatus.InsufficientFunds, result.Status);
            Assert.AreEqual(0, state.GetUpgradeLevel("hull"));
            Assert.AreEqual(100, state.money);
        }

        [Test]
        public void Upgrade_CostScalesWithDifficulty()
        {
            economy.SetDifficulty(data.Hard);
            Assert.AreEqual(375, economy.QuoteUpgrade(data.Hull));
        }

        [Test]
        public void TankUpgrade_AddsEmptyCapacity()
        {
            float before = state.subFuel;
            Assert.IsTrue(economy.BuyUpgrade(data.Tanks).Success);
            Assert.AreEqual(data.Stats.FuelCapacity * 1.5f, economy.CurrentStats.fuelCapacity, 0.001f);
            Assert.AreEqual(before, state.subFuel, 0.001f);
            economy.BuyFuel(10000f);
            Assert.AreEqual(300f, state.subFuel, 0.001f);
        }

        [Test]
        public void EngineUpgrade_ImprovesThrustAndEfficiency()
        {
            var baseStats = economy.CurrentStats;
            float baseBurn = FuelModel.BurnRate(data.Stats, baseStats, 1f, 0f);
            economy.BuyUpgrade(data.Engine);
            var stats = economy.CurrentStats;
            Assert.AreEqual(baseStats.engineThrust * 1.2f, stats.engineThrust, 1f);
            Assert.AreEqual(baseBurn * 0.75f, FuelModel.BurnRate(data.Stats, stats, 1f, 0f), 0.0001f);
        }

        [Test]
        public void FuelBurn_ScalesWithThrottleAndBallast_AndNeverGoesNegative()
        {
            var stats = SubmarineStats.FromBase(data.Stats);
            float idle = FuelModel.BurnRate(data.Stats, stats, 0f, 0f);
            float full = FuelModel.BurnRate(data.Stats, stats, 1f, 0f);
            float reverse = FuelModel.BurnRate(data.Stats, stats, -1f, 0f);
            float pumping = FuelModel.BurnRate(data.Stats, stats, 0f, 1f);
            Assert.AreEqual(data.Stats.IdleBurnPerSecond, idle, 1e-6f);
            Assert.Greater(full, idle);
            Assert.AreEqual(full, reverse, 1e-6f, "Reverse thrust burns like forward thrust.");
            Assert.Greater(pumping, idle);

            Assert.AreEqual(0f, FuelModel.Consume(1f, full, 100f));
            Assert.AreEqual(10f - full * 2f, FuelModel.Consume(10f, full, 2f), 1e-5f);
            Assert.AreEqual(10f / full, FuelModel.Endurance(10f, full), 1e-4f);
        }

        [Test]
        public void ImpactDamage_SafeBelowThreshold_GrowsAboveIt_RespectsResistance()
        {
            Assert.AreEqual(0f, HullDamageModel.ImpactDamage(1.5f, 1.6f, 0f, 1f));
            float slow = HullDamageModel.ImpactDamage(3f, 1.6f, 0f, 1f);
            float fast = HullDamageModel.ImpactDamage(6f, 1.6f, 0f, 1f);
            Assert.Greater(slow, 0f);
            Assert.Greater(fast, slow * 3f, "Damage grows faster than linearly with speed.");
            Assert.AreEqual(fast * 0.5f, HullDamageModel.ImpactDamage(6f, 1.6f, 0.5f, 1f), 1e-4f);
            Assert.AreEqual(fast * 1.3f, HullDamageModel.ImpactDamage(6f, 1.6f, 0f, 1.3f), 1e-4f);
        }
    }

    public class SaveSystemTests
    {
        [Test]
        public void RoundTrip_PreservesEverything()
        {
            var data = new TestData();
            try
            {
                var state = ExpeditionState.CreateNew(data.Config);
                var economy = new EconomyService(data.Config, state);
                economy.BuySupply(data.Flare, 2);
                state.SetUpgradeLevel("hull", 1);
                state.cargoHold.Add(new ScrapRecord("scrap_gear", 52));

                var saves = new SaveSystem(new MemorySaveStorage());
                Assert.IsFalse(saves.HasSave());
                saves.Save(state);
                Assert.IsTrue(saves.TryLoad(out var loaded));
                Assert.AreEqual(state.money, loaded.money);
                Assert.AreEqual(state.subFuel, loaded.subFuel, 1e-5f);
                Assert.AreEqual(1, loaded.GetUpgradeLevel("hull"));
                Assert.AreEqual(2, loaded.GetStoreCount("supply_flare"));
                Assert.AreEqual(52, loaded.cargoHold[0].value);
            }
            finally
            {
                data.Destroy();
            }
        }

        [Test]
        public void CorruptSave_IsRejected()
        {
            var storage = new MemorySaveStorage();
            storage.Write(SaveSystem.DefaultSlot, "{ not json");
            Assert.IsFalse(new SaveSystem(storage).TryLoad(out _));
            Assert.AreEqual(LoadResult.Corrupt, new SaveSystem(storage).Load(out _));
        }

        [Test]
        public void UnreadableSave_IsSetAsideNotOverwritten()
        {
            // CR-16: a save from a newer build used to be replaced by a fresh expedition on the first write.
            var storage = new MemorySaveStorage();
            storage.Write(SaveSystem.DefaultSlot, "{\"version\": 999, \"money\": 12345}");
            var saves = new SaveSystem(storage);
            Assert.AreEqual(LoadResult.NewerVersion, saves.Load(out ExpeditionState state));
            Assert.IsNull(state);
            string backup = saves.SetAside();
            Assert.IsFalse(storage.Exists(SaveSystem.DefaultSlot));
            Assert.IsTrue(storage.Exists(backup));
            StringAssert.Contains("12345", storage.Read(backup));
        }

        [Test]
        public void FileStorage_FirstWriteAndOverwrite_LeaveOneCompleteFile()
        {
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SubGameSaveTest_" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var storage = new FileSaveStorage(dir);
                storage.Write("slot", "first");                    // no file yet: move into place
                storage.Write("slot", "second, longer contents");  // existing file: atomic replace
                Assert.IsTrue(storage.Exists("slot"));
                Assert.AreEqual("second, longer contents", storage.Read("slot"));
                Assert.AreEqual(1, System.IO.Directory.GetFiles(dir).Length, "temp or backup files were left behind");
            }
            finally
            {
                if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
            }
        }
    }

    public class WaterProfileTests
    {
        [Test]
        public void BandWeights_CrossfadeAndSumToOne()
        {
            var profile = UnityEngine.ScriptableObject.CreateInstance<WaterEnvironmentProfile>();
            var weights = new float[4];
            foreach (float depth in new[] { -5f, 0f, 9f, 18f, 40f, 70f, 125f, 180f, 400f })
            {
                profile.EvaluateBandWeights(depth, weights);
                float sum = weights[0] + weights[1] + weights[2] + weights[3];
                Assert.AreEqual(1f, sum, 1e-4f, $"weights at {depth} m");
            }

            profile.EvaluateBandWeights(18f, weights);
            Assert.AreEqual(1f, weights[1], 1e-4f);
            profile.EvaluateBandWeights(400f, weights);
            Assert.AreEqual(1f, weights[3], 1e-4f);
            UnityEngine.Object.DestroyImmediate(profile);
        }
    }
}
