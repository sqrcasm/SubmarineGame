using System;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class InventoryManager : MonoBehaviour
{
    public static InventoryManager Instance { get; private set; }

    // Event notifying player scripts when the inventory opens or closes
    public static event Action<bool> OnInventoryToggle;

    public Image itemImage;
    public TMP_Text itemText;
    public TMP_Text itemNameText;

    [SerializeField] private GameObject inventoryMenu;
    [SerializeField] private ItemSlot[] itemSlots;

    [Header("Context Menu Reference")]
    [SerializeField] private SlotContextMenu contextMenu;

    public bool IsOpen { get; private set; }
    private GameInput gameInput;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        // Auto-populate slots if array wasn't assigned in Inspector
        if (itemSlots == null || itemSlots.Length == 0)
        {
            itemSlots = GetComponentsInChildren<ItemSlot>(true);
        }
    }

    private void Start()
    {
        IsOpen = false;
        if (itemImage != null) itemImage.enabled = false;
        if (inventoryMenu != null) inventoryMenu.SetActive(false);

        gameInput = GetComponent<GameInput>();
        if (gameInput == null) gameInput = FindObjectOfType<GameInput>();
    }

    private void Update()
    {
        // 1. Handle opening/closing the inventory menu
        if (gameInput != null && gameInput.GetInventorytoggled())
        {
            ToggleInventory(!IsOpen);
        }

        if (!IsOpen || Mouse.current == null) return;

        // 2. Handle Left & Right Clicks for Slots using manual screen bounds
        if (Mouse.current.leftButton.wasPressedThisFrame&&!contextMenu.IsMouseOverMenu())
        {
            ItemSlot clickedSlot = GetHoveredSlot();
            if (clickedSlot != null)
            {
                Debug.Log("Slot Clicked");
                if (contextMenu != null) contextMenu.Hide();
                clickedSlot.OnLeftClick();
            }
            else if (contextMenu != null && contextMenu.gameObject.activeSelf)
            {
                // Clicked outside menu & slots -> Dismiss context menu
                contextMenu.Hide();
            }
        }

        if (Mouse.current.rightButton.wasPressedThisFrame)
        {
            ItemSlot clickedSlot = GetHoveredSlot();
            if (clickedSlot != null)
            {
                clickedSlot.OnRightClick();
            }
            else if (contextMenu != null && contextMenu.gameObject.activeSelf)
            {
                contextMenu.Hide();
            }
        }

        // Press 'F1' to instantly spawn 100 of a test item into your inventory
        if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
        {
            ItemData testItem = ItemDatabase.Instance.GetItemById("Box");
            if (testItem != null)
            {
                AddItem(testItem, 1000);
            }
        }
    }

    /// <summary>
    /// Loops through all slots and checks which one contains the mouse cursor position.
    /// </summary>
    private ItemSlot GetHoveredSlot()
    {
        foreach (ItemSlot slot in itemSlots)
        {
            if (slot != null && slot.IsMouseOverSlot())
            {
                return slot;
            }
        }
        return null;
    }

    public void OpenContextMenu(ItemSlot slot)
    {
        if (contextMenu != null && slot != null && slot.isFull)
        {
            Vector2 mousePos = Mouse.current.position.ReadValue();
            contextMenu.Show(slot, mousePos);
        }
    }

    public void SplitSlotStack(ItemSlot slot)
    {
        if (slot == null || !slot.isFull || slot.quantity <= 1) return;

        int halfQuantity = slot.quantity / 2;
        int remainingQuantity = slot.quantity - halfQuantity;

        // Reduce original stack
        slot.AddItem(slot.itemName, remainingQuantity, slot.itemSprite, slot.itemDescription);

        // Find first empty slot to place the split half
        for (int i = 0; i < itemSlots.Length; i++)
        {
            if (!itemSlots[i].isFull)
            {
                itemSlots[i].AddItem(slot.itemName, halfQuantity, slot.itemSprite, slot.itemDescription);
                Debug.Log($"Split {halfQuantity}x {slot.itemName} into slot: {itemSlots[i].gameObject.name}");
                return;
            }
        }

        Debug.LogWarning("No empty slot available to place split stack!");
    }

    public void ToggleInventory(bool open)
    {
        IsOpen = open;

        if (inventoryMenu != null)
        {
            inventoryMenu.SetActive(IsOpen);
            DeselectAllSlots();
        }

        if (contextMenu != null) contextMenu.Hide();

        Cursor.lockState = IsOpen ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = IsOpen;

        // Broadcast event to the local player script
        OnInventoryToggle?.Invoke(IsOpen);
    }

    public bool AddItem(ItemData itemData, int amountToAdd)
    {
        if (itemData == null || amountToAdd <= 0) return false;

        int remaining = amountToAdd;

        // STEP 1: Top off existing stacks of the same item
        for (int i = 0; i < itemSlots.Length; i++)
        {
            ItemSlot slot = itemSlots[i];

            if (slot.isFull && slot.itemName == itemData.itemName && slot.quantity < ItemSlot.MAX_QUANTITY)
            {
                int spaceInSlot = ItemSlot.MAX_QUANTITY - slot.quantity;
                int amountToAddToThisSlot = Mathf.Min(spaceInSlot, remaining);

                slot.AddItem(itemData.itemName, slot.quantity + amountToAddToThisSlot, itemData.icon, itemData.description);
                remaining -= amountToAddToThisSlot;

                if (remaining <= 0)
                {
                    return true;
                }
            }
        }

        // STEP 2: Overflow remaining items into empty slots
        for (int i = 0; i < itemSlots.Length; i++)
        {
            ItemSlot slot = itemSlots[i];

            if (!slot.isFull)
            {
                int amountToPlaceInNewSlot = Mathf.Min(ItemSlot.MAX_QUANTITY, remaining);

                slot.AddItem(itemData.itemName, amountToPlaceInNewSlot, itemData.icon, itemData.description);
                remaining -= amountToPlaceInNewSlot;

                if (remaining <= 0)
                {
                    return true;
                }
            }
        }

        Debug.LogWarning($"[InventoryManager] Inventory full! Could not fit {remaining}x {itemData.itemName}");
        return false;
    }

    public void DeselectAllSlots()
    {
        if (itemText != null) itemText.text = "";
        if (itemNameText != null) itemNameText.text = "";
        if (itemImage != null) itemImage.enabled = false;

        for (int i = 0; i < itemSlots.Length; i++)
        {
            if (itemSlots[i] != null)
            {
                itemSlots[i].Deselect();
            }
        }
    }
    public void DropItemFromSlot(ItemSlot slot)
    {
        if (slot == null || !slot.isFull) return;

        string itemName = slot.itemName;
        int quantity = slot.quantity;

        // Clear the slot locally (or trigger server validation first)
        slot.ClearSlot();

        // Find the local player's network inventory script and request a server drop
        PlayerInventory playerInv = FindObjectOfType<PlayerInventory>(); // Or get via local player reference
        if (playerInv != null)
        {
            playerInv.RequestDropItemServerRpc(itemName, quantity);
        }

        Debug.Log($"[InventoryManager] Dropped {quantity}x {itemName}");
    }

    public void HandleSlotDrop(ItemSlot sourceSlot, ItemSlot targetSlot)
    {
        if (sourceSlot == null || targetSlot == null || sourceSlot == targetSlot) return;

        // Case 1: Target slot is empty -> Move entire stack from source to target
        if (!targetSlot.isFull)
        {
            targetSlot.AddItem(sourceSlot.itemName, sourceSlot.quantity, sourceSlot.itemSprite, sourceSlot.itemDescription);
            sourceSlot.ClearSlot();
            return;
        }

        // Case 2: Same item type -> Combine / Stack items
        if (sourceSlot.itemName == targetSlot.itemName)
        {
            int totalQuantity = targetSlot.quantity + sourceSlot.quantity;

            if (totalQuantity <= ItemSlot.MAX_QUANTITY)
            {
                // Fits entirely into the target slot
                targetSlot.AddItem(targetSlot.itemName, totalQuantity, targetSlot.itemSprite, targetSlot.itemDescription);
                sourceSlot.ClearSlot();
            }
            else
            {
                // Overflow: Fill target to MAX_QUANTITY (99), leave the remainder in the source slot
                int remainder = totalQuantity - ItemSlot.MAX_QUANTITY;
                targetSlot.AddItem(targetSlot.itemName, ItemSlot.MAX_QUANTITY, targetSlot.itemSprite, targetSlot.itemDescription);
                sourceSlot.AddItem(sourceSlot.itemName, remainder, sourceSlot.itemSprite, sourceSlot.itemDescription);
            }
        }
        else
        {
            // Case 3: Different items -> Swap their contents
            string tempName = targetSlot.itemName;
            int tempQty = targetSlot.quantity;
            Sprite tempSprite = targetSlot.itemSprite;
            string tempDesc = targetSlot.itemDescription;
            // Move source item data into target slot
            targetSlot.AddItem(sourceSlot.itemName, sourceSlot.quantity, sourceSlot.itemSprite, sourceSlot.itemDescription);

            // Move old target item data back into source slot
            sourceSlot.AddItem(tempName, tempQty, tempSprite, tempDesc);
        }
    }
}