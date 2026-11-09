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
        [SerializeField] private float fuelPricePerLiter = 1.5f;
        [SerializeField] private float repairPricePerHullPoint = 4f;
        [Tooltip("The emergency tow takes this share of the funds...")]
        [SerializeField, Range(0f, 1f)] private float towFeeFraction = 0.25f;
        [Tooltip("...but at least this much (never more than the crew has).")]
        [SerializeField, Min(0)] private int towFeeMinimum = 60;
        [Tooltip("A breached hull is patched to this share of its maximum before the tow (PT-017).")]
        [SerializeField, Range(0f, 1f)] private float breachPatchFraction = 0.1f;
        [SerializeField] private string currencySymbol = "$";

        [Header("Player")]
        [SerializeField, Min(1)] private int carrySlots = 4;
        [Tooltip("Each kilogram carried takes this share off the diver's speed, on land and on the seabed (GameplayLoop §6.5)...")]
        [SerializeField, Range(0f, 0.05f)] private float carrySlowPerKg = 0.012f;
        [Tooltip("...but the diver never drops below this share of their speed.")]
        [SerializeField, Range(0.1f, 1f)] private float carryMinSpeed = 0.5f;

        [Header("The contract (quota cycle, GameplayLoop §3)")]
        [Tooltip("The first cycle's quota, before the difficulty and crew-size multipliers.")]
        [SerializeField, Min(1)] private int firstQuota = 1000;
        [Tooltip("Each cycle's quota is the last one times this, rounded to the quota step.")]
        [SerializeField, Min(1f)] private float quotaGrowth = 1.5f;
        [SerializeField, Min(1)] private int quotaStep = 50;
        [Tooltip("Dives per cycle. The audit is the day the last one docks (or is towed home).")]
        [SerializeField, Min(1)] private int divesPerCycle = 3;
        [Tooltip("Quota multiplier by crew size: element 0 is a solo crew, element 1 two, and the last covers every larger crew.")]
        [SerializeField] private float[] crewQuotaMultipliers = { 0.65f, 0.65f, 1f };
        [Tooltip("Share of the scrap value Old Marta pays at the salvage exchange; her broker's cut is the rest.")]
        [SerializeField, Range(0f, 1f)] private float brokerRate = 0.65f;
        [Tooltip("Share of the scrap value the Company pays, on audit day only.")]
        [SerializeField, Range(0f, 2f)] private float companyRate = 1f;
        [Tooltip("Paid at the audit on the sales above the quota.")]
        [SerializeField, Range(0f, 1f)] private float overtimeRate = 0.2f;

        [Header("Air banks (GameplayLoop §6.1, milestone 3, D-123)")]
        [Tooltip("A new crew's banks start this full.")]
        [SerializeField, Range(0f, 1f)] private float startingAirFraction = 1f;
        [Tooltip("Pump No. 2 charges the banks at this price per cubic metre of free air (the difficulty's fuel multiplier applies).")]
        [SerializeField, Min(0f)] private float airPricePerCubicMetre = 0.85f;
        [Tooltip("The boat's own air (the cabin's renewal, 'the crew's breathing'), m3/min, whenever she is away from the cradle, whoever is aboard.")]
        [SerializeField, Min(0f)] private float airBoatDraw = 6f;
        [Tooltip("A diver in the water draws this, m3/min, at the surface (29 L/min: a diver at rest)...")]
        [SerializeField, Min(0f)] private float airDiverDraw = 0.029f;
        [Tooltip("...times 1 + depth / this (metres of water to an atmosphere): the absolute pressure, as real divers breathe.")]
        [SerializeField, Min(1f)] private float airDepthScale = 10f;
        [Tooltip("The recall horn sounds when the banks cross this share of their capacity.")]
        [SerializeField, Range(0f, 1f)] private float airReserveFraction = 0.25f;
        [Tooltip("Below the reserve, the horn sounds once more every this many seconds while anyone is still in the water.")]
        [SerializeField, Min(5f)] private float recallRepeatSeconds = 60f;
        [Tooltip("Seconds of breathing in a diver's bail-out bottle, at any depth.")]
        [SerializeField, Min(1f)] private float bottleSeconds = 60f;
        [Tooltip("An empty bottle recharges from the banks (or at the station) in this many seconds.")]
        [SerializeField, Min(0.1f)] private float bottleRefillSeconds = 10f;
        [Tooltip("At zero, a stale cabin is a headache for this many seconds...")]
        [SerializeField, Min(0f)] private float staleGraceSeconds = 90f;
        [Tooltip("...then it does harm: the distress meter fills in this many seconds, and full is a blackout.")]
        [SerializeField, Min(1f)] private float staleHarmSeconds = 120f;
        [Tooltip("A diver in the water with an empty bottle is drowning: the distress meter fills in this many seconds.")]
        [SerializeField, Min(1f)] private float drownSeconds = 15f;
        [Tooltip("Breathing well again, the distress meter drains in this many seconds.")]
        [SerializeField, Min(1f)] private float distressRecoverSeconds = 20f;

        [Header("Registries")]
        [Header("The Congregation (GameplayLoop §7, milestone 4)")]
        [Tooltip("A live figure's pace while nothing lights it (m/s). The lead boots manage 0.62 on the bottom.")]
        [SerializeField, Min(0.1f)] private float figureSpeed = 1.4f;
        [Tooltip("An unlit figure this close across the floor takes the diver (m).")]
        [SerializeField, Min(0.1f)] private float figureTakeReach = 0.9f;
        [Tooltip("Within this of the diver it is after, a figure reaches out (m); the pose changes only while nothing lights it.")]
        [SerializeField, Min(0f)] private float figureReachPose = 3f;
        [SerializeField, Min(5f)] private float flareBurnSeconds = 60f;
        [Tooltip("Flares a diver's pouch holds, filled from the boat's stores whenever the diver is dry in good air.")]
        [SerializeField, Min(0)] private int flarePouch = 4;

        [Header("The Stir's time on site (GameplayLoop §6.2), until milestone 5 builds the Stir")]
        [Tooltip("Ruin monsters start moving at Uneasy: the Congregation wakes when the time on site alone would reach it.")]
        [SerializeField, Min(1f)] private float stirUneasy = 25f;
        [Tooltip("The Stir a minute on site, times the map's threat and the difficulty's monster aggression.")]
        [SerializeField, Min(0.01f)] private float stirPerMinute = 2f;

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
        public float TowFeeFraction => towFeeFraction;
        public int TowFeeMinimum => towFeeMinimum;
        public float BreachPatchFraction => breachPatchFraction;
        public string CurrencySymbol => currencySymbol;
        public int CarrySlots => carrySlots;
        public float CarrySlowPerKg => carrySlowPerKg;
        public float CarryMinSpeed => carryMinSpeed;
        public int FirstQuota => firstQuota;
        public float QuotaGrowth => quotaGrowth;
        public int QuotaStep => quotaStep;
        public int DivesPerCycle => divesPerCycle;
        public IReadOnlyList<float> CrewQuotaMultipliers => crewQuotaMultipliers;
        public float BrokerRate => brokerRate;
        public float CompanyRate => companyRate;
        public float OvertimeRate => overtimeRate;
        public float StartingAirFraction => startingAirFraction;
        public float AirPricePerCubicMetre => airPricePerCubicMetre;
        public float AirBoatDraw => airBoatDraw;
        public float AirDiverDraw => airDiverDraw;
        public float AirDepthScale => airDepthScale;
        public float AirReserveFraction => airReserveFraction;
        public float RecallRepeatSeconds => recallRepeatSeconds;
        public float BottleSeconds => bottleSeconds;
        public float BottleRefillSeconds => bottleRefillSeconds;
        public float StaleGraceSeconds => staleGraceSeconds;
        public float StaleHarmSeconds => staleHarmSeconds;
        public float DrownSeconds => drownSeconds;
        public float DistressRecoverSeconds => distressRecoverSeconds;
        public float FigureSpeed => figureSpeed;
        public float FigureTakeReach => figureTakeReach;
        public float FigureReachPose => figureReachPose;
        public float FlareBurnSeconds => flareBurnSeconds;
        public int FlarePouch => flarePouch;
        public float StirUneasy => stirUneasy;
        public float StirPerMinute => stirPerMinute;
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

        public void EditorSetupTow(float feeFraction, int feeMinimum, float breachPatch)
        {
            towFeeFraction = feeFraction;
            towFeeMinimum = feeMinimum;
            breachPatchFraction = breachPatch;
        }

        public void EditorSetupCarry(float slowPerKg, float minSpeed)
        {
            carrySlowPerKg = slowPerKg;
            carryMinSpeed = minSpeed;
        }

        public void EditorSetupAir(float startFraction, float pricePerCubicMetre, float boatDraw, float diverDraw, float depthScale,
            float reserveFraction, float recallRepeat)
        {
            startingAirFraction = startFraction;
            airPricePerCubicMetre = pricePerCubicMetre;
            airBoatDraw = boatDraw;
            airDiverDraw = diverDraw;
            airDepthScale = depthScale;
            airReserveFraction = reserveFraction;
            recallRepeatSeconds = recallRepeat;
        }

        public void EditorSetupBreath(float bottle, float bottleRefill, float staleGrace, float staleHarm, float drown, float recover)
        {
            bottleSeconds = bottle;
            bottleRefillSeconds = bottleRefill;
            staleGraceSeconds = staleGrace;
            staleHarmSeconds = staleHarm;
            drownSeconds = drown;
            distressRecoverSeconds = recover;
        }

        public void EditorSetupStir(float uneasy, float perMinute)
        {
            stirUneasy = uneasy;
            stirPerMinute = perMinute;
        }

        public void EditorSetupCongregation(float speed, float takeReach, float reachPose, float flareBurn, int pouch)
        {
            figureSpeed = speed;
            figureTakeReach = takeReach;
            figureReachPose = reachPose;
            flareBurnSeconds = flareBurn;
            flarePouch = pouch;
        }

        public void EditorSetupContract(int quota, float growth, int step, int dives, float[] crewMultipliers, float broker,
            float company, float overtime)
        {
            firstQuota = quota;
            quotaGrowth = growth;
            quotaStep = step;
            divesPerCycle = dives;
            crewQuotaMultipliers = crewMultipliers;
            brokerRate = broker;
            companyRate = company;
            overtimeRate = overtime;
        }
#endif
    }
}
