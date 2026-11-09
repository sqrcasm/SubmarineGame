using NUnit.Framework;
using SubGame.Core;
using UnityEngine;

namespace SubGame.Tests
{
    /// <summary>
    /// Milestone 3's rules on their own (the air bot plays them on real input): the banks' draws and the reserve line, what
    /// a dive needs, a diver's breathing at zero (the bail-out bottle, the stale cabin, drowning, the blackout), charging
    /// the banks at the pump, and the save migration. The tuned data's time on site is BalanceSimulation's target; these
    /// use the GameConfig defaults, which are the design values (D-123, D-124).
    /// </summary>
    public class AirTests
    {
        private TestData data;
        private GameConfig config;

        [SetUp]
        public void SetUp()
        {
            data = new TestData();
            config = data.Config;
        }

        [TearDown]
        public void TearDown() => data.Destroy();

        // ------------------------------------------------------------------ the banks

        [Test]
        public void Banks_TheBoatDrawsAwayFromTheCradle_AndEachDiverMoreTheDeeper()
        {
            Assert.AreEqual(6f, AirModel.BoatDraw(config, true), 1e-5f, "the boat's own air at sea");
            Assert.AreEqual(0f, AirModel.BoatDraw(config, false), "nothing in the cradle: the station keeps her air");
            Assert.AreEqual(0.029f, AirModel.DiverDraw(config, 0f), 1e-6f, "a diver at the surface: 29 L/min");
            Assert.AreEqual(0.058f, AirModel.DiverDraw(config, 10f), 1e-6f, "twice that at 10 m (two atmospheres)");
            Assert.AreEqual(0.029f * (1f + 101f / 10f), AirModel.DiverDraw(config, 101f), 1e-5f, "the chapel's quay: 11.1 atmospheres");
            Assert.Greater(AirModel.DiverDraw(config, 260f), AirModel.DiverDraw(config, 101f) * 2.4f, "the foundry draws 2.4x the chapel");
            Assert.AreEqual(0.029f, AirModel.DiverDraw(config, -3f), 1e-6f, "above the surface is the surface");

            Assert.AreEqual(100f - 5f / 60f * 6f, AirModel.Draw(100f, 5f, 6f), 1e-4f, "six seconds of a 5 m3/min draw");
            Assert.AreEqual(0f, AirModel.Draw(0.01f, 5f, 60f), "never below empty");
            Assert.AreEqual(100f, AirModel.Draw(100f, -5f, 6f), "a negative draw draws nothing");

            Assert.AreEqual(200f, AirModel.Bar(120f, 120f), 1e-4f, "full is 200 bar");
            Assert.AreEqual(50f, AirModel.Bar(30f, 120f), 1e-4f, "the reserve line is 50 bar");
            Assert.AreEqual(200f, AirModel.Bar(130f, 120f), 1e-4f, "the gauge stops at its pin");
            Assert.AreEqual(30f, AirModel.Reserve(config, 120f), 1e-4f);
        }

        [Test]
        public void Source_IsWorkedOutFromWhereTheDiverIs_NotFromTheirOwnClaim()
        {
            // The milestone 3 follow-up (R1-5): the server classes each diver from the hull, the airlock's water and the sea.
            Assert.AreEqual(BreathSource.Station, AirModel.Source(false, true, true, true), "the boat in the cradle: the station's air, wherever the diver is");
            Assert.AreEqual(BreathSource.Cabin, AirModel.Source(true, true, false, true), "aboard and dry: the boat's air (the sea outside doesn't count)");
            Assert.AreEqual(BreathSource.Water, AirModel.Source(true, true, true, false), "aboard, the flooded airlock over the chest: the water");
            Assert.AreEqual(BreathSource.Water, AirModel.Source(true, false, false, true), "outside, the chest under water: the sea");
            Assert.AreEqual(BreathSource.Station, AirModel.Source(true, false, true, false), "outside and out of the sea (the station, its pool): the station's air");
        }

