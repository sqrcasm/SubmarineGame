using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SubThreeSimple
{
    [System.Serializable]
    public class ScrapItem
    {
        public string name = "Candlestick";
        public float value = 60f;
        public float kg = 4f;
        public bool twoHanded;
    }

    [System.Serializable]
    public class Difficulty
    {
        public string name;
        public float fuelCost;
        public float scrapValue;
        public float monsterSpeed;
        public float hullDamage;
        public float upgradeCost;
        public float quota;
    }

    [System.Serializable]
    public class RunData
    {
        public float money = 600f;
        public float fuel = 140f;
        public float tankSize = 200f;
        public float air = 120f;
        public float airCapacity = 120f;
        public float hull = 100f;
        public float maxHull = 100f;
        public int patchKits;
        public int flares;
        public int contract = 1;
        public float quota;
        public float sold;
        public int divesLeft = 3;
        public bool auditDay;
        public int difficulty = 1;
        public int[] upgradeTiers = new int[6];
        public List<ScrapItem> cargoHold = new List<ScrapItem>();
    }

    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance;
        public static RunData Data => Instance.data;

        public RunData data = new RunData();
        public int crewSize = 1;
        public Submarine boat;
        public Airlock airlock;
        public List<Collider> dryRooms = new List<Collider>();
        public Transform plottedRuin;
        public Transform[] wakeUpSpots;

        public Difficulty[] difficulties =
        {
            new Difficulty { name = "Salvager", fuelCost = 0.8f, scrapValue = 1.2f, monsterSpeed = 0.6f, hullDamage = 0.7f, upgradeCost = 0.85f, quota = 0.85f },
            new Difficulty { name = "Diver", fuelCost = 1f, scrapValue = 1f, monsterSpeed = 1f, hullDamage = 1f, upgradeCost = 1f, quota = 1f },
            new Difficulty { name = "Abyssal", fuelCost = 1.35f, scrapValue = 0.85f, monsterSpeed = 1.6f, hullDamage = 1.4f, upgradeCost = 1.2f, quota = 1.2f }
        };

        public Difficulty CurrentDifficulty => difficulties[data.difficulty];
        public float SellRate => data.auditDay ? 1f : 0.65f;
        string SavePath => Path.Combine(Application.persistentDataPath, "subthree.json");

        void Awake()
        {
            Instance = this;
            data.quota = QuotaFor(data.contract);
        }

        public bool Spend(float price)
        {
            if (price > data.money)
            {
                return false;
            }

            data.money -= price;
            return true;
        }

        public float QuotaFor(int contract)
        {
            float quota = 1000f * Mathf.Pow(1.8f, contract - 1);
            if (crewSize <= 2)
            {
                quota *= 0.65f;
            }

            quota *= CurrentDifficulty.quota;
            return Mathf.Round(quota / 50f) * 50f;
        }

        public float Sell(ScrapItem item)
        {
            float paid = Mathf.Round(item.value * CurrentDifficulty.scrapValue * SellRate);
            data.money += paid;
            data.sold += paid;
            return paid;
        }

        public void PlotCourse(Transform ruin)
        {
            plottedRuin = ruin;
        }

        public void SetDifficulty(int index)
        {
            bool contractStarted = data.sold > 0f || data.divesLeft < 3;
            if (!contractStarted)
            {
                data.difficulty = index;
                data.quota = QuotaFor(data.contract);
            }
        }

        public void EndDive(bool towed)
        {
            if (towed)
            {
                float fee = Mathf.Max(60f, Mathf.Round(data.money * 0.25f));
                data.money = Mathf.Max(0f, data.money - fee);
                data.cargoHold.Clear();
                Debug.Log("The station tows the boat home for $" + fee + ". The hold is lost.");
            }

            boat.Dock();
            WakeEveryoneUp();
            data.divesLeft--;
            if (data.divesLeft <= 0)
            {
                data.divesLeft = 0;
                data.auditDay = true;
            }
        }

        public void CloseAudit()
        {
            if (!data.auditDay)
            {
                return;
            }

            if (data.sold >= data.quota)
            {
                data.money += Mathf.Round((data.sold - data.quota) * 0.2f);
                StartContract(data.contract + 1);
            }
            else
            {
                int difficulty = data.difficulty;
                data = new RunData();
                data.difficulty = difficulty;
                StartContract(1);
                Debug.Log("Quota missed. The Company fires the crew.");
            }
        }

        void StartContract(int number)
        {
            data.contract = number;
            data.quota = QuotaFor(number);
            data.sold = 0f;
            data.divesLeft = 3;
            data.auditDay = false;
        }

        public void CheckWholeCrewDown()
        {
            foreach (Diver diver in Diver.All)
            {
                if (!diver.blackedOut)
                {
                    return;
                }
            }

            EndDive(true);
        }

        void WakeEveryoneUp()
        {
            for (int i = 0; i < Diver.All.Count; i++)
            {
                Diver diver = Diver.All[i];
                if (diver.blackedOut && wakeUpSpots.Length > 0)
                {
                    diver.transform.position = wakeUpSpots[i % wakeUpSpots.Length].position;
                }

                diver.WakeUp();
            }
        }

        public string Summary()
        {
            string rate = data.auditDay ? "AUDIT DAY: THE COMPANY PAYS 100%" : "MARTA PAYS 65%";
            return "QUOTA $" + data.quota + "   SOLD $" + data.sold + "   DIVES LEFT " + data.divesLeft + "\n" +
                   rate + "\n" +
                   "MONEY $" + data.money.ToString("0") + "   FUEL " + data.fuel.ToString("0") + "/" + data.tankSize + " L   HULL " + data.hull.ToString("0");
        }

        public string Checklist()
        {
            bool plotted = plottedRuin != null;
            bool enoughFuel = plotted && data.fuel >= boat.RoundTripFuel(plottedRuin.position);
            return Step(plotted, "Course plotted") +
                   Step(enoughFuel, "Fuel for the round trip") +
                   Step(data.air >= data.airCapacity * 0.5f, "Air for the dive") +
                   Step(boat.CrewAboard > 0, "Crew aboard") +
                   Step(boat.PilotSeated, "Someone at the helm") +
                   Step(!boat.docked, "Clamps released");
        }

        string Step(bool done, string text)
        {
            return (done ? "[X] " : "[ ] ") + text + "\n";
        }

        public void Save()
        {
            File.WriteAllText(SavePath, JsonUtility.ToJson(data, true));
        }

        public void Load()
        {
            if (File.Exists(SavePath))
            {
                data = JsonUtility.FromJson<RunData>(File.ReadAllText(SavePath));
            }
        }
    }
}
