using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class SlotContextMenu : MonoBehaviour
{
    [SerializeField] private Button dropButton;
    [SerializeField] private Button splitButton;

    private ItemSlot targetSlot;

    private void Awake()
    {
        dropButton.onClick.AddListener(OnDropPressed);
        splitButton.onClick.AddListener(OnSplitPressed);
    }

    public void Show(ItemSlot slot, Vector2 mousePosition)
    {
        targetSlot = slot;

        // Move the context menu directly to mouse screen coordinates
        transform.position = mousePosition;
        gameObject.SetActive(true);

        // Only allow splitting if stack has more than 1 item
        if (splitButton != null)
        {
            splitButton.interactable = slot.quantity > 1;
        }
    }

    public void Hide()
    {
        targetSlot = null;
        gameObject.SetActive(false);
    }

    private void OnDropPressed()
    {
        if (targetSlot != null && targetSlot.isFull)
        {
            InventoryManager.Instance.DropItemFromSlot(targetSlot);
            Debug.Log("drop pressed");
        }
        Hide();
    }

    private void OnSplitPressed()
    {
        if (targetSlot != null && targetSlot.isFull && targetSlot.quantity > 1)
        {
            InventoryManager.Instance.SplitSlotStack(targetSlot);
        }
        Hide();
    }

    public bool IsMouseOverMenu()
    {
        RectTransform rectTransform = GetComponent<RectTransform>();
        Vector2 mousePos = Mouse.current.position.ReadValue();
        return RectTransformUtility.RectangleContainsScreenPoint(rectTransform, mousePos, null);
    }
}