        [Test]
        public void Banks_CrossingTheReserveLine_SoundsOnce_ThenEmptyOnce()
        {
            const float reserve = 30f;
            Assert.AreEqual(AirAlarm.None, AirModel.Crossed(40f, 31f, reserve), "above the line");
            Assert.AreEqual(AirAlarm.Reserve, AirModel.Crossed(31f, 29.9f, reserve), "the recall horn");
            Assert.AreEqual(AirAlarm.Reserve, AirModel.Crossed(30.01f, 30f, reserve), "on the line counts");
            Assert.AreEqual(AirAlarm.None, AirModel.Crossed(29.9f, 20f, reserve), "below it, nothing new");
            Assert.AreEqual(AirAlarm.Empty, AirModel.Crossed(0.5f, 0f, reserve), "empty");
            Assert.AreEqual(AirAlarm.Empty, AirModel.Crossed(40f, 0f, reserve), "a fall through both lines is the emptier one");
            Assert.AreEqual(AirAlarm.None, AirModel.Crossed(0f, 0f, reserve), "empty stays empty: once");
            Assert.AreEqual(AirAlarm.None, AirModel.Crossed(10f, 60f, reserve), "a charge at the pump crosses nothing");
        }

        [Test]
        public void Banks_TimeOnSite_IsTheChargeAboveTheReserve_LessTheWayOut_OverTheSiteDraw()
        {
            var stats = new SubmarineStats { maxSpeed = 6f };
            float transit = 420f / 4.5f / 60f;      // the chapel at the planned cruise, minutes
            float site = 6f + 2f * AirModel.DiverDraw(config, 101f);
            float expected = (120f - 30f - 6f * transit) / site;
            float three = AirModel.MinutesOnSite(config, stats, 120f, 120f, 420f, 101f, 2);
            Assert.AreEqual(expected, three, 1e-3f, "the intended crew at the chapel");
            Assert.That(three, Is.InRange(11.5f, 12.5f), "§6.1: about 12 minutes");
            Assert.That(AirModel.MinutesOnSite(config, stats, 120f, 120f, 950f, 260f, 2), Is.InRange(8.5f, 9.5f), "§6.1: about 9 at the foundry");
            float solo = AirModel.MinutesOnSite(config, stats, 120f, 120f, 420f, 101f, 1);
            Assert.That(solo - three, Is.InRange(0.2f, 1f), "a solo diver within a minute of the intended crew (D-123)");
            Assert.Less(AirModel.MinutesOnSite(config, stats, 120f, 120f, 420f, 101f, 3), three - 0.3f, "a third diver takes time off");
            Assert.Less(AirModel.MinutesOnSite(config, stats, 120f, 120f, 950f, 260f, 3), AirModel.MinutesOnSite(config, stats, 120f, 120f, 950f, 260f, 2) - 0.6f,
                "and more of it deep down");
            Assert.AreEqual(0f, AirModel.MinutesOnSite(config, stats, 20f, 120f, 420f, 101f, 1), "banks under the reserve: no time on site");

            Assert.AreEqual(1, AirModel.DiversFor(1));
            Assert.AreEqual(1, AirModel.DiversFor(2), "a pair keeps a tender");
            Assert.AreEqual(2, AirModel.DiversFor(3));
            Assert.AreEqual(3, AirModel.DiversFor(4));
        }

        [Test]
        public void Banks_DiveNeed_IsTheReservePlusTheWayOutPlusTheSite()
        {
            var stats = new SubmarineStats { maxSpeed = 6f };
            float transit = 420f / 4.5f / 60f;
            float need = AirModel.DiveNeed(config, stats, 120f, 420f, 101f, 1, 3f);
            Assert.AreEqual(30f + 6f * transit + 3f * (6f + AirModel.DiverDraw(config, 101f)), need, 1e-3f);
            // Whatever the need, the time on site it buys is the minutes asked for.
            Assert.AreEqual(3f, AirModel.MinutesOnSite(config, stats, need, 120f, 420f, 101f, 1), 1e-3f);
        }

