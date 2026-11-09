using UnityEngine;

namespace SubGame.Core
{
    public enum ItemCategory
    {
        Scrap,
        Supply,
        Cargo
    }

    /// <summary>
    /// Anything that can be carried, sold or bought. Scrap rolls its value between min and max when it spawns;
    /// supplies are bought at <see cref="BuyPrice"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "SubGame/Item Definition", fileName = "Item_")]
    public class ItemDefinition : ScriptableObject
    {
        [SerializeField] private string id = "item_id";
        [SerializeField] private string displayName = "Item";
        [SerializeField, TextArea] private string description;
        [SerializeField] private ItemCategory category;
        [SerializeField] private Vector2Int valueRange = new Vector2Int(10, 20);
        [SerializeField] private int buyPrice = 50;
        [SerializeField] private float weightKg = 1f;
        [Tooltip("A heavy piece: it takes both hands and every carry slot (GameplayLoop §6.5).")]
        [SerializeField] private bool twoHanded;
        [Tooltip("A supply bought as a pack: each purchase puts this many in the stores (a bundle of six flares).")]
        [SerializeField, Min(1)] private int unitsPerPurchase = 1;
        [Tooltip("What one of those is called on the requisition page (\"flares\"); empty counts purchases.")]
        [SerializeField] private string unitLabel;
        [SerializeField] private Sprite icon;
        [SerializeField] private GameObject worldPrefab;

        public string Id => id;
        public string DisplayName => displayName;
        public string Description => description;
        public ItemCategory Category => category;
        public Vector2Int ValueRange => valueRange;
        public int BuyPrice => buyPrice;
        public float WeightKg => weightKg;
        public bool TwoHanded => twoHanded;
        public int UnitsPerPurchase => Mathf.Max(1, unitsPerPurchase);
        public string UnitLabel => unitLabel;
        public Sprite Icon => icon;
        public GameObject WorldPrefab => worldPrefab;

        /// <summary>Deterministic value roll so a seeded spawn produces the same value on every machine.</summary>
        public int RollValue(System.Random random)
        {
            int min = Mathf.Min(valueRange.x, valueRange.y);
            int max = Mathf.Max(valueRange.x, valueRange.y);
            return random.Next(min, max + 1);
        }

#if UNITY_EDITOR
        public void EditorSetup(string newId, string newName, string newDescription, ItemCategory newCategory,
            Vector2Int newValueRange, int newBuyPrice, float newWeight)
        {
            id = newId;
            displayName = newName;
            description = newDescription;
            category = newCategory;
            valueRange = newValueRange;
            buyPrice = newBuyPrice;
            weightKg = newWeight;
        }

        public void EditorSetTwoHanded(bool heavy) => twoHanded = heavy;

        public void EditorSetUnits(int units, string label)
        {
            unitsPerPurchase = Mathf.Max(1, units);
            unitLabel = label;
        }

        public void EditorSetPrefab(GameObject prefab) => worldPrefab = prefab;
#endif
    }
}
