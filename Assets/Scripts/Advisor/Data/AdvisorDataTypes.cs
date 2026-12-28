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
                default: return 0.5f;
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
        [Tooltip("Stage band this tier covers (set from the adventure length at start-up). 0 = not stage based.")]
        public int firstStage;
        public int lastStage;   // clearing this stage clears the tier
        [Range(0f, 1f)] public float threatLevel;
        [Range(0f, 1f)] public float accessibilityNormalized; // 1.0 = unlocked, 0.0 = locked

        /// <summary>The one definition of "unlocked" (the accessibility is a 0..1 value so a half-open tier can be shown).</summary>
        public bool IsUnlocked => accessibilityNormalized > 0.5f;
    }

    /// <summary>
    /// The kinds of things a shop can offer, as plain ids: a new kind of item needs a new id in the shop that sells it and an
    /// advisor action asset that targets it. No advisor code changes. (These are only the ids the project ships with.)
    /// </summary>
    public static class ShopCategories
    {
        public const string Gear = "gear";                 // equipment on sale
        public const string GearInBag = "gear-in-bag";     // gear that is already bought and sits in the bag: it only gives stats once worn
        public const string HomeObject = "home";           // furniture for the home
    }

    [Serializable]
    public struct ShopItemInfo
    {
        public string itemId;
        public string displayName;
        public int goldCost;
        [Tooltip("One of ShopCategories (or any id an advisor action targets).")]
        public string category;
        public float estimatedStatBonus;         // combat power the item adds
        public float estimatedNeedFulfillment;   // how much of a home need it fills
        public HomeNeedType homeNeedTarget;      // the need above (None when the item is not for the home)
    }

    /// <summary>What kind of target a recommendation carries (so the loop knows what to pass to the command).</summary>
    public enum AdvisorTargetKind
    {
        None,
        DungeonTier,   // a dungeon tier (Embark)
        ShopItem,      // the best item of a shop category (Buy / Equip / Install)
        Supplies       // the prep supplies (potions): the price is read from the supply provider
    }
}
