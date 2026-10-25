using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SubGame.Core;
using UnityEngine;

namespace SubGame.Tests
{
    /// <summary>
    /// Milestone 2's rules on their own (the chapel bot plays them through on real input): the airlock's cycle and its
    /// interlock, the anchor and the helm's held control, a ruin's loot roll, and what carrying weighs.
    /// </summary>
    public class ChapelDiveTests
    {
        private static AirlockContext AtSea(bool moored, bool innerShut, bool outerShut) => new AirlockContext(false, moored, innerShut, outerShut);

        // ------------------------------------------------------------------ the airlock

        [Test]
        public void Airlock_LockoutCycle_FloodsThenOpensTheHatchThenDrainsThenOpensTheDoor()
        {
            var a = new AirlockModel();
            Assert.IsFalse(a.CanFlood(AtSea(true, false, true), out string why), "the inner door must be shut to flood");
            StringAssert.Contains("inner door", why);
            Assert.IsFalse(a.CanOpenOuter(AtSea(true, true, true), out why), "a dry airlock keeps the hatch shut");
            StringAssert.Contains("Flood", why);

            Assert.IsTrue(a.Flood(AtSea(true, true, true)));
            Assert.AreEqual(AirlockPhase.Flooding, a.Phase);
            Assert.IsFalse(a.CanOpenOuter(AtSea(true, true, true), out why), "not while it floods");
            for (int i = 0; i < 119; i++) a.Tick(0.1f, AtSea(true, true, true));
            Assert.AreEqual(AirlockPhase.Flooding, a.Phase, "flooding takes FloodSeconds");
            a.Tick(0.2f, AtSea(true, true, true));
            Assert.AreEqual(AirlockPhase.Flooded, a.Phase);
            Assert.AreEqual(1f, a.Level, 1e-4f);
            Assert.IsTrue(a.CanOpenOuter(AtSea(true, true, true), out _), "moored, flooded, inner shut: the hatch opens");
            Assert.IsFalse(a.CanOpenInner(AtSea(true, true, true), out why), "a flooded airlock keeps the inner door shut");
            StringAssert.Contains("Drain", why);

            Assert.IsFalse(a.CanDrain(AtSea(true, true, false), out why), "the hatch must be shut to drain");
            StringAssert.Contains("outer hatch", why);
            Assert.IsTrue(a.Drain(AtSea(true, true, true)));
            Assert.IsFalse(a.CanOpenInner(AtSea(true, true, true), out _), "not while it drains");
            for (int i = 0; i < 101; i++) a.Tick(0.1f, AtSea(true, true, true));
            Assert.AreEqual(AirlockPhase.Dry, a.Phase);
            Assert.IsTrue(a.CanOpenInner(AtSea(true, true, true), out _), "dry with the hatch shut: the inner door opens");
        }

        [Test]
        public void Airlock_AtSea_NeverOpensBothDoors()
        {
            var a = new AirlockModel();
            foreach (AirlockPhase phase in new[] { AirlockPhase.Dry, AirlockPhase.Flooding, AirlockPhase.Flooded, AirlockPhase.Draining })
            {
                foreach (bool moored in new[] { false, true })
                {
                    a.Set(phase, phase == AirlockPhase.Dry ? 0f : phase == AirlockPhase.Flooded ? 1f : 0.5f);
                    Assert.IsFalse(a.CanOpenOuter(AtSea(moored, false, true), out _), $"{phase}, moored {moored}: the hatch with the inner door open");
                    Assert.IsFalse(a.CanOpenInner(AtSea(moored, true, false), out _), $"{phase}, moored {moored}: the inner door with the hatch open");
                }
            }
        }

        [Test]
        public void Airlock_UnderWay_KeepsTheHatchSealed()
        {
            var a = new AirlockModel();
            a.Set(AirlockPhase.Flooded, 1f);
            Assert.IsFalse(a.CanOpenOuter(AtSea(false, true, true), out string why));
            StringAssert.Contains("under way", why);
        }

