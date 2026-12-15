using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;

namespace DungeonHousehold.Advisor.Considerations
{
    /// <summary>
    /// NOTE: serialized as an int. Only ever APPEND new metrics at the end,
    /// or existing consideration assets will silently change meaning.
    /// </summary>
    public enum EvaluatorMetric
    {
        HealthNormalized,          // 0 to 1
        EnergyNormalized,          // 0 to 1
        RecoveryNeed,              // max(health, energy, gear-durability deficit) -> urgency to rest/repair
        GearDurability,            // 0 to 1 -> gear condition
        HomeComfortDeficit,        // worst home-quality deficit; vetoes when everything is >= 80%
        SmartSuppliesNeed,         // How much rations raise the odds of the tier we'd actually run
        GearUpgradeUrgency,        // How far below "comfortable" the next goal tier is (needs an affordable upgrade)
        CategoryAffordability,     // Best useful item in a category that keeps the gold reserve intact
        TierAccessibility,         // 1 if unlocked, hard veto if locked
        CompoundWinProbability,    // Probability of clearing all 3 rooms (asked from the combat system)
        SupplyAffordability,       // Can we pay for rations AND tomorrow's upkeep?
        GoldPressure               // 0 = comfortable gold runway, 1 = about to starve. Pushes towards earning gold.
    }

    [CreateAssetMenu(fileName = "Consideration_Metric", menuName = "Advisor/Considerations/Unified Metric")]
    public class UnifiedMetricConsideration : UtilityConsideration
    {
        private const float StrongEnoughOdds = 0.85f;      // Above this we call the tier "comfortable"
        private const float MinHealthForRations = 0.70f;   // Don't recommend rations to someone who must rest first
        private const float RationsFullValueGain = 0.40f;  // Odds gain at which rations are worth full marks
        private const float AffordabilityRampGold = 25f;   // Surplus gold at which affordability reaches 1.0

        [Header("Metric Selection")]
        [SerializeField] private EvaluatorMetric metricType = EvaluatorMetric.HealthNormalized;

        [Header("Target Parameters (When Applicable)")]
        [Tooltip("Used by CompoundWinProbability and TierAccessibility")]
        [SerializeField] private int targetTierIndex = 1;

        [Tooltip("Used by CategoryAffordability")]
        [SerializeField] private ShopItemCategory targetCategory = ShopItemCategory.GearEquipment;

        [Tooltip("Used by GoldPressure: days of upkeep in the bank that count as 'comfortable'.")]
        [SerializeField, Min(1f)] private float comfortableRunwayDays = 10f;

        protected override ConsiderationInput GetInput(in AdvisorContext context)
        {
            AdventurerSnapshot snap = context.Snapshot;

            switch (metricType)
            {
                case EvaluatorMetric.HealthNormalized:
                    return ConsiderationInput.Value(snap.healthNormalized, snap.healthNormalized);

                case EvaluatorMetric.EnergyNormalized:
                    return ConsiderationInput.Value(snap.energyNormalized, snap.energyNormalized);

                case EvaluatorMetric.RecoveryNeed:
                {
                    float need = Mathf.Max(1f - snap.healthNormalized, 1f - snap.energyNormalized, 1f - snap.gearDurabilityNormalized);
                    return ConsiderationInput.Value(need, need);
                }

                case EvaluatorMetric.GearDurability:
                    return ConsiderationInput.Value(snap.gearDurabilityNormalized, snap.gearDurabilityNormalized);

                case EvaluatorMetric.HomeComfortDeficit:
                    return EvaluateHomeDeficit(context);

                case EvaluatorMetric.SmartSuppliesNeed:
                    return EvaluateSuppliesNeed(context);

                case EvaluatorMetric.GearUpgradeUrgency:
                    return EvaluateGearUrgency(context);

                case EvaluatorMetric.CategoryAffordability:
                    return EvaluateCategoryAffordability(context);

                case EvaluatorMetric.TierAccessibility:
                    return EvaluateTierAccessibility(context);

                case EvaluatorMetric.CompoundWinProbability:
                    return EvaluateWinProbability(context);

                case EvaluatorMetric.SupplyAffordability:
                    return EvaluateSupplyAffordability(context);

                case EvaluatorMetric.GoldPressure:
                {
                    int upkeep = Mathf.Max(1, context.Economy.DailyUpkeep);
                    float runwayDays = (float)context.Gold / upkeep;
                    float pressure = 1f - Mathf.Clamp01(runwayDays / Mathf.Max(1f, comfortableRunwayDays));
                    return ConsiderationInput.Value(runwayDays, pressure);
                }

                default:
                    return ConsiderationInput.Veto("Unknown metric");
            }
        }

        // ------------------------------------------------------------------ home

        private static ConsiderationInput EvaluateHomeDeficit(in AdvisorContext ctx)
        {
            HomeQualitySnapshot home = ctx.HomeSnapshot;
            if (home.restQualityNormalized >= 0.80f && home.maintenanceQualityNormalized >= 0.80f)
                return ConsiderationInput.Veto("Home is already comfortable (rest & maintenance >= 80%)");

            float deficit = home.MaxDeficit;
            return ConsiderationInput.Value(deficit, deficit);
        }

        // ------------------------------------------------------------------ supplies

        private static ConsiderationInput EvaluateSuppliesNeed(in AdvisorContext ctx)
        {
            if (ctx.HasPrepSupplies)
                return ConsiderationInput.Veto("Rations are already stocked");

            AdventurerSnapshot snap = ctx.Snapshot;
            if (snap.healthNormalized < MinHealthForRations)
                return ConsiderationInput.Veto($"Too hurt to run ({snap.healthNormalized * 100:F0}% HP) - rest first");

            if (!TryGetIntendedTier(ctx, out DungeonTierInfo tier))
                return ConsiderationInput.Veto("No unlocked dungeon to prepare for");

            float unbuffed = ctx.Odds.EstimateWinProbability(snap, tier, 0f);
            float buffed = ctx.Odds.EstimateWinProbability(snap, tier, 1f);

            if (unbuffed >= StrongEnoughOdds)
                return ConsiderationInput.Veto($"Already strong enough for {tier.tierName} ({unbuffed * 100:F0}% odds) - keep the gold");

            float gain = buffed - unbuffed;
            float need = Mathf.Clamp01(gain / RationsFullValueGain);
            return ConsiderationInput.Value(gain, need);
        }

        /// <summary>
        /// The tier the advisor would realistically send the adventurer to: the highest unlocked tier
        /// that is viable WITH rations; if none is viable, the safest (lowest) unlocked tier.
        /// </summary>
        private static bool TryGetIntendedTier(in AdvisorContext ctx, out DungeonTierInfo intended)
        {
            var dungeons = ctx.Dungeon.GetAvailableDungeons();
            intended = default;
            bool found = false;
            bool intendedViable = false;

            for (int i = 0; i < dungeons.Count; i++)
            {
                DungeonTierInfo d = dungeons[i];
                if (d.accessibilityNormalized <= 0.5f) continue;

                bool viable = ctx.Odds.EstimateWinProbability(ctx.Snapshot, d, 1f) >= 0.5f;

                if (!found)
                {
                    intended = d; found = true; intendedViable = viable;
                    continue;
                }

                if (viable && !intendedViable)
                {
                    intended = d; intendedViable = true;
                }
                else if (viable == intendedViable)
                {
                    bool preferHigher = viable;
                    if (preferHigher ? d.tierIndex > intended.tierIndex : d.tierIndex < intended.tierIndex)
                        intended = d;
                }
            }

            return found;
        }

        // Gear

