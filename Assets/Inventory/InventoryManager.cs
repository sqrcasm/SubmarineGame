using UnityEngine;
[RequireComponent(typeof(GameInput))]
public class InventoryManager : MonoBehaviour
{
    public GameObject InventoryMenu;
    private bool menuActivated;
    private GameInput gameInput;

    [SerializeField] private ItemSlot[] itemSlot;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        InventoryMenu.SetActive(false);
        menuActivated = false;
        gameInput = GetComponent<GameInput>();
    }

    // Update is called once per frame
    void Update()
    {
        HandleInventory();
    }
    private void HandleInventory()
    {
        if (gameInput.GetInventorytoggled())
        {
            Debug.Log("toggled");
            menuActivated = !menuActivated;
            if (menuActivated == true)
            {
                InventoryMenu.SetActive(true);
            }
            else
            {
                InventoryMenu.SetActive(false);
            }
        }
       
    }

    public void AddItem(string itemName, int quatnity, Sprite itemSprite)
    {
        for (int i = 0; i < itemSlot.Length; i++)
        {
            if (!itemSlot[i].isFull)
            {
                itemSlot[i].AddItem(itemName, quatnity, itemSprite);
                return;
            }
        }
    }
}
