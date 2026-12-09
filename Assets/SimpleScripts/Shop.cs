using UnityEngine;

namespace SubThreeSimple
{
    public enum UpgradeType { HullPlating, Engine, AuxTanks, ArcLamps, Economizer, Hydrophone }

    [System.Serializable]
    public class Upgrade
    {
        public string name;
        public float[] prices;
        public float[] bonuses;
    }

    public class Shop : MonoBehaviour
    {
        public static Shop Instance;

        public float fuelPrice = 1.5f;
        public float airPrice = 0.85f;
        public float patchKitPrice = 80f;
        public float flareBundlePrice = 35f;
        public float repairPrice = 4f;
        public string lastMessage = "";

        public Upgrade[] upgrades =
        {
            new Upgrade { name = "Hull Plating", prices = new[] { 350f, 700f, 1300f }, bonuses = new[] { 25f, 55f, 90f } },
            new Upgrade { name = "Engine Overhaul", prices = new[] { 400f, 850f, 1500f }, bonuses = new[] { 0.15f, 0.3f, 0.5f } },
            new Upgrade { name = "Auxiliary Tanks", prices = new[] { 300f, 650f, 1100f }, bonuses = new[] { 80f, 180f, 320f } },
            new Upgrade { name = "Arc-Lamp Headlights", prices = new[] { 250f, 600f }, bonuses = new[] { 12f, 24f } },
            new Upgrade { name = "Fuel Economizer", prices = new[] { 450f, 900f }, bonuses = new[] { 0.12f, 0.25f } },
            new Upgrade { name = "Hydrophone Array", prices = new[] { 300f, 700f }, bonuses = new[] { 80f, 200f } }
        };

        void Awake()
        {
            Instance = this;
        }

        public static int Tier(UpgradeType type)
        {
            return GameManager.Data.upgradeTiers[(int)type];
        }

        public static float Bonus(UpgradeType type)
        {
            int tier = Tier(type);
            if (tier == 0 || Instance == null)
            {
                return 0f;
            }

            return Instance.upgrades[(int)type].bonuses[tier - 1];
        }

        public void BuyFuel(float litres)
        {
            RunData data = GameManager.Data;
            litres = Mathf.Min(litres, data.tankSize - data.fuel);
            if (litres > 0f && Pay(litres * fuelPrice * GameManager.Instance.CurrentDifficulty.fuelCost))
            {
                data.fuel += litres;
            }
        }

        public void FillAirBanks()
        {
            RunData data = GameManager.Data;
            float missing = data.airCapacity - data.air;
            if (missing > 0f && Pay(missing * airPrice * GameManager.Instance.CurrentDifficulty.fuelCost))
            {
                data.air = data.airCapacity;
            }
        }

        public void BuyPatchKit()
        {
            if (Pay(patchKitPrice))
            {
                GameManager.Data.patchKits++;
            }
        }

        public void BuyFlareBundle()
        {
            if (Pay(flareBundlePrice))
            {
                GameManager.Data.flares += 6;
            }
        }

        public void BuyUpgrade(int index)
        {
            RunData data = GameManager.Data;
            Upgrade upgrade = upgrades[index];
            int tier = data.upgradeTiers[index];
            if (tier >= upgrade.prices.Length)
            {
                lastMessage = "ALREADY MAXED";
                return;
            }

            if (Pay(upgrade.prices[tier] * GameManager.Instance.CurrentDifficulty.upgradeCost))
            {
                data.upgradeTiers[index] = tier + 1;
                data.maxHull = 100f + Bonus(UpgradeType.HullPlating);
                data.tankSize = 200f + Bonus(UpgradeType.AuxTanks);
            }
        }

        public void RepairHull()
        {
            RunData data = GameManager.Data;
            float damage = data.maxHull - data.hull;
            if (damage > 0f && Pay(damage * repairPrice))
            {
                data.hull = data.maxHull;
            }
        }

        public void SellCarried()
        {
            float total = 0f;
            foreach (ScrapItem item in Diver.Local.carried)
            {
                total += GameManager.Instance.Sell(item);
            }

            Diver.Local.carried.Clear();
            lastMessage = "PAID OUT $" + total;
        }

        public void SellCargoHold()
        {
            float total = 0f;
            foreach (ScrapItem item in GameManager.Data.cargoHold)
            {
                total += GameManager.Instance.Sell(item);
            }

            GameManager.Data.cargoHold.Clear();
            lastMessage = "PAID OUT $" + total;
        }

        bool Pay(float price)
        {
            bool paid = GameManager.Instance.Spend(price);
            lastMessage = paid ? "PAID $" + price.ToString("0") : "NOT ENOUGH MONEY";
            return paid;
        }
    }
}
