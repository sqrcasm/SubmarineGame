using System;
using Unity.Netcode;
using UnityEngine;

public class InventoryManager : MonoBehaviour
{
    public static InventoryManager Instance { get; private set; }

    // Event notifying player scripts when the inventory opens or closes
    public static event Action<bool> OnInventoryToggle;

    [SerializeField] private GameObject inventoryMenu;
    [SerializeField] private ItemSlot[] itemSlots;

    public bool IsOpen { get; private set; }
    private GameInput gameInput;

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        IsOpen = false;
        if (inventoryMenu != null) inventoryMenu.SetActive(false);
        gameInput = GetComponent<GameInput>();
    }

    private void Update()
    {
        if (gameInput != null && gameInput.GetInventorytoggled())
        {
            ToggleInventory(!IsOpen);
        }
    }

    public void ToggleInventory(bool open)
    {
        IsOpen = open;

        if (inventoryMenu != null)
        {
            inventoryMenu.SetActive(IsOpen);
            DeselectAllSlots();
        }

        Cursor.lockState = IsOpen ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = IsOpen;

        // Broadcast event to the local player script
        OnInventoryToggle?.Invoke(IsOpen);
    }

    public bool AddItem(ItemData itemData, int quantity = 1)
    {
        for (int i = 0; i < itemSlots.Length; i++)
        {
            if (!itemSlots[i].isFull)
            {
                itemSlots[i].AddItem(itemData.itemName, quantity, itemData.icon, itemData.description);
                return true;
            }
        }

        Debug.Log("Inventory Full!");
        return false;
    }

    public void DeselectAllSlots()
    {
        for (int i = 0; i < itemSlots.Length; i++)
        {
            itemSlots[i].Deselect();
            Debug.Log("deselected" + itemSlots[i]);
        }
    }
}