        // ------------------------------------------------------------------ a diver's breathing

        private static void Run(ref DiverBreath b, GameConfig c, BreathSource source, bool banks, float seconds, float step = 0.1f)
        {
            for (float t = 0f; t < seconds - 1e-4f; t += step) b.Step(c, source, banks, Mathf.Min(step, seconds - t));
        }

        [Test]
        public void Breath_InTheWater_TheBottleLasts60s_ThenDrowningBlacksOutIn15s()
        {
            DiverBreath b = DiverBreath.Fresh(config);
            Run(ref b, config, BreathSource.Water, true, 300f);
            Assert.AreEqual(BreathMode.Free, b.mode, "on the banks through the helmet");
            Assert.AreEqual(60f, b.bottle, 1e-4f, "the bottle untouched");

            Run(ref b, config, BreathSource.Water, false, 59.5f);
            Assert.AreEqual(BreathMode.Bottle, b.mode, "the banks empty: the bail-out bottle");
            Assert.AreEqual(0.5f, b.bottle, 0.05f);
            Assert.AreEqual(0f, b.distress, 1e-4f, "breathing fine on the bottle");
            Assert.AreEqual(0f, b.Narrowing(config), 1e-4f, "the vision clear on the bottle");

            Run(ref b, config, BreathSource.Water, false, 1f);
            Assert.AreEqual(BreathMode.Drowning, b.mode, "60 s: the bottle is empty");
            Run(ref b, config, BreathSource.Water, false, 13f);
            Assert.IsFalse(b.BlackedOut, "not yet at 14 s");
            Assert.Greater(b.Narrowing(config), 0.8f, "the vision nearly closed");
            Run(ref b, config, BreathSource.Water, false, 1.6f);
            Assert.IsTrue(b.BlackedOut, "15 s without air: a blackout");
            Assert.AreEqual(1f, b.Narrowing(config), "black");

            Run(ref b, config, BreathSource.Station, true, 60f);
            Assert.IsTrue(b.BlackedOut, "a blackout lasts until the diver is revived");
        }

        [Test]
        public void Breath_StaleCabin_IsAHeadacheFor90s_ThenHarmBlacksOutIn120s()
        {
            DiverBreath b = DiverBreath.Fresh(config);
            Run(ref b, config, BreathSource.Cabin, false, 89f);
            Assert.AreEqual(BreathMode.Stale, b.mode);
            Assert.AreEqual(0f, b.distress, 1e-4f, "a headache: no harm in the first 90 s");
            Assert.That(b.Narrowing(config), Is.InRange(0.25f, 0.31f), "the vision narrows a little");
            Assert.Greater(b.Labour(config), 0.75f, "the breathing gets loud");
            Assert.AreEqual(60f, b.bottle, 1e-4f, "the bottle isn't used aboard");

            Run(ref b, config, BreathSource.Cabin, false, 61f);
            Assert.AreEqual(0.5f, b.distress, 0.01f, "harm: half way after another minute");
            Run(ref b, config, BreathSource.Cabin, false, 58.5f);
            Assert.IsFalse(b.BlackedOut, "not yet");
            Run(ref b, config, BreathSource.Cabin, false, 1.6f);
            Assert.IsTrue(b.BlackedOut, "90 s of headache and 120 s of harm: a blackout");
        }

