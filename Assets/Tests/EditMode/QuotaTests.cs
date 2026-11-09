using System.Collections.Generic;
using NUnit.Framework;
using SubGame.Core;
using UnityEngine;

namespace SubGame.Tests
{
    /// <summary>
    /// The contract (GameplayLoop §3, milestone 1): the quota math and its multipliers, Marta's cut and the Company rate,
    /// the dive counter, the audit (met, exact, missed), overtime, the firing reset and the save migration.
    /// </summary>
    public class QuotaTests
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

        private static List<ScrapRecord> Scrap(params int[] values)
        {
            var list = new List<ScrapRecord>();
            foreach (int v in values) list.Add(new ScrapRecord("scrap_gear", v));
            return list;
        }

        /// <summary>Launch and come home (docked or towed: both end the dive the same way).</summary>
        private void Dive()
        {
            Assert.IsTrue(economy.BeginDive().Success, "launch");
            Assert.IsTrue(economy.EndDive().Success, "home");
        }

        // ------------------------------------------------------------------ quota math

        [Test]
        public void BaseQuota_StartsAtTheFirstQuota_ThenGrowsByHalfRoundedToFifty()
        {
            int[] expected = { 1000, 1500, 2250, 3400, 5100, 7650 };   // 3,375 rounds up to 3,400 (GameplayLoop §8)
            for (int cycle = 1; cycle <= expected.Length; cycle++)
                Assert.AreEqual(expected[cycle - 1], Contract.BaseQuota(data.Config, cycle), $"cycle {cycle}");
        }

        [Test]
        public void Quota_AppliesTheCrewSizeMultiplier()
        {
            Assert.AreEqual(600, Contract.Quota(data.Config, 1, data.Normal, 1), "solo x0.6");
            Assert.AreEqual(850, Contract.Quota(data.Config, 1, data.Normal, 2), "two x0.85");
            Assert.AreEqual(1000, Contract.Quota(data.Config, 1, data.Normal, 3), "three x1");
            Assert.AreEqual(1000, Contract.Quota(data.Config, 1, data.Normal, 4), "four: the last multiplier covers larger crews");
            Assert.AreEqual(600, Contract.Quota(data.Config, 1, data.Normal, 0), "no crew counts as solo");
        }

        [Test]
        public void Quota_AppliesTheDifficultyMultiplier_AndRoundsToTheStep()
        {
            Assert.AreEqual(1250, Contract.Quota(data.Config, 1, data.Hard, 3), "Hard x1.25");
            Assert.AreEqual(750, Contract.Quota(data.Config, 1, data.Hard, 1), "Hard and solo: 1,000 x 1.25 x 0.6");
            // 1,500 x 0.85 = 1,275, exactly between 1,250 and 1,300: halves round up, whatever the float noise in 0.85.
            Assert.AreEqual(1300, Contract.Quota(data.Config, 2, data.Normal, 2));
            Assert.AreEqual(1350, Contract.Quota(data.Config, 3, data.Normal, 1), "2,250 x 0.6");
        }

        [Test]
        public void EveryTerm_ComesFromTheData()
        {
            data.Config.EditorSetupContract(410, 2f, 25, 4, new[] { 0.5f }, 0.5f, 1.2f, 0.1f);
            Assert.AreEqual(200, Contract.Quota(data.Config, 1, data.Normal, 3), "410 x 0.5 = 205, to the nearest 25; one multiplier for every crew");
            Assert.AreEqual(825, Contract.Quota(data.Config, 3, data.Normal, 1), "410, 825 (820 to the step), 1,650; x 0.5");
            Assert.AreEqual(250, Contract.Quota(data.Config, 1, data.Hard, 1), "410 x 1.25 x 0.5 = 256.25, to the nearest 25");
            Assert.AreEqual(200, Contract.Quota(data.Config, 1, null, 1), "no difficulty counts as x1");
            var fresh = ExpeditionState.CreateNew(data.Config);
            Assert.AreEqual(4, fresh.divesLeft, "dives per cycle");
            var terms = new EconomyService(data.Config, fresh);
            Assert.AreEqual(50, terms.PriceOf(100, terms.SaleRate), "the broker's rate");
            fresh.auditDay = true;
            Assert.AreEqual(120, terms.PriceOf(100, terms.SaleRate), "the Company's rate");
            Assert.AreEqual(10, Contract.Overtime(data.Config, 200, 300), "the overtime rate");
        }

        [Test]
        public void Overtime_IsTheRateOnTheOvershoot_HalvesRoundUp()
        {
            Assert.AreEqual(0, Contract.Overtime(data.Config, 1000, 900), "short: nothing");
            Assert.AreEqual(0, Contract.Overtime(data.Config, 1000, 1000), "exact: nothing over");
            Assert.AreEqual(3, Contract.Overtime(data.Config, 1000, 1013), "20 % of 13 = 2.6");
            Assert.AreEqual(1, Contract.Overtime(data.Config, 1000, 1005), "20 % of 5 = 1");
            Assert.AreEqual(100, Contract.Overtime(data.Config, 1000, 1500));
        }

