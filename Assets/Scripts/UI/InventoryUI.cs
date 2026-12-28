using DungeonHousehold.Stats;
using UnityEngine;

namespace DungeonHousehold.UI
{
    // The inventory grid. What a click does depends on the open tab:
    // EQUIP tab = equip (or use a potion), SHOP tab = sell, STATS tab = nothing.
    public class InventoryUI : MonoBehaviour
    {
        [SerializeField] private PlayerInventoryComponent player;
        [SerializeField] private StatsComponent hero;
        [SerializeField] private MenuController menu;
        [SerializeField] private ItemDetailsUI details;
        [Tooltip("The grid object; its ItemSlotUI children are found automatically, in Hierarchy order")]
        [SerializeField] private Transform slotParent;

        ItemSlotUI[] slots;
        Inventory inventory;
        Wallet wallet;

        MenuTab CurrentTab => menu != null ? menu.CurrentTab : MenuTab.EQUIP;

        private void Start()
        {
            if (player == null || hero == null || slotParent == null)
            {
                Debug.LogWarning("InventoryUI: assign Player, Hero and Slot Parent", this);
                return;
            }

            inventory = player.Inventory;
            wallet = player.Wallet;

            slots = slotParent.GetComponentsInChildren<ItemSlotUI>(true);
            foreach (var slot in slots)
            {
                slot.Clicked += OnSlotClicked;
                slot.HoverStarted += OnSlotHovered;
            }

            inventory.Changed += Refresh;
            if (menu != null) menu.TabChanged += OnTabChanged;

            Refresh();
        }

        private void OnDestroy()
        {
            if (inventory != null) inventory.Changed -= Refresh;
            if (menu != null) menu.TabChanged -= OnTabChanged;

            if (slots == null) return;
            foreach (var slot in slots)
            {
                slot.Clicked -= OnSlotClicked;
                slot.HoverStarted -= OnSlotHovered;
            }
        }

        void Refresh()
        {
            for (int i = 0; i < slots.Length; i++)
                slots[i].SetItem(inventory.GetAt(i));

            // The item on show was sold, used or equipped
            if (details != null && details.ShownItem != null && !inventory.Contains(details.ShownItem)
                && !IsEquipped(details.ShownItem))
            {
                details.Clear();
            }
        }

        void OnTabChanged(MenuTab tab)
        {
            // The action hint ("CLICK TO SELL"...) depends on the tab
            if (details != null && details.ShownItem != null && inventory.Contains(details.ShownItem))
                ShowDetails(details.ShownItem);
        }

        void OnSlotHovered(ItemSlotUI slot)
        {
            if (slot.Item != null) ShowDetails(slot.Item);
        }

        void ShowDetails(Item item)
        {
            if (details == null) return;

            var compare = item.IsConsumable ? CompareMode.NONE : CompareMode.EQUIP;
            details.Show(item, ActionText(item), compare);
        }

        string ActionText(Item item)
        {
            switch (CurrentTab)
            {
                case MenuTab.EQUIP: return item.IsConsumable ? "CLICK TO USE" : "CLICK TO EQUIP";
                case MenuTab.SHOP: return $"CLICK TO SELL FOR {item.SellPrice} G";
                default: return item.IsConsumable ? "" : "OPEN EQUIP TO WEAR";
            }
        }

        void OnSlotClicked(ItemSlotUI slot)
        {
            var item = slot.Item;
            if (item == null) return;

            switch (CurrentTab)
            {
                case MenuTab.EQUIP:
                    if (item.IsConsumable) Use(item);
                    else Equip(item);
                    break;

                case MenuTab.SHOP:
                    Sell(item);
                    break;
            }
        }

        void Equip(Item item)
        {
            inventory.Remove(item);

            // Whatever was in that slot goes back into the bag (there's room: we just freed one)
            Item previous = hero.Equipment.Equip(item);
            if (previous != null) inventory.Add(previous);

            if (details != null) details.Clear();
        }

        void Use(Item item)
        {
            var stats = hero.Stats;
            if (item.HealAmount > 0f) stats.Health.Change(item.HealAmount);
            if (item.ManaAmount > 0f) stats.Mana.Change(item.ManaAmount);

            inventory.Remove(item);
        }

        void Sell(Item item)
        {
            if (!inventory.Remove(item)) return;
            wallet.Add(item.SellPrice);
        }

        bool IsEquipped(Item item) => hero != null && hero.Equipment.Get(item.Slot) == item;
    }
}