        [Test]
        public void Airlock_Docked_StandsOpenAndAFloodedLockDrainsOnTheStationsPumps()
        {
            var a = new AirlockModel();
            var docked = new AirlockContext(true, false, false, false);
            Assert.IsTrue(a.CanOpenInner(docked, out _) && a.CanOpenOuter(docked, out _), "in the station's air both doors may stand open");
            Assert.IsFalse(a.CanFlood(docked, out _), "and nothing floods there");
            a.Set(AirlockPhase.Flooded, 1f);
            Assert.IsTrue(a.Tick(0.1f, new AirlockContext(true, false, true, true)), "a boat that docks flooded drains");
            Assert.AreEqual(AirlockPhase.Draining, a.Phase);
        }

        [Test]
        public void Airlock_ValveSpam_TurnsTheCycleRoundButNeverSkipsIt()
        {
            var a = new AirlockModel();
            var sea = AtSea(true, true, true);
            Assert.IsTrue(a.Flood(sea));
            Assert.IsFalse(a.Flood(sea), "flooding twice does nothing");
            a.Tick(3f, sea);
            Assert.IsTrue(a.Drain(sea), "turning the valve back mid-flood drains");
            Assert.AreEqual(AirlockPhase.Draining, a.Phase);
            Assert.Greater(a.Level, 0f, "from where the water was");
            Assert.IsFalse(a.CanOpenOuter(sea, out _));
            Assert.IsFalse(a.CanOpenInner(sea, out _));
        }

        // ------------------------------------------------------------------ the anchor

        [Test]
        public void Mooring_Window_ChecksPositionThenDepthThenHeadingThenSpeed()
        {
            MooringWindow w = MooringWindow.Default;
            Assert.AreEqual(MooringFault.None, MooringRules.Check(w, new Vector3(3.5f, 1f, -2f), 10f, 0.8f, out _));
            Assert.AreEqual(MooringFault.Position, MooringRules.Check(w, new Vector3(10f, 0f, 0f), 0f, 0f, out _), "too far off the quay");
            Assert.AreEqual(MooringFault.Position, MooringRules.Check(w, new Vector3(-1f, 0f, 0f), 0f, 0f, out _), "into the quay");
            Assert.AreEqual(MooringFault.Position, MooringRules.Check(w, new Vector3(3f, 0f, 9f), 0f, 0f, out _), "past the quay's end");
            Assert.AreEqual(MooringFault.TooHigh, MooringRules.Check(w, new Vector3(3f, 6.5f, 0f), 0f, 0f, out float dive));
            Assert.AreEqual(2.5f, dive, 1e-4f);
            Assert.AreEqual("Dive 3 M.", MooringRules.Describe(MooringFault.TooHigh, dive));
            Assert.AreEqual(MooringFault.TooLow, MooringRules.Check(w, new Vector3(3f, -5f, 0f), 0f, 0f, out _));
            Assert.AreEqual(MooringFault.Heading, MooringRules.Check(w, new Vector3(3f, 0f, 0f), 40f, 0f, out _));
            Assert.AreEqual(MooringFault.Speed, MooringRules.Check(w, new Vector3(3f, 0f, 0f), 0f, 1.5f, out _));
        }

        [Test]
        public void Mooring_HeightExcess_IsWhatTheDashAsksToDiveOrRise()
        {
            MooringWindow w = MooringWindow.Default;
            Assert.AreEqual(0f, MooringRules.HeightExcess(w, new Vector3(0f, 3.9f, 0f)), 1e-5f, "inside the band");
            Assert.AreEqual(2f, MooringRules.HeightExcess(w, new Vector3(0f, 6f, 0f)), 1e-5f, "2 m too high: dive 2");
            Assert.AreEqual(-1.5f, MooringRules.HeightExcess(w, new Vector3(0f, -5.5f, 0f)), 1e-5f, "1.5 m too low: rise 1.5");
            // The window's check and the dash's figures agree (pass 1: the dash had its own copy of the rule).
            Assert.AreEqual(MooringFault.TooHigh, MooringRules.Check(w, new Vector3(1f, 6f, 0f), 0f, 0f, out float dive));
            Assert.AreEqual(MooringRules.HeightExcess(w, new Vector3(1f, 6f, 0f)), dive, 1e-5f);
        }

        [Test]
        public void Airlock_SaysWhyEachDoorWaits_InEveryPhase()
        {
            var a = new AirlockModel();
            a.Set(AirlockPhase.Flooding, 0.4f);
            Assert.IsFalse(a.CanOpenInner(AtSea(true, true, true), out string why));
            StringAssert.Contains("Flooding", why, "while it floods the inner door says so, not 'flooded'");
            a.Set(AirlockPhase.Draining, 0.4f);
            Assert.IsFalse(a.CanOpenOuter(new AirlockContext(true, false, true, true), out why), "docked, the hatch waits for the pumps");
            StringAssert.Contains("pumps", why);
            a.Set(AirlockPhase.Flooded, 1f);
            Assert.IsFalse(a.CanOpenOuter(new AirlockContext(false, false, true, true, atCollar: true), out why), "the anchor running at the quay keeps it sealed");
            StringAssert.Contains("anchor", why, "and the hatch says it is the anchor, not 'under way' (pass 2)");
        }

        [Test]
        public void Mooring_AnchorDropsOnlyInTheWindowAtSea_AndLiftsOnlyWhenMoored()
        {
            Assert.IsFalse(MooringRules.CanDropAnchor(true, false, false, true, true, null, out _), "docked");
            Assert.IsFalse(MooringRules.CanDropAnchor(false, true, false, true, true, null, out _), "while the boat is being moved");
            Assert.IsFalse(MooringRules.CanDropAnchor(false, false, true, true, true, null, out _), "already moored");
            Assert.IsFalse(MooringRules.CanDropAnchor(false, false, false, false, true, null, out string why), "no collar");
            Assert.AreEqual("No mooring collar here.", why);
            Assert.IsFalse(MooringRules.CanDropAnchor(false, false, false, true, false, "Too fast. Hold still.", out why));
            Assert.AreEqual("Too fast. Hold still.", why, "out of the window it says what to fix");
            Assert.IsTrue(MooringRules.CanDropAnchor(false, false, false, true, true, null, out _));
            Assert.IsFalse(MooringRules.CanDropAnchor(false, true, false, false, true, true, null, out why), "not in the breach alarm (pass 2, R2-3)");
            StringAssert.Contains("breached", why);

            Assert.IsFalse(MooringRules.CanLiftAnchor(false, false, out _), "not moored");
            Assert.IsFalse(MooringRules.CanLiftAnchor(true, true, out _), "still winching");
            Assert.IsTrue(MooringRules.CanLiftAnchor(true, false, out _));
        }

        [Test]
        public void HoldLatch_ActsOncePerHold_AndAHoldKeptThroughAManoeuvreWaitsForRelease()
        {
            var latch = new HoldLatch();
            latch.Update(true, false, 0.25f);
            latch.Update(true, false, 0.25f);
            Assert.IsFalse(latch.Fire(0.6f), "half a second is not yet a hold");
            latch.Update(true, false, 0.25f);
            Assert.IsTrue(latch.Fire(0.6f), "held past 0.6 s, it acts");
            latch.Update(true, false, 0.25f);
            Assert.IsFalse(latch.Fire(0.6f), "once per hold");

            // Kept down through the anchor's lift and after (pass 2, R2-1): no second anchor, and no tow on a dry tank.
            latch.Update(true, true, 2.4f);
            latch.Update(true, false, 3f);
            Assert.IsFalse(latch.Fire(0.6f), "the boat free and the key still down, the spent hold drops no anchor");
            Assert.IsFalse(latch.Fire(1.8f), "nor fires the tow beacon");

            latch.Update(false, false, 0.25f);
            Assert.AreEqual(0f, latch.Held, "let go, it re-arms");
            for (int i = 0; i < 3; i++) latch.Update(true, false, 0.25f);
            Assert.IsTrue(latch.Fire(0.6f), "and the next hold acts");

            latch.Update(false, false, 0.25f);
            latch.Update(true, true, 0.25f);
            for (int i = 0; i < 4; i++) latch.Update(true, false, 0.25f);
            Assert.IsFalse(latch.Fire(0.6f), "a hold begun while the boat is busy waits for the key to be let go");

            latch.Update(false, false, 0.25f);
            latch.Update(true, false, 0.25f);
            latch.Update(true, false, 0.25f);
            latch.Interrupt();
            Assert.AreEqual(0f, latch.Held, "a menu over the helm starts the count again");
            latch.Update(true, false, 0.25f);
            Assert.IsFalse(latch.Fire(0.6f));
            latch.Update(true, false, 0.25f);
            latch.Update(true, false, 0.25f);
            Assert.IsTrue(latch.Fire(0.6f), "an unspent hold acts once the count is made up again");
        }

