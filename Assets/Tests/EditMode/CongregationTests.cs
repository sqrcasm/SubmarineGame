using System.Collections.Generic;
using NUnit.Framework;
using SubGame.Core;
using UnityEngine;

namespace SubGame.Tests
{
    /// <summary>
    /// Milestone 4's rules on their own (the congregation bot plays them on real input in the chapel): the lamp's cone and a
    /// flare's light that hold a figure, the live figures' roll, their poses, the reach that takes a diver, a flare's burn,
    /// and the flare pouch and the bundle the stores sell.
    /// </summary>
    public class CongregationTests
    {
        private TestData data;

        [SetUp]
        public void SetUp() => data = new TestData();

        [TearDown]
        public void TearDown() => data.Destroy();

        // ------------------------------------------------------------------ the light that holds a figure

        [Test]
        public void Lamp_HoldsWhatIsInItsCone_WithinItsReach()
        {
            Vector3 lamp = Vector3.zero, axis = Vector3.forward;
            Assert.IsTrue(CongregationRules.InCone(lamp, axis, 10f, 26f, new Vector3(0f, 0f, 9.9f)), "straight ahead, inside the reach");
            Assert.IsFalse(CongregationRules.InCone(lamp, axis, 10f, 26f, new Vector3(0f, 0f, 10.1f)), "straight ahead, past the reach");
            Assert.IsFalse(CongregationRules.InCone(lamp, axis, 10f, 26f, new Vector3(0f, 0f, -2f)), "behind the lamp");
            // 25 and 27 degrees off the beam, 5 m out.
            Vector3 in25 = Quaternion.Euler(0f, 25f, 0f) * Vector3.forward * 5f;
            Vector3 out27 = Quaternion.Euler(0f, 27f, 0f) * Vector3.forward * 5f;
            Assert.IsTrue(CongregationRules.InCone(lamp, axis, 10f, 26f, in25), "25 degrees off a 26 degree half-angle");
            Assert.IsFalse(CongregationRules.InCone(lamp, axis, 10f, 26f, out27), "27 degrees off it");
            // The axis needn't be a unit vector; a zero one lights nothing.
            Assert.IsTrue(CongregationRules.InCone(lamp, axis * 3f, 10f, 26f, in25), "a long axis");
            Assert.IsFalse(CongregationRules.InCone(lamp, Vector3.zero, 10f, 26f, in25), "no axis");
        }

        [Test]
        public void Flare_HoldsWhatIsWithinItsRadius()
        {
            Vector3 flare = new Vector3(2f, 0.1f, 3f);
            Assert.IsTrue(CongregationRules.InFlare(flare, 6f, flare + new Vector3(4f, 1.5f, 3.9f)), "5.8 m off");
            Assert.IsFalse(CongregationRules.InFlare(flare, 6f, flare + new Vector3(4f, 1.5f, 4.3f)), "6.1 m off");
        }

        [Test]
        public void Samples_AreTheHoodChestAndKnees_LowerForAKneeler()
        {
            Assert.AreEqual(3, CongregationRules.Samples);
            for (int i = 0; i < CongregationRules.Samples; i++)
            {
                Assert.Greater(CongregationRules.SampleHeight(FigurePose.Standing, i), CongregationRules.SampleHeight(FigurePose.Kneeling, i), $"sample {i}");
                Assert.Greater(CongregationRules.SampleHeight(FigurePose.Kneeling, i), 0.2f, $"sample {i} above the floor");
            }

            Assert.AreEqual(CongregationRules.SampleHeight(FigurePose.Standing, 0), CongregationRules.SampleHeight(FigurePose.Reaching, 0), "a reacher is as tall");
        }

        // ------------------------------------------------------------------ the live figures

        [Test]
        public void Roll_PicksDistinctSpots_EachEquallyOften()
        {
            var rng = new System.Random(7);
            var picked = new List<int>();
            var counts = new int[6];
            const int rolls = 6000;
            for (int r = 0; r < rolls; r++)
            {
                CongregationRules.PickLive(6, 3, rng, picked);
                Assert.AreEqual(3, picked.Count);
                for (int i = 0; i < picked.Count; i++)
                {
                    Assert.That(picked[i], Is.InRange(0, 5));
                    if (i > 0) Assert.Greater(picked[i], picked[i - 1], "distinct, in order");
                    counts[picked[i]]++;
                }
            }

            // Each spot is live half the time (3 of 6), within 5 points.
            foreach (int c in counts) Assert.That(c / (float)rolls, Is.InRange(0.45f, 0.55f));
        }

