using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DungeonHousehold.UI
{
    public enum MenuTab
    {
        EQUIP,
        STATS,
        SHOP
    }

    // Opens/closes the menu and switches the left panel. The inventory stays visible on every tab.
    // Put this on an object that is ALWAYS active (e.g. the HUD canvas or an empty "UIManager"),
    // not on the menu itself - otherwise hiding the menu also switches this script off.
    public class MenuController : MonoBehaviour
    {
        [Serializable]
        private class TabView
        {
            public MenuTab tab;
            public GameObject panel;        // EquipUI / StatsUI / ShopUI
            public Image tabBackground;     // optional
            public TMP_Text tabLabel;       // optional
        }

        [Tooltip("What to show and hide, e.g. the menu Canvas. Not the object this script is on.")]
        [SerializeField] private GameObject menuRoot;
        [SerializeField] private TabView[] tabs;
        [SerializeField] private bool startOpen;
        [SerializeField] private MenuTab startTab = MenuTab.EQUIP;

        [Header("Tab colours")]
        [SerializeField] private Color activeTabColor = new Color32(0x2B, 0x20, 0x38, 0xFF);
        [SerializeField] private Color inactiveTabColor = new Color32(0x1E, 0x16, 0x29, 0xFF);
        [SerializeField] private Color activeLabelColor = new Color32(0xE8, 0xB0, 0x4A, 0xFF);
        [SerializeField] private Color inactiveLabelColor = new Color32(0xB9, 0xA6, 0xC9, 0xFF);

        [Header("Keyboard")]
        [SerializeField] private bool keyboardShortcuts = true;

        public MenuTab CurrentTab { get; private set; }
        public bool IsOpen => menuRoot != null && menuRoot.activeSelf;

        public event Action<MenuTab> TabChanged;
        public event Action<bool> OpenChanged;

        private void Start()
        {
            CurrentTab = startTab;

            if (startOpen) Open(startTab);
            else Close();
        }

        // ---------- For Button On Click () lists (Unity buttons can't pass an enum) ----------

        public void OpenEquip() => Open(MenuTab.EQUIP);
        public void OpenStats() => Open(MenuTab.STATS);
        public void OpenShop() => Open(MenuTab.SHOP);

        public void ToggleEquip() => Toggle(MenuTab.EQUIP);
        public void ToggleStats() => Toggle(MenuTab.STATS);
        public void ToggleShop() => Toggle(MenuTab.SHOP);

        // ---------- The real work ----------

        public void Open(MenuTab tab)
        {
            if (menuRoot == null)
            {
                Debug.LogWarning("MenuController: no Menu Root assigned", this);
                return;
            }

            bool wasOpen = IsOpen;
            menuRoot.SetActive(true);

            CurrentTab = tab;
            ShowPanelFor(tab);

            TabChanged?.Invoke(tab);
            if (!wasOpen) OpenChanged?.Invoke(true);
        }

        public void Close()
        {
            if (menuRoot == null) return;

            bool wasOpen = IsOpen;
            menuRoot.SetActive(false);

            if (wasOpen) OpenChanged?.Invoke(false);
        }

        public void Toggle(MenuTab tab)
        {
            if (IsOpen && CurrentTab == tab) Close();
            else Open(tab);
        }

        private void ShowPanelFor(MenuTab tab)
        {
            if (tabs == null) return;

            foreach (var view in tabs)
            {
                bool active = view.tab == tab;

                if (view.panel != null) view.panel.SetActive(active);
                if (view.tabBackground != null) view.tabBackground.color = active ? activeTabColor : inactiveTabColor;
                if (view.tabLabel != null) view.tabLabel.color = active ? activeLabelColor : inactiveLabelColor;
            }
        }

        private void Update()
        {
            if (!keyboardShortcuts) return;

#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.escapeKey.wasPressedThisFrame) Close();
            if (keyboard.cKey.wasPressedThisFrame) Toggle(MenuTab.STATS);
            if (keyboard.eKey.wasPressedThisFrame) Toggle(MenuTab.EQUIP);
            if (keyboard.iKey.wasPressedThisFrame) Toggle(MenuTab.EQUIP);
            if (keyboard.sKey.wasPressedThisFrame) Toggle(MenuTab.SHOP);
#else
            if (Input.GetKeyDown(KeyCode.Escape)) Close();
            if (Input.GetKeyDown(KeyCode.C)) Toggle(MenuTab.STATS);
            if (Input.GetKeyDown(KeyCode.E)) Toggle(MenuTab.EQUIP);
            if (Input.GetKeyDown(KeyCode.I)) Toggle(MenuTab.EQUIP);
            if (Input.GetKeyDown(KeyCode.S)) Toggle(MenuTab.SHOP);
#endif
        }
    }
}
