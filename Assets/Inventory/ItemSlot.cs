using UnityEngine;
using TMPro;
using UnityEngine.UI;

public class ItemSlot : MonoBehaviour
{
    //ITEM DATA//

    public static readonly int MAX_QUANTITY = 99;
    public string itemName;
    public int quantity;
    public Sprite itemSprite;
    public bool isFull;


    //ITEM SLOT//
    [SerializeField] private TMP_Text quantityText;
    [SerializeField] private Image itemImage;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    public void AddItem(string itemName, int quatnity, Sprite itemSprite)
    {
        Debug.Log("added");
        this.itemName = itemName;
        this.quantity = quatnity;
        this.itemSprite = itemSprite;
        isFull = true;
        quantityText.text = quantity.ToString();
        quantityText.enabled = true;
        itemImage.sprite = itemSprite;
    }
}
