using UnityEngine;

namespace SubGame.Core
{
    /// <summary>
    /// Selectable difficulty. Systems read multipliers from here instead of hard-coding them, so new difficulties are data only.
    /// </summary>
    [CreateAssetMenu(menuName = "SubGame/Difficulty", fileName = "Difficulty_")]
    public class DifficultyDefinition : ScriptableObject
    {
        [SerializeField] private string id = "normal";
        [SerializeField] private string displayName = "Normal";
        [SerializeField, TextArea] private string description;
        [SerializeField, Min(0.1f)] private float fuelCostMultiplier = 1f;
        [SerializeField, Min(0.1f)] private float scrapValueMultiplier = 1f;
        [Tooltip("Placeholder consumed by monster AI: detection range, chase speed and spawn rate scale with it.")]
        [SerializeField, Min(0f)] private float monsterAggression = 1f;
        [SerializeField, Min(0.1f)] private float hullDamageMultiplier = 1f;
        [SerializeField, Min(0.1f)] private float upgradeCostMultiplier = 1f;
        [Tooltip("Scales every quota the Company sets (with the crew-size multiplier, GameConfig).")]
        [SerializeField, Min(0.1f)] private float quotaMultiplier = 1f;

        public string Id => id;
        public string DisplayName => displayName;
        public string Description => description;
        public float FuelCostMultiplier => fuelCostMultiplier;
        public float ScrapValueMultiplier => scrapValueMultiplier;
        public float MonsterAggression => monsterAggression;
        public float HullDamageMultiplier => hullDamageMultiplier;
        public float UpgradeCostMultiplier => upgradeCostMultiplier;
        public float QuotaMultiplier => quotaMultiplier;

#if UNITY_EDITOR
        public void EditorSetup(string newId, string newName, string newDescription, float fuelCost, float scrapValue,
            float aggression, float hullDamage, float upgradeCost, float quota = 1f)
        {
            quotaMultiplier = quota;
            id = newId;
            displayName = newName;
            description = newDescription;
            fuelCostMultiplier = fuelCost;
            scrapValueMultiplier = scrapValue;
            monsterAggression = aggression;
            hullDamageMultiplier = hullDamage;
            upgradeCostMultiplier = upgradeCost;
        }
#endif
    }
}
