using System;
using System.Collections.Generic;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Interfaces;
using DungeonHousehold.Loop.Services;

namespace DungeonHousehold.Integration
{
    [Serializable]
    public class GearShopEntry
    {
        public string itemId = "item";
        public string displayName = "Item";
        [Min(0)] public int goldCost = 20;
        public AutoBattler.EquipmentSlots slot = AutoBattler.EquipmentSlots.HAND_RIGHT;

        [Tooltip("Boosts are ADDED to the multiplier, e.g. attack = (1 + sum of boosts) x hero base attack.")]
        public double attackBoost;
        public double magAttackBoost;
        public double defenseBoost;
        public double magDefenseBoost;
    }

    /// <summary>
    /// A gear shop for the loop, on top of the PlayerBattler.Equip().
    /// Gold is spent through ResourceManager (not PlayerBattler.Gold). Equipment REPLACES whatever is in its slot,
    /// so the advisor is told the real power GAIN of each item over what the hero currently wears.
    /// </summary>
    public class AutoBattlerGearShop : MonoBehaviour, IShopDataProvider, IShopPurchaseService, IStateChangeNotifier, IResettable
    {
        [SerializeField] private AutoBattler.PlayerBattler player;
        [SerializeField] private AutoBattlerAdventurerAdapter adventurer; // optional: notified after a purchase
        [SerializeField] private ResourceManager resourceManager;

        [SerializeField]
        private List<GearShopEntry> entries = new List<GearShopEntry>
        {
            new GearShopEntry { itemId = "sword_iron",   displayName = "Iron Shortsword",     goldCost = 25,  slot = AutoBattler.EquipmentSlots.HAND_RIGHT, attackBoost = 1.0 },
            new GearShopEntry { itemId = "shield_wood",  displayName = "Oak Tower Shield",    goldCost = 20,  slot = AutoBattler.EquipmentSlots.HAND_LEFT,  defenseBoost = 1.0 },
            new GearShopEntry { itemId = "armor_chain",  displayName = "Reinforced Chainmail", goldCost = 40,  slot = AutoBattler.EquipmentSlots.CHEST,     defenseBoost = 1.5 },
            new GearShopEntry { itemId = "sword_steel",  displayName = "Steel Broadsword",    goldCost = 60,  slot = AutoBattler.EquipmentSlots.HAND_RIGHT, attackBoost = 2.5 },
            new GearShopEntry { itemId = "armor_plate",  displayName = "Knight's Full Plate", goldCost = 90,  slot = AutoBattler.EquipmentSlots.CHEST,     defenseBoost = 3.0 },
            new GearShopEntry { itemId = "sword_runic",  displayName = "Runic Greatsword",    goldCost = 110, slot = AutoBattler.EquipmentSlots.HAND_RIGHT, attackBoost = 4.0 }
        };

        public event Action OnStateChanged;

        private readonly HashSet<string> owned = new HashSet<string>();
        private readonly List<ShopItemInfo> buffer = new List<ShopItemInfo>();

        private void Awake()
        {
            if (player == null) player = FindAnyObjectByType<AutoBattler.PlayerBattler>();
            if (adventurer == null) adventurer = FindAnyObjectByType<AutoBattlerAdventurerAdapter>();
            if (resourceManager == null) resourceManager = FindAnyObjectByType<ResourceManager>();
        }

        // ------------------------------------------------------------------ IShopDataProvider

        public IReadOnlyList<ShopItemInfo> GetAvailablePurchases()
        {
            buffer.Clear();
            if (player == null) return buffer;

            AutoBattler.PlayerBattler.PlayerSnapshot s = player.CreateSnapshot();
            for (int i = 0; i < entries.Count; i++)
            {
                GearShopEntry e = entries[i];
                if (e == null || owned.Contains(e.itemId)) continue;

                double gain = PowerWith(s, e) - PowerWith(s, null);
                if (gain <= 0.0001) continue; // no improvement over what is worn in that slot

                buffer.Add(new ShopItemInfo
                {
                    itemId = e.itemId,
                    displayName = e.displayName,
                    goldCost = e.goldCost,
                    category = ShopItemCategory.GearEquipment,
                    estimatedStatBonus = (float)gain
                });
            }
            return buffer;
        }

        /// <summary>Hero power (attack + defense) if 'replacement' were worn in its slot (null = current gear).</summary>
        private static double PowerWith(in AutoBattler.PlayerBattler.PlayerSnapshot s, GearShopEntry replacement)
        {
            double attack = 1.0;
            double defense = 1.0;
            AutoBattler.Equipment[] gear = s.EquippedGearCopy;

            for (int i = 0; i < gear.Length; i++)
            {
                if (replacement != null && i == (int)replacement.slot)
                {
                    attack += replacement.attackBoost;
                    defense += replacement.defenseBoost;
                }
                else
                {
                    attack += gear[i].AttackBoost;
                    defense += gear[i].DefenseBoost;
                }
            }
            return attack * s.BaseAttack + defense * s.BaseDefense;
        }

        // ------------------------------------------------------------------ IShopPurchaseService

        public bool TryPurchase(string itemId)
        {
            if (player == null || resourceManager == null || string.IsNullOrEmpty(itemId) || owned.Contains(itemId)) return false;

            GearShopEntry entry = entries.Find(e => e != null && e.itemId == itemId);
            if (entry == null) return false;

            AutoBattler.PlayerBattler.PlayerSnapshot s = player.CreateSnapshot();
            if (PowerWith(s, entry) - PowerWith(s, null) <= 0.0001) return false;

            if (!resourceManager.TrySpendGold(entry.goldCost)) return false;

            player.Equip(new AutoBattler.Equipment(entry.slot, entry.attackBoost, entry.magAttackBoost, entry.defenseBoost, entry.magDefenseBoost));
            owned.Add(entry.itemId);

            Debug.Log($"<color=green>[Gear Shop] Bought {entry.displayName} ({entry.slot}) for {entry.goldCost}g.</color>");
            if (adventurer != null) adventurer.NotifyExternalChange(); // (not ?. : Unity null checks)
            OnStateChanged?.Invoke();
            return true;
        }

        public void ResetState()
        {
            owned.Clear(); // the hero's equipment itself is restored by the adventurer adapter
            OnStateChanged?.Invoke();
        }
    }
}
