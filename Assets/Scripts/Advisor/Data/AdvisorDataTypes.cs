using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonHousehold.Advisor.Data
{
    [Serializable]
    public struct AdventurerSnapshot
    {
        [Range(0f, 1f)] public float healthNormalized; // 0.0 to 1.0
        [Range(0f, 1f)] public float energyNormalized; // 0.0 to 1.0 
        public float attackPower;
        public float defensePower;
        public int currentGold;
        public bool hasBrokenGear;
    }

    [Serializable]
    public struct DungeonTierInfo
    {
        public int tierIndex;
        public string tierName;
        public float recommendedCombatPower;
        public int expectedGoldReward;
        [Range(0f, 1f)] public float threatLevel; // Difficulty baseline
        public bool isUnlocked;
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
        public float estimatedStatBonus;      // Projected combat increase
        public float estimatedNeedFulfillment; // Projected need recovery increase
        public bool isAffordable;
    }
}