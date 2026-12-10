using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using DungeonHousehold.Advisor.Interfaces;

namespace DungeonHousehold.Advisor.Considerations
{
    public enum EvaluatorMetric
    {
        HealthNormalized,          // 0 to 1
        EnergyNormalized,          // 0 to 1
        VitalityDeficit,           // max(1-Health, 1-Energy) -> Urgency to rest
        GearDurability,            // 0 to 1 -> Gear condition
        HomeComfortDeficit,        // 1 - RestQuality -> Vetoes when comfort >= 80%
        SmartSuppliesNeed,         // Only needed when accessible dungeon is challenging!
        GearUpgradeUrgency,        // High when underpowered for next tier & gear is affordable
        CategoryAffordability,     // Evaluates if spending gold leaves a safe buffer
        TierAccessibility,         // 1 if accessible, 0 if locked
        CompoundWinProbability     // Compound 3-room survival probability
    }

    [CreateAssetMenu(fileName = "Consideration_Metric", menuName = "Advisor/Considerations/Unified Metric")]
    public class UnifiedMetricConsideration : UtilityConsideration
    {
        [Header("Metric Selection")]
        [SerializeField] private EvaluatorMetric metricType = EvaluatorMetric.HealthNormalized;

        [Header("Target Parameters (When Applicable)")]
        [Tooltip("Used by CompoundWinProbability and TierAccessibility")]
        [SerializeField] private int targetTierIndex = 1;

        [Tooltip("Used by CategoryAffordability")]
        [SerializeField] private ShopItemCategory targetCategory = ShopItemCategory.GearEquipment;

        [Tooltip("Minimum gold buffer to protect after purchase")]
        [SerializeField] private int desiredGoldBuffer = 15;