        // ------------------------------------------------------------------ the cycle

        [Test]
        public void NewExpedition_OpensCycleOne_WithThreeDivesAndNothingSold()
        {
            Assert.AreEqual(1, state.cycle);
            Assert.AreEqual(600, state.quotaTarget, "a new ledger is sized for the host alone until the crew joins");
            Assert.AreEqual(1, state.quotaCrew);
            Assert.AreEqual(3, state.divesLeft);
            Assert.AreEqual(0, state.soldThisCycle);
            Assert.IsFalse(state.auditDay);
            Assert.IsFalse(state.quotaFixed);
        }

        [Test]
        public void Quota_FollowsTheCrewUntilTheFirstLaunch_ThenIsFixed()
        {
            Assert.IsTrue(economy.SetCrew(3), "a crew joins at the station");
            Assert.AreEqual(1000, state.quotaTarget);
            Assert.IsFalse(economy.SetCrew(3), "same crew: no change");
            Assert.IsTrue(economy.BeginDive().Success);
            Assert.IsTrue(state.quotaFixed, "the first launch signs the quota");
            Assert.IsFalse(economy.SetCrew(1), "someone leaves mid-cycle");
            Assert.AreEqual(1000, state.quotaTarget, "the quota stays as signed");
            Assert.IsTrue(economy.EndDive().Success);
            Assert.IsFalse(economy.SetCrew(4));
            Assert.AreEqual(1000, state.quotaTarget);
        }

        [Test]
        public void Difficulty_ResizesTheQuota_ThenIsSetForTheContract()
        {
            Assert.IsTrue(economy.SetDifficulty(data.Hard).Success);
            Assert.AreEqual(750, state.quotaTarget, "solo on Hard");
            Assert.IsTrue(economy.SetDifficulty(data.Normal).Success);
            Assert.AreEqual(600, state.quotaTarget);
            Dive();
            // Pass 1, C-2: CR-17 let it change between dives, so a crew could sign on one difficulty and sell under another.
            TransactionResult change = economy.SetDifficulty(data.Hard);
            Assert.AreEqual(TransactionStatus.Locked, change.Status, "docked between dives the contract's difficulty stays");
            StringAssert.Contains("contract", change.Message);
            Assert.AreEqual("normal", state.difficultyId);
            Dive();
            Dive();
            Assert.AreEqual(TransactionStatus.Locked, economy.SetDifficulty(data.Hard).Status, "on audit day too");
            economy.SellScrap(Scrap(1000));
            Assert.IsTrue(economy.CloseAudit(1).Met);
            Assert.IsTrue(economy.SetDifficulty(data.Hard).Success, "the next contract opens with the difficulty free again");
            Assert.AreEqual(Contract.Quota(data.Config, 2, data.Hard, 1), state.quotaTarget, "and the new quota follows it");
        }

        [Test]
        public void Difficulty_IsFixedByTheFirstMoneyMoved_FromTheSecondContract()
        {
            // Pass 2 (review): between an audit and the next launch a crew could switch to the cheapest difficulty, buy
            // fuel and refits, sell leftovers into the new contract, and switch back.
            // Pass 3 (review): but a new ledger's crew starts away from the board with a course already plotted, so the
            // checklist sends it to the fuel pump first. Its first contract stays open until the launch.
            Assert.IsTrue(economy.BuyFuel(5f).Success);
            economy.SellScrap(Scrap(10));
            Assert.IsFalse(economy.DifficultyFixed, "a new ledger's first contract: money moving doesn't set it");
            Assert.IsTrue(economy.SetDifficulty(data.Hard).Success);
            Assert.AreEqual(750, state.quotaTarget, "and the quota follows it");
            Assert.IsTrue(economy.SetDifficulty(data.Normal).Success);
            Dive();
            Assert.IsTrue(economy.DifficultyFixed, "the launch sets it");
            Dive();
            Dive();
            economy.SellScrap(Scrap(2000));
            Assert.IsTrue(economy.CloseAudit(1).Met);
            Assert.IsFalse(economy.DifficultyFixed, "the next contract opens free, at the board");
            Assert.IsTrue(economy.BuyFuel(5f).Success);
            Assert.IsTrue(economy.DifficultyFixed, "from the second contract the first purchase sets it");
            Assert.AreEqual(TransactionStatus.Locked, economy.SetDifficulty(data.Hard).Status);
            Assert.IsFalse(state.quotaFixed, "the quota still follows the crew until the launch");
            Assert.IsTrue(economy.SetCrew(3), "so a crew still gathering is sized right");
            Dive();
            Dive();
            Dive();
            economy.SellScrap(Scrap(5000));
            Assert.IsTrue(economy.CloseAudit(1).Met);
            economy.SellScrap(Scrap(10));
            Assert.AreEqual(TransactionStatus.Locked, economy.SetDifficulty(data.Hard).Status, "a sale sets it too");
        }

