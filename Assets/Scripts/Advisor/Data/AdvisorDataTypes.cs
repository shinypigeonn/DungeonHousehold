using System;
using UnityEngine;

namespace DungeonHousehold.Advisor.Data
{
    [Serializable]
    public struct AdventurerSnapshot
    {
        [Range(0f, 1f)] public float healthNormalized;          // 0.0 to 1.0
        [Range(0f, 1f)] public float energyNormalized;          // 0.0 to 1.0
        [Range(0f, 1f)] public float gearDurabilityNormalized;  // 1.0 = brand new, <= 0.1 = broken/critical
        public float attackPower;
        public float defensePower;
        public int currentGold;
    }

    [Serializable]
    public struct HomeQualitySnapshot
    {
        [Range(0f, 1f)] public float restQualityNormalized;     
        [Range(0f, 1f)] public float maintenanceQualityNormalized; 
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
    }
}