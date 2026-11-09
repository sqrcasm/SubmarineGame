using System.Collections.Generic;
using SubGame.Core;
using UnityEngine;

namespace SubGame.Tests
{
    /// <summary>Builds an isolated in-memory GameConfig so tests never depend on the tunable assets in Assets/Data.</summary>
    internal sealed class TestData
    {
        public GameConfig Config;
        public SubmarineStatsDefinition Stats;
        public DifficultyDefinition Normal;
        public DifficultyDefinition Hard;
        public UpgradeDefinition Hull;
        public UpgradeDefinition Tanks;
        public UpgradeDefinition Engine;
        public UpgradeDefinition Flasks;
        public ItemDefinition Gear;
        public ItemDefinition Flare;
        public MapDefinition Trench;
        public MapDefinition Locked;
        private readonly List<Object> created = new List<Object>();

        public TestData(int startingMoney = 600)
        {
            Stats = Make<SubmarineStatsDefinition>();
            Normal = Make<DifficultyDefinition>();
            Normal.EditorSetup("normal", "Normal", "", 1f, 1f, 1f, 1f, 1f);
            Hard = Make<DifficultyDefinition>();
            Hard.EditorSetup("hard", "Hard", "", 1.5f, 0.5f, 1.5f, 1.3f, 1.25f, 1.25f);

            Hull = Make<UpgradeDefinition>();
            Hull.EditorSetup("hull", "Hull Plating", "", new[]
            {
                new UpgradeDefinition.Tier { cost = 300, modifiers = new[] { new StatModifier(SubStat.MaxHull, ModifierOp.Add, 25f) } },
                new UpgradeDefinition.Tier { cost = 700, modifiers = new[] { new StatModifier(SubStat.MaxHull, ModifierOp.Add, 60f) } }
            });
            Tanks = Make<UpgradeDefinition>();
            Tanks.EditorSetup("tanks", "Reserve Tanks", "", new[]
            {
                new UpgradeDefinition.Tier { cost = 250, modifiers = new[] { new StatModifier(SubStat.FuelCapacity, ModifierOp.AddPercent, 0.5f) } }
            });
            Engine = Make<UpgradeDefinition>();
            Engine.EditorSetup("engine", "Engine Tuning", "", new[]
            {
                new UpgradeDefinition.Tier
                {
                    cost = 400,
                    modifiers = new[]
                    {
                        new StatModifier(SubStat.EngineThrust, ModifierOp.AddPercent, 0.2f),
                        new StatModifier(SubStat.FuelEfficiency, ModifierOp.Add, 0.25f)
                    }
                }
            });

            // Milestone 3: an upgrade on the air banks' capacity.
            Flasks = Make<UpgradeDefinition>();
            Flasks.EditorSetup("flasks", "Air Flasks", "", new[]
            {
                new UpgradeDefinition.Tier { cost = 100, modifiers = new[] { new StatModifier(SubStat.AirCapacity, ModifierOp.Add, 30f) } }
            });

            Gear = Make<ItemDefinition>();
            Gear.EditorSetup("scrap_gear", "Brass Gear", "", ItemCategory.Scrap, new Vector2Int(40, 60), 0, 2f);
            Flare = Make<ItemDefinition>();
            Flare.EditorSetup("supply_flare", "Flare", "", ItemCategory.Supply, Vector2Int.zero, 35, 0.3f);

            Trench = Make<MapDefinition>();
            Trench.EditorSetup("trench", "Test Trench", "", "", 400f, 200f, 1, true, null);
            Locked = Make<MapDefinition>();
            Locked.EditorSetup("basilica", "Sunken Basilica", "", "", 900f, 400f, 3, false, null);

            Config = Make<GameConfig>();
            Config.EditorSetup(startingMoney, 0.5f, 1f, 2f, 4f, 4, Stats,
                new List<ItemDefinition> { Gear, Flare }, new List<ItemDefinition> { Flare },
                new List<UpgradeDefinition> { Hull, Tanks, Engine, Flasks }, new List<MapDefinition> { Trench, Locked },
                new List<DifficultyDefinition> { Normal, Hard }, Normal, Trench);
            // The contract as the milestone 1 brief states it: Q1 1,000, x1.5 to the nearest 50, three dives, solo x0.6,
            // two x0.85, three or more x1, Marta 65 %, the Company 100 %, overtime 20 %. (The tuned data in Assets/Data
            // grows x1.8; BalanceSimulation checks that. These tests check the arithmetic, and x1.5 has a midpoint.)
            Config.EditorSetupContract(1000, 1.5f, 50, 3, new[] { 0.6f, 0.85f, 1f }, 0.65f, 1f, 0.2f);
            Config.EditorSetupTow(0.25f, 60, 0.1f);
        }

        private T Make<T>() where T : ScriptableObject
        {
            var instance = ScriptableObject.CreateInstance<T>();
            created.Add(instance);
            return instance;
        }

        public void Destroy()
        {
            foreach (Object o in created) Object.DestroyImmediate(o);
        }
    }
}