        [Test]
        public void Resume_AtSeaWithADryTank_ChargesTheTow()
        {
            // Pass 2 (review): quitting with the tank dry at sea brought the sub home without the tow fee.
            state.money = 400;
            Assert.IsTrue(economy.BeginDive().Success);
            state.subFuel = 0f;
            var resumed = new EconomyService(data.Config, state);
            Assert.IsTrue(resumed.Resume(1));
            Assert.AreEqual(300, state.money, "a quarter of 400, as the tow beacon would have charged");
            Assert.AreEqual(2, state.divesLeft);
            Assert.IsFalse(state.expeditionStarted);
        }

        /// <summary>The fuel and the boat's air for the trip home from the plotted ruin at the planned cruise (D-134).</summary>
        private (float fuel, float air) TripHome()
        {
            SubmarineStats stats = economy.CurrentStats;
            float distance = data.Config.FindMap(state.selectedMapId).DistanceMeters;
            return (FuelModel.RoundTrip(data.Stats, stats, distance) * 0.5f,
                    data.Config.AirBoatDraw * AirModel.CruiseSeconds(stats, distance) / 60f);
        }

        [Test]
        public void Resume_AtSeaWithFuel_SailsHomeFromThePlottedRuin()
        {
            // D-134 (the owner's call; D-106 had left it free): a quit at the ruin no longer saves the trip home.
            state.money = 400;
            Assert.IsTrue(economy.BeginDive().Success);
            state.cargoHold.Add(new ScrapRecord("scrap_gear", 50));
            float fuel0 = state.subFuel, air0 = state.subAir;
            (float fuel, float air) trip = TripHome();
            Assert.Greater(fuel0 - trip.fuel, 10f, "the test's tank covers the trip");
            var resumed = new EconomyService(data.Config, state);
            Assert.IsTrue(resumed.Resume(1));
            Assert.AreEqual(400, state.money, "she sails home on her own fuel: no fee");
            Assert.AreEqual(1, state.cargoHold.Count, "the hold is kept");
            Assert.AreEqual(fuel0 - trip.fuel, state.subFuel, 0.01f, "the trip home's fuel is burned");
            Assert.AreEqual(air0 - trip.air, state.subAir, 0.01f, "and the boat's air for its minutes");
            Assert.AreEqual(trip.fuel, resumed.ResumeFuelHome, 0.01f);
            Assert.AreEqual(trip.air, resumed.ResumeAirHome, 0.01f);
            Assert.AreEqual(2, state.divesLeft, "the dive counts");
            Assert.IsFalse(state.expeditionStarted);
        }

        [Test]
        public void Resume_AtSeaShortOfFuelForTheTripHome_RunsDryAndIsTowed()
        {
            state.money = 400;
            Assert.IsTrue(economy.BeginDive().Success);
            (float fuel, float air) trip = TripHome();
            state.subFuel = trip.fuel * 0.4f;
            state.subAir = 2f;
            var resumed = new EconomyService(data.Config, state);
            Assert.IsTrue(resumed.Resume(1));
            Assert.AreEqual(300, state.money, "the tow brings her the rest of the way: a quarter of 400");
            Assert.AreEqual(0f, state.subFuel, "the tank ran dry on the way");
            Assert.AreEqual(trip.fuel * 0.4f, resumed.ResumeFuelHome, 0.01f);
            Assert.AreEqual(0f, state.subAir, 1e-4f, "the banks never go below zero");
            Assert.AreEqual(2f, resumed.ResumeAirHome, 1e-4f, "air drawn for the part she sailed, what the banks held");
            Assert.AreEqual(2, state.divesLeft);
        }

        [Test]
        public void Resume_AtSeaWithTheBanksEmpty_SailsHomeInAStaleCabin_ButNoFurtherThanTheCabinAllows()
        {
            // Pass 1, R1-4: a quit at zero air was a free rescue. The crew aboard sails on the banks and then the stale cabin's
            // grace and harm; a trip home longer than that ends in the whole crew's blackout on the way, and the tow.
            GameConfig config = data.Config;
            float cabin = config.StaleGraceSeconds + config.StaleHarmSeconds;
            state.money = 400;
            Assert.IsTrue(economy.BeginDive().Success);
            state.subAir = 0f;
            var resumed = new EconomyService(config, state);
            Assert.IsTrue(resumed.Resume(1));
            Assert.Less(AirModel.CruiseSeconds(economy.CurrentStats, data.Trench.DistanceMeters), cabin, "the trench is near");
            Assert.AreEqual(400, state.money, "the trench's trip home fits in the stale cabin: no fee");
            Assert.IsFalse(resumed.ResumeAirGaveOut);

            // A far ruin, 1,500 m: 333 s home at the planned cruise, against 210 s of stale cabin.
            data.Locked.EditorSetup("basilica", "Sunken Basilica", "", "", 1500f, 400f, 3, false, null);
            state.selectedMapId = "basilica";
            Assert.IsTrue(resumed.BeginDive().Success);
            state.subFuel = 200f;
            state.subAir = 0f;
            float seconds = AirModel.CruiseSeconds(economy.CurrentStats, 1500f);
            (float fuel, float air) trip = TripHome();
            Assert.Greater(seconds, cabin);
            var again = new EconomyService(config, state);
            Assert.IsTrue(again.Resume(1));
            Assert.IsTrue(again.ResumeAirGaveOut, "the crew blacks out on the way");
            Assert.AreEqual(300, state.money, "and the tow brings her in: a quarter of 400");
            Assert.AreEqual(trip.fuel * cabin / seconds, again.ResumeFuelHome, 0.5f, "the fuel for the part she sailed");
            Assert.AreEqual(200f - again.ResumeFuelHome, state.subFuel, 0.01f);
            Assert.AreEqual(0f, state.subAir);
        }

