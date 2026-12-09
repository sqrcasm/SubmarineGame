using System.Collections.Generic;
using System.Linq;
using SubGame.Core;
using UnityEditor;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Creates (or refreshes in place, keeping GUIDs) every gameplay ScriptableObject: items, upgrades, maps,
    /// difficulties, the hull stats, the water look and the GameConfig that ties them together.
    /// </summary>
    public static class DataAssetBuilder
    {
        public const string Root = "Assets/Data";
        public const string ConfigPath = Root + "/GameConfig.asset";

        private struct ItemSpec
        {
            public string Id, Name, Desc, Mesh;
            public ItemCategory Category;
            public Vector2Int Value;
            public int Price;
            public float Kg;
            public bool NotStocked;
            public bool TwoHanded;
            public int Units;
            public string UnitLabel;
        }

        public static readonly (string id, string mesh)[] ScrapMeshes =
        {
            ("scrap_brass_gear", "SM_Scrap_BrassGear"),
            ("scrap_copper_coil", "SM_Scrap_CopperCoil"),
            ("scrap_compass", "SM_Scrap_Compass"),
            ("scrap_pressure_gauge", "SM_Scrap_PressureGauge"),
            ("scrap_idol", "SM_Scrap_Idol"),
            ("scrap_lantern", "SM_Scrap_Lantern"),
            // The Sunken Chapel's own pieces (milestone 2).
            ("scrap_chalice", "SM_Scrap_Chalice"),
            ("scrap_thurible", "SM_Scrap_Thurible"),
            ("scrap_lectern_eagle", "SM_Scrap_LecternEagle"),
        };

        private static readonly ItemSpec[] Items =
        {
            new ItemSpec { Id = "scrap_brass_gear", Name = "Brass Gear", Desc = "Heavy, toothed, still greased. Foundries pay by the kilo.", Category = ItemCategory.Scrap, Value = new Vector2Int(30, 55), Kg = 6f },
            new ItemSpec { Id = "scrap_copper_coil", Name = "Copper Coil", Desc = "Hand-wound windings from a drowned dynamo.", Category = ItemCategory.Scrap, Value = new Vector2Int(40, 70), Kg = 4f },
            new ItemSpec { Id = "scrap_compass", Name = "Ship's Compass", Desc = "Gimballed binnacle compass. The needle won't settle.", Category = ItemCategory.Scrap, Value = new Vector2Int(70, 110), Kg = 3f },
            new ItemSpec { Id = "scrap_pressure_gauge", Name = "Pressure Gauge", Desc = "Pegged past the red. Somebody went too deep.", Category = ItemCategory.Scrap, Value = new Vector2Int(45, 80), Kg = 2f },
            new ItemSpec { Id = "scrap_idol", Name = "Verdigris Idol", Desc = "Many-eyed and faintly warm. The buyers ask no questions.", Category = ItemCategory.Scrap, Value = new Vector2Int(150, 260), Kg = 5f },
            new ItemSpec { Id = "scrap_lantern", Name = "Storm Lantern", Desc = "Brass hurricane lamp, glass intact. A small mercy.", Category = ItemCategory.Scrap, Value = new Vector2Int(35, 60), Kg = 2f },
            // The chapel's pieces (milestone 2, GameplayLoop §8: ruin-specific scrap). The eagle is the heavy one: both hands,
            // every slot, and at 32 kg it slows its carrier by more than a third (CarryModel).
            new ItemSpec { Id = "scrap_chalice", Name = "Gilt Chalice", Desc = "Silver-gilt, the bowl still bright inside. Somebody kept polishing it after the water came in.", Category = ItemCategory.Scrap, Value = new Vector2Int(70, 120), Kg = 1.2f },
            new ItemSpec { Id = "scrap_thurible", Name = "Thurible", Desc = "A censer on three chains. The lid is packed with something that isn't incense.", Category = ItemCategory.Scrap, Value = new Vector2Int(45, 85), Kg = 2.5f },
            new ItemSpec { Id = "scrap_lectern_eagle", Name = "Lectern Eagle", Desc = "Brass, wings spread to carry the Book, broken off its column. Both hands, and mind your back.", Category = ItemCategory.Scrap, Value = new Vector2Int(220, 320), Kg = 32f, TwoHanded = true },
            new ItemSpec { Id = "supply_patch_kit", Name = "Hull Patch Kit", Desc = "Rivets, sealant and a prayer. The crew patches the worst leak when the hull drops below a third (+25 %).", Category = ItemCategory.Supply, Price = 80, Kg = 8f },
            // Stocked from milestone 4: a bundle puts six flares in the stores, and each diver's pouch draws up to four from
            // them whenever the diver is dry in good air (D-145). A flare holds the Congregation (GameplayLoop §7).
            new ItemSpec { Id = "supply_flares", Name = "Flare Bundle", Desc = "Six magnesium flares. Each diver's pouch takes four from the stores. Stone does not move in their light.", Category = ItemCategory.Supply, Price = 35, Kg = 2f, Units = 6, UnitLabel = "flares" },
            // Not stocked (CR-22): nothing in the game uses them yet, so the locker doesn't sell them. The assets stay.
            new ItemSpec { Id = "supply_lamp_cells", Name = "Spare Lamp Cells", Desc = "Fresh accumulator cells for the hand lamps.", Category = ItemCategory.Supply, Price = 45, Kg = 3f, NotStocked = true },
            new ItemSpec { Id = "supply_rations", Name = "Ration Crate", Desc = "Tinned fish, hard tack, chicory. Morale is a resource.", Category = ItemCategory.Supply, Price = 20, Kg = 10f, NotStocked = true },
        };

        public static GameConfig Build()
        {
            BuildUtil.EnsureFolder(Root + "/Items");
            BuildUtil.EnsureFolder(Root + "/Upgrades");
            BuildUtil.EnsureFolder(Root + "/Maps");
            BuildUtil.EnsureFolder(Root + "/Difficulty");

            var stats = BuildUtil.LoadOrCreate<SubmarineStatsDefinition>(Root + "/SubStats_Explorer.asset");
            var water = BuildUtil.LoadOrCreate<WaterEnvironmentProfile>(Root + "/WaterProfile_Default.asset");
            ConfigureWater(water);

            var allItems = new List<ItemDefinition>();
            var stock = new List<ItemDefinition>();
            foreach (ItemSpec spec in Items)
            {
                var item = BuildUtil.LoadOrCreate<ItemDefinition>($"{Root}/Items/{spec.Id}.asset");
                item.EditorSetup(spec.Id, spec.Name, spec.Desc, spec.Category, spec.Value, spec.Price, spec.Kg);
                item.EditorSetTwoHanded(spec.TwoHanded);
                item.EditorSetUnits(spec.Units > 0 ? spec.Units : 1, spec.UnitLabel);
                EditorUtility.SetDirty(item);
                allItems.Add(item);
                if (spec.Category == ItemCategory.Supply && !spec.NotStocked) stock.Add(item);
            }

            var upgrades = new List<UpgradeDefinition>
            {
                Upgrade("upg_hull", "Hull Plating", "Doubled riveted plates over the pressure hull. More to dent before it gives.",
                    T(350, "+25 hull, 10% less damage", M(SubStat.MaxHull, ModifierOp.Add, 25f), M(SubStat.DamageResistance, ModifierOp.Add, 0.10f)),
                    T(700, "+55 hull, 20% less damage", M(SubStat.MaxHull, ModifierOp.Add, 55f), M(SubStat.DamageResistance, ModifierOp.Add, 0.20f)),
                    T(1300, "+90 hull, 30% less damage", M(SubStat.MaxHull, ModifierOp.Add, 90f), M(SubStat.DamageResistance, ModifierOp.Add, 0.30f))),
                Upgrade("upg_engine", "Engine Overhaul", "Rebored cylinders and a coarser screw. Pushes harder, runs faster.",
                    T(400, "+15% thrust, +10% top speed", M(SubStat.EngineThrust, ModifierOp.AddPercent, 0.15f), M(SubStat.MaxSpeed, ModifierOp.AddPercent, 0.10f)),
                    T(850, "+30% thrust, +20% top speed", M(SubStat.EngineThrust, ModifierOp.AddPercent, 0.30f), M(SubStat.MaxSpeed, ModifierOp.AddPercent, 0.20f)),
                    T(1500, "+50% thrust, +30% top speed", M(SubStat.EngineThrust, ModifierOp.AddPercent, 0.50f), M(SubStat.MaxSpeed, ModifierOp.AddPercent, 0.30f))),
                Upgrade("upg_tanks", "Auxiliary Tanks", "Saddle tanks strapped along the keel. Range is life.",
                    T(300, "+80 L capacity", M(SubStat.FuelCapacity, ModifierOp.Add, 80f)),
                    T(650, "+180 L capacity", M(SubStat.FuelCapacity, ModifierOp.Add, 180f)),
                    T(1100, "+320 L capacity", M(SubStat.FuelCapacity, ModifierOp.Add, 320f))),
                Upgrade("upg_lamps", "Arc-Lamp Headlights", "Carbon-arc lamps behind thicker lenses. See it before it sees you.",
                    T(250, "+12 m reach, +30% output", M(SubStat.LightRange, ModifierOp.Add, 12f), M(SubStat.LightIntensity, ModifierOp.AddPercent, 0.30f)),
                    T(600, "+24 m reach, +60% output", M(SubStat.LightRange, ModifierOp.Add, 24f), M(SubStat.LightIntensity, ModifierOp.AddPercent, 0.60f))),
                Upgrade("upg_economizer", "Fuel Economizer", "A governor and a better injector pump. Fewer liters per league.",
                    T(450, "12% lower fuel burn", M(SubStat.FuelEfficiency, ModifierOp.Add, 0.12f)),
                    T(900, "25% lower fuel burn", M(SubStat.FuelEfficiency, ModifierOp.Add, 0.25f))),
                Upgrade("upg_sonar", "Hydrophone Array", "Wider ears on the hull. Hear the ruins, and what lives in them.",
                    T(300, "+80 m sonar range", M(SubStat.SonarRange, ModifierOp.Add, 80f)),
                    T(700, "+200 m sonar range", M(SubStat.SonarRange, ModifierOp.Add, 200f))),
            };

            // The chapel is built in the station scene at its marker (ChapelBuilder, D-108), so it loads no scene of its own.
            var maps = new List<MapDefinition>
            {
                Map("map_chapel", "The Sunken Chapel", "A drowned seminary on the shelf edge. Shallow enough for a first salvage run.", string.Empty, 420f, 140f, 2, true, water),
                Map("map_foundry", "Drowned Foundry", "Furnaces and gantries down the slope. Something keeps the boilers warm.", "Ruin_Foundry", 950f, 260f, 3, true, water),
                Map("map_cathedral", "Trench Cathedral", "Uncharted. The hydrophones pick up singing.", "Ruin_Cathedral", 2100f, 640f, 5, false, water),
            };

            // The ruins' salvage (milestone 2, GameplayLoop §8). The chapel holds 14-17 pieces a dive, the eagle among them:
            // commons near the porch, the censers and gauges from the nave on, the chalices and the compass from the
            // chancel, the idol only in the crypt, so the best of it lies deepest. Its band, x0.8-0.9, is from the balance
            // simulation on the real ruin and timed trips (D-117): the intended crew's dive grosses about $900, inside §8's
            // $800-1,000, and Q3 still needs the foundry. The foundry's band is §8's 2-2.5x; its table waits for its ruin
            // (milestone 8).
            ItemDefinition I(string itemId) => allItems.First(i => i.Id == itemId);
            maps[0].EditorSetupLoot(new Vector2(0.8f, 0.9f), new Vector2Int(14, 17), new List<LootEntry>
            {
                new LootEntry(I("scrap_lantern"), 14f, 0),
                new LootEntry(I("scrap_brass_gear"), 12f, 0),
                new LootEntry(I("scrap_copper_coil"), 9f, 0),
                new LootEntry(I("scrap_pressure_gauge"), 8f, 1),
                new LootEntry(I("scrap_thurible"), 12f, 1),
                new LootEntry(I("scrap_compass"), 6f, 2),
                new LootEntry(I("scrap_chalice"), 9f, 2),
                new LootEntry(I("scrap_idol"), 3f, 3),
            }, new List<ItemDefinition> { I("scrap_lectern_eagle") });
            maps[1].EditorSetupLoot(new Vector2(1.8f, 2.3f), new Vector2Int(14, 18), new List<LootEntry>(), new List<ItemDefinition>());
            // The monster rosters (GameplayLoop §12). The chapel's Congregation (milestone 4, D-143): three of its seven
            // interior stone figures are alive on a dive, picked at every launch. The foundry's Stoker waits for milestone 8.
            maps[0].EditorSetupRoster(3);
            maps[1].EditorSetupRoster(0);
            maps[2].EditorSetupRoster(0);

            // The last column is the quota multiplier (milestone 1): it compounds with the scrap price multiplier.
            var difficulties = new List<DifficultyDefinition>
            {
                Difficulty("diff_salvager", "Salvager", "Forgiving seas: cheaper fuel, better prices, softer knocks, lazier monsters, lighter quotas.", 0.8f, 1.2f, 0.6f, 0.7f, 0.85f, 0.85f),
                Difficulty("diff_diver", "Diver", "The intended experience.", 1f, 1f, 1f, 1f, 1f, 1f),
                Difficulty("diff_abyssal", "Abyssal", "Dear fuel, stingy buyers, brittle hulls, hungry things and a hungrier Company.", 1.35f, 0.85f, 1.6f, 1.4f, 1.2f, 1.2f),
            };

            var config = BuildUtil.LoadOrCreate<GameConfig>(ConfigPath);
            // Fuel $1.50 a litre (D-135, the owner's call from milestone 2's hauls; it was $2).
            config.EditorSetup(600, 0.7f, 1f, 1.5f, 4f, 4, stats, allItems, stock, upgrades, maps, difficulties, difficulties[1], maps[0]);
            // The contract (GameplayLoop §3, milestone 1): Q1 1,000, then x1.8 to the nearest 50 (1,800, 3,250, 5,850);
            // three dives a cycle; quota x0.65 solo and for two, x1 for three or more (D-136: one diver out either way, and
            // with the air banks one diver out gets 0.7 minutes more on site than three; it was x0.6 and x0.85); Marta pays
            // 65 %, the Company 100 % on audit day; overtime 20 % of the overshoot. The growth was x1.5 in the design; the
            // balance simulation found that three good chapel dives (about $2,700 at the Company rate) carried x1.5's Q3 of
            // $2,250 in 97 % of runs, so Q3 didn't need the foundry. At x1.8 a chapel-only crew makes Q3 in 1 % (Pass 1, B-1).
            config.EditorSetupContract(1000, 1.8f, 50, 3, new[] { 0.65f, 0.65f, 1f }, 0.65f, 1f, 0.2f);
            // The emergency tow (CR-05, D-13): a quarter of the funds, at least $60. A breached hull is patched to 10 % for
            // it (PT-017, D-49).
            config.EditorSetupTow(0.25f, 60, 0.1f);
            // Carrying (GameplayLoop §6.5, milestone 2): each kilogram takes 1.2 % off the diver's speed, down to half. Four
            // commons (about 12-20 kg) leave 76-86 %; the 32 kg eagle leaves 62 %.
            config.EditorSetupCarry(0.012f, 0.5f);
            // The air banks (GameplayLoop §6.1, milestone 3, D-123): a new crew starts charged; $0.85 a cubic metre (a full
            // charge of the 120 m3 base bank is $102); the boat draws 6 m3/min at sea whoever is aboard, a diver in the water
            // 29 L/min at the surface (a diver at rest) times the absolute pressure, 1 + depth / 10 m; the recall horn at 25 %,
            // again every minute while divers are out. Solved on §6.1's targets: 12 minutes on site at the chapel and 9 at the
            // foundry for a crew of three, a solo diver within a minute of them (D-123).
            config.EditorSetupAir(1f, 0.85f, 6f, 0.029f, 10f, 0.25f, 60f);
            // At zero (D-124): a 60 s bail-out bottle (recharged in 10 s); a stale cabin is a headache for 90 s, then harm
            // fills the distress meter in 120 s; drowning fills it in 15 s; fresh air drains it in 20 s.
            config.EditorSetupBreath(60f, 10f, 90f, 120f, 15f, 20f);
            // The Congregation (GameplayLoop §7, milestone 4, D-143, D-144): an unlit figure walks 1.4 m/s, a little over
            // twice the lead boots' 0.62 on the bottom, so a diver can't outwalk one but has a few seconds to look away;
            // it takes a diver from 0.9 m and reaches out from 3 m. A helmet lamp holds one wherever its light reaches it (the
            // lamp's own cone, 14 m and 62 degrees across: DiverController.LampReach); a flare holds everything its light reaches
            // (its own range, 8 m) while it gives any light, about a minute. The pouch holds four flares.
            config.EditorSetupCongregation(1.4f, 0.9f, 3f, 60f, 4);
            // The Stir's time on site (GameplayLoop §6.2): +2 a minute × the map's threat × the difficulty's aggression, ruin
            // monsters moving from Uneasy at 25. Until milestone 5 builds the Stir this alone wakes the Congregation (pass 1,
            // P1-1): 6.3 minutes after the anchor at the chapel on Diver, 10.4 on Salvager, 3.9 on Abyssal.
            config.EditorSetupStir(25f, 2f);
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            BuildUtil.Log($"data: {allItems.Count} items, {upgrades.Count} upgrades, {maps.Count} maps, {difficulties.Count} difficulties");
            return config;
        }

        /// <summary>The shelf-sea look: teal at the surface, green-black by 80 m, ink by 200 m.</summary>
        private static void ConfigureWater(WaterEnvironmentProfile w)
        {
            w.fogColorByDepth = Grad((0f, new Color(0.10f, 0.34f, 0.36f)), (0.12f, new Color(0.05f, 0.21f, 0.23f)),
                (0.4f, new Color(0.022f, 0.10f, 0.115f)), (1f, new Color(0.006f, 0.025f, 0.035f)));
            // Mid-depth ambient lifted about 25%: outside the headlights the hull, rocks and seabed vanished into the fog;
            // now they hold a faint silhouette. The abyss end stays as dark as before.
            w.ambientByDepth = Grad((0f, new Color(0.30f, 0.45f, 0.46f)), (0.15f, new Color(0.15f, 0.29f, 0.31f)),
                (0.45f, new Color(0.065f, 0.13f, 0.155f)), (1f, new Color(0.02f, 0.035f, 0.05f)));
            w.fogDensityByDepth = new AnimationCurve(new Keyframe(0f, 0.02f), new Keyframe(20f, 0.026f), new Keyframe(80f, 0.034f), new Keyframe(200f, 0.045f));
            w.sunIntensityByDepth = new AnimationCurve(new Keyframe(0f, 1.2f), new Keyframe(25f, 0.5f), new Keyframe(60f, 0.12f), new Keyframe(100f, 0.02f));
            EditorUtility.SetDirty(w);
        }

        private static Gradient Grad(params (float t, Color c)[] keys)
        {
            var g = new Gradient();
            g.SetKeys(keys.Select(k => new GradientColorKey(k.c, k.t)).ToArray(), new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }

        /// <summary>Links each scrap item to its pickup prefab (called by the prefab builder).</summary>
        public static void LinkPrefabs(Dictionary<string, GameObject> prefabsByItemId)
        {
            foreach (KeyValuePair<string, GameObject> kv in prefabsByItemId)
            {
                var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>($"{Root}/Items/{kv.Key}.asset");
                if (item == null) continue;
                item.EditorSetPrefab(kv.Value);
                EditorUtility.SetDirty(item);
            }

            AssetDatabase.SaveAssets();
        }

        private static StatModifier M(SubStat stat, ModifierOp op, float value) => new StatModifier(stat, op, value);

        private static UpgradeDefinition.Tier T(int cost, string summary, params StatModifier[] mods) =>
            new UpgradeDefinition.Tier { cost = cost, summary = summary, modifiers = mods };

        private static UpgradeDefinition Upgrade(string id, string name, string desc, params UpgradeDefinition.Tier[] tiers)
        {
            var u = BuildUtil.LoadOrCreate<UpgradeDefinition>($"{Root}/Upgrades/{id}.asset");
            u.EditorSetup(id, name, desc, tiers);
            EditorUtility.SetDirty(u);
            return u;
        }

        private static MapDefinition Map(string id, string name, string desc, string scene, float distance, float depth, int threat, bool unlocked, WaterEnvironmentProfile water)
        {
            var m = BuildUtil.LoadOrCreate<MapDefinition>($"{Root}/Maps/{id}.asset");
            m.EditorSetup(id, name, desc, scene, distance, depth, threat, unlocked, water);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static DifficultyDefinition Difficulty(string id, string name, string desc, float fuel, float scrap, float aggression, float hull, float upgrades, float quota)
        {
            var d = BuildUtil.LoadOrCreate<DifficultyDefinition>($"{Root}/Difficulty/{id}.asset");
            d.EditorSetup(id, name, desc, fuel, scrap, aggression, hull, upgrades, quota);
            EditorUtility.SetDirty(d);
            return d;
        }
    }
}
