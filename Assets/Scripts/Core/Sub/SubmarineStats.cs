using System;

namespace SubGame.Core
{
    /// <summary>
    /// Final submarine stats after upgrades: base values from <see cref="SubmarineStatsDefinition"/> plus the modifiers
    /// of the highest owned tier of every upgrade. Pure value type, recomputed whenever upgrades change.
    /// </summary>
    [Serializable]
    public struct SubmarineStats
    {
        public float maxHull;
        public float damageResistance;
        public float lightRange;
        public float lightIntensity;
        public float engineThrust;
        public float maxSpeed;
        public float fuelEfficiency;
        public float fuelCapacity;
        public float sonarRange;
        /// <summary>Cubic metres of free air the banks hold, shown as 200 bar full (milestone 3).</summary>
        public float airCapacity;

        public float Get(SubStat stat)
        {
            switch (stat)
            {
                case SubStat.MaxHull: return maxHull;
                case SubStat.DamageResistance: return damageResistance;
                case SubStat.LightRange: return lightRange;
                case SubStat.LightIntensity: return lightIntensity;
                case SubStat.EngineThrust: return engineThrust;
                case SubStat.MaxSpeed: return maxSpeed;
                case SubStat.FuelEfficiency: return fuelEfficiency;
                case SubStat.FuelCapacity: return fuelCapacity;
                case SubStat.SonarRange: return sonarRange;
                case SubStat.AirCapacity: return airCapacity;
                default: return 0f;
            }
        }

        private void Set(SubStat stat, float value)
        {
            switch (stat)
            {
                case SubStat.MaxHull: maxHull = value; break;
                case SubStat.DamageResistance: damageResistance = value; break;
                case SubStat.LightRange: lightRange = value; break;
                case SubStat.LightIntensity: lightIntensity = value; break;
                case SubStat.EngineThrust: engineThrust = value; break;
                case SubStat.MaxSpeed: maxSpeed = value; break;
                case SubStat.FuelEfficiency: fuelEfficiency = value; break;
                case SubStat.FuelCapacity: fuelCapacity = value; break;
                case SubStat.SonarRange: sonarRange = value; break;
                case SubStat.AirCapacity: airCapacity = value; break;
            }
        }

        private static readonly SubStat[] AllStats = (SubStat[])Enum.GetValues(typeof(SubStat));

        /// <summary>Fuel efficiency and damage resistance are fractions: no upgrade combination or tuning may exceed this,
        /// so fuel and damage are never free (CR-25: the stats capped at 0.8, the damage model at 0.9).</summary>
        public const float MaxFraction = 0.8f;

        public static SubmarineStats FromBase(SubmarineStatsDefinition definition)
        {
            var stats = new SubmarineStats();
            if (definition == null) return stats;
            for (int i = 0; i < AllStats.Length; i++) stats.Set(AllStats[i], definition.GetBase(AllStats[i]));
            return stats;
        }

        /// <summary>Base stats with the owned tier of every upgrade in <paramref name="config"/> applied.</summary>
        public static SubmarineStats Compute(SubmarineStatsDefinition definition, ExpeditionState state, GameConfig config)
        {
            var stats = FromBase(definition);
            if (definition == null || state == null || config == null) return stats;

            Span<float> flat = stackalloc float[AllStats.Length];      // no garbage per recompute (CR-25)
            Span<float> percent = stackalloc float[AllStats.Length];
            for (int u = 0; u < config.Upgrades.Count; u++)
            {
                UpgradeDefinition upgrade = config.Upgrades[u];
                if (upgrade == null) continue;
                UpgradeDefinition.Tier tier = upgrade.GetTier(state.GetUpgradeLevel(upgrade.Id));
                if (tier == null) continue;
                foreach (StatModifier m in tier.modifiers)
                {
                    int s = (int)m.stat;
                    if (m.op == ModifierOp.Add) flat[s] += m.value;
                    else percent[s] += m.value;
                }
            }

            for (int i = 0; i < AllStats.Length; i++)
            {
                SubStat stat = AllStats[i];
                float baseValue = definition.GetBase(stat);
                float value = (baseValue + flat[i]) * (1f + percent[i]);
                // Efficiency and resistance are fractions; cap them so no upgrade combination makes fuel or damage free.
                if (stat == SubStat.FuelEfficiency || stat == SubStat.DamageResistance) value = Math.Min(value, MaxFraction);
                stats.Set(stat, value);
            }

            return stats;
        }
    }
}