        [Test]
        public void Resume_InTheCradlesGrip_IsHome_WithNoTripAndNoFee()
        {
            // Pass 2, R2-1: a session closed while the dock's winch drew her in was charged the trip from the ruin, and a tank
            // too short for it was towed.
            state.money = 400;
            Assert.IsTrue(economy.BeginDive().Success);
            state.subFuel = 30f;
            float air0 = state.subAir;
            economy.CradleHasHer();
            var resumed = new EconomyService(data.Config, state);
            Assert.IsTrue(resumed.Resume(1));
            Assert.AreEqual(400, state.money, "no fee");
            Assert.AreEqual(30f, state.subFuel, 1e-4f, "no trip burned");
            Assert.AreEqual(air0, state.subAir, 1e-4f);
            Assert.IsFalse(resumed.ResumeTowed);
            Assert.AreEqual(2, state.divesLeft, "the dive counts");
            Assert.IsFalse(state.homeWinch, "cleared with the dive");
        }

        [Test]
        public void Resume_DeepInAStaleCabin_IsTowedWhenTheTripOutlastsTheCrew()
        {
            // Pass 2, R2-4: the crew's breath isn't saved, so a resume started their stale clock fresh and a crew three minutes
            // into it came home free. What they had left is saved at sea now.
            state.money = 400;
            Assert.IsTrue(economy.BeginDive().Success);
            state.subAir = 0f;
            state.crewAirLeft = 30f;
            Assert.Greater(AirModel.CruiseSeconds(economy.CurrentStats, data.Trench.DistanceMeters), 30f);
            var resumed = new EconomyService(data.Config, state);
            Assert.IsTrue(resumed.Resume(1));
            Assert.IsTrue(resumed.ResumeAirGaveOut && resumed.ResumeTowed, "the crew blacks out on the way, and the tow brings her");
            Assert.AreEqual(300, state.money);
            Assert.AreEqual(-1f, state.crewAirLeft, "cleared with the dive");
        }

        [Test]
        public void Resume_ABrokeCrewsTow_IsStillATow()
        {
            // Pass 2, R2-6: the toast read the tow off the money taken, so a crew with nothing left read "Sailed home".
            state.money = 0;
            Assert.IsTrue(economy.BeginDive().Success);
            state.subFuel = 0f;
            var resumed = new EconomyService(data.Config, state);
            Assert.IsTrue(resumed.Resume(1));
            Assert.IsTrue(resumed.ResumeTowed);
            Assert.AreEqual(0, state.money);
        }

        [Test]
        public void SelectMap_WhileADiveIsUnderWay_IsRefused()
        {
            // Pass 2, R2-3: a crewmate at the board could re-plot the course while the boat was out, changing her guidance and
            // what a resume charged.
            Assert.IsTrue(economy.BeginDive().Success);
            TransactionResult refused = economy.SelectMap(data.Trench);
            Assert.AreEqual(TransactionStatus.Locked, refused.Status, refused.Message);
            Assert.IsTrue(economy.EndDive().Success);
            Assert.IsTrue(economy.SelectMap(data.Trench).Success, "home again, the course may change");
        }

        [Test]
        public void Resume_AfterTheTowWasPaid_DoesNotSailHomeAsWell()
        {
            // The whole crew blacked out (D-127) with fuel in the tank: the tow was called and paid, and the session closed
            // during its winch. The tow is bringing her; the trip home isn't burned on top.
            state.money = 400;
            Assert.IsTrue(economy.BeginDive().Success);
            Assert.AreEqual(100, economy.ChargeTow(), "the line goes on");
            float fuel0 = state.subFuel, air0 = state.subAir;
            var resumed = new EconomyService(data.Config, state);
            Assert.IsTrue(resumed.Resume(1));
            Assert.AreEqual(300, state.money, "charged once");
            Assert.AreEqual(fuel0, state.subFuel, "no trip home burned");
            Assert.AreEqual(air0, state.subAir);
            Assert.AreEqual(0f, resumed.ResumeFuelHome);
        }

