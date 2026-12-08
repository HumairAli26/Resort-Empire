
using UnityEngine;

public class ShopTabController : MonoBehaviour
{
    [Header("Sub Panels")]
    public GameObject[] subPanels;

    private void Start()
    {
        gameObject.SetActive(false);

        // Hide all sub-panels at the start
        for (int i = 0; i < subPanels.Length; i++)
        {
            if (subPanels[i] != null)
            {
                subPanels[i].SetActive(false);
            }
        }
    }

    public void OpenCategoryTab(int panelIndex)
    {
        if (panelIndex < 0 || panelIndex >= subPanels.Length)
            return;

        // If the menu is already open and this category is active,
        // close the entire menu.
        if (gameObject.activeSelf && subPanels[panelIndex] != null
            && subPanels[panelIndex].activeSelf)
        {
            CloseShopMenu();
            return;
        }

        // Open the menu
        gameObject.SetActive(true);

        // Hide all other category panels
        for (int i = 0; i < subPanels.Length; i++)
        {
            if (subPanels[i] != null)
            {
                subPanels[i].SetActive(false);
            }
        }

        // Open the selected category
        if (subPanels[panelIndex] != null)
        {
            subPanels[panelIndex].SetActive(true);
        }
    }

    public void CloseShopMenu()
    {
        gameObject.SetActive(false);
    }

    public void CloseCategoryTab(int panelIndex)
    {
        if (panelIndex < 0 || panelIndex >= subPanels.Length)
            return;

        if (subPanels[panelIndex] != null)
        {
            subPanels[panelIndex].SetActive(false);
        }
    }
}
