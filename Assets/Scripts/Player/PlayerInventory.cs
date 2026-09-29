using NUnit.Framework.Interfaces;
using System.Collections.Generic;
using UnityEngine;

public class PlayerInventory : MonoBehaviour
{
    public int maxSlots = 10;
    public List<ItemData> items = new List<ItemData>();

    public bool AddItem(ItemData item)
    {
        if (items.Count >= maxSlots)
        {
            Debug.Log("Inventory Full!");
            return false;
        }

        items.Add(item);
        Debug.Log($"Picked up: {item.itemName}");
        Debug.Log(item.ToString());
        return true;
    }

    public void RemoveItem(ItemData item)
    {
        if (items.Contains(item))
        {
            items.Remove(item);
        }
    }


    public bool HasItem(ItemData item)
    {
        return items.Contains(item);
    }
}