        [Test]
        public void Resume_DuringABreach_FloodsTheHoldAndTows()
        {
            // Pass 2 (review): quitting in the breach alarm's 4 s kept the hold the flood would have taken.
            state.money = 400;
            Assert.IsTrue(economy.BeginDive().Success);
            state.cargoHold.Add(new ScrapRecord("scrap_gear", 50));
            state.cargoHold.Add(new ScrapRecord("scrap_gear", 60));
            state.subHull = 0.0005f;   // breached by the submarine's measure, not only at zero (pass 3)
            Assert.IsTrue(new EconomyService(data.Config, state).Resume(1));
            Assert.AreEqual(0, state.cargoHold.Count, "the hold floods");
            Assert.AreEqual(10f, state.subHull, 1e-4f, "patched to 10 % for the tow");
            Assert.AreEqual(300, state.money, "and the tow is charged");
        }

        [Test]
        public void Resume_DuringTheTowsWinch_DoesNotChargeTheTowAgain()
        {
            // Pass 3: the fee is taken when the line goes on, and the winch takes 6-12 s more to dock the sub. A session
            // closed in between was charged a second time when it was loaded.
            state.money = 400;
            Assert.IsTrue(economy.BeginDive().Success);
            state.subFuel = 0f;
            Assert.AreEqual(100, economy.ChargeTow(), "the line goes on");
            Assert.AreEqual(0, economy.ChargeTow(), "a dive pays for one tow");
            var saves = new SaveSystem(new MemorySaveStorage());
            saves.Save(state);   // quit during the winch
            Assert.AreEqual(LoadResult.Loaded, saves.Load(out ExpeditionState loaded));
            var resumed = new EconomyService(data.Config, loaded);
            Assert.IsTrue(resumed.Resume(1));
            Assert.AreEqual(300, loaded.money, "charged once");
            Assert.AreEqual(2, loaded.divesLeft, "the dive is used");
            Assert.IsFalse(loaded.expeditionStarted);
            Assert.IsFalse(loaded.towPaid, "the paid tow ends with the dive");
            loaded.subFuel = 50f;
            Assert.IsTrue(resumed.BeginDive().Success);
            loaded.subFuel = 0f;
            Assert.AreEqual(75, resumed.ChargeTow(), "the next dive's tow is charged as usual");
        }

        [Test]
        public void Breach_FloodsTheHold_AndPatchesTheHullToTheData()
        {
            state.cargoHold.Add(new ScrapRecord("scrap_gear", 50));
            state.subHull = 0f;
            Assert.AreEqual(1, economy.Breach(), "pieces lost");
            Assert.AreEqual(0, state.cargoHold.Count);
            Assert.AreEqual(10f, state.subHull, 1e-4f);
            data.Config.EditorSetupTow(0.25f, 60, 0.3f);
            state.subHull = 0f;
            economy.Breach();
            Assert.AreEqual(30f, state.subHull, 1e-4f, "the patch is data");
            state.subHull = 50f;
            economy.Breach();
            Assert.AreEqual(50f, state.subHull, 1e-4f, "never patched below what's left");
        }

        [Test]
        public void ScrubDive_UsesADive_OnlyWithADryTank()
        {
            // Pass 1, C-1: docked, dry and broke, a crew could never launch, so its cycle never reached the audit.
            Assert.IsFalse(economy.CanScrubDive, "fuel in the tank: launch instead");
            Assert.AreEqual(TransactionStatus.Invalid, economy.ScrubDive().Status);
            state.subFuel = 0f;
            state.money = 0;
            Assert.IsTrue(economy.CanScrubDive);
            TransactionResult scrub = economy.ScrubDive();
            Assert.IsTrue(scrub.Success, scrub.Message);
            Assert.AreEqual(2, state.divesLeft);
            Assert.IsTrue(state.quotaFixed, "a scrubbed dive signs the contract like a launch");
            Assert.AreEqual(0, state.money, "it costs nothing but the dive");
            Assert.IsTrue(economy.ScrubDive().Success);
            Assert.IsTrue(economy.ScrubDive().Success);
            Assert.IsTrue(state.auditDay, "the last one opens audit day");
            Assert.IsFalse(economy.CanScrubDive);
            Assert.AreEqual(TransactionStatus.Locked, economy.ScrubDive().Status);
            Assert.IsTrue(economy.CloseAudit(1).Fired, "and the audit ends the contract");
        }

        [Test]
        public void ScrubDive_AStaleRequestIsRefused_SoTwoCrewMembersLoseOneDive()
        {
            // Pass 2: two crew members at the board each press twice, both having seen "3 dives left".
            state.subFuel = 0f;
            Assert.IsTrue(economy.ScrubDive(3).Success, "the first scrub lands");
            TransactionResult second = economy.ScrubDive(3);
            Assert.AreEqual(TransactionStatus.NothingToDo, second.Status, "the second asked for the same dive");
            Assert.AreEqual(2, state.divesLeft, "one dive lost, not two");
            Assert.IsTrue(economy.ScrubDive(2).Success, "a scrub of the dive now showing still works");
        }

