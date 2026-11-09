using System;
using System.Collections.Generic;
using UnityEngine;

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
        /// <summary>2: the contract (quota cycle) fields. 3: the air banks (milestone 3). Older saves are migrated by
        /// <see cref="SaveSystem"/>.</summary>
        public const int CurrentVersion = 3;

        /// <summary><see cref="subAir"/> when the banks' charge isn't known yet (a save from before the banks): the
        /// economy charges them full when it resumes the ledger, as the Company would have.</summary>
        public const float AirUnknown = -1f;

        public int version = CurrentVersion;
        public int money;
        public long totalEarned;
        public string difficultyId;
        public string selectedMapId;
        /// <summary>True from the launch until the sub is back in the cradle (docked or towed): a dive is under way.</summary>
        public bool expeditionStarted;
        /// <summary>This dive's tow is paid: the line went on and the winch is bringing the sub home. A session closed
        /// before the winch docks it is not charged a second time when it is loaded (milestone 1, pass 3).</summary>
        public bool towPaid;
        /// <summary>The cradle has her: the winch is drawing the boat into the dock, the dive about to end. A session closed
        /// then resumes as home, with no trip to sail (milestone 3, pass 2, R2-1: it was charged the trip from the ruin, and
        /// a tank too short for that trip was towed).</summary>
        public bool homeWinch;
        /// <summary>Seconds the crew still standing at sea could breathe once the banks are empty, the longest of them
        /// (DiverBreath.SecondsLeft), written every step at sea; -1 when nobody is out or it isn't known. A resume at sea
        /// sails her home only as far as that and the banks allow (milestone 3, pass 2, R2-4: every resume started the
        /// crew's stale cabin fresh, so a crew three minutes into it came home free).</summary>
        public float crewAirLeft = -1f;

        // The contract (GameplayLoop §3). Kept by EconomyService; read by the expedition board and the salvage exchange.
        /// <summary>The quota cycle, from 1. 0 means no contract is open yet (a new ledger, or a save from before the quota).</summary>
        public int cycle;
        /// <summary>What the crew must have sold by this cycle's audit.</summary>
        public int quotaTarget;
        /// <summary>The crew size the quota was sized for.</summary>
        public int quotaCrew;
        /// <summary>Set at the cycle's first launch (or scrubbed dive). Until then the quota follows the crew size and the
        /// difficulty.</summary>
        public bool quotaFixed;
        /// <summary>Set at the cycle's first sale, purchase, repair, launch or scrub: from then the contract's prices are the
        /// difficulty's, so it can't change until the next cycle (milestone 1, pass 2). A new ledger's first contract waits
        /// for the launch instead (pass 3, <c>EconomyService.DifficultyFixed</c>). Separate from <see cref="quotaFixed"/>,
        /// which waits for the launch so a crew still gathering at the station is sized right.</summary>
        public bool difficultyFixed;
        /// <summary>Paid for scrap this cycle, at the prices actually paid.</summary>
        public int soldThisCycle;
        /// <summary>Dives left before the audit. A dive is used when it ends: docked in the cradle or towed home.</summary>
        public int divesLeft;
        /// <summary>The cycle's last dive is in: the exchange pays the Company rate, and no launch until the audit closes.</summary>
        public bool auditDay;

        public float subFuel;
        public float subHull;
        /// <summary>Fuel paid for but not yet charged, in money units (-0.5..0.5): the pump rounds each sale to whole
        /// money and carries the rest, so four 25 L fills cost what one 100 L fill does (CR-24).</summary>
        public float fuelCostCarry;
        /// <summary>Cubic metres of free air in the boat's banks (milestone 3, D-123). The server draws it at sea.</summary>
        public float subAir = AirUnknown;
        /// <summary>The pump's rounding carry for air, as <see cref="fuelCostCarry"/> is for fuel.</summary>
        public float airCostCarry;
        public List<UpgradeLevel> upgrades = new List<UpgradeLevel>();
        public List<ItemStack> shipStores = new List<ItemStack>();
        public List<ScrapRecord> cargoHold = new List<ScrapRecord>();
        /// <summary>One-off loot already taken (e.g. the dock stash), by spawn id, so it does not respawn each session.</summary>
        public List<string> collectedSpawns = new List<string>();

        /// <summary>A new expedition: the starting money, fuel and hull, and cycle 1 of the contract sized for the crew.</summary>
        public static ExpeditionState CreateNew(GameConfig config, int crew = 1)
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
            state.subAir = stats.airCapacity * config.StartingAirFraction;
            Contract.StartCycle(config, state, 1, crew);
            return state;
        }

        /// <summary>Turns this ledger into a new expedition's, in place, so everything holding it sees the new one (firing,
        /// and the host's NEW EXPEDITION). Through JSON, so no field can be missed.</summary>
        public void ResetToNew(GameConfig config, int crew) => JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(CreateNew(config, crew)), this);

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
