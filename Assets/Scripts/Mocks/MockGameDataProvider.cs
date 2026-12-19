using System;
using System.Collections.Generic;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;
using DungeonHousehold.Loop.Services;

namespace DungeonHousehold.Mocks
{
    /// <summary>
    /// TEMPORARY sandbox stand-in for the systems (stats, home/smart objects, shop, dungeons).
    /// Delete it once the real components implement the same interfaces (see INTEGRATION.md).
    /// </summary>
    public class MockGameDataProvider : MonoBehaviour,
        IAdventurerDataProvider,
        IHomeStateProvider,
        IDungeonDataProvider,
        IShopDataProvider,
        IHomeSimulation,
        IAdventurerStateWriter,
        IDungeonProgression,
        IShopPurchaseService,
        IStateChangeNotifier,
        IResettable
    {
        [Header("Authority References")]
        [Tooltip("Used to spend gold when buying shop items.")]
        [SerializeField] private ResourceManager resourceManager;

        [Header("Adventurer State (Mock)")]
        [SerializeField]
        private AdventurerSnapshot adventurer = new AdventurerSnapshot
        {
            healthNormalized = 1.0f,
            energyNormalized = 1.0f,
            gearDurabilityNormalized = 1.0f,
            attackPower = 10f,
            defensePower = 5f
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

            // Home Objects (each declares which need it improves)
            new ShopItemInfo { itemId = "bed_comfort", displayName = "Goose-Feather Bed", goldCost = 45, category = ShopItemCategory.HomeObject, estimatedNeedFulfillment = 0.45f, homeNeedTarget = HomeNeedType.Rest },
            new ShopItemInfo { itemId = "workbench", displayName = "Repair Workbench", goldCost = 30, category = ShopItemCategory.HomeObject, estimatedNeedFulfillment = 0.40f, homeNeedTarget = HomeNeedType.Maintenance }
        };

        [Header("Shop Participation (switch off what a real system now provides)")]
        [Tooltip("Turn OFF when a real gear shop (e.g. AutoBattlerGearShop) is connected.")]
        [SerializeField] private bool sellGear = true;
        [Tooltip("Turn OFF when the smart-object system provides real home upgrades.")]
        [SerializeField] private bool sellHomeObjects = true;

        // Runtime-only state
        private readonly HashSet<string> ownedItemIds = new HashSet<string>();
        private readonly List<ShopItemInfo> availableCache = new List<ShopItemInfo>();
        private bool cacheDirty = true;

        public event Action OnStateChanged;

        private void Awake()
        {
            if (resourceManager == null) resourceManager = GetComponent<ResourceManager>();
        }

        private void OnValidate() => cacheDirty = true;

        private bool IsSold(ShopItemCategory category)
        {
            if (category == ShopItemCategory.GearEquipment) return sellGear;
            if (category == ShopItemCategory.HomeObject) return sellHomeObjects;
            return true;
        }

        private void NotifyChanged() => OnStateChanged?.Invoke();

        // ------------------------------------------------------------ IAdventurerDataProvider
        public AdventurerSnapshot GetAdventurerSnapshot() => adventurer;

        // ------------------------------------------------------------ IHomeStateProvider
        public HomeQualitySnapshot GetHomeSnapshot() => homeQuality;

        // ------------------------------------------------------------ IHomeSimulation
        public void SleepUntilMorning(float recoveryMultiplier)
        {
            float mult = Mathf.Clamp01(recoveryMultiplier);
            float hpGain = (0.20f + homeQuality.restQualityNormalized * 0.60f) * mult;
            float energyGain = (0.25f + homeQuality.restQualityNormalized * 0.65f) * mult;
            float repairGain = (0.10f + homeQuality.maintenanceQualityNormalized * 0.50f) * mult;

            adventurer.healthNormalized = Mathf.Clamp01(adventurer.healthNormalized + hpGain);
            adventurer.energyNormalized = Mathf.Clamp01(adventurer.energyNormalized + energyGain);
            adventurer.gearDurabilityNormalized = Mathf.Clamp01(adventurer.gearDurabilityNormalized + repairGain);
            NotifyChanged();
        }

        // ------------------------------------------------------------ IAdventurerStateWriter
        public void ApplyExpeditionResult(in ExpeditionResult result)
        {
            adventurer.healthNormalized = Mathf.Clamp01(adventurer.healthNormalized - result.healthLost);
            adventurer.energyNormalized = Mathf.Clamp01(adventurer.energyNormalized - result.energyConsumed);
            adventurer.gearDurabilityNormalized = Mathf.Clamp01(adventurer.gearDurabilityNormalized - result.durabilityLost);
            NotifyChanged();
        }

        // ------------------------------------------------------------ IDungeonDataProvider / IDungeonProgression
        public IReadOnlyList<DungeonTierInfo> GetAvailableDungeons() => dungeonTiers;
        public DungeonTierInfo GetTier(int tierIndex) => dungeonTiers.Find(d => d.tierIndex == tierIndex);

        public void UnlockTier(int tierIndex) => SetTierAccessibility(tierIndex, 1f);

        // ------------------------------------------------------------ IShopDataProvider / IShopPurchaseService
        public IReadOnlyList<ShopItemInfo> GetAvailablePurchases()
        {
            if (cacheDirty)
            {
                availableCache.Clear();
                for (int i = 0; i < shopCatalogue.Count; i++)
                {
                    if (!ownedItemIds.Contains(shopCatalogue[i].itemId) && IsSold(shopCatalogue[i].category))
                        availableCache.Add(shopCatalogue[i]);
                }
                cacheDirty = false;
            }
            return availableCache;
        }

        public bool TryPurchase(string itemId)
        {
            if (string.IsNullOrEmpty(itemId) || ownedItemIds.Contains(itemId)) return false;

            int index = shopCatalogue.FindIndex(i => i.itemId == itemId);
            if (index < 0) return false;

            ShopItemInfo item = shopCatalogue[index];
            if (!IsSold(item.category)) return false;
            if (resourceManager == null || !resourceManager.TrySpendGold(item.goldCost)) return false;

            ownedItemIds.Add(item.itemId);
            cacheDirty = true;

            if (item.category == ShopItemCategory.GearEquipment)
            {
                adventurer.attackPower += item.estimatedStatBonus * 0.6f;
                adventurer.defensePower += item.estimatedStatBonus * 0.4f;
                Debug.Log($"<color=green>[Shop] Bought {item.displayName}! New Total Power: {adventurer.TotalPower:F0}</color>");
            }
            else if (item.category == ShopItemCategory.HomeObject)
            {
                switch (item.homeNeedTarget)
                {
                    case HomeNeedType.Rest:
                        homeQuality.restQualityNormalized = Mathf.Clamp01(homeQuality.restQualityNormalized + item.estimatedNeedFulfillment);
                        Debug.Log($"<color=green>[Shop] Installed {item.displayName}! Home Rest Quality is now: {homeQuality.restQualityNormalized * 100:F0}%</color>");
                        break;
                    case HomeNeedType.Maintenance:
                        homeQuality.maintenanceQualityNormalized = Mathf.Clamp01(homeQuality.maintenanceQualityNormalized + item.estimatedNeedFulfillment);
                        Debug.Log($"<color=green>[Shop] Installed {item.displayName}! Gear Maintenance Quality is now: {homeQuality.maintenanceQualityNormalized * 100:F0}%</color>");
                        break;
                }
            }

            NotifyChanged();
            return true;
        }

        // ------------------------------------------------------------ Sandbox setters (debug UI only)
        public void SetHealth(float health) { adventurer.healthNormalized = Mathf.Clamp01(health); NotifyChanged(); }
        public void SetEnergy(float energy) { adventurer.energyNormalized = Mathf.Clamp01(energy); NotifyChanged(); }
        public void SetDurability(float durability) { adventurer.gearDurabilityNormalized = Mathf.Clamp01(durability); NotifyChanged(); }
        public void SetAttackPower(float atk) { adventurer.attackPower = Mathf.Max(1f, atk); NotifyChanged(); }
        public void SetDefensePower(float def) { adventurer.defensePower = Mathf.Max(0f, def); NotifyChanged(); }

        public void SetTierAccessibility(int tierIndex, float accessibility)
        {
            for (int i = 0; i < dungeonTiers.Count; i++)
            {
                if (dungeonTiers[i].tierIndex != tierIndex) continue;

                DungeonTierInfo tier = dungeonTiers[i];
                tier.accessibilityNormalized = Mathf.Clamp01(accessibility);
                dungeonTiers[i] = tier;
                break;
            }
            NotifyChanged();
        }

        // ------------------------------------------------------------ IResettable
        public void ResetState()
        {
            adventurer.healthNormalized = 1f;
            adventurer.energyNormalized = 1f;
            adventurer.gearDurabilityNormalized = 1f;
            adventurer.attackPower = 10f;
            adventurer.defensePower = 5f;
            homeQuality.restQualityNormalized = 0.35f;
            homeQuality.maintenanceQualityNormalized = 0.2f;

            ownedItemIds.Clear();
            cacheDirty = true;

            for (int i = 0; i < dungeonTiers.Count; i++)
            {
                DungeonTierInfo tier = dungeonTiers[i];
                tier.accessibilityNormalized = tier.tierIndex == 1 ? 1f : 0f;
                dungeonTiers[i] = tier;
            }
            NotifyChanged();
        }

        public void ResetFullMockState() => ResetState();
    }
}