        [Test]
        public void ScrubDive_IsRefusedUnderWay()
        {
            Assert.IsTrue(economy.BeginDive().Success);
            state.subFuel = 0f;   // dry at sea: that's the tow beacon's job, not the board's
            Assert.IsFalse(economy.CanScrubDive);
            Assert.AreEqual(TransactionStatus.Locked, economy.ScrubDive().Status);
            Assert.AreEqual(3, state.divesLeft);
        }

        [Test]
        public void Tow_TakesAShareOfTheFunds_AtLeastTheMinimum_NeverMoreThanHeld()
        {
            state.money = 600;
            Assert.AreEqual(150, economy.ChargeTow(), "a quarter of 600");
            Assert.AreEqual(450, state.money);
            state.money = 100;
            Assert.AreEqual(60, economy.ChargeTow(), "the $60 minimum");
            state.money = 40;
            Assert.AreEqual(40, economy.ChargeTow(), "never more than the crew has");
            Assert.AreEqual(0, state.money);
            data.Config.EditorSetupTow(0.5f, 10, 0.1f);
            state.money = 30;
            Assert.AreEqual(15, economy.ChargeTow(), "the share and the minimum are data");
        }

        [Test]
        public void ADive_IsUsedWhenItEnds_NotWhenItLaunches()
        {
            Assert.IsTrue(economy.BeginDive().Success);
            Assert.AreEqual(3, state.divesLeft, "under way: not used yet");
            Assert.IsTrue(state.expeditionStarted);
            Assert.IsTrue(economy.EndDive().Success);
            Assert.AreEqual(2, state.divesLeft);
            Assert.IsFalse(state.expeditionStarted);
            Assert.AreEqual(TransactionStatus.NothingToDo, economy.EndDive().Status, "docking twice uses one dive");
            Assert.AreEqual(2, state.divesLeft);
        }

        [Test]
        public void TheLastDive_MakesItAuditDay_AndLaunchingIsRefused()
        {
            Dive();
            Dive();
            Assert.IsFalse(state.auditDay);
            Assert.AreEqual(1, state.divesLeft);
            Dive();   // a tow home ends the dive the same way: the third dive can be a tow
            Assert.AreEqual(0, state.divesLeft);
            Assert.IsTrue(state.auditDay);
            TransactionResult launch = economy.BeginDive();
            Assert.AreEqual(TransactionStatus.Locked, launch.Status);
            StringAssert.Contains("expedition board", launch.Message);
            Assert.IsFalse(state.expeditionStarted);
        }

        // ------------------------------------------------------------------ selling

        [Test]
        public void OffAuditDay_MartaPays65Percent_AndTheSaleCountsAtThatPrice()
        {
            Assert.AreEqual(0.65f, economy.SaleRate, 1e-6f);
            TransactionResult sold = economy.SellScrap(Scrap(100, 60));
            Assert.AreEqual(65 + 39, sold.MoneyDelta);
            Assert.AreEqual(104, state.soldThisCycle);
            StringAssert.Contains("Marta", sold.Message);
        }

        [Test]
        public void OnAuditDay_TheExchangePaysTheCompanyRate()
        {
            Dive();
            Dive();
            Dive();
            Assert.AreEqual(1f, economy.SaleRate, 1e-6f);
            TransactionResult sold = economy.SellScrap(Scrap(100, 60));
            Assert.AreEqual(160, sold.MoneyDelta);
            Assert.AreEqual(160, state.soldThisCycle);
            StringAssert.Contains("Company", sold.Message);
        }

        [Test]
        public void Rates_StackWithTheDifficultyScrapMultiplier()
        {
            economy.SetDifficulty(data.Hard);   // scrap x0.5
            Assert.AreEqual(33, economy.PriceOf(100, economy.SaleRate), "100 x 0.5 x 0.65 = 32.5, halves round up");
            Assert.AreEqual(50, economy.PriceOf(100, data.Config.CompanyRate));
            Assert.AreEqual(33 + 16, economy.QuoteScrap(Scrap(100, 50)), "priced piece by piece: 32.5 + 16.25");
        }

        [Test]
        public void SellingNothing_ChangesNothing()
        {
            int money = state.money;
            Assert.AreEqual(TransactionStatus.NothingToDo, economy.SellScrap(new List<ScrapRecord>()).Status);
            Assert.AreEqual(TransactionStatus.NothingToDo, economy.SellScrap(null).Status);
            Assert.AreEqual(money, state.money);
            Assert.AreEqual(0, state.soldThisCycle);
        }

        // ------------------------------------------------------------------ the audit

        [Test]
        public void Audit_IsRefusedBeforeTheLastDive()
        {
            Dive();
            AuditResult early = economy.CloseAudit(1);
            Assert.AreEqual(TransactionStatus.Locked, early.Status);
            Assert.IsFalse(early.Closed);
            Assert.AreEqual(1, state.cycle);
            Assert.AreEqual(2, state.divesLeft);
        }

