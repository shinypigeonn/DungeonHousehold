using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Services;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonHousehold.Advisor.Mocks
{
    public class MockGameDataProvider : MonoBehaviour,
        IAdventurerDataProvider,
        IDungeonDataProvider,
        IShopDataProvider,
        IResourceEconomyProvider
    {
        [Header("Authority References")]
        [SerializeField] private ResourceManager resourceManager;

        [Header("Adventurer State (Mock)")]
        [SerializeField]
        private AdventurerSnapshot adventurer = new AdventurerSnapshot
        {
            healthNormalized = 1.0f,
            energyNormalized = 1.0f,
            attackPower = 10f,
            defensePower = 5f,
            currentGold = 60,
            hasBrokenGear = false
        };

        [Header("Dungeon Tiers (Mock)")]
        [SerializeField]
        private List<DungeonTierInfo> dungeonTiers = new List<DungeonTierInfo>
        {
            new DungeonTierInfo { tierIndex = 1, tierName = "Rat Cellar (Tier 1)", recommendedCombatPower = 15f, expectedGoldReward = 40, threatLevel = 0.2f, isUnlocked = true },
            new DungeonTierInfo { tierIndex = 2, tierName = "Goblin Caves (Tier 2)", recommendedCombatPower = 28f, expectedGoldReward = 85, threatLevel = 0.5f, isUnlocked = false },
            new DungeonTierInfo { tierIndex = 3, tierName = "Crypt of Lich (Tier 3)", recommendedCombatPower = 52f, expectedGoldReward = 220, threatLevel = 0.85f, isUnlocked = false }
        };

        [Header("Shop Catalogue (Mock)")]
        [SerializeField]
        private List<ShopItemInfo> shopCatalogue = new List<ShopItemInfo>
        {
            new ShopItemInfo { itemId = "sword_iron", displayName = "Iron Shortsword", goldCost = 35, category = ShopItemCategory.GearEquipment, estimatedStatBonus = 10f },
            new ShopItemInfo { itemId = "shield_wood", displayName = "Oak Tower Shield", goldCost = 25, category = ShopItemCategory.GearEquipment, estimatedStatBonus = 8f },
            new ShopItemInfo { itemId = "bed_comfort", displayName = "Goose-Feather Bed", goldCost = 45, category = ShopItemCategory.HomeObject, estimatedNeedFulfillment = 0.5f },
            new ShopItemInfo { itemId = "training_dummy", displayName = "Practice Dummy", goldCost = 30, category = ShopItemCategory.HomeObject, estimatedStatBonus = 4f }
        };

        private void Awake()
        {
            if (resourceManager == null) resourceManager = GetComponent<ResourceManager>();
        }

        // --- IAdventurerDataProvider ---
        public AdventurerSnapshot GetAdventurerSnapshot()
        {
            if (resourceManager != null)
            {
                adventurer.currentGold = resourceManager.CurrentGold;
            }
            return adventurer;
        }

        // --- IDungeonDataProvider ---
        public IReadOnlyList<DungeonTierInfo> GetAvailableDungeons() => dungeonTiers;
        public DungeonTierInfo GetTier(int tierIndex) => dungeonTiers.Find(d => d.tierIndex == tierIndex);

        // --- IShopDataProvider ---
        public IReadOnlyList<ShopItemInfo> GetAvailablePurchases()
        {
            int gold = CurrentGold;
            for (int i = 0; i < shopCatalogue.Count; i++)
            {
                var item = shopCatalogue[i];
                item.isAffordable = item.goldCost <= gold;
                shopCatalogue[i] = item;
            }
            return shopCatalogue;
        }

        // --- IResourceEconomyProvider (Forward to ResourceManager authority) ---
        public int CurrentGold => resourceManager != null ? resourceManager.CurrentGold : adventurer.currentGold;
        public int CurrentDayOrTimeTick => resourceManager != null ? resourceManager.CurrentDayOrTimeTick : 1;
        public bool CanAfford(int cost) => CurrentGold >= cost;

        public bool TrySpendGold(int cost)
        {
            if (resourceManager != null) return resourceManager.TrySpendGold(cost);
            if (!CanAfford(cost)) return false;
            adventurer.currentGold -= cost;
            return true;
        }

        public void AddGold(int amount)
        {
            if (resourceManager != null) resourceManager.AddGold(amount);
            else adventurer.currentGold += amount;
        }

        public void AdvanceTime(int ticks)
        {
            if (resourceManager != null) resourceManager.AdvanceTime(ticks);
        }

        // --- Sandbox Mutation Methods ---
        public void SetHealth(float health) => adventurer.healthNormalized = Mathf.Clamp01(health);
        public void SetEnergy(float energy) => adventurer.energyNormalized = Mathf.Clamp01(energy);
        public void SetAttackPower(float atk) => adventurer.attackPower = Mathf.Max(1f, atk);
        public void SetDefensePower(float def) => adventurer.defensePower = Mathf.Max(0f, def);
        public void SetBrokenGear(bool broken) => adventurer.hasBrokenGear = broken;

        public void SetTierUnlocked(int tierIndex, bool unlocked)
        {
            for (int i = 0; i < dungeonTiers.Count; i++)
            {
                if (dungeonTiers[i].tierIndex == tierIndex)
                {
                    var tier = dungeonTiers[i];
                    tier.isUnlocked = unlocked;
                    dungeonTiers[i] = tier;
                    break;
                }
            }
        }

        public bool PurchaseShopItem(ShopItemInfo item)
        {
            // Deduct gold once through ResourceManager
            if (resourceManager != null)
            {
                if (!resourceManager.TrySpendGold(item.goldCost)) return false;
            }
            else if (!TrySpendGold(item.goldCost))
            {
                return false;
            }

            // Apply item effect to stats
            if (item.category == ShopItemCategory.GearEquipment)
            {
                adventurer.attackPower += item.estimatedStatBonus * 0.6f;
                adventurer.defensePower += item.estimatedStatBonus * 0.4f;
                Debug.Log($"<color=green>[Shop] Bought {item.displayName}! New Stats -> Atk: {adventurer.attackPower:F0}, Def: {adventurer.defensePower:F0}</color>");
            }
            else if (item.category == ShopItemCategory.HomeObject)
            {
                Debug.Log($"<color=green>[Shop] Installed {item.displayName}! Home rest recovery boosted.</color>");
            }

            return true;
        }

        public void ResetFullMockState()
        {
            adventurer.healthNormalized = 1f;
            adventurer.energyNormalized = 1f;
            adventurer.attackPower = 10f;
            adventurer.defensePower = 5f;
            adventurer.hasBrokenGear = false;
            SetTierUnlocked(1, true);
            SetTierUnlocked(2, false);
            SetTierUnlocked(3, false);
        }
    }
}