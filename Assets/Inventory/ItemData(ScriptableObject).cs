using UnityEngine;

[CreateAssetMenu(fileName = "NewItem", menuName = "Inventory/Basic Item")]
public class ItemData : ScriptableObject
{
    public string id;
    public string itemName;
    public Sprite icon;
    public GameObject prefab;
    public string description;
}