        [Test]
        public void Audit_Met_PaysOvertimeOnTheOvershoot_AndOpensTheNextCycle()
        {
            economy.SellScrap(Scrap(100, 100, 100, 100, 100, 100));   // 6 x 65 = 390 at Marta's
            Dive();
            Dive();
            Dive();
            economy.SellScrap(Scrap(150, 150));                       // 300 at the Company rate
            Assert.AreEqual(690, state.soldThisCycle);
            int money = state.money;

            AuditResult audit = economy.CloseAudit(1);
            Assert.IsTrue(audit.Closed && audit.Met && !audit.Fired);
            Assert.AreEqual(1, audit.Cycle);
            Assert.AreEqual(600, audit.Quota);
            Assert.AreEqual(690, audit.Sold);
            Assert.AreEqual(18, audit.Overtime, "20 % of the 90 over");
            Assert.AreEqual(money + 18, state.money);
            Assert.AreEqual(18, audit.ToTransaction().MoneyDelta);

            Assert.AreEqual(2, state.cycle);
            Assert.AreEqual(900, state.quotaTarget, "1,500 x 0.6");
            Assert.AreEqual(900, audit.NextQuota);
            Assert.AreEqual(3, state.divesLeft);
            Assert.AreEqual(3, audit.NextDives);
            Assert.AreEqual(0, state.soldThisCycle);
            Assert.IsFalse(state.auditDay);
            Assert.IsFalse(state.quotaFixed, "the new quota follows the crew until the next launch");
            Assert.AreEqual(0.65f, economy.SaleRate, 1e-6f, "after the audit, Marta again");
            Assert.AreEqual(TransactionStatus.Locked, economy.CloseAudit(1).Status, "one audit per cycle");
        }

        [Test]
        public void Audit_ExactQuota_IsMet_WithNoOvertime()
        {
            Dive();
            Dive();
            Dive();
            economy.SellScrap(Scrap(200, 200, 200));                  // exactly 600 at the Company rate
            int money = state.money;
            AuditResult audit = economy.CloseAudit(1);
            Assert.IsTrue(audit.Met);
            Assert.AreEqual(0, audit.Overtime);
            Assert.AreEqual(money, state.money);
            Assert.AreEqual(2, state.cycle);
        }

        [Test]
        public void Audit_NextQuota_IsSizedForTheCrewAtTheBoard()
        {
            Dive();
            Dive();
            Dive();
            economy.SellScrap(Scrap(700));
            AuditResult audit = economy.CloseAudit(3);
            Assert.IsTrue(audit.Met);
            Assert.AreEqual(1500, state.quotaTarget, "cycle 2 for a crew of three");
            Assert.AreEqual(3, state.quotaCrew);
        }

        [Test]
        public void Audit_Missed_FiresTheCrew_AndResetsEverything()
        {
            // A crew that has spent and stocked up: upgrades, stores, scrap in the hold, money, a used hull.
            state.money = 2345;
            state.totalEarned = 9999;
            state.SetUpgradeLevel("hull", 2);
            state.AddStores("supply_flare", 3);
            state.cargoHold.Add(new ScrapRecord("scrap_gear", 80));
            state.collectedSpawns.Add("dock_stash_1");
            state.subHull = 20f;
            state.selectedMapId = "basilica";
            economy.SetDifficulty(data.Hard);
            economy.SellScrap(Scrap(100));
            Dive();
            Dive();
            Dive();

            AuditResult audit = economy.CloseAudit(2);
            Assert.IsTrue(audit.Closed);
            Assert.IsTrue(audit.Fired);
            Assert.AreEqual(1, audit.Cycle);
            Assert.AreEqual(750, audit.Quota, "the quota it was judged on: solo on Hard");
            Assert.AreEqual(33, audit.Sold);
            Assert.AreEqual(0, audit.Overtime);
            Assert.AreEqual(0, audit.NextQuota);

            ExpeditionState fresh = ExpeditionState.CreateNew(data.Config, 2);
            Assert.AreEqual(JsonUtility.ToJson(fresh), JsonUtility.ToJson(state), "the ledger is a new expedition's, field for field");
            Assert.AreEqual(600, state.money);
            Assert.AreEqual(0, state.totalEarned);
            Assert.AreEqual(0, state.upgrades.Count, "upgrades repossessed");
            Assert.AreEqual(0, state.shipStores.Count, "stores repossessed");
            Assert.AreEqual(0, state.cargoHold.Count, "the hold repossessed");
            Assert.AreEqual(0, state.collectedSpawns.Count);
            Assert.AreEqual(100f, state.subHull, 1e-4f);
            Assert.AreEqual("normal", state.difficultyId, "a new expedition's difficulty");
            Assert.AreEqual(1, state.cycle);
            Assert.AreEqual(850, state.quotaTarget, "cycle 1 for the crew of two at the board");
            Assert.AreEqual(3, state.divesLeft);
            Assert.IsFalse(state.auditDay);
            Assert.AreSame(state, economy.State, "reset in place: every holder sees the new ledger");
        }

