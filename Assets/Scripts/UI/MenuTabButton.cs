using UnityEngine;
using UnityEngine.UI;

namespace DungeonHousehold.UI
{
    // Put this on a tab button (or a HUD menu button, or a close button) instead of using On Click.
    // It finds the MenuController in the scene by itself, so it works inside prefabs.
    [RequireComponent(typeof(Button))]
    public class MenuTabButton : MonoBehaviour
    {
        [SerializeField] private MenuTab tab = MenuTab.EQUIP;
        [Tooltip("Tick for a close button: it closes the menu instead of opening a tab")]
        [SerializeField] private bool closeMenu;

        MenuController menu;

        private void Awake()
        {
            GetComponent<Button>().onClick.AddListener(OnClick);
        }

        private void OnClick()
        {
            if (menu == null) menu = FindFirstObjectByType<MenuController>();

            if (menu == null)
            {
                Debug.LogWarning("MenuTabButton: no MenuController in the scene", this);
                return;
            }

            if (closeMenu) menu.Close();
            else menu.Open(tab);
        }
    }
}
