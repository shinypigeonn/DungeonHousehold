using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonHousehold.Stats
{
    // One item the player owns. Made from an ItemData template (or by code for tests).
    public class Item
    {
        public ItemData Data { get; }
        public string Name { get; }
        public EquipmentSlots Slot { get; }
        public IReadOnlyList<StatModifier> Modifiers => modifiers;

        public ItemType Type => Data != null ? Data.type : ItemType.EQUIPMENT;
        public bool IsConsumable => Type == ItemType.CONSUMABLE;
        public Sprite Icon => Data != null ? Data.icon : null;
        public string Description => Data != null ? Data.description : "";
        public int Price => Data != null ? Data.price : 0;
        public int SellPrice => Mathf.Max(1, Price / 2);
        public float HealAmount => Data != null ? Data.healAmount : 0f;
        public float ManaAmount => Data != null ? Data.manaAmount : 0f;

        readonly List<StatModifier> modifiers = new List<StatModifier>();

        public Item(ItemData data)
        {
            Data = data ?? throw new ArgumentNullException(nameof(data));
            Name = data.itemName;
            Slot = data.slot;

            foreach (var mod in data.modifiers)
                modifiers.Add(new StatModifier(mod.stat, mod.flat, mod.percent, this));
        }

        // For quick tests without a ScriptableObject
        public Item(string name, EquipmentSlots slot)
        {
            Name = name;
            Slot = slot;
        }

        // The item is the Source, so unequipping removes exactly its modifiers
        public Item AddFlat(StatType type, float value)
        {
            modifiers.Add(StatModifier.Flat(type, value, this));
            return this;
        }

        public Item AddPercent(StatType type, float percent)
        {
            modifiers.Add(StatModifier.Percent(type, percent, this));
            return this;
        }
    }

    public class Equipment
    {
        public event Action<EquipmentSlots, Item> Changed; // item is null when a slot is emptied

        readonly CharacterStats stats;
        readonly Dictionary<EquipmentSlots, Item> equipped = new Dictionary<EquipmentSlots, Item>();

        public Equipment(CharacterStats stats)
        {
            this.stats = stats ?? throw new ArgumentNullException(nameof(stats));
        }

        public Item Get(EquipmentSlots slot) =>
            equipped.TryGetValue(slot, out var item) ? item : null;

        // Returns the item that was in the slot before (or null), e.g. to put back in the inventory
        public Item Equip(Item item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            if (item.IsConsumable) throw new ArgumentException($"{item.Name} is a consumable and can't be equipped");

            var previous = Unequip(item.Slot);

            equipped[item.Slot] = item;
            foreach (var mod in item.Modifiers)
                stats.AddModifier(mod);

            Changed?.Invoke(item.Slot, item);
            return previous;
        }

        public Item Unequip(EquipmentSlots slot)
        {
            if (!equipped.TryGetValue(slot, out var item)) return null;

            equipped.Remove(slot);
            stats.RemoveModifiersFromSource(item);

            Changed?.Invoke(slot, null);
            return item;
        }
    }
}