        // ------------------------------------------------------------------ loading

        [Test]
        public void Resume_EndsADiveThatWasUnderWayWhenSaved()
        {
            Assert.IsTrue(economy.BeginDive().Success);
            var saves = new SaveSystem(new MemorySaveStorage());
            saves.Save(state);   // quit at sea
            Assert.AreEqual(LoadResult.Loaded, saves.Load(out ExpeditionState loaded));
            var resumed = new EconomyService(data.Config, loaded);
            Assert.IsTrue(resumed.Resume(1));
            Assert.IsFalse(loaded.expeditionStarted, "the sub is back in the cradle");
            Assert.AreEqual(2, loaded.divesLeft, "quitting at sea uses the dive");
            Assert.IsTrue(loaded.quotaFixed);
        }

        [Test]
        public void ContractFields_SurviveASaveOnAuditDay()
        {
            economy.SetCrew(2);
            economy.SellScrap(Scrap(100));
            Dive();
            Dive();
            Dive();
            var saves = new SaveSystem(new MemorySaveStorage());
            saves.Save(state);
            Assert.AreEqual(LoadResult.Loaded, saves.Load(out ExpeditionState loaded));
            Assert.IsFalse(new EconomyService(data.Config, loaded).Resume(2), "nothing to change on load");
            Assert.AreEqual(1, loaded.cycle);
            Assert.AreEqual(850, loaded.quotaTarget);
            Assert.AreEqual(2, loaded.quotaCrew);
            Assert.IsTrue(loaded.quotaFixed);
            Assert.AreEqual(65, loaded.soldThisCycle);
            Assert.AreEqual(0, loaded.divesLeft);
            Assert.IsTrue(loaded.auditDay, "still audit day after a reload: launching stays refused");
            Assert.AreEqual(TransactionStatus.Locked, new EconomyService(data.Config, loaded).BeginDive().Status);
        }

        [Test]
        public void VersionOneSave_StartsAtCycleOneWithAFreshQuota_KeepingEverythingElse()
        {
            // A save written before the quota cycle (version 1), quit at sea with scrap in the hold.
            const string v1 = "{\"version\":1,\"money\":1234,\"totalEarned\":800,\"difficultyId\":\"normal\",\"selectedMapId\":\"trench\"," +
                              "\"expeditionStarted\":true,\"subFuel\":55.5,\"subHull\":80.0,\"fuelCostCarry\":0.0," +
                              "\"upgrades\":[{\"id\":\"hull\",\"level\":1}],\"shipStores\":[{\"id\":\"supply_flare\",\"count\":2}]," +
                              "\"cargoHold\":[{\"itemId\":\"scrap_gear\",\"value\":52}],\"collectedSpawns\":[\"dock_stash_1\"]}";
            var storage = new MemorySaveStorage();
            storage.Write(SaveSystem.DefaultSlot, v1);
            var saves = new SaveSystem(storage);
            Assert.AreEqual(LoadResult.Loaded, saves.Load(out ExpeditionState loaded));
            Assert.AreEqual(ExpeditionState.CurrentVersion, loaded.version);
            Assert.AreEqual(0, loaded.cycle, "no contract until the session opens one");
            Assert.IsFalse(loaded.expeditionStarted, "the dive under way predates the contract");

            var resumed = new EconomyService(data.Config, loaded);
            Assert.IsTrue(resumed.Resume(1));
            Assert.AreEqual(1, loaded.cycle);
            Assert.AreEqual(600, loaded.quotaTarget, "a fresh quota");
            Assert.AreEqual(3, loaded.divesLeft, "every dive left");
            Assert.AreEqual(0, loaded.soldThisCycle);
            Assert.IsFalse(loaded.auditDay);
            Assert.AreEqual(1234, loaded.money, "the rest carries over");
            Assert.AreEqual(800, loaded.totalEarned);
            Assert.AreEqual(55.5f, loaded.subFuel, 1e-4f);
            Assert.AreEqual(1, loaded.GetUpgradeLevel("hull"));
            Assert.AreEqual(2, loaded.GetStoreCount("supply_flare"));
            Assert.AreEqual(52, loaded.cargoHold[0].value);
            Assert.AreEqual(1, loaded.collectedSpawns.Count);

            saves.Save(loaded);
            StringAssert.Contains("\"version\": " + ExpeditionState.CurrentVersion, storage.Read(SaveSystem.DefaultSlot), "written back in the new format");
            // Milestone 3: a version 1 save goes through every migration, so its banks are charged full on resume too.
            Assert.AreEqual(resumed.CurrentStats.airCapacity, loaded.subAir, 1e-4f, "the banks charged full");
        }
    }
}
