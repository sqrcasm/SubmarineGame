using System;
using System.Collections.Generic;
using UnityEngine;

namespace SubGame.Core
{
    /// <summary>One weighted line of a ruin's spawn table.</summary>
    [Serializable]
    public struct LootEntry
    {
        public ItemDefinition item;
        [Min(0f)] public float weight;
        [Tooltip("Spawns only at points this deep into the ruin or deeper (0 the entrance .. 3 the deepest room), so the best "
                 + "pieces lie deepest in.")]
        [Range(0, 3)] public int minTier;

        public LootEntry(ItemDefinition item, float weight, int minTier)
        {
            this.item = item;
            this.weight = weight;
            this.minTier = minTier;
        }
    }

    /// <summary>
    /// A dive destination. The rest station's expedition board lists these; selecting one sets the destination that
    /// the in-scene ruin markers and future scene loading key off (<see cref="Id"/>). A ruin also carries its spawn table
    /// (milestone 2): what lies in it at the start of a dive, rolled by <see cref="RuinLoot"/> when the boat launches.
    /// </summary>
    [CreateAssetMenu(menuName = "SubGame/Map Definition", fileName = "Map_")]
    public class MapDefinition : ScriptableObject
    {
        [SerializeField] private string id = "map_id";
        [SerializeField] private string displayName = "Unnamed Trench";
        [SerializeField, TextArea] private string description;
        [Tooltip("Scene loaded for this destination. Empty = destination lives in the current scene (test area).")]
        [SerializeField] private string sceneName;
        [SerializeField] private Sprite preview;
        [SerializeField] private float distanceMeters = 400f;
        [SerializeField] private float maxDepthMeters = 220f;
        [SerializeField, Range(1, 5)] private int threatLevel = 1;
        [SerializeField] private bool unlocked = true;
        [SerializeField] private WaterEnvironmentProfile environment;

        [Header("Salvage (GameplayLoop §8)")]
        [Tooltip("Each piece's value is its item's roll times a multiplier drawn from this band, so deeper ruins roll higher "
                 + "on the same items.")]
        [SerializeField] private Vector2 valueBand = Vector2.one;
        [Tooltip("Pieces in the ruin at the start of a dive, guaranteed ones included.")]
        [SerializeField] private Vector2Int lootCount = new Vector2Int(12, 16);
        [SerializeField] private List<LootEntry> loot = new List<LootEntry>();
        [Tooltip("One of each lies in the ruin on every dive, at a point that takes a heavy piece (the two-handed ones).")]
        [SerializeField] private List<ItemDefinition> guaranteedLoot = new List<ItemDefinition>();

        [Header("Threats (GameplayLoop §7, §12: the monster roster)")]
        [Tooltip("How many of the ruin's stone figures are the Congregation on a dive (milestone 4): picked at random every "
                 + "launch, so a crew never knows which.")]
        [SerializeField, Min(0)] private int congregation;

        public string Id => id;
        public string DisplayName => displayName;
        public string Description => description;
        public string SceneName => sceneName;
        public Sprite Preview => preview;
        public float DistanceMeters => distanceMeters;
        public float MaxDepthMeters => maxDepthMeters;
        public int ThreatLevel => threatLevel;
        public bool Unlocked => unlocked;
        public WaterEnvironmentProfile Environment => environment;
        public Vector2 ValueBand => valueBand;
        public Vector2Int LootCount => lootCount;
        public IReadOnlyList<LootEntry> Loot => loot;
        public IReadOnlyList<ItemDefinition> GuaranteedLoot => guaranteedLoot;
        public int Congregation => congregation;

#if UNITY_EDITOR
        public void EditorSetup(string newId, string newName, string newDescription, string newScene, float distance,
            float maxDepth, int threat, bool isUnlocked, WaterEnvironmentProfile profile)
        {
            id = newId;
            displayName = newName;
            description = newDescription;
            sceneName = newScene;
            distanceMeters = distance;
            maxDepthMeters = maxDepth;
            threatLevel = threat;
            unlocked = isUnlocked;
            environment = profile;
        }

        public void EditorSetupLoot(Vector2 band, Vector2Int count, List<LootEntry> table, List<ItemDefinition> guaranteed)
        {
            valueBand = band;
            lootCount = count;
            loot = table;
            guaranteedLoot = guaranteed;
        }

        public void EditorSetupRoster(int congregationFigures) => congregation = congregationFigures;
#endif
    }
}
