using System;
using System.Collections.Generic;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Interfaces;
using DungeonHousehold.Stats;
using DungeonHousehold.UI;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// The advisor's gear shop, built on the stats REAL items (ItemData) and the SAME stock as the merchant tab of their UI.
    ///
    ///  * Stock: whatever the scene's ShopUI sells (its 'Stock' list is read, so adding an item there adds it for the advisor too),
    ///    plus the optional 'Extra Stock' below.
    ///  * The advisor is told the real power GAIN of each item: attack + defense of the hero with the item worn
    ///    (CharacterStats.CreatePreview) minus the hero as it is. Items that would not improve the slot are not offered.
    ///  * Buying: gold is spent through the loop's ResourceManager (the Wallet in the UI follows through GoldWalletBridge) and the item goes
    ///    into the bag. It gives NO stats until it is equipped (the EQUIP screen), so the advisor follows a purchase with an "Equip" recommendation:
    ///    gear in the bag that beats what is worn is listed as ShopCategories.GearInBag (cost 0) and worn through IGearEquipService.
    ///    Whatever was worn before goes back into the bag, so it can still be sold.
    /// </summary>
    public class ItemGearShop : MonoBehaviour, IShopDataProvider, IShopPurchaseService, IGearEquipService, IStateChangeNotifier, IResettable
    {
        private IHeroStatsLink statsLink;
        private IResourceLedger resourceManager;
        [SerializeField] private StatsComponent stats;
        [SerializeField] private PlayerInventoryComponent inventory;
        [Tooltip("The merchant of the UI: its stock is the advisor's stock too. Found automatically.")]
        [SerializeField] private ShopUI shopUi;
        [Tooltip("Extra items only the advisor's shop sells (usually empty).")]
        [SerializeField] private ItemData[] extraStock;

        public event Action OnStateChanged;

        private readonly List<ShopItemInfo> buffer = new List<ShopItemInfo>();
        private readonly List<ItemData> stockBuffer = new List<ItemData>();
        private bool subscribed;
        private bool warnedNoStock;

        private void Awake()
        {
            if (stats == null) stats = FindAnyObjectByType<StatsComponent>();
            if (inventory == null) inventory = FindAnyObjectByType<PlayerInventoryComponent>();
            if (resourceManager == null) resourceManager = DungeonHousehold.Loop.SceneServices.Find<IResourceLedger>();
            if (statsLink == null) statsLink = DungeonHousehold.Loop.SceneServices.Find<IHeroStatsLink>();
            if (shopUi == null) shopUi = FindAnyObjectByType<ShopUI>(FindObjectsInactive.Include);
        }

        private void Start() => Subscribe();

        private void OnDestroy()
        {
            if (!subscribed) return;
            if (inventory != null && inventory.Inventory != null) inventory.Inventory.Changed -= HandleChanged;
            if (stats != null && stats.Equipment != null) stats.Equipment.Changed -= HandleEquipmentChanged;
        }

        private void Subscribe()
        {
            if (subscribed || inventory == null || inventory.Inventory == null || stats == null || stats.Equipment == null) return;
            inventory.Inventory.Changed += HandleChanged;
            stats.Equipment.Changed += HandleEquipmentChanged;
            subscribed = true;
        }

        private void HandleChanged() => OnStateChanged?.Invoke();
        private void HandleEquipmentChanged(EquipmentSlots slot, Item item) => OnStateChanged?.Invoke();

        /// <summary>The items on sale: the UI merchant's stock plus the extra stock, without duplicates or empty slots.</summary>
        public IReadOnlyList<ItemData> Stock
        {
            get
            {
                stockBuffer.Clear();

                if (shopUi != null)
                {
                    IReadOnlyList<ItemData> uiStock = shopUi.Stock;
                    if (uiStock != null) AddStock(uiStock);
                    else if (!warnedNoStock)
                    {
                        warnedNoStock = true;
                        Debug.LogWarning("[ItemGearShop] The ShopUI has no stock list. Only the 'Extra Stock' list is used.", this);
                    }
                }

                AddStock(extraStock);
                return stockBuffer;
            }
        }

        private void AddStock(IReadOnlyList<ItemData> items)
        {
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
                if (items[i] != null && !stockBuffer.Contains(items[i])) stockBuffer.Add(items[i]);
        }

        private bool Owns(ItemData data)
        {
            if (inventory != null && inventory.Inventory != null)
            {
                IReadOnlyList<Item> bag = inventory.Inventory.Items;
                for (int i = 0; i < bag.Count; i++) if (bag[i].Data == data) return true;
            }

            Item worn = stats != null && stats.Equipment != null ? stats.Equipment.Get(data.slot) : null;
            return worn != null && worn.Data == data;
        }

        /// <summary>Attack + defense gained by wearing the item instead of what is in its slot now (same 'power' the advisor uses).</summary>
        private float PowerGain(Item candidate)
        {
            if (stats == null || stats.Stats == null || stats.Equipment == null) return 0f;

            CharacterStats now = stats.Stats;
            CharacterStats preview = now.CreatePreview(candidate, stats.Equipment.Get(candidate.Slot));

            float before = now.Get(StatType.ATTACK) + now.Get(StatType.DEFENSE);
            float after = preview.Get(StatType.ATTACK) + preview.Get(StatType.DEFENSE);
            return after - before;
        }

        public IReadOnlyList<ShopItemInfo> GetAvailablePurchases()
        {
            Subscribe();
            buffer.Clear();
            if (stats == null || stats.Stats == null) return buffer;

            // A full bag cannot take a purchase, so nothing is offered (equipping what is in the bag still is).
            bool bagFull = inventory != null && inventory.Inventory != null && inventory.Inventory.IsFull;

            IReadOnlyList<ItemData> stock = Stock;
            for (int i = 0; i < stock.Count && !bagFull; i++)
            {
                ItemData data = stock[i];
                if (data.type != ItemType.EQUIPMENT || Owns(data)) continue;

                float gain = PowerGain(data.CreateItem());
                if (gain <= 0.0001f) continue;

                buffer.Add(new ShopItemInfo
                {
                    itemId = data.name,
                    displayName = data.itemName,
                    goldCost = data.price,
                    category = ShopCategories.Gear,
                    estimatedStatBonus = gain
                });
            }

            if (inventory != null && inventory.Inventory != null)
            {
                IReadOnlyList<Item> bag = inventory.Inventory.Items;
                for (int i = 0; i < bag.Count; i++)
                {
                    Item candidate = bag[i];
                    if (candidate == null || candidate.IsConsumable || candidate.Data == null) continue;

                    float gain = PowerGain(candidate);
                    if (gain <= 0.0001f) continue;

                    buffer.Add(new ShopItemInfo
                    {
                        itemId = candidate.Data.name,
                        displayName = candidate.Name,
                        goldCost = 0,
                        category = ShopCategories.GearInBag,
                        estimatedStatBonus = gain
                    });
                }
            }
            return buffer;
        }

        public bool TryPurchase(string itemId)
        {
            if (stats == null || stats.Stats == null || inventory == null || inventory.Inventory == null || resourceManager == null) return false;
            if (string.IsNullOrEmpty(itemId)) return false;

            ItemData data = null;
            IReadOnlyList<ItemData> stock = Stock;
            for (int i = 0; i < stock.Count; i++) if (stock[i].name == itemId) { data = stock[i]; break; }

            if (data == null || data.type != ItemType.EQUIPMENT || Owns(data)) return false;
            if (inventory.Inventory.IsFull) return false;

            Item item = data.CreateItem();
            if (PowerGain(item) <= 0.0001f) return false;
            if (!resourceManager.TrySpendGold(data.price)) return false;

            inventory.Inventory.Add(item);

            Debug.Log($"<color=green>[Gear Shop] Bought {data.itemName} ({item.Slot}) for {data.price}g. It is in the bag: equip it to get its stats.</color>");
            OnStateChanged?.Invoke();
            return true;
        }

        /// <summary>Wears a piece of gear from the bag (same result as pressing EQUIP in the inventory): the old piece goes back into the bag.</summary>
        public bool TryEquip(string itemId, out string failReason)
        {
            failReason = null;
            if (stats == null || stats.Equipment == null || inventory == null || inventory.Inventory == null)
            {
                failReason = "The hero has no equipment.";
                return false;
            }

            Item item = null;
            IReadOnlyList<Item> bag = inventory.Inventory.Items;
            for (int i = 0; i < bag.Count; i++)
            {
                if (bag[i].Data != null && bag[i].Data.name == itemId && !bag[i].IsConsumable && PowerGain(bag[i]) > 0.0001f)
                {
                    item = bag[i];
                    break;
                }
            }
            if (item == null)
            {
                failReason = "That gear is no longer in the bag (or no longer an upgrade).";
                return false;
            }

            inventory.Inventory.Remove(item);
            Item previous = stats.Equipment.Equip(item);
            if (previous != null) inventory.Inventory.Add(previous);

            if (statsLink != null) statsLink.Flush();
            Debug.Log($"<color=green>[Gear Shop] Equipped {item.Name} ({item.Slot}).</color>");
            OnStateChanged?.Invoke();
            return true;
        }

        public void ResetState()
        {
            OnStateChanged?.Invoke();
        }
    }
}