        [Test]
        public void Roll_NeverPicksMoreThanThereAre_AndTheSameSeedPicksTheSame()
        {
            var picked = new List<int>();
            CongregationRules.PickLive(2, 5, new System.Random(1), picked);
            CollectionAssert.AreEqual(new[] { 0, 1 }, picked);
            CongregationRules.PickLive(0, 3, new System.Random(1), picked);
            Assert.AreEqual(0, picked.Count);
            var a = new List<int>();
            var b = new List<int>();
            CongregationRules.PickLive(6, 3, new System.Random(42), a);
            CongregationRules.PickLive(6, 3, new System.Random(42), b);
            CollectionAssert.AreEqual(a, b);
        }

        [Test]
        public void Roll_ShuffleIsAnOrderOfEverySpot()
        {
            var order = new List<int>();
            CongregationRules.Shuffle(6, new System.Random(3), order);
            var sorted = new List<int>(order);
            sorted.Sort();
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4, 5 }, sorted, "every spot once, in a roll's order of preference");
        }

        [Test]
        public void Samples_AReachersHandsAreOutInFront()
        {
            Assert.AreEqual(3, CongregationRules.SampleCount(FigurePose.Standing));
            Assert.AreEqual(3, CongregationRules.SampleCount(FigurePose.Kneeling));
            Assert.AreEqual(4, CongregationRules.SampleCount(FigurePose.Reaching), "the hands too (pass 1, R1-1)");
            Vector3 at = new Vector3(5f, -60f, 10f);
            Vector3 hands = CongregationRules.SamplePoint(FigurePose.Reaching, 3, at, Vector3.right);
            Assert.AreEqual(0.75f, hands.x - at.x, 1e-4f, "out in front, where the model's hands are");
            Assert.AreEqual(1.22f, hands.y - at.y, 1e-4f);
            Assert.AreEqual(at + Vector3.up * 1.6f, CongregationRules.SamplePoint(FigurePose.Standing, 0, at, Vector3.right), "the hood");
        }

        [Test]
        public void Wake_IsTheStirsTimeOnSiteToUneasy()
        {
            // GameplayLoop §6.2: +2 a minute × threat × aggression, Uneasy at 25 (pass 1, P1-1).
            Assert.AreEqual(6.25f, CongregationRules.WakeMinutes(25f, 2f, 2, 1f), 1e-3f, "the chapel on Diver");
            Assert.AreEqual(10.42f, CongregationRules.WakeMinutes(25f, 2f, 2, 0.6f), 0.01f, "on Salvager");
            Assert.AreEqual(3.91f, CongregationRules.WakeMinutes(25f, 2f, 2, 1.6f), 0.01f, "on Abyssal");
            Assert.AreEqual(4.17f, CongregationRules.WakeMinutes(25f, 2f, 3, 1f), 0.01f, "a threat-3 ruin on Diver");
            Assert.Greater(CongregationRules.WakeMinutes(25f, 2f, 2, 0f), 0f, "no aggression is a very long wait, not a crash");
        }

        [Test]
        public void Pose_AtRestItsOwn_ThenStanding_ThenReachingWhenClose()
        {
            Assert.AreEqual(FigurePose.Kneeling, CongregationRules.PoseFor(FigurePose.Kneeling, false, 1f, 3f), "a kneeler that hasn't moved kneels");
            Assert.AreEqual(FigurePose.Standing, CongregationRules.PoseFor(FigurePose.Kneeling, true, 8f, 3f), "once it has moved it stands");
            Assert.AreEqual(FigurePose.Reaching, CongregationRules.PoseFor(FigurePose.Kneeling, true, 2.9f, 3f), "close, it reaches");
            Assert.AreEqual(FigurePose.Standing, CongregationRules.PoseFor(FigurePose.Standing, false, 0.5f, 3f), "a statue stays a statue");
        }

        [Test]
        public void Take_WithinReachAcrossTheFloor_NotThroughACeiling()
        {
            Vector3 figure = new Vector3(10f, -60f, 20f);
            Assert.IsTrue(CongregationRules.CanTake(figure, figure + new Vector3(0.6f, 0.2f, 0.6f), 0.9f, 1.5f), "0.85 m off, a step up");
            Assert.IsFalse(CongregationRules.CanTake(figure, figure + new Vector3(0.7f, 0f, 0.7f), 0.9f, 1.5f), "0.99 m off");
            Assert.IsFalse(CongregationRules.CanTake(figure, figure + new Vector3(0f, -3.5f, 0f), 0.9f, 1.5f), "in the crypt under it");
        }

        // ------------------------------------------------------------------ flares

        [Test]
        public void Flare_FlaresUp_BurnsSteady_FailsOverItsLastSeconds()
        {
            Assert.AreEqual(0f, FlareModel.Brightness(-0.1f, 60f), "not struck");
            Assert.AreEqual(1f, FlareModel.Brightness(0.3f, 60f), 1e-4f, "full in a quarter of a second");
            Assert.AreEqual(1f, FlareModel.Brightness(30f, 60f), 1e-4f, "steady");
            float late = FlareModel.Brightness(58f, 60f);
            Assert.That(late, Is.InRange(0.5f, 0.75f), "failing two seconds from the end");
            Assert.AreEqual(0f, FlareModel.Brightness(60f, 60f), "out");
            // It holds while it gives any light (pass 1, R1-4: it used to stop a second early, still 45 % bright).
            Assert.IsFalse(FlareModel.Holds(0.0005f, 60f), "not before it has caught");
            Assert.IsTrue(FlareModel.Holds(0.05f, 60f), "caught at once");
            Assert.IsTrue(FlareModel.Holds(30f, 60f));
            Assert.IsTrue(FlareModel.Holds(59.5f, 60f), "still holding as it fails, while it gives light");
            Assert.IsTrue(FlareModel.Holds(59.98f, 60f), "its last glimmer");
            Assert.IsFalse(FlareModel.Holds(60f, 60f), "out");
        }

        [Test]
        public void Pouch_FillsFromTheStores_UpToWhatItHolds()
        {
            ExpeditionState state = ExpeditionState.CreateNew(data.Config);
            state.AddStores(FlareModel.ItemId, 6);
            Assert.AreEqual(4, FlareModel.TopUp(state, 0, 4), "four of six");
            Assert.AreEqual(2, state.GetStoreCount(FlareModel.ItemId));
            Assert.AreEqual(4, FlareModel.TopUp(state, 3, 4), "one more for a pouch with three");
            Assert.AreEqual(1, state.GetStoreCount(FlareModel.ItemId));
            Assert.AreEqual(1, FlareModel.TopUp(state, 0, 4), "the stores run out");
            Assert.AreEqual(0, state.GetStoreCount(FlareModel.ItemId));
            Assert.AreEqual(4, FlareModel.TopUp(state, 4, 4), "a full pouch takes none");
            Assert.AreEqual(0, FlareModel.TopUp(null, 0, 4), "no state, no flares");
        }

        [Test]
        public void Bundle_PutsSixFlaresInTheStores()
        {
            data.Flare.EditorSetUnits(6, "flares");
            ExpeditionState state = ExpeditionState.CreateNew(data.Config);
            var economy = new EconomyService(data.Config, state);
            int money = state.money;
            TransactionResult r = economy.BuySupply(data.Flare);
            Assert.IsTrue(r.Success, r.Message);
            Assert.AreEqual(6, state.GetStoreCount(data.Flare.Id));
            Assert.AreEqual(money - data.Flare.BuyPrice, state.money);
            StringAssert.Contains("6 flares", r.Message);
            economy.BuySupply(data.Flare, 2);
            Assert.AreEqual(18, state.GetStoreCount(data.Flare.Id), "two more bundles");
        }

        [Test]
        public void Defaults_ATakeIsCloserThanAReach_AndAFigureOutwalksTheLeadBoots()
        {
            GameConfig c = data.Config;
            Assert.Less(c.FigureTakeReach, c.FigureReachPose, "it reaches out before it can take");
            Assert.Greater(c.FigureSpeed, 0.62f * 2f, "more than twice the lead boots' 0.62 m/s on the bottom");
            Assert.Greater(c.FlareBurnSeconds, 10f);
            Assert.Greater(c.FlarePouch, 0);
        }
    }
}
