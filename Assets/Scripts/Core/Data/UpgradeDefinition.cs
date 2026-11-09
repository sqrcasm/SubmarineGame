using System;
using UnityEngine;

namespace SubGame.Core
{
    /// <summary>Every submarine stat an upgrade can touch. Add new stats at the end so serialized data stays valid.</summary>
    public enum SubStat
    {
        MaxHull,
        DamageResistance,
        LightRange,
        LightIntensity,
        EngineThrust,
        MaxSpeed,
        FuelEfficiency,
        FuelCapacity,
        SonarRange,
        /// <summary>The air banks, in cubic metres of free air (milestone 3).</summary>
        AirCapacity
    }

    public enum ModifierOp
    {
        /// <summary>Adds the value to the base stat.</summary>
        Add,
        /// <summary>Adds value as a fraction of the base stat (0.25 = +25%). Percentages from several upgrades stack additively.</summary>
        AddPercent
    }

    [Serializable]
    public struct StatModifier
    {
        public SubStat stat;
        public ModifierOp op;
        public float value;

        public StatModifier(SubStat stat, ModifierOp op, float value)
        {
            this.stat = stat;
            this.op = op;
            this.value = value;
        }
    }

    /// <summary>
    /// A purchasable submarine upgrade with one or more tiers. Each tier's modifiers *replace* the previous tier's,
    /// so a tier lists its full effect (designers don't have to reason about stacking across tiers).
    /// </summary>
    [CreateAssetMenu(menuName = "SubGame/Upgrade Definition", fileName = "Upgrade_")]
    public class UpgradeDefinition : ScriptableObject
    {
        [Serializable]
        public class Tier
        {
            public int cost = 300;
            public string summary = "+10%";
            public StatModifier[] modifiers = Array.Empty<StatModifier>();
        }

        [SerializeField] private string id = "upgrade_id";
        [SerializeField] private string displayName = "Upgrade";
        [SerializeField, TextArea] private string description;
        [SerializeField] private Sprite icon;
        [SerializeField] private Tier[] tiers = Array.Empty<Tier>();

        public string Id => id;
        public string DisplayName => displayName;
        public string Description => description;
        public Sprite Icon => icon;
        public int MaxLevel => tiers.Length;

        /// <summary>Tier data for a level in 1..MaxLevel.</summary>
        public Tier GetTier(int level)
        {
            if (level < 1 || level > tiers.Length) return null;
            return tiers[level - 1];
        }

        /// <summary>Cost of buying the level after <paramref name="currentLevel"/>, or -1 when maxed out.</summary>
        public int GetNextCost(int currentLevel)
        {
            Tier next = GetTier(currentLevel + 1);
            return next != null ? next.cost : -1;
        }

#if UNITY_EDITOR
        public void EditorSetup(string newId, string newName, string newDescription, Tier[] newTiers)
        {
            id = newId;
            displayName = newName;
            description = newDescription;
            tiers = newTiers;
        }
#endif
    }
}
