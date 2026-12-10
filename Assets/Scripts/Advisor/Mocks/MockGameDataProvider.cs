using System.Collections.Generic;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Services;

namespace DungeonHousehold.Advisor.Mocks
{
    public class MockGameDataProvider : MonoBehaviour,
        IAdventurerDataProvider,
        IHomeStateProvider,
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
            gearDurabilityNormalized = 1.0f,
            attackPower = 10f,
            defensePower = 5f,
            currentGold = 60
        };

        [Header("Home Smart Objects State (Mock)")]
        [SerializeField]
        private HomeQualitySnapshot homeQuality = new HomeQualitySnapshot
        {
            restQualityNormalized = 0.35f,
            maintenanceQualityNormalized = 0.2f
        };

        [Header("Dungeon Tiers (Mock)")]
        [SerializeField]
        private List<DungeonTierInfo> dungeonTiers = new List<DungeonTierInfo>
        {
            new DungeonTierInfo { tierIndex = 1, tierName = "Rat Cellar (Tier 1)", recommendedCombatPower = 15f, expectedGoldReward = 40, threatLevel = 0.2f, accessibilityNormalized = 1.0f },
            new DungeonTierInfo { tierIndex = 2, tierName = "Goblin Caves (Tier 2)", recommendedCombatPower = 28f, expectedGoldReward = 85, threatLevel = 0.5f, accessibilityNormalized = 0.0f },
            new DungeonTierInfo { tierIndex = 3, tierName = "Crypt of Lich (Tier 3)", recommendedCombatPower = 52f, expectedGoldReward = 220, threatLevel = 0.85f, accessibilityNormalized = 0.0f }
        };

        [Header("Shop Catalogue (Full Progression)")]
        [SerializeField]
        private List<ShopItemInfo> shopCatalogue = new List<ShopItemInfo>
        {
            // Tier 1 Starter Gear
            new ShopItemInfo { itemId = "sword_iron", displayName = "Iron Shortsword", goldCost = 35, category = ShopItemCategory.GearEquipment, estimatedStatBonus = 10f },
            new ShopItemInfo { itemId = "shield_wood", displayName = "Oak Tower Shield", goldCost = 25, category = ShopItemCategory.GearEquipment, estimatedStatBonus = 8f },

            // Tier 2 Midgame Gear
            new ShopItemInfo { itemId = "armor_chain", displayName = "Reinforced Chainmail", goldCost = 55, category = ShopItemCategory.GearEquipment, estimatedStatBonus = 12f },
            new ShopItemInfo { itemId = "sword_steel", displayName = "Steel Broadsword", goldCost = 70, category = ShopItemCategory.GearEquipment, estimatedStatBonus = 16f },

            // Tier 3 Endgame Gear (Needed to reach 52+ Power!)
            new ShopItemInfo { itemId = "armor_plate", displayName = "Knight's Full Plate", goldCost = 110, category = ShopItemCategory.GearEquipment, estimatedStatBonus = 22f },
            new ShopItemInfo { itemId = "sword_runic", displayName = "Runic Greatsword", goldCost = 125, category = ShopItemCategory.GearEquipment, estimatedStatBonus = 26f },

            // Home Objects
            new ShopItemInfo { itemId = "bed_comfort", displayName = "Goose-Feather Bed", goldCost = 45, category = ShopItemCategory.HomeObject, estimatedNeedFulfillment = 0.45f },
            new ShopItemInfo { itemId = "workbench", displayName = "Repair Workbench", goldCost = 30, category = ShopItemCategory.HomeObject, estimatedNeedFulfillment = 0.40f }
        };

        private void Awake()
        {
            if (resourceManager == null) resourceManager = GetComponent<ResourceManager>();
        }

        // IAdventurerDataProvider 
        public AdventurerSnapshot GetAdventurerSnapshot()
        {
            if (resourceManager != null) adventurer.currentGold = resourceManager.CurrentGold;
            return adventurer;
        }

        // IHomeStateProvider 
        public HomeQualitySnapshot GetHomeSnapshot() => homeQuality;

        public void PerformHomeRestCycle(ref AdventurerSnapshot target)
        {
            float hpGain = 0.20f + (homeQuality.restQualityNormalized * 0.60f);
            float energyGain = 0.25f + (homeQuality.restQualityNormalized * 0.65f);
            float repairGain = 0.10f + (homeQuality.maintenanceQualityNormalized * 0.50f);

            target.healthNormalized = Mathf.Clamp01(target.healthNormalized + hpGain);
            target.energyNormalized = Mathf.Clamp01(target.energyNormalized + energyGain);
            target.gearDurabilityNormalized = Mathf.Clamp01(target.gearDurabilityNormalized + repairGain);

            adventurer = target;
        }

        // IDungeonDataProvider 
        public IReadOnlyList<DungeonTierInfo> GetAvailableDungeons() => dungeonTiers;
        public DungeonTierInfo GetTier(int tierIndex) => dungeonTiers.Find(d => d.tierIndex == tierIndex);

        // IShopDataProvider 
        public IReadOnlyList<ShopItemInfo> GetAvailablePurchases() => shopCatalogue;

        // IResourceEconomyProvider 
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

        // Sandbox Setters 
        public void SetHealth(float health) => adventurer.healthNormalized = Mathf.Clamp01(health);
        public void SetEnergy(float energy) => adventurer.energyNormalized = Mathf.Clamp01(energy);
        public void SetDurability(float durability) => adventurer.gearDurabilityNormalized = Mathf.Clamp01(durability);
        public void SetAttackPower(float atk) => adventurer.attackPower = Mathf.Max(1f, atk);
        public void SetDefensePower(float def) => adventurer.defensePower = Mathf.Max(0f, def);

        public void SetTierAccessibility(int tierIndex, float accessibility)
        {
            for (int i = 0; i < dungeonTiers.Count; i++)
            {
                if (dungeonTiers[i].tierIndex == tierIndex)
                {
                    var tier = dungeonTiers[i];
                    tier.accessibilityNormalized = Mathf.Clamp01(accessibility);
                    dungeonTiers[i] = tier;
                    break;
                }
            }
        }

        public bool PurchaseShopItem(ShopItemInfo item)
        {
            if (resourceManager != null)
            {
                if (!resourceManager.TrySpendGold(item.goldCost)) return false;
            }
            else if (!TrySpendGold(item.goldCost)) return false;

            if (item.category == ShopItemCategory.GearEquipment)
            {
                adventurer.attackPower += item.estimatedStatBonus * 0.6f;
                adventurer.defensePower += item.estimatedStatBonus * 0.4f;
                adventurer.gearDurabilityNormalized = 1.0f;
                Debug.Log($"<color=green>[Shop] Bought {item.displayName}! New Total Power: {(adventurer.attackPower + adventurer.defensePower):F0}</color>");
            }
            else if (item.category == ShopItemCategory.HomeObject)
            {
                if (item.itemId.Contains("bed"))
                {
                    homeQuality.restQualityNormalized = Mathf.Clamp01(homeQuality.restQualityNormalized + item.estimatedNeedFulfillment);
                    Debug.Log($"<color=green>[Shop] Upgraded Bed! Home Rest Quality is now: {homeQuality.restQualityNormalized * 100:F0}%</color>");
                }
                else if (item.itemId.Contains("workbench"))
                {
                    homeQuality.maintenanceQualityNormalized = Mathf.Clamp01(homeQuality.maintenanceQualityNormalized + item.estimatedNeedFulfillment);
                    Debug.Log($"<color=green>[Shop] Upgraded Workbench! Gear Maintenance Quality is now: {homeQuality.maintenanceQualityNormalized * 100:F0}%</color>");
                }
            }

            return true;
        }

        public void ResetFullMockState()
        {
            adventurer.healthNormalized = 1f;
            adventurer.energyNormalized = 1f;
            adventurer.gearDurabilityNormalized = 1f;
            adventurer.attackPower = 10f;
            adventurer.defensePower = 5f;
            homeQuality.restQualityNormalized = 0.35f;
            homeQuality.maintenanceQualityNormalized = 0.2f;
            SetTierAccessibility(1, 1f);
            SetTierAccessibility(2, 0f);
            SetTierAccessibility(3, 0f);
        }
    }
}