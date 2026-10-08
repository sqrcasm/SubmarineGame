using System.Collections.Generic;
using UnityEngine;

public class ItemDatabase : MonoBehaviour
{
    public static ItemDatabase Instance { get; private set; }

    [SerializeField] private List<ItemData> allItems;
    private Dictionary<string, ItemData> itemDictionary;

    private void Awake()
    {
        Instance = this;
        itemDictionary = new Dictionary<string, ItemData>();

        foreach (var item in allItems)
        {
            if (item != null && !itemDictionary.ContainsKey(item.id))
            {
                itemDictionary.Add(item.id, item);
            }
        }
    }

    public ItemData GetItemById(string id)
    {
        itemDictionary.TryGetValue(id, out ItemData item);
        return item;
    }
}