        [Test]
        public void Breath_FreshAir_ClearsTheHeadache_DrainsTheDistress_AndRechargesTheBottle()
        {
            DiverBreath b = DiverBreath.Fresh(config);
            Run(ref b, config, BreathSource.Water, false, 60f);       // the bottle spent
            Run(ref b, config, BreathSource.Water, false, 6f);        // and drowning for 6 s
            Assert.AreEqual(0.4f, b.distress, 0.01f);
            Assert.AreEqual(0f, b.bottle, 1e-4f);

            Run(ref b, config, BreathSource.Cabin, false, 30f);       // aboard, the banks still empty
            Assert.AreEqual(BreathMode.Stale, b.mode);
            Assert.AreEqual(0.4f, b.distress, 0.01f, "a stale cabin doesn't let the distress drain");
            Assert.AreEqual(0f, b.bottle, 1e-4f, "and doesn't charge the bottle");

            Run(ref b, config, BreathSource.Station, true, 4f);
            Assert.AreEqual(BreathMode.Free, b.mode);
            Assert.AreEqual(0f, b.stale, "fresh air clears the headache");
            Assert.AreEqual(0.2f, b.distress, 0.01f, "the distress drains over 20 s");
            Assert.AreEqual(24f, b.bottle, 0.1f, "the bottle charges in 10 s");
            Run(ref b, config, BreathSource.Station, true, 10f);
            Assert.AreEqual(60f, b.bottle, 1e-4f);
            Assert.AreEqual(0f, b.distress, 1e-4f);

            // The banks hold air again aboard: the same.
            DiverBreath c = DiverBreath.Fresh(config);
            Run(ref c, config, BreathSource.Cabin, false, 100f);
            Run(ref c, config, BreathSource.Cabin, true, 1f);
            Assert.AreEqual(BreathMode.Free, c.mode);
            Assert.AreEqual(0f, c.stale);
        }

        [Test]
        public void Breath_InTheWaterWithAir_DoesNotRechargeTheBottle_AndTheBottleDoesNotResetTheStaleCabin()
        {
            DiverBreath b = DiverBreath.Fresh(config);
            Run(ref b, config, BreathSource.Water, false, 20f);
            Run(ref b, config, BreathSource.Water, true, 30f);
            Assert.AreEqual(40f, b.bottle, 0.05f, "the bottle charges from the banks only aboard or at the station");

            Run(ref b, config, BreathSource.Cabin, false, 85f);
            Assert.AreEqual(85f, b.stale, 0.05f);
            Run(ref b, config, BreathSource.Water, false, 2f);
            Assert.AreEqual(BreathMode.Bottle, b.mode, "locked out at zero: on the bottle");
            Assert.AreEqual(85f, b.stale, 0.05f, "the stale cabin's clock waits while the diver is on the bottle");
            // Pass 1, R1-2: it used to clear, so a dip into the flooded airlock bought a fresh 90 s of grace each time.
            Run(ref b, config, BreathSource.Cabin, false, 10f);
            Assert.AreEqual(95f, b.stale, 0.05f, "and runs on from where it was back aboard");
            Assert.Greater(b.distress, 0f, "into the harm");
            Run(ref b, config, BreathSource.Station, false, 1f);
            Assert.AreEqual(0f, b.stale, "fresh air clears it");
        }

        [Test]
        public void Breath_TheBottleDoesNotDrainTheStaleCabinsHarm()
        {
            // Pass 2, R2-2: the bottle drained the distress in 20 s while the cabin fills it in 120 s, so 20 s on the bottle in
            // the flooded airlock bought back two minutes of harm.
            DiverBreath b = DiverBreath.Fresh(config);
            Run(ref b, config, BreathSource.Cabin, false, config.StaleGraceSeconds + 60f);
            Assert.AreEqual(0.5f, b.distress, 0.01f);
            Run(ref b, config, BreathSource.Water, false, 20f);
            Assert.AreEqual(BreathMode.Bottle, b.mode);
            Assert.AreEqual(0.5f, b.distress, 0.01f, "the harm waits on the bottle, as the stale clock does");
            Run(ref b, config, BreathSource.Station, false, 20f);
            Assert.AreEqual(0f, b.distress, 1e-4f, "fresh air drains it");
        }

