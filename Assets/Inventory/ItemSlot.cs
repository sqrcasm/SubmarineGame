using UnityEngine;
using TMPro;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Image = UnityEngine.UI.Image;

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

    public Sprite backgroundSprite;
    public Image itemDescriptionImage;
    public TMP_Text itemDescriptionNameText;
    public TMP_Text itemDescriptionText;

    public bool thisItemSelected;

    private RectTransform rectTransform;

    private void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
    }

    private void Start()
    {
        quantity = 0;
        if (itemDescriptionImage != null)
        {
            itemDescriptionImage.sprite = backgroundSprite;
        }

        if (selectedShader != null)
        {
            selectedShader.SetActive(false);
        }
    }

    /// <summary>
    /// Checks if the mouse cursor is currently over this slot's RectTransform bounds.
    /// </summary>
    public bool IsMouseOverSlot()
    {
        if (Mouse.current == null) return false;
        Vector2 mousePosition = Mouse.current.position.ReadValue();
        return RectTransformUtility.RectangleContainsScreenPoint(rectTransform, mousePosition);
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
        thisItemSelected = true;

        if (selectedShader != null)
        {
            selectedShader.SetActive(true);
        }

        if (isFull)
        {
            if (itemDescriptionImage != null)
            {
                itemDescriptionImage.enabled = true;
                itemDescriptionImage.sprite = itemSprite;
            }
            if (itemDescriptionNameText != null)
            {
                itemDescriptionNameText.text = itemName;
            }
            if (itemDescriptionText != null)
            {
                itemDescriptionText.text = itemDescription;
            }
        }
        else
        {
            if (itemDescriptionImage != null)
            {
                itemDescriptionImage.sprite = backgroundSprite;
            }
        }
    }

    public void OnRightClick()
    {
        // Open the context menu on right-click if the slot has an item
        if (isFull && InventoryManager.Instance != null)
        {
            InventoryManager.Instance.OpenContextMenu(this);
        }
    }

    public void Deselect()
    {
        thisItemSelected = false;
        if (selectedShader != null)
        {
            selectedShader.SetActive(false);
        }
    }

    public void ClearSlot()
    {
        itemName = "";
        quantity = 0;
        itemSprite = null;
        itemDescription = "";
        isFull = false;

        if (quantityText != null)
        {
            quantityText.text = "";
            quantityText.enabled = false;
        }

        if (itemImage != null)
        {
            itemImage.sprite = null;
            itemImage.enabled = false;
        }

        Deselect();
    }
}