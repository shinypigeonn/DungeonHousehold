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
        RecoveryNeed,              // max(health deficit, armor deficit, half the energy deficit) -> urgency to rest/repair
        GearDurability,            // 0 to 1 -> gear condition
        HomeComfortDeficit,        // worst home-quality deficit; vetoes when everything is >= 80%
        SmartSuppliesNeed,         // How much more potions would raise the odds of the tier we'd actually run
        GearUpgradeUrgency,        // How far below "comfortable" the next goal tier is (needs an affordable upgrade)
        CategoryAffordability,     // Best useful item in a category that keeps the gold reserve intact
        TierAccessibility,         // 1 if unlocked, hard veto if locked
        CompoundWinProbability,    // Probability of clearing all 3 rooms (asked from the combat system)
        SupplyAffordability,       // Can we pay for a potion AND tomorrow's upkeep?
        GoldPressure,              // 0 = comfortable gold runway, 1 = about to starve. Pushes towards earning gold.
        TierIsFrontier,            // Vetoes every tier except the current goal (an expedition always pushes as deep as it can)
        EquipUpgrade               // Gear in the bag that is better than what is worn: how much power wearing it adds (veto when there is none)
    }

    [CreateAssetMenu(fileName = "Consideration_Metric", menuName = "Advisor/Considerations/Unified Metric")]
    public class UnifiedMetricConsideration : UtilityConsideration
    {
        [Header("Metric Selection")]
        [SerializeField] private EvaluatorMetric metricType = EvaluatorMetric.HealthNormalized;

        [Header("Target Parameters (When Applicable)")]
        [Tooltip("Used by CompoundWinProbability and TierAccessibility")]
        [SerializeField] private int targetTierIndex = 1;

        [Tooltip("Used by GearUpgradeUrgency, CategoryAffordability and EquipUpgrade: the shop item category looked at (gear, gear-in-bag, home ...)")]
        [SerializeField] private string targetCategoryId = ShopCategories.Gear;

        [Tooltip("Used by GoldPressure: days of upkeep in the bank that count as 'comfortable'.")]
        [SerializeField, Min(1f)] private float comfortableRunwayDays = 10f;

        [Header("Tuning (all metrics)")]
        [Tooltip("Win odds above this make a dungeon tier 'comfortable'.")]
        [SerializeField, Range(0f, 1f)] private float strongEnoughOdds = 0.85f;
        [Tooltip("Win odds from which a tier counts as viable.")]
        [SerializeField, Range(0f, 1f)] private float viableOdds = 0.50f;
        [Tooltip("Lowest value the win-odds consideration gives (odds never fully veto an expedition).")]
        [SerializeField, Range(0f, 1f)] private float minOddsScore = 0.10f;
        [Tooltip("SmartSuppliesNeed: no potions are advised to someone below this health (rest first).")]
        [SerializeField, Range(0f, 1f)] private float minHealthForPotions = 0.70f;
        [Tooltip("SmartSuppliesNeed: odds gain at which potions are worth full marks.")]
        [SerializeField, Range(0.01f, 1f)] private float potionsFullValueGain = 0.40f;
        [Tooltip("EquipUpgrade: power gain at which equipping is worth full marks.")]
        [SerializeField, Min(0.1f)] private float equipFullValueGain = 8f;
        [Tooltip("Affordability metrics: gold left over after the purchase at which the score reaches 1.")]
        [SerializeField, Min(1f)] private float affordabilityRampGold = 25f;
        [Tooltip("Affordability metrics: score when the purchase only just fits.")]
        [SerializeField, Range(0f, 1f)] private float affordabilityBaseScore = 0.40f;
        [Tooltip("HomeComfortDeficit: the home counts as comfortable (no need to improve it) at or above this quality.")]
        [SerializeField, Range(0f, 1f)] private float comfortableHomeQuality = 0.80f;
        [Tooltip("GearUpgradeUrgency and HomeComfortDeficit: urgency of a purchase when gold is plentiful (enough left for two more of the same price). Idle gold has no other use.")]
        [SerializeField, Range(0f, 1f)] private float plentifulGoldFloor = 0.90f;

        protected override ConsiderationInput GetInput(in AdvisorContext context)
        {
            AdventurerSnapshot snap = context.Snapshot;

            switch (metricType)
            {
                case EvaluatorMetric.HealthNormalized:
                    return ConsiderationInput.Value(snap.healthNormalized, snap.healthNormalized);

                case EvaluatorMetric.EnergyNormalized:
                    // Soft factor: energy drains constantly at home, so it may lower the score but never veto an expedition.
                    return ConsiderationInput.Value(snap.energyNormalized, Mathf.Max(snap.energyNormalized, 0.30f));

                case EvaluatorMetric.RecoveryNeed:
                {
                    // Energy only matters when it is really low (it drains constantly at home); health and armor are what the run needs.
                    float need = Mathf.Max(1f - snap.healthNormalized, 1f - snap.gearDurabilityNormalized, (1f - snap.energyNormalized) * 0.25f);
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

                case EvaluatorMetric.TierIsFrontier:
                    return EvaluateTierIsFrontier(context);

                case EvaluatorMetric.EquipUpgrade:
                    return EvaluateEquipUpgrade(context);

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

        private ConsiderationInput EvaluateEquipUpgrade(in AdvisorContext ctx)
        {
            if (!ShopItemPicker.TryPickBest(targetCategoryId, ctx, out ShopItemInfo item, out _))
                return ConsiderationInput.Veto("Nothing in the bag is better than what the hero wears");

            return ConsiderationInput.Value(item.estimatedStatBonus, Mathf.Clamp01(item.estimatedStatBonus / equipFullValueGain));
        }

        private ConsiderationInput EvaluateHomeDeficit(in AdvisorContext ctx)
        {
            HomeQualitySnapshot home = ctx.HomeSnapshot;
            if (home.restQualityNormalized >= comfortableHomeQuality && home.maintenanceQualityNormalized >= comfortableHomeQuality)
                return ConsiderationInput.Veto($"Home is already comfortable (rest & maintenance >= {comfortableHomeQuality * 100:F0}%)");

            float deficit = home.MaxDeficit;
            float urgency = Mathf.Max(deficit, PlentifulGoldUrgency(ctx, ShopCategories.HomeObject));
            return ConsiderationInput.Value(deficit, urgency);
        }

        /// <summary>
        /// Urgency of buying the best item of a category just because there is gold to spare: 0 when the purchase is a stretch,
        /// up to plentifulGoldFloor when two more of the same price would still fit above the reserve.
        /// </summary>
        private float PlentifulGoldUrgency(in AdvisorContext ctx, string category)
        {
            if (!ShopItemPicker.TryPickBest(category, ctx, out ShopItemInfo item, out _)) return 0f;

            float spare = ctx.Gold - ctx.Economy.SafetyReserve - item.goldCost;
            float plenty = Mathf.Clamp01(spare / Mathf.Max(1f, item.goldCost * 2f));
            return plenty * plentifulGoldFloor;
        }

        private ConsiderationInput EvaluateSuppliesNeed(in AdvisorContext ctx)
        {
            if (ctx.HasPrepSupplies)
                return ConsiderationInput.Veto("The hero already carries enough potions");

            AdventurerSnapshot snap = ctx.Snapshot;
            if (snap.healthNormalized < minHealthForPotions)
                return ConsiderationInput.Veto($"Too hurt to run ({snap.healthNormalized * 100:F0}% HP) - rest first");

            if (!TryGetIntendedTier(ctx, out DungeonTierInfo tier))
                return ConsiderationInput.Veto("No unlocked dungeon to prepare for");

            float unbuffed = ctx.Odds.EstimateWinProbability(snap, tier, ctx.PrepQuality);
            float buffed = ctx.Odds.EstimateWinProbability(snap, tier, 1f);

            if (unbuffed >= strongEnoughOdds)
                return ConsiderationInput.Veto($"Already strong enough for {tier.tierName} ({unbuffed * 100:F0}% odds) - keep the gold");

            float gain = buffed - unbuffed;
            float need = Mathf.Clamp01(gain / potionsFullValueGain);
            return ConsiderationInput.Value(gain, need);
        }

        /// <summary>
        /// The tier the advisor would realistically send the adventurer to: the highest unlocked tier
        /// that is viable WITH a full set of potions; if none is viable, the safest (lowest) unlocked tier.
        /// </summary>
        private bool TryGetIntendedTier(in AdvisorContext ctx, out DungeonTierInfo intended)
        {
            var dungeons = ctx.Dungeon.GetAvailableDungeons();
            intended = default;
            bool found = false;
            bool intendedViable = false;

            for (int i = 0; i < dungeons.Count; i++)
            {
                DungeonTierInfo d = dungeons[i];
                if (!d.IsUnlocked) continue;

                bool viable = ctx.Odds.EstimateWinProbability(ctx.Snapshot, d, 1f) >= viableOdds;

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


        private ConsiderationInput EvaluateGearUrgency(in AdvisorContext ctx)
        {
            if (!ShopItemPicker.TryPickBest(targetCategoryId, ctx, out _, out string failReason))
                return ConsiderationInput.Veto(failReason);

            AdventurerSnapshot ideal = ctx.Snapshot;
            ideal.healthNormalized = 1f;
            ideal.gearDurabilityNormalized = 1f;

            var dungeons = ctx.Dungeon.GetAvailableDungeons();
            bool hasGoal = false;
            DungeonTierInfo goal = default;
            float goalOdds = 1f;

            for (int i = 0; i < dungeons.Count; i++)
            {
                DungeonTierInfo d = dungeons[i];
                float odds = ctx.Odds.EstimateWinProbability(ideal, d, 0f);
                if (odds >= strongEnoughOdds) continue;

                if (!hasGoal || d.tierIndex < goal.tierIndex)
                {
                    goal = d;
                    goalOdds = odds;
                    hasGoal = true;
                }
            }

            if (!hasGoal)
                return ConsiderationInput.Veto("Already strong enough for every dungeon tier");

            float gap = Mathf.Clamp01((strongEnoughOdds - goalOdds) / strongEnoughOdds);
            float urgency = Mathf.Max(gap, PlentifulGoldUrgency(ctx, targetCategoryId));
            return ConsiderationInput.Value(goalOdds, urgency);
        }

        private ConsiderationInput EvaluateCategoryAffordability(in AdvisorContext ctx)
        {
            if (!ShopItemPicker.TryPickBest(targetCategoryId, ctx, out ShopItemInfo item, out string failReason))
                return ConsiderationInput.Veto(failReason);

            float surplus = ctx.Gold - item.goldCost - ctx.Economy.SafetyReserve;
            float normalized = Mathf.Clamp01(affordabilityBaseScore + (surplus / affordabilityRampGold) * (1f - affordabilityBaseScore));
            return ConsiderationInput.Value(surplus, normalized);
        }

        private ConsiderationInput EvaluateSupplyAffordability(in AdvisorContext ctx)
        {
            if (ctx.Supplies == null)
                return ConsiderationInput.Veto("No supply provider connected");

            int cost = ctx.Supplies.SupplyCost;
            int upkeep = ctx.Economy.DailyUpkeep;
            int surplus = ctx.Gold - cost - upkeep;

            if (surplus < 0)
                return ConsiderationInput.Veto($"Can't afford a potion ({cost}g) and still pay tomorrow's {upkeep}g upkeep (have {ctx.Gold}g)");

            float normalized = Mathf.Clamp01(affordabilityBaseScore + (surplus / affordabilityRampGold) * (1f - affordabilityBaseScore));
            return ConsiderationInput.Value(surplus, normalized);
        }

        private ConsiderationInput EvaluateTierAccessibility(in AdvisorContext ctx)
        {
            DungeonTierInfo tier = ctx.Dungeon.GetTier(targetTierIndex);
            if (tier.tierIndex != targetTierIndex)
                return ConsiderationInput.Veto($"Tier {targetTierIndex} does not exist");
            if (!tier.IsUnlocked)
                return ConsiderationInput.Veto($"{tier.tierName} is still locked");

            return ConsiderationInput.Value(tier.accessibilityNormalized, tier.accessibilityNormalized);
        }

        /// <summary>
        /// With stage-band tiers every expedition runs as deep as the hero can, so only the CURRENT GOAL tier
        /// (the highest unlocked one) is a meaningful choice. Without bands (sandbox) every unlocked tier is allowed.
        /// </summary>
        private ConsiderationInput EvaluateTierIsFrontier(in AdvisorContext ctx)
        {
            DungeonTierInfo tier = ctx.Dungeon.GetTier(targetTierIndex);
            if (tier.tierIndex != targetTierIndex)
                return ConsiderationInput.Veto($"Tier {targetTierIndex} does not exist");
            if (tier.lastStage <= 0)
                return ConsiderationInput.Value(1f, 1f);

            var dungeons = ctx.Dungeon.GetAvailableDungeons();
            int frontier = 0;
            for (int i = 0; i < dungeons.Count; i++)
            {
                if (dungeons[i].IsUnlocked) frontier = Mathf.Max(frontier, dungeons[i].tierIndex);
            }

            if (targetTierIndex != frontier)
                return ConsiderationInput.Veto($"{tier.tierName} is not the current goal (Tier {frontier} is: an expedition always pushes as deep as it can)");

            return ConsiderationInput.Value(1f, 1f);
        }

        private ConsiderationInput EvaluateWinProbability(in AdvisorContext ctx)
        {
            DungeonTierInfo tier = ctx.Dungeon.GetTier(targetTierIndex);
            if (tier.tierIndex != targetTierIndex)
                return ConsiderationInput.Veto($"Tier {targetTierIndex} does not exist");
            if (!tier.IsUnlocked)
                return ConsiderationInput.Veto($"{tier.tierName} is still locked");

            float odds = Mathf.Clamp01(ctx.Odds.EstimateWinProbability(ctx.Snapshot, tier, ctx.PrepQuality));
            // Odds are a strong preference but never a hard veto: an expedition always pushes as deep as the hero can,
            // so even a hopeless run earns XP and gold
            return ConsiderationInput.Value(odds, Mathf.Max(odds, minOddsScore));
        }
    }
}
