using System;
using System.Collections.Generic;

namespace DungeonHousehold.Stats
{
    // TEMPORARY item. Later: data-driven (ScriptableObject template + generated modifiers).
    public class Item
    {
        public string Name { get; }
        public EquipmentSlots Slot { get; }
        public IReadOnlyList<StatModifier> Modifiers => modifiers;

        readonly List<StatModifier> modifiers = new List<StatModifier>();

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