        protected override void GetInputValues(in AdvisorContext context, out float rawValue, out float normalizedValue)
        {
            var snap = context.Adventurer.GetAdventurerSnapshot();
            int currentGold = context.Economy.CurrentGold;

            switch (metricType)
            {
                case EvaluatorMetric.HealthNormalized:
                    rawValue = snap.healthNormalized;
                    normalizedValue = snap.healthNormalized;
                    break;

                case EvaluatorMetric.EnergyNormalized:
                    rawValue = snap.energyNormalized;
                    normalizedValue = snap.energyNormalized;
                    break;

                case EvaluatorMetric.VitalityDeficit:
                    // Urgency to rest is driven by the worst need
                    float hDeficit = 1.0f - snap.healthNormalized;
                    float eDeficit = 1.0f - snap.energyNormalized;
                    rawValue = Mathf.Max(hDeficit, eDeficit);
                    normalizedValue = rawValue;
                    break;

                case EvaluatorMetric.GearDurability:
                    rawValue = snap.gearDurabilityNormalized;
                    normalizedValue = snap.gearDurabilityNormalized;
                    break;

                case EvaluatorMetric.HomeComfortDeficit:
                    if (context.Adventurer is IHomeStateProvider home)
                    {
                        var homeSnap = home.GetHomeSnapshot();
                        // If rest quality is already >= 80%, desire to buy furniture is 0 (Veto)
                        if (homeSnap.restQualityNormalized >= 0.80f)
                        {
                            rawValue = 0f;
                            normalizedValue = 0f;
                            return;
                        }
                        rawValue = 1.0f - homeSnap.restQualityNormalized;
                        normalizedValue = rawValue;
                    }
                    else
                    {
                        rawValue = 0f;
                        normalizedValue = 0f;
                    }
                    break;

                case EvaluatorMetric.SmartSuppliesNeed:
                    bool hasSupplies = context.Economy is DungeonHousehold.Loop.Services.ResourceManager rm && rm.HasPrepSupplies;
                    if (hasSupplies || snap.healthNormalized < 0.70f)
                    {
                        rawValue = 0f;
                        normalizedValue = 0f;
                        return;
                    }

                    // Find the best viable frontier tier we can actually run right now
                    var allDungeons = context.Dungeon.GetAvailableDungeons();
                    DungeonTierInfo intendedTier = allDungeons[0];
                    float bestViableScore = -1f;

                    for (int i = 0; i < allDungeons.Count; i++)
                    {
                        if (allDungeons[i].accessibilityNormalized > 0.5f)
                        {
                            float unbuffed = CalculateOddsForTier(allDungeons[i], snap, false);
                            // If this tier is at least semi-viable (>35%), it is our intended tier
                            if (unbuffed >= 0.35f && allDungeons[i].tierIndex > intendedTier.tierIndex)
                            {
                                intendedTier = allDungeons[i];
                            }
                        }
                    }

                    float tierUnbuffedOdds = CalculateOddsForTier(intendedTier, snap, false);
                    float tierBuffedOdds = CalculateOddsForTier(intendedTier, snap, true);

                    // SMART SUPPLY LOGIC:
                    // If the tier we are running already has >= 85% win rate, DO NOT buy rations!
                    if (tierUnbuffedOdds >= 0.85f)
                    {
                        rawValue = 0.0f; // VETO! You are already strong enough, keep your gold!
                    }
                    // If rations are the difference-maker (turns 50-80% into 80%+), buy rations!
                    else if (tierUnbuffedOdds >= 0.40f && tierBuffedOdds >= 0.70f)
                    {
                        rawValue = 0.95f; // Strongly recommended!
                    }
                    else
                    {
                        rawValue = 0.10f;
                    }

                    normalizedValue = rawValue;
                    break;

                case EvaluatorMetric.GearUpgradeUrgency:
                    // Find the best affordable equipment upgrade in the shop
                    var purchases = context.Shop.GetAvailablePurchases();
                    float bestStatBonus = 0f;
                    int cheapestGearCost = int.MaxValue;
                    bool hasAffordableGear = false;

                    for (int i = 0; i < purchases.Count; i++)
                    {
                        if (purchases[i].category == ShopItemCategory.GearEquipment && purchases[i].goldCost <= currentGold)
                        {
                            hasAffordableGear = true;
                            if (purchases[i].estimatedStatBonus > bestStatBonus)
                                bestStatBonus = purchases[i].estimatedStatBonus;
                            if (purchases[i].goldCost < cheapestGearCost)
                                cheapestGearCost = purchases[i].goldCost;
                        }
                    }

                    // If we cannot afford any gear in the shop -> VETO (0)
                    if (!hasAffordableGear)
                    {
                        rawValue = 0f;
                        normalizedValue = 0f;
                        return;
                    }

                    // 2. Calculate the Upgrade Impact Ratio: (StatBonus / CurrentPower)
                    // If current power is 15, and the sword gives +10: ratio = 10 / 15 = 0.67
                    float currentPower = Mathf.Max(snap.attackPower + snap.defensePower, 1f);
                    float upgradeRatio = (bestStatBonus / currentPower) * 1.5f; 

                    // Also factor in gear damage: if gear is broken or worn, urgency is maxed
                    float damageUrgency = 1.0f - snap.gearDurabilityNormalized;

                    rawValue = Mathf.Max(upgradeRatio, damageUrgency);
                    normalizedValue = Mathf.Clamp01(rawValue);
                    break;

                case EvaluatorMetric.CategoryAffordability:
                    var shopItems = context.Shop.GetAvailablePurchases();
                    int cheapestCost = int.MaxValue;
                    bool found = false;
                    for (int i = 0; i < shopItems.Count; i++)
                    {
                        if (shopItems[i].category == targetCategory)
                        {
                            found = true;
                            if (shopItems[i].goldCost < cheapestCost) cheapestCost = shopItems[i].goldCost;
                        }
                    }

                    // Cannot afford it at all -> VETO (0)
                    if (!found || currentGold < cheapestCost)
                    {
                        rawValue = 0f;
                        normalizedValue = 0f;
                        return;
                    }

                    float surplus = currentGold - cheapestCost;
                    normalizedValue = Mathf.Clamp01(0.40f + (surplus / 25f) * 0.60f);
                    rawValue = surplus;
                    break;

                case EvaluatorMetric.TierAccessibility:
                    var t = context.Dungeon.GetTier(targetTierIndex);
                    rawValue = t.accessibilityNormalized;
                    normalizedValue = Mathf.Clamp01(t.accessibilityNormalized);
                    break;

                case EvaluatorMetric.CompoundWinProbability:
                    var tierInfo = context.Dungeon.GetTier(targetTierIndex);
                    if (tierInfo.accessibilityNormalized <= 0.01f || tierInfo.recommendedCombatPower <= 0f)
                    {
                        rawValue = 0f;
                        normalizedValue = 0f;
                        return;
                    }

                    float effectivePower = snap.attackPower + snap.defensePower;
                    if (context.Economy is DungeonHousehold.Loop.Services.ResourceManager resMan && resMan.HasPrepSupplies)
                    {
                        effectivePower *= 1.25f;
                    }

                    float baseRatio = effectivePower / tierInfo.recommendedCombatPower;
                    float r1 = Mathf.Clamp01((baseRatio / 1.0f) * snap.healthNormalized);
                    float r2 = Mathf.Clamp01((baseRatio / 1.15f) * snap.healthNormalized);
                    float r3 = Mathf.Clamp01((baseRatio / 1.30f) * snap.healthNormalized);

                    float compoundOdds = r1 * r2 * r3 * Mathf.Clamp01(snap.gearDurabilityNormalized * 1.2f);
                    rawValue = compoundOdds;
                    normalizedValue = Mathf.Clamp01(compoundOdds);
                    break;

                default:
                    rawValue = 0f;
                    normalizedValue = 0f;
                    break;
            }
        }

        private float GetCompoundOdds(in AdvisorContext context, AdventurerSnapshot snap, bool withSupplies, out DungeonTierInfo highestTier)
        {
            var dungeons = context.Dungeon.GetAvailableDungeons();
            highestTier = dungeons[0];
            for (int i = 0; i < dungeons.Count; i++)
            {
                if (dungeons[i].accessibilityNormalized > 0.5f) highestTier = dungeons[i];
            }

            float power = snap.attackPower + snap.defensePower;
            if (withSupplies) power *= 1.25f;

            float ratio = power / highestTier.recommendedCombatPower;
            float r1 = Mathf.Clamp01(ratio / 1.0f * snap.healthNormalized);
            float r2 = Mathf.Clamp01(ratio / 1.15f * snap.healthNormalized);
            float r3 = Mathf.Clamp01(ratio / 1.30f * snap.healthNormalized);
            return r1 * r2 * r3;
        }

        private float CalculateOddsForTier(DungeonTierInfo tier, AdventurerSnapshot snap, bool withSupplies)
        {
            if (tier.recommendedCombatPower <= 0f) return 0f;
            float power = snap.attackPower + snap.defensePower;
            if (withSupplies) power *= 1.25f;

            float ratio = power / tier.recommendedCombatPower;
            float r1 = Mathf.Clamp01(ratio / 1.0f * snap.healthNormalized);
            float r2 = Mathf.Clamp01(ratio / 1.15f * snap.healthNormalized);
            float r3 = Mathf.Clamp01(ratio / 1.30f * snap.healthNormalized);
            return r1 * r2 * r3;
        }
    }
}