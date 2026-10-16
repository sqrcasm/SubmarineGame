using UnityEngine;
using TMPro;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class ItemSlot : MonoBehaviour, IPointerClickHandler
{
    public static readonly int MAX_QUANTITY = 99;

    [Header("Item Data")]
    public string itemName;
    public int quantity;
    public Sprite itemSprite;
    public bool isFull;

    public string itemDescription;

    [Header("UI References")]
    [SerializeField] private TMP_Text quantityText;
    [SerializeField] private Image itemImage;
    [SerializeField] private GameObject selectedShader;

    public Image itemDescriptionImage;
    public TMP_Text itemDescriptionNameText;
    public TMP_Text itemDescriptionText;

    public bool thisItemSelected;

    private void Start()
    {
        if (selectedShader != null)
        {
            selectedShader.SetActive(false);
        }
    }

    public void AddItem(string itemName, int quantity, Sprite itemSprite, string description)
    {
        this.itemName = itemName;
        this.quantity = quantity;
        this.itemSprite = itemSprite;
        this.itemDescription = description;
        isFull = true;

        if (quantityText != null)
        {
            quantityText.text = quantity.ToString();
            quantityText.enabled = true;
        }

        if (itemImage != null)
        {
            itemImage.sprite = itemSprite;
            itemImage.enabled = true;
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
        {
            OnLeftClick();
        }
        else if (eventData.button == PointerEventData.InputButton.Right)
        {
            OnRightClick();
        }
    }

    public void OnLeftClick()
    {
        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.DeselectAllSlots();
        }

        if (selectedShader != null)
        {
            selectedShader.SetActive(true);
        }

        if (itemDescriptionNameText != null)
        {
            itemDescriptionNameText.text = itemName.ToString();
        }
        if(itemDescriptionText != null)
        {
            itemDescriptionNameText.text = itemDescription.ToString();
        }
        thisItemSelected = true;
    }

    public void OnRightClick()
    {
        // Right click action (e.g., drop item, split stack, or use item)s
    }

    public void Deselect()
    {
        thisItemSelected = false;
        if (selectedShader != null)
        {
            selectedShader.SetActive(false);
        }
    }
}