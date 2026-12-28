using UnityEngine;

namespace DungeonHousehold.Stats
{
    // Put this on the hero (next to StatsComponent). Owns the bag and the gold.
    public class PlayerInventoryComponent : MonoBehaviour
    {
        [SerializeField, Range(1, 60)] private int capacity = 18;
        [SerializeField] private int startingGold = 120;
        [SerializeField] private ItemData[] startingItems;

        // What the bag starts with (read-only)
        public System.Collections.Generic.IReadOnlyList<ItemData> StartingItems => startingItems;

        public Inventory Inventory { get; private set; }
        public Wallet Wallet { get; private set; }

        // Awake, so the bag exists before any UI reads it in Start
        private void Awake()
        {
            Inventory = new Inventory(capacity);
            Wallet = new Wallet(startingGold);

            if (startingItems == null) return;

            foreach (var data in startingItems)
            {
                if (data != null) Inventory.Add(data.CreateItem());
            }
        }
    }
}