        // ------------------------------------------------------------------ the loot roll

        private sealed class Ruin
        {
            public readonly TestData Data = new TestData();
            public readonly ItemDefinition Light, Deep, Eagle;
            public readonly MapDefinition Map;
            public readonly List<LootPoint> Points = new List<LootPoint>();

            public Ruin(Vector2Int count, int heavyPoints = 1)
            {
                Light = Item("light", new Vector2Int(40, 60), 1f);
                Deep = Item("deep", new Vector2Int(100, 120), 2f);
                Eagle = Item("eagle", new Vector2Int(220, 320), 32f);
                Eagle.EditorSetTwoHanded(true);
                Map = ScriptableObject.CreateInstance<MapDefinition>();
                Map.EditorSetup("ruin", "Ruin", "", "", 400f, 100f, 1, true, null);
                Map.EditorSetupLoot(new Vector2(1f, 1.1f), count,
                    new List<LootEntry> { new LootEntry(Light, 10f, 0), new LootEntry(Deep, 5f, 3), new LootEntry(Eagle, 50f, 0) },
                    new List<ItemDefinition> { Eagle });
                for (int t = 0; t < 4; t++)
                for (int i = 0; i < 6; i++)
                    Points.Add(new LootPoint(t, t == 2 && i < heavyPoints));
            }

            private static ItemDefinition Item(string id, Vector2Int range, float kg)
            {
                var item = ScriptableObject.CreateInstance<ItemDefinition>();
                item.EditorSetup(id, id, "", ItemCategory.Scrap, range, 0, kg);
                return item;
            }

            public void Destroy()
            {
                Object.DestroyImmediate(Light);
                Object.DestroyImmediate(Deep);
                Object.DestroyImmediate(Eagle);
                Object.DestroyImmediate(Map);
                Data.Destroy();
            }
        }

        [Test]
        public void RuinLoot_RollsTheCountRange_OneHeavyPieceAtTheHeavyPoint_AndRespectsDepth()
        {
            var ruin = new Ruin(new Vector2Int(12, 15));
            try
            {
                var drops = new List<LootDrop>();
                for (int seed = 0; seed < 200; seed++)
                {
                    RuinLoot.Roll(ruin.Map, ruin.Points, new System.Random(seed), drops);
                    Assert.That(drops.Count, Is.InRange(12, 15), $"seed {seed}: the count");
                    Assert.AreEqual(drops.Count, drops.Select(d => d.Point).Distinct().Count(), $"seed {seed}: one piece per point");
                    Assert.AreEqual(1, drops.Count(d => d.Item == ruin.Eagle), $"seed {seed}: the guaranteed eagle, once (heavy pieces only where they fit)");
                    LootDrop eagle = drops.First(d => d.Item == ruin.Eagle);
                    Assert.IsTrue(ruin.Points[eagle.Point].Heavy, $"seed {seed}: the eagle at the heavy point");
                    foreach (LootDrop d in drops)
                    {
                        if (d.Item == ruin.Deep) Assert.AreEqual(3, ruin.Points[d.Point].Tier, $"seed {seed}: a tier-3 item only in the deepest room");
                        Vector2Int r = d.Item.ValueRange;
                        Assert.That(d.Value, Is.InRange(r.x, Mathf.RoundToInt(r.y * 1.1f)), $"seed {seed}: {d.Item.Id}'s value in its range times the band");
                    }
                }
            }
            finally
            {
                ruin.Destroy();
            }
        }

