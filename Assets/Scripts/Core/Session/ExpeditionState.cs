using System;
using System.Collections.Generic;

namespace SubGame.Core
{
    [Serializable]
    public struct UpgradeLevel
    {
        public string id;
        public int level;
    }

    [Serializable]
    public struct ItemStack
    {
        public string id;
        public int count;
    }

    [Serializable]
    public struct ScrapRecord
    {
        public string itemId;
        public int value;

        public ScrapRecord(string itemId, int value)
        {
            this.itemId = itemId;
            this.value = value;
        }
    }

    /// <summary>
    /// The complete persistent state of a crew's run: money, sub condition, purchases and destination. It is a plain
    /// serializable object (JsonUtility-friendly) so saving, loading and network snapshots all use the same data.
    /// The server owns the authoritative copy.
    /// </summary>
    [Serializable]
    public class ExpeditionState
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public int money;
        public long totalEarned;
        public string difficultyId;
        public string selectedMapId;
        public bool expeditionStarted;
        public float subFuel;
        public float subHull;
        /// <summary>Fuel paid for but not yet charged, in money units (-0.5..0.5): the pump rounds each sale to whole
        /// money and carries the rest, so four 25 L fills cost what one 100 L fill does (CR-24).</summary>
        public float fuelCostCarry;
        public List<UpgradeLevel> upgrades = new List<UpgradeLevel>();
        public List<ItemStack> shipStores = new List<ItemStack>();
        public List<ScrapRecord> cargoHold = new List<ScrapRecord>();
        /// <summary>One-off loot already taken (e.g. the dock stash), by spawn id, so it does not respawn each session.</summary>
        public List<string> collectedSpawns = new List<string>();

        public static ExpeditionState CreateNew(GameConfig config)
        {
            var state = new ExpeditionState
            {
                money = config.StartingMoney,
                difficultyId = config.DefaultDifficulty != null ? config.DefaultDifficulty.Id : string.Empty,
                selectedMapId = config.DefaultMap != null ? config.DefaultMap.Id : string.Empty
            };

            var stats = SubmarineStats.Compute(config.SubmarineStats, state, config);
            state.subFuel = stats.fuelCapacity * config.StartingFuelFraction;
            state.subHull = stats.maxHull * config.StartingHullFraction;
            return state;
        }

        public int GetUpgradeLevel(string upgradeId)
        {
            for (int i = 0; i < upgrades.Count; i++)
            {
                if (upgrades[i].id == upgradeId) return upgrades[i].level;
            }

            return 0;
        }

        public void SetUpgradeLevel(string upgradeId, int level)
        {
            for (int i = 0; i < upgrades.Count; i++)
            {
                if (upgrades[i].id != upgradeId) continue;
                upgrades[i] = new UpgradeLevel { id = upgradeId, level = level };
                return;
            }

            upgrades.Add(new UpgradeLevel { id = upgradeId, level = level });
        }

        public int GetStoreCount(string itemId)
        {
            for (int i = 0; i < shipStores.Count; i++)
            {
                if (shipStores[i].id == itemId) return shipStores[i].count;
            }

            return 0;
        }

        /// <summary>Takes one of the item from the ship's stores; false when there is none.</summary>
        public bool TryUseStore(string itemId)
        {
            for (int i = 0; i < shipStores.Count; i++)
            {
                if (shipStores[i].id != itemId || shipStores[i].count <= 0) continue;
                int left = shipStores[i].count - 1;
                if (left > 0) shipStores[i] = new ItemStack { id = itemId, count = left };
                else shipStores.RemoveAt(i);
                return true;
            }

            return false;
        }

        public void AddStores(string itemId, int count)
        {
            for (int i = 0; i < shipStores.Count; i++)
            {
                if (shipStores[i].id != itemId) continue;
                shipStores[i] = new ItemStack { id = itemId, count = shipStores[i].count + count };
                return;
            }

            shipStores.Add(new ItemStack { id = itemId, count = count });
        }

        public ExpeditionState Clone()
        {
            var copy = (ExpeditionState)MemberwiseClone();
            copy.upgrades = new List<UpgradeLevel>(upgrades);
            copy.shipStores = new List<ItemStack>(shipStores);
            copy.cargoHold = new List<ScrapRecord>(cargoHold);
            copy.collectedSpawns = new List<string>(collectedSpawns ?? new List<string>());
            return copy;
        }
    }
}
