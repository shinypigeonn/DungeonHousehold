using System;
using System.Collections.Generic;
using DungeonHousehold.Stats;
using UnityEngine;

namespace DungeonHousehold.UI
{
    // The six equipment slots around the character sprite. Click a slot to take the item off.
    public class EquipmentUI : MonoBehaviour
    {
        [Serializable]
        private class SlotView
        {
            public EquipmentSlots slot;
            public ItemSlotUI view;
        }

        [SerializeField] private StatsComponent hero;
        [SerializeField] private PlayerInventoryComponent player;
        [SerializeField] private ItemDetailsUI details;
        [SerializeField] private SlotView[] slots;

        Equipment equipment;
        readonly Dictionary<ItemSlotUI, EquipmentSlots> slotOfView = new Dictionary<ItemSlotUI, EquipmentSlots>();

        private void Start()
        {
            if (hero == null || player == null)
            {
                Debug.LogWarning("EquipmentUI: assign Hero and Player", this);
                return;
            }

            equipment = hero.Equipment;

            foreach (var entry in slots)
            {
                if (entry.view == null) continue;

                slotOfView[entry.view] = entry.slot;
                entry.view.Clicked += OnSlotClicked;
                entry.view.HoverStarted += OnSlotHovered;
            }

            equipment.Changed += OnEquipmentChanged;
            RefreshAll();
        }

        private void OnDestroy()
        {
            if (equipment != null) equipment.Changed -= OnEquipmentChanged;

            foreach (var view in slotOfView.Keys)
            {
                view.Clicked -= OnSlotClicked;
                view.HoverStarted -= OnSlotHovered;
            }
        }

        void RefreshAll()
        {
            foreach (var pair in slotOfView)
                pair.Key.SetItem(equipment.Get(pair.Value));
        }

        void OnEquipmentChanged(EquipmentSlots slot, Item item) => RefreshAll();

        void OnSlotHovered(ItemSlotUI view)
        {
            if (details == null || view.Item == null) return;

            string action = player.Inventory.IsFull ? "BAG IS FULL" : "CLICK TO UNEQUIP";
            details.Show(view.Item, action, CompareMode.UNEQUIP);
        }

        void OnSlotClicked(ItemSlotUI view)
        {
            if (view.Item == null || !slotOfView.TryGetValue(view, out var slot)) return;
            if (player.Inventory.IsFull) return; // nowhere to put it

            Item item = equipment.Unequip(slot);
            player.Inventory.Add(item);

            if (details != null) details.Clear();
        }
    }
}