        [Test]
        public void Breath_SecondsLeft_IsWhatTheDiverCouldStillBreatheAtEmpty()
        {
            // Pass 2, R2-4: saved at sea for a resume, since the breath itself isn't.
            float cabin = config.StaleGraceSeconds + config.StaleHarmSeconds;
            DiverBreath fresh = DiverBreath.Fresh(config);
            Assert.AreEqual(cabin, fresh.SecondsLeft(config, false), 0.01f, "aboard: the stale cabin's grace and harm");
            Assert.AreEqual(config.BottleSeconds + cabin, fresh.SecondsLeft(config, true), 0.01f, "in the water: the bottle first");
            DiverBreath b = fresh;
            Run(ref b, config, BreathSource.Cabin, false, config.StaleGraceSeconds + 30f);
            Assert.AreEqual(config.StaleHarmSeconds - 30f, b.SecondsLeft(config, false), 0.1f, "30 s into the harm");
            DiverBreath drowning = DiverBreath.Fresh(config);
            Run(ref drowning, config, BreathSource.Water, false, config.BottleSeconds + 5f);
            Assert.AreEqual(BreathMode.Drowning, drowning.mode);
            Assert.AreEqual(config.DrownSeconds - 5f, drowning.SecondsLeft(config, true), 0.1f, "drowning: what the meter has left");
            drowning.distress = 1f;
            Assert.AreEqual(0f, drowning.SecondsLeft(config, true), "blacked out");
        }

        [Test]
        public void Breath_PacksIn32Bits()
        {
            var b = new DiverBreath { mode = BreathMode.Bottle, bottle = 33.3f, stale = 91.7f, distress = 0.42f };
            DiverBreath r = DiverBreath.Unpack(config, b.Pack(config));
            Assert.AreEqual(BreathMode.Bottle, r.mode);
            Assert.AreEqual(33.3f, r.bottle, 60f / 255f);
            Assert.AreEqual(91f, r.stale, "whole seconds");
            Assert.AreEqual(0.42f, r.distress, 1f / 255f);
            Assert.IsTrue(DiverBreath.Unpack(config, new DiverBreath { distress = 1f }.Pack(config)).BlackedOut, "a blackout survives the trip");
            Assert.AreEqual(255f, DiverBreath.Unpack(config, new DiverBreath { stale = 900f }.Pack(config)).stale, "capped");
        }

        // ------------------------------------------------------------------ the pump, the ledger and the save

        [Test]
        public void Pump_ChargesTheBanksByTheCubicMetre_PartlyWhenShortOfMoney()
        {
            ExpeditionState state = ExpeditionState.CreateNew(data.Config);
            var economy = new EconomyService(data.Config, state);
            Assert.AreEqual(120f, state.subAir, 1e-4f, "a new crew's banks start charged");
            Assert.AreEqual(TransactionStatus.NothingToDo, economy.BuyAir(10f).Status, "full banks take nothing");

            state.subAir = 0f;
            Assert.AreEqual(102, economy.QuoteAir(120f), "a full charge of the base bank: 120 m3 at $0.85");
            int money0 = state.money;
            TransactionResult r = economy.BuyAir(60f);
            Assert.IsTrue(r.Success, r.Message);
            Assert.AreEqual(51, money0 - state.money);
            Assert.AreEqual(60f, state.subAir, 1e-4f);
            StringAssert.Contains("100 bar", r.Message);

            r = economy.BuyAir(500f);
            Assert.AreEqual(60f, r.Amount, 1e-4f, "no more than the banks hold");
            Assert.AreEqual(120f, state.subAir, 1e-4f);

            state.subAir = 0f;
            state.money = 10;
            r = economy.BuyAir(120f);
            Assert.IsTrue(r.Success);
            Assert.AreEqual(0, state.money, "a partial charge spends what there is");
            Assert.AreEqual(10f / 0.85f, state.subAir, 0.6f);
            state.money = 0;
            Assert.AreEqual(TransactionStatus.InsufficientFunds, economy.BuyAir(10f).Status);
        }

