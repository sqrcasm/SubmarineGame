using System.Collections.Generic;
using UnityEngine;

namespace SubGame.Core
{
    /// <summary>
    /// Root of all tunable game data: starting conditions, prices and the registries of items, upgrades, maps and
    /// difficulties. Systems receive this asset by reference; nothing reads prices from code constants.
    /// </summary>
    [CreateAssetMenu(menuName = "SubGame/Game Config", fileName = "GameConfig")]
    public class GameConfig : ScriptableObject
    {
        [Header("Start of a new expedition")]
        [SerializeField] private int startingMoney = 600;
        [SerializeField, Range(0f, 1f)] private float startingFuelFraction = 0.35f;
        [SerializeField, Range(0f, 1f)] private float startingHullFraction = 1f;

        [Header("Prices")]
        [SerializeField] private float fuelPricePerLiter = 2f;
        [SerializeField] private float repairPricePerHullPoint = 4f;
        [SerializeField] private string currencySymbol = "$";

        [Header("Player")]
        [SerializeField, Min(1)] private int carrySlots = 4;

        [Header("Registries")]
        [SerializeField] private SubmarineStatsDefinition submarineStats;
        [SerializeField] private List<ItemDefinition> items = new List<ItemDefinition>();
        [SerializeField] private List<ItemDefinition> storeStock = new List<ItemDefinition>();
        [SerializeField] private List<UpgradeDefinition> upgrades = new List<UpgradeDefinition>();
        [SerializeField] private List<MapDefinition> maps = new List<MapDefinition>();
        [SerializeField] private List<DifficultyDefinition> difficulties = new List<DifficultyDefinition>();
        [SerializeField] private DifficultyDefinition defaultDifficulty;
        [SerializeField] private MapDefinition defaultMap;

        public int StartingMoney => startingMoney;
        public float StartingFuelFraction => startingFuelFraction;
        public float StartingHullFraction => startingHullFraction;
        public float FuelPricePerLiter => fuelPricePerLiter;
        public float RepairPricePerHullPoint => repairPricePerHullPoint;
        public string CurrencySymbol => currencySymbol;
        public int CarrySlots => carrySlots;
        public SubmarineStatsDefinition SubmarineStats => submarineStats;
        public IReadOnlyList<ItemDefinition> Items => items;
        public IReadOnlyList<ItemDefinition> StoreStock => storeStock;
        public IReadOnlyList<UpgradeDefinition> Upgrades => upgrades;
        public IReadOnlyList<MapDefinition> Maps => maps;
        public IReadOnlyList<DifficultyDefinition> Difficulties => difficulties;
        public DifficultyDefinition DefaultDifficulty => defaultDifficulty != null ? defaultDifficulty : (difficulties.Count > 0 ? difficulties[0] : null);
        public MapDefinition DefaultMap => defaultMap != null ? defaultMap : (maps.Count > 0 ? maps[0] : null);

        public string FormatMoney(int amount) => currencySymbol + amount.ToString("N0");

        public ItemDefinition FindItem(string itemId) => FindById(items, itemId, i => i.Id);
        public UpgradeDefinition FindUpgrade(string upgradeId) => FindById(upgrades, upgradeId, u => u.Id);
        public MapDefinition FindMap(string mapId) => FindById(maps, mapId, m => m.Id);
        public DifficultyDefinition FindDifficulty(string difficultyId) => FindById(difficulties, difficultyId, d => d.Id);

        public int IndexOfItem(ItemDefinition item) => items.IndexOf(item);
        public int IndexOfUpgrade(UpgradeDefinition upgrade) => upgrades.IndexOf(upgrade);

        private static T FindById<T>(List<T> list, string key, System.Func<T, string> getId) where T : class
        {
            if (string.IsNullOrEmpty(key)) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && getId(list[i]) == key) return list[i];
            }

            return null;
        }

#if UNITY_EDITOR
        public void EditorSetup(int money, float fuelFraction, float hullFraction, float fuelPrice, float repairPrice, int slots,
            SubmarineStatsDefinition stats, List<ItemDefinition> allItems, List<ItemDefinition> stock, List<UpgradeDefinition> allUpgrades,
            List<MapDefinition> allMaps, List<DifficultyDefinition> allDifficulties, DifficultyDefinition difficulty, MapDefinition map)
        {
            startingMoney = money;
            startingFuelFraction = fuelFraction;
            startingHullFraction = hullFraction;
            fuelPricePerLiter = fuelPrice;
            repairPricePerHullPoint = repairPrice;
            carrySlots = slots;
            submarineStats = stats;
            items = allItems;
            storeStock = stock;
            upgrades = allUpgrades;
            maps = allMaps;
            difficulties = allDifficulties;
            defaultDifficulty = difficulty;
            defaultMap = map;
        }
#endif
    }
}
