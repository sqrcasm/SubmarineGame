using System.Collections.Generic;
using NUnit.Framework;
using SubGame.Core;

namespace SubGame.Tests
{
    public class EconomyTests
    {
        private TestData data;
        private ExpeditionState state;
        private EconomyService economy;

        [SetUp]
        public void SetUp()
        {
            data = new TestData();
            state = ExpeditionState.CreateNew(data.Config);
            economy = new EconomyService(data.Config, state);
        }

        [TearDown]
        public void TearDown() => data.Destroy();

        [Test]
        public void NewExpedition_StartsWithConfiguredMoneyFuelAndHull()
        {
            Assert.AreEqual(600, state.money);
            Assert.AreEqual(data.Stats.FuelCapacity * 0.5f, state.subFuel, 0.001f);
            Assert.AreEqual(data.Stats.MaxHull, state.subHull, 0.001f);
            Assert.AreEqual("normal", state.difficultyId);
            Assert.AreEqual("trench", state.selectedMapId);
        }

        [Test]
        public void BuyFuel_ChargesPerLiterAndFillsTank()
        {
            var result = economy.BuyFuel(10f);
            Assert.IsTrue(result.Success);
            Assert.AreEqual(-20, result.MoneyDelta);
            Assert.AreEqual(580, state.money);
            Assert.AreEqual(110f, state.subFuel, 0.001f);
        }

        [Test]
        public void BuyFuel_NeverOverfillsTank()
        {
            var result = economy.BuyFuel(10000f);
            Assert.IsTrue(result.Success);
            Assert.AreEqual(data.Stats.FuelCapacity, state.subFuel, 0.001f);
            Assert.AreEqual(600 - 200, state.money, "Only the missing 100 L is billed.");
            Assert.AreEqual(TransactionStatus.NothingToDo, economy.BuyFuel(1f).Status);
        }

        [Test]
        public void BuyFuel_PartialFillWhenMoneyRunsShort()
        {
            state.money = 30;
            var result = economy.BuyFuel(100f);
            Assert.IsTrue(result.Success);
            Assert.AreEqual(15f, result.Amount, 0.001f);
            Assert.AreEqual(0, state.money);
        }

        [Test]
        public void BuyFuel_SplitFillsCostTheSameAsOne()
        {
            // CR-24: each sale used to round up on its own, so four small top-ups cost more than one fill.
            int before = state.money;
            for (int i = 0; i < 4; i++) Assert.IsTrue(economy.BuyFuel(0.75f).Success);
            Assert.AreEqual(6, before - state.money, "3 L at 2 per litre");
            Assert.AreEqual(economy.QuoteFuel(1f), 2, "the quote matches what the pump charges");
        }

        [Test]
        public void PatchKit_UsedOnceBelowThreshold()
        {
            // CR-22: supplies used to do nothing once bought.
            state.AddStores(PatchKit.ItemId, 1);
            state.subHull = 100f * 0.5f;
            Assert.AreEqual(50f, PatchKit.Apply(state, 100f), 1e-4f, "above the threshold the kit stays in the stores");
            state.subHull = 20f;
            Assert.AreEqual(45f, PatchKit.Apply(state, 100f), 1e-4f);
            Assert.AreEqual(0, state.GetStoreCount(PatchKit.ItemId));
            state.subHull = 10f;
            Assert.AreEqual(10f, PatchKit.Apply(state, 100f), 1e-4f, "no kit left");
        }

        [Test]
        public void BuyFuel_FailsWhenBroke()
        {
            state.money = 0;
            Assert.AreEqual(TransactionStatus.InsufficientFunds, economy.BuyFuel(10f).Status);
        }

        [Test]
        public void Difficulty_ScalesFuelCostAndScrapValue()
        {
            Assert.IsTrue(economy.SetDifficulty(data.Hard).Success);
            Assert.AreEqual(30, economy.QuoteFuel(10f));
            var scrap = new List<ScrapRecord> { new ScrapRecord("scrap_gear", 100), new ScrapRecord("scrap_gear", 50) };
            // Marta's 65 % stacks with Hard's x0.5 per piece: 32.5 rounds up to 33, 16.25 down to 16. (Before the
            // quota cycle every day paid the full x0.5: 75.)
            Assert.AreEqual(49, economy.QuoteScrap(scrap));
            state.auditDay = true;
            Assert.AreEqual(75, economy.QuoteScrap(scrap), "the Company rate (100 %) stacks with the difficulty the same way");
        }

        [Test]
        public void Difficulty_LockedAfterLaunch()
        {
            state.expeditionStarted = true;
            Assert.AreEqual(TransactionStatus.Locked, economy.SetDifficulty(data.Hard).Status);
            Assert.AreEqual("normal", state.difficultyId);
        }

        [Test]
        public void SellScrap_AddsMoneyAndTracksEarnings()
        {
            var scrap = new List<ScrapRecord> { new ScrapRecord("scrap_gear", 45), new ScrapRecord("scrap_gear", 55) };
            var result = economy.SellScrap(scrap);
            Assert.IsTrue(result.Success);
            // Off audit day Marta pays 65 % per piece: 29.25 -> 29 and 35.75 -> 36. (Before the quota cycle: 100.)
            Assert.AreEqual(65, result.MoneyDelta);
            Assert.AreEqual(665, state.money);
            Assert.AreEqual(65, state.totalEarned);
            Assert.AreEqual(65, state.soldThisCycle, "the sale counts toward the quota at the price paid");
            Assert.AreEqual(TransactionStatus.NothingToDo, economy.SellScrap(new List<ScrapRecord>()).Status);
        }

        [Test]
        public void BuySupply_AddsToShipStores()
        {
            var result = economy.BuySupply(data.Flare, 3);
            Assert.IsTrue(result.Success);
            Assert.AreEqual(600 - 105, state.money);
            Assert.AreEqual(3, state.GetStoreCount("supply_flare"));
            Assert.AreEqual(TransactionStatus.Invalid, economy.BuySupply(data.Gear).Status, "Scrap can't be bought.");
        }

        [Test]
        public void Repair_BillsMissingHullOnly()
        {
            state.subHull = 70f;
            Assert.AreEqual(120, economy.QuoteRepair());
            var result = economy.RepairHull();
            Assert.IsTrue(result.Success);
            Assert.AreEqual(100f, state.subHull, 0.001f);
            Assert.AreEqual(480, state.money);
            Assert.AreEqual(TransactionStatus.NothingToDo, economy.RepairHull().Status);
        }

        [Test]
        public void SelectMap_RejectsLockedDestinations()
        {
            Assert.AreEqual(TransactionStatus.Locked, economy.SelectMap(data.Locked).Status);
            Assert.AreEqual("trench", state.selectedMapId);
        }
    }
}