        private static ConsiderationInput EvaluateGearUrgency(in AdvisorContext ctx)
        {
            if (!ShopItemPicker.TryPickBest(ShopItemCategory.GearEquipment, ctx, out _, out string failReason))
                return ConsiderationInput.Veto(failReason);

            // Judge the GEAR itself: assume the adventurer is rested and repaired.
            AdventurerSnapshot ideal = ctx.Snapshot;
            ideal.healthNormalized = 1f;
            ideal.gearDurabilityNormalized = 1f;

            // Goal = the lowest tier (locked or not) that we are NOT yet comfortably strong enough for.
            var dungeons = ctx.Dungeon.GetAvailableDungeons();
            bool hasGoal = false;
            DungeonTierInfo goal = default;
            float goalOdds = 1f;

            for (int i = 0; i < dungeons.Count; i++)
            {
                DungeonTierInfo d = dungeons[i];
                float odds = ctx.Odds.EstimateWinProbability(ideal, d, 0f);
                if (odds >= StrongEnoughOdds) continue;

                if (!hasGoal || d.tierIndex < goal.tierIndex)
                {
                    goal = d;
                    goalOdds = odds;
                    hasGoal = true;
                }
            }

            if (!hasGoal)
                return ConsiderationInput.Veto("Already strong enough for every dungeon tier");

            float gap = Mathf.Clamp01((StrongEnoughOdds - goalOdds) / StrongEnoughOdds);
            return ConsiderationInput.Value(goalOdds, gap);
        }

        // ------------------------------------------------------------------ gold

        private ConsiderationInput EvaluateCategoryAffordability(in AdvisorContext ctx)
        {
            if (!ShopItemPicker.TryPickBest(targetCategory, ctx, out ShopItemInfo item, out string failReason))
                return ConsiderationInput.Veto(failReason);

            float surplus = ctx.Gold - item.goldCost - ctx.Economy.SafetyReserve;
            float normalized = Mathf.Clamp01(0.40f + (surplus / AffordabilityRampGold) * 0.60f);
            return ConsiderationInput.Value(surplus, normalized);
        }

        private static ConsiderationInput EvaluateSupplyAffordability(in AdvisorContext ctx)
        {
            if (ctx.Supplies == null)
                return ConsiderationInput.Veto("No supply provider connected");

            int cost = ctx.Supplies.SupplyCost;
            int upkeep = ctx.Economy.DailyUpkeep;
            int surplus = ctx.Gold - cost - upkeep;

            if (surplus < 0)
                return ConsiderationInput.Veto($"Can't afford rations ({cost}g) and still pay tomorrow's {upkeep}g upkeep (have {ctx.Gold}g)");

            float normalized = Mathf.Clamp01(0.40f + (surplus / AffordabilityRampGold) * 0.60f);
            return ConsiderationInput.Value(surplus, normalized);
        }

        // ------------------------------------------------------------------ dungeons

        private ConsiderationInput EvaluateTierAccessibility(in AdvisorContext ctx)
        {
            DungeonTierInfo tier = ctx.Dungeon.GetTier(targetTierIndex);
            if (tier.tierIndex != targetTierIndex)
                return ConsiderationInput.Veto($"Tier {targetTierIndex} does not exist");
            if (tier.accessibilityNormalized <= 0.5f)
                return ConsiderationInput.Veto($"{tier.tierName} is still locked");

            return ConsiderationInput.Value(tier.accessibilityNormalized, tier.accessibilityNormalized);
        }

        private ConsiderationInput EvaluateWinProbability(in AdvisorContext ctx)
        {
            DungeonTierInfo tier = ctx.Dungeon.GetTier(targetTierIndex);
            if (tier.tierIndex != targetTierIndex || tier.recommendedCombatPower <= 0f)
                return ConsiderationInput.Veto($"Tier {targetTierIndex} is unavailable");
            if (tier.accessibilityNormalized <= 0.5f)
                return ConsiderationInput.Veto($"{tier.tierName} is still locked");

            float odds = Mathf.Clamp01(ctx.Odds.EstimateWinProbability(ctx.Snapshot, tier, ctx.PrepQuality));
            return ConsiderationInput.Value(odds, odds);
        }
    }
}
