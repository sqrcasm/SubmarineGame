using System.Collections.Generic;
using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>Marks where the server spawns a piece of salvage when the session starts (test scrap, level loot).</summary>
    public class ScrapSpawnPoint : MonoBehaviour
    {
        public static readonly List<ScrapSpawnPoint> All = new List<ScrapSpawnPoint>();

        [SerializeField] private ItemDefinition item;
        [Tooltip("Fixed base value; 0 rolls one from the item's range.")]
        [SerializeField] private int presetValue;

        public ItemDefinition Item => item;
        public int PresetValue => presetValue;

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

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.8f);
            Gizmos.DrawWireCube(transform.position + Vector3.up * 0.15f, new Vector3(0.4f, 0.3f, 0.4f));
        }
    }
}