        [Test]
        public void Pump_SplitCharges_CostWhatOneChargeDoes_AndTheDifficultysFuelPriceApplies()
        {
            ExpeditionState a = ExpeditionState.CreateNew(data.Config), b = ExpeditionState.CreateNew(data.Config);
            a.subAir = b.subAir = 0f;
            var ea = new EconomyService(data.Config, a);
            var eb = new EconomyService(data.Config, b);
            int a0 = a.money, b0 = b.money;
            for (int i = 0; i < 8; i++) ea.BuyAir(15f);
            eb.BuyAir(120f);
            Assert.AreEqual(b0 - b.money, a0 - a.money, 1, "eight 15 m3 charges cost what one 120 m3 charge does");

            ExpeditionState h = ExpeditionState.CreateNew(data.Config);
            var eh = new EconomyService(data.Config, h);
            Assert.IsTrue(eh.SetDifficulty(data.Hard).Success);
            Assert.AreEqual(0.85f * 1.5f, eh.AirPricePerCubicMetre, 1e-5f, "air is bought at the pump: the fuel multiplier");
        }

        [Test]
        public void Ledger_AnUpgradesExtraAirCapacityArrivesEmpty()
        {
            ExpeditionState state = ExpeditionState.CreateNew(data.Config);
            var economy = new EconomyService(data.Config, state);
            Assert.AreEqual(120f, economy.CurrentStats.airCapacity, 1e-4f);
            Assert.IsTrue(economy.BuyUpgrade(data.Flasks).Success);
            Assert.AreEqual(150f, economy.CurrentStats.airCapacity, 1e-4f, "the stat");
            Assert.AreEqual(120f, state.subAir, 1e-4f, "the new flasks arrive empty");
            Assert.AreEqual(Mathf.RoundToInt(30f * 0.85f), economy.QuoteAir(30f));
            Assert.IsTrue(economy.BuyAir(30f).Success);
            Assert.AreEqual(200f, AirModel.Bar(state.subAir, economy.CurrentStats.airCapacity), 1e-3f, "charged, the bigger bank reads 200 bar");
        }

        [Test]
        public void Save_VersionTwo_ChargesTheBanksFullWhenResumed_AndVersionThreeKeepsTheCharge()
        {
            ExpeditionState v2 = ExpeditionState.CreateNew(data.Config);
            v2.version = 2;
            string json = System.Text.RegularExpressions.Regex.Replace(JsonUtility.ToJson(v2), ",\"(subAir|airCostCarry)\":[^,}]*", string.Empty);
            StringAssert.DoesNotContain("subAir", json, "the version 2 format has no banks");
            var storage = new MemorySaveStorage();
            storage.Write(SaveSystem.DefaultSlot, json);
            var saves = new SaveSystem(storage);
            Assert.AreEqual(LoadResult.Loaded, saves.Load(out ExpeditionState loaded));
            Assert.AreEqual(ExpeditionAirUnknown, loaded.subAir, "not known until the session resumes it");
            Assert.IsTrue(new EconomyService(data.Config, loaded).Resume(1), "the resume changed the ledger");
            Assert.AreEqual(120f, loaded.subAir, 1e-4f, "charged full");

            loaded.subAir = 47.5f;
            saves.Save(loaded);
            Assert.AreEqual(LoadResult.Loaded, saves.Load(out ExpeditionState again));
            Assert.AreEqual(3, again.version);
            Assert.AreEqual(47.5f, again.subAir, 1e-4f, "a version 3 save keeps its charge");
            Assert.IsFalse(new EconomyService(data.Config, again).Resume(1), "nothing to fix up");
            Assert.AreEqual(47.5f, again.subAir, 1e-4f);
        }

        private const float ExpeditionAirUnknown = ExpeditionState.AirUnknown;
    }
}
