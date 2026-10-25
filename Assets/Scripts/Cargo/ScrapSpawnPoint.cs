using System.Collections.Generic;
using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Marks where the server spawns a piece of salvage. Without a map it is the station's one-off stash (test scrap,
    /// taken once per ledger). With a map it is a ruin's loot point (milestone 2): the ruin's spawn table is rolled over
    /// its points when the boat launches for that map (<see cref="RuinLoot"/>), so the point only says how deep in it lies
    /// and whether a heavy piece fits.
    /// </summary>
    public class ScrapSpawnPoint : MonoBehaviour
    {
        public static readonly List<ScrapSpawnPoint> All = new List<ScrapSpawnPoint>();

        [SerializeField] private ItemDefinition item;
        [Tooltip("Fixed base value; 0 rolls one from the item's range.")]
        [SerializeField] private int presetValue;
        [Tooltip("A ruin's loot point: rolled from this map's spawn table every dive (empty = a one-off stash piece).")]
        [SerializeField] private MapDefinition map;
        [Tooltip("How deep into the ruin: 0 the entrance .. 3 the deepest room.")]
        [SerializeField, Range(0, 3)] private int tier;
        [Tooltip("A heavy, two-handed piece fits here.")]
        [SerializeField] private bool heavy;

        public ItemDefinition Item => item;
        public int PresetValue => presetValue;
        public MapDefinition Map => map;
        public int Tier => tier;
        public bool Heavy => heavy;
        public LootPoint LootPoint => new LootPoint(tier, heavy);

        /// <summary>Stable id for the save (generated scenes keep names and positions).</summary>
        public string SpawnId
        {
            get
            {
                Vector3 p = transform.position;
                return $"{gameObject.scene.name}:{name}@{p.x:0.0},{p.y:0.0},{p.z:0.0}";
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => All.Clear();

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        public void Configure(ItemDefinition newItem, int value)
        {
            item = newItem;
            presetValue = value;
        }

        public void ConfigureLoot(MapDefinition ruin, int depthTier, bool takesHeavy)
        {
            item = null;
            presetValue = 0;
            map = ruin;
            tier = depthTier;
            heavy = takesHeavy;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = map != null ? Color.Lerp(new Color(0.4f, 1f, 0.6f, 0.8f), new Color(1f, 0.3f, 0.2f, 0.9f), tier / 3f) : new Color(1f, 0.6f, 0.1f, 0.8f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.15f, heavy ? new Vector3(0.8f, 0.5f, 0.8f) : new Vector3(0.4f, 0.3f, 0.4f));
        }
    }
}
