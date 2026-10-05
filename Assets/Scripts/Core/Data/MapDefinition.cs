using UnityEngine;

namespace SubGame.Core
{
    /// <summary>
    /// A dive destination. The rest station's expedition board lists these; selecting one sets the destination that
    /// the in-scene ruin markers and future scene loading key off (<see cref="Id"/>).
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
#endif
    }
}