        [Test]
        public void RuinLoot_SameSeedSameRuin_AndTheCountIsCappedByThePoints()
        {
            var ruin = new Ruin(new Vector2Int(30, 40));
            try
            {
                var a = new List<LootDrop>();
                var b = new List<LootDrop>();
                RuinLoot.Roll(ruin.Map, ruin.Points, new System.Random(7), a);
                RuinLoot.Roll(ruin.Map, ruin.Points, new System.Random(7), b);
                CollectionAssert.AreEqual(a.Select(d => (d.Point, d.Item, d.Value)).ToList(), b.Select(d => (d.Point, d.Item, d.Value)).ToList(), "the same seed rolls the same ruin");
                Assert.AreEqual(ruin.Points.Count, a.Count, "never more pieces than points");
            }
            finally
            {
                ruin.Destroy();
            }
        }

        [Test]
        public void RuinLoot_NoHeavyPoint_LeavesTheHeavyPieceOut()
        {
            var ruin = new Ruin(new Vector2Int(12, 15), heavyPoints: 0);
            try
            {
                var drops = new List<LootDrop>();
                RuinLoot.Roll(ruin.Map, ruin.Points, new System.Random(3), drops);
                Assert.IsFalse(drops.Any(d => d.Item == ruin.Eagle), "a two-handed piece never lies where it cannot fit");
            }
            finally
            {
                ruin.Destroy();
            }
        }

        // ------------------------------------------------------------------ carrying

        [Test]
        public void Carry_HeavyPieceTakesBothHands_AndWeightSlowsTheDiver()
        {
            var data = new TestData();
            var eagle = ScriptableObject.CreateInstance<ItemDefinition>();
            try
            {
                eagle.EditorSetup("eagle", "Eagle", "", ItemCategory.Scrap, new Vector2Int(220, 320), 0, 32f);
                eagle.EditorSetTwoHanded(true);
                GameConfig config = data.Config;
                config.EditorSetupCarry(0.012f, 0.5f);
                Assert.AreEqual(config.CarrySlots, CarryModel.SlotsFor(config, eagle), "both hands: every slot");
                Assert.AreEqual(1, CarryModel.SlotsFor(config, data.Gear));
                Assert.IsTrue(CarryModel.CanAdd(config, 0, eagle), "empty-handed it can be lifted");
                Assert.IsFalse(CarryModel.CanAdd(config, 1, eagle), "not with anything else in hand");
                Assert.IsFalse(CarryModel.CanAdd(config, config.CarrySlots, data.Gear), "and nothing goes on top of it");
                Assert.IsTrue(CarryModel.CanAdd(config, config.CarrySlots - 1, data.Gear));

                Assert.AreEqual(1f, CarryModel.SpeedFactor(config, 0f), 1e-5f);
                Assert.AreEqual(1f - 2f * 0.012f, CarryModel.SpeedFactor(config, 2f), 1e-5f, "a gear barely shows");
                Assert.AreEqual(1f - 32f * 0.012f, CarryModel.SpeedFactor(config, 32f), 1e-5f, "the eagle costs 38 %");
                Assert.AreEqual(0.5f, CarryModel.SpeedFactor(config, 100f), 1e-5f, "never below the floor");
                Assert.Less(CarryModel.SpeedFactor(config, 10f), CarryModel.SpeedFactor(config, 5f), "heavier is slower");
            }
            finally
            {
                Object.DestroyImmediate(eagle);
                data.Destroy();
            }
        }
    }
}
