using UnityEngine;
using TMPro;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Image = UnityEngine.UI.Image;

public class ItemSlot : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler
{
    public static readonly int MAX_QUANTITY = 64;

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
    private CanvasGroup canvasGroup;
    private static GameObject draggedIcon;

    private void Awake()
    {
        rectTransform = GetComponent<RectTransform>();

        // Ensure CanvasGroup exists for drag-and-drop raycast handling
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }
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
            quantityText.text = quantity > 1 ? quantity.ToString() : "";
            quantityText.enabled = quantity > 1;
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

    // ==========================================
    // DRAG AND DROP IMPLEMENTATION
    // ==========================================

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (!isFull) return;

        // Disable raycasts on this slot so the pointer can detect other slots underneath during drag
        if (canvasGroup != null)
        {
            canvasGroup.blocksRaycasts = false;
        }

        // Create a visual icon that follows the mouse cursor while dragging
        draggedIcon = new GameObject("DraggedIcon");
        draggedIcon.transform.SetParent(InventoryManager.Instance != null ? InventoryManager.Instance.transform.root : transform.root);
        Image img = draggedIcon.AddComponent<Image>();
        img.sprite = itemSprite;
        img.raycastTarget = false;

        RectTransform rt = draggedIcon.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(50, 50); // Matches your slot icon dimensions

        if (Mouse.current != null)
        {
            draggedIcon.transform.position = Mouse.current.position.ReadValue();
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (draggedIcon != null && Mouse.current != null)
        {
            draggedIcon.transform.position = Mouse.current.position.ReadValue();
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        // Re-enable raycasts
        if (canvasGroup != null)
        {
            canvasGroup.blocksRaycasts = true;
        }

        if (draggedIcon != null)
        {
            Destroy(draggedIcon);
        }
    }

    public void OnDrop(PointerEventData eventData)
    {
        ItemSlot sourceSlot = eventData.pointerDrag?.GetComponent<ItemSlot>();
        if (sourceSlot == null || sourceSlot == this) return;

        // Pass the dragged source slot and target destination slot to the InventoryManager
        if (InventoryManager.Instance != null)
        {
            InventoryManager.Instance.HandleSlotDrop(sourceSlot, this);
        }
    }
}