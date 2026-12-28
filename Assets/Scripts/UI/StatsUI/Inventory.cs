using System;
using System.Collections.Generic;

namespace DungeonHousehold.Stats
{
    // The bag: a list of items with a fixed number of slots. Plain C#, like Equipment.
    public class Inventory
    {
        public event Action Changed;

        public int Capacity { get; }
        public IReadOnlyList<Item> Items => items;
        public int Count => items.Count;
        public bool IsFull => items.Count >= Capacity;

        readonly List<Item> items = new List<Item>();

        public Inventory(int capacity)
        {
            Capacity = Math.Max(1, capacity);
        }

        public bool Add(Item item)
        {
            if (item == null || IsFull) return false;

            items.Add(item);
            Changed?.Invoke();
            return true;
        }

        public bool Remove(Item item)
        {
            if (!items.Remove(item)) return false;

            Changed?.Invoke();
            return true;
        }

        public bool Contains(Item item) => items.Contains(item);

        // null for an empty slot, so the grid can ask for any slot index
        public Item GetAt(int index) =>
            index >= 0 && index < items.Count ? items[index] : null;
    }
}
