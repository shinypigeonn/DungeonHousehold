using System;
using UnityEngine;

namespace DungeonHousehold.Advisor.Data
{
    /// <summary>
    /// The bridge DTO between the stats system and the advisor.
    /// Gold is NOT part of the snapshot: ResourceManager is the single authority for gold.
    /// </summary>
    [Serializable]
    public struct AdventurerSnapshot
    {
        [Range(0f, 1f)] public float healthNormalized;          // 0.0 to 1.0
        [Range(0f, 1f)] public float energyNormalized;          // 0.0 to 1.0
        [Range(0f, 1f)] public float gearDurabilityNormalized;  // 1.0 = brand new, 0 = broken
        public float attackPower;
        public float defensePower;

        /// <summary>Single place that defines "combat power" for the advisor and mock combat.</summary>
        public float TotalPower => attackPower + defensePower;
    }

    /// <summary>Which home need a home object improves. Lets the advisor pick furniture by actual deficit.</summary>
    public enum HomeNeedType
    {
        None,
        Rest,
        Maintenance
    }

    [Serializable]
    public struct HomeQualitySnapshot
    {
        [Range(0f, 1f)] public float restQualityNormalized;
        [Range(0f, 1f)] public float maintenanceQualityNormalized;

        /// <summary>How much room for improvement there is for a given need (0 = maxed, 1 = nothing yet).</summary>
        public float GetDeficit(HomeNeedType need)
        {
            switch (need)
            {
                case HomeNeedType.Rest: return 1f - restQualityNormalized;
                case HomeNeedType.Maintenance: return 1f - maintenanceQualityNormalized;
                default: return 0.5f; // unknown need: neutral
            }
        }

        public float MaxDeficit => Mathf.Max(1f - restQualityNormalized, 1f - maintenanceQualityNormalized);
    }

    [Serializable]
    public struct DungeonTierInfo
    {
        public int tierIndex;
        public string tierName;
        public float recommendedCombatPower;
        public int expectedGoldReward;
        [Range(0f, 1f)] public float threatLevel;
        [Range(0f, 1f)] public float accessibilityNormalized; // 1.0 = unlocked, 0.0 = locked
    }

    public enum ShopItemCategory
    {
        HomeObject,
        GearEquipment,
        Consumable
    }

    [Serializable]
    public struct ShopItemInfo
    {
        public string itemId;
        public string displayName;
        public int goldCost;
        public ShopItemCategory category;
        public float estimatedStatBonus;
        public float estimatedNeedFulfillment;
        public HomeNeedType homeNeedTarget; // Only meaningful for HomeObject items
    }

    /// <summary>What a recommendation actually DOES, so the loop can execute it (no string matching).</summary>
    public enum AdvisorActionType
    {
        Rest,
        Embark,
        BuyGear,
        BuyHomeObject,
        BuySupplies
    }
}
