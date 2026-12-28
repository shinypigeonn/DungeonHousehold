using System;
using System.Collections.Generic;
using UnityEngine;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Interfaces;
using DungeonHousehold.Stats;
using DungeonHousehold.UI;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// The hero's POTIONS: the only preparation for a dungeon run (rations do not exist any more).
    ///
    ///  * The potions are the merchant's real Potion item in the hero's bag. The run drinks them (the fighter gets exactly as many
    ///    as the bag holds) and the ones that were drunk are removed from the bag afterwards.
    ///  * The advisor sees them as 'prep': PrepQuality = potions carried / potions a run is prepared with (TargetPotions),
    ///    so 'Buy Potions' raises its win odds, and it keeps buying one at a time until the hero is stocked.
    ///  * The player buys them in the ordinary GEAR page of the merchant. The potion item is the first consumable that heals
    ///    in the merchant's stock (or the one assigned below).
    /// </summary>
    public class PotionStock : MonoBehaviour, IPotionSupply, IStateChangeNotifier
    {
        private IResourceLedger resourceManager;
        [SerializeField] private PlayerInventoryComponent inventory;
        private ICombatForecast combat;
        [SerializeField] private AutoBattler.PlayerBattler player;
        [Tooltip("The potion that is bought and drunk. Empty = the first healing consumable in the merchant's stock.")]
        [SerializeField] private ItemData potion;
        [Tooltip("Used when there is no combat service to ask.")]
        [SerializeField, Min(1)] private int fallbackTarget = 3;

        public event Action OnStateChanged;

        private ShopUI shopUi;
        private bool subscribed;
        private bool healApplied;

        private void Awake()
        {
            if (inventory == null) inventory = FindAnyObjectByType<PlayerInventoryComponent>();
            if (resourceManager == null) resourceManager = DungeonHousehold.Loop.SceneServices.Find<IResourceLedger>();
            if (combat == null) combat = DungeonHousehold.Loop.SceneServices.Find<ICombatForecast>();
            if (player == null) player = FindAnyObjectByType<AutoBattler.PlayerBattler>();
            shopUi = FindAnyObjectByType<ShopUI>(FindObjectsInactive.Include);
        }

        private void Start()
        {
            Subscribe();
            _ = PotionData;
        }

        private void OnDestroy()
        {
            if (subscribed && inventory != null && inventory.Inventory != null) inventory.Inventory.Changed -= HandleChanged;
        }

        private void Subscribe()
        {
            if (subscribed || inventory == null || inventory.Inventory == null) return;
            inventory.Inventory.Changed += HandleChanged;
            subscribed = true;
        }

        private void HandleChanged() => OnStateChanged?.Invoke();

        /// <summary>The potion on sale (null when the merchant sells none).</summary>
        public ItemData PotionData
        {
            get
            {
                if (potion != null) return potion;

                if (shopUi != null)
                {
                    var stock = shopUi.Stock;
                    if (stock != null)
                    {
                        for (int i = 0; i < stock.Count; i++)
                            if (IsHealthPotion(stock[i])) { potion = stock[i]; break; }
                    }
                }
                ApplyHeal();
                return potion;
            }
        }

        private static bool IsHealthPotion(ItemData data) => data != null && data.type == ItemType.CONSUMABLE && data.healAmount > 0f;

        /// <summary>The fighter heals with the same amount the potion says (shop text, inventory and dungeon agree).</summary>
        private void ApplyHeal()
        {
            if (healApplied || potion == null || player == null) return;
            player.PotionHeal = potion.healAmount;
            healApplied = true;
        }

        public int HealthPotions
        {
            get
            {
                if (inventory == null || inventory.Inventory == null) return 0;
                int count = 0;
                IReadOnlyList<Item> bag = inventory.Inventory.Items;
                for (int i = 0; i < bag.Count; i++)
                    if (bag[i].IsConsumable && bag[i].HealAmount > 0f) count++;
                return count;
            }
        }

        public int TargetPotions => Mathf.Max(1, combat != null ? combat.PotionsPerRun : fallbackTarget);
        public bool HasPrepSupplies => HealthPotions >= TargetPotions;
        public int SupplyCost => PotionData != null ? PotionData.price : 0;
        public float PrepQuality => Mathf.Clamp01(HealthPotions / (float)TargetPotions);

        public bool TryBuyPotion(out string failReason)
        {
            failReason = null;
            ItemData data = PotionData;
            if (data == null || inventory == null || inventory.Inventory == null || resourceManager == null) failReason = "The merchant sells no potions.";
            else if (inventory.Inventory.IsFull) failReason = "The bag is full.";
            else if (!resourceManager.CanAfford(data.price)) failReason = $"Not enough gold for a potion ({data.price}g).";
            if (failReason != null) return false;

            if (!resourceManager.TrySpendGold(data.price)) { failReason = "Not enough gold."; return false; }
            inventory.Inventory.Add(data.CreateItem());
            return true;
        }

        public void ConsumePotions(int count)
        {
            if (count <= 0 || inventory == null || inventory.Inventory == null) return;

            // work on a copy: Remove changes the bag's list
            var potions = new List<Item>();
            foreach (Item item in inventory.Inventory.Items)
                if (item.IsConsumable && item.HealAmount > 0f) potions.Add(item);

            for (int i = 0; i < count && i < potions.Count; i++) inventory.Inventory.Remove(potions[i]);
        }
    }
}
