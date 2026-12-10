using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonHousehold.Advisor.Framework
{
    [CreateAssetMenu(fileName = "NewAdvisorAction", menuName = "Advisor/Action")]
    public class AdvisorAction : ScriptableObject
    {
        [Header("Action Info")]
        [SerializeField] private string actionName = "New Action";
        [TextArea(2, 3)]
        [SerializeField] private string actionDescription = "Description of what this recommendation will achieve.";

        [Header("Scoring Tuning")]
        [Range(0f, 2f)]
        [SerializeField] private float baseWeight = 1.0f;

        [Header("Specific Item Recommendation (Optional)")]
        [Tooltip("If true, dynamically names the best affordable item in the shop.")]
        [SerializeField] private bool targetsSpecificShopItem = false;
        [SerializeField] private ShopItemCategory shopCategoryTarget = ShopItemCategory.GearEquipment;

        [Header("Considerations")]
        [SerializeField] private List<UtilityConsideration> considerations = new List<UtilityConsideration>();

        public string ActionName => actionName;
        public string ActionDescription => actionDescription;
        public IReadOnlyList<UtilityConsideration> Considerations => considerations;

        public virtual ActionEvaluationReport Evaluate(in AdvisorContext context)
        {
            var report = new ActionEvaluationReport
            {
                actionName = string.IsNullOrEmpty(actionName) ? name : actionName,
                description = actionDescription,
                isVetoed = false
            };

            // Dynamic Specific Item Resolution
            if (targetsSpecificShopItem)
            {
                var purchases = context.Shop.GetAvailablePurchases();
                int currentGold = context.Economy.CurrentGold;
                ShopItemInfo bestItem = default;
                float bestValue = -1f;
                bool found = false;

                for (int i = 0; i < purchases.Count; i++)
                {
                    var item = purchases[i];
                    if (item.category == shopCategoryTarget && item.goldCost <= currentGold)
                    {
                        float value = shopCategoryTarget == ShopItemCategory.GearEquipment ? item.estimatedStatBonus : item.estimatedNeedFulfillment;
                        if (value > bestValue)
                        {
                            bestValue = value;
                            bestItem = item;
                            found = true;
                        }
                    }
                }

                if (found)
                {
                    report.targetItemId = bestItem.itemId;
                    if (shopCategoryTarget == ShopItemCategory.GearEquipment)
                    {
                        report.actionName = $"Buy Gear: {bestItem.displayName} ({bestItem.goldCost}g)";
                        report.description = $"Equip {bestItem.displayName} (+{bestItem.estimatedStatBonus:F0} Power) to prepare for upcoming dungeon tiers.";
                    }
                    else if (shopCategoryTarget == ShopItemCategory.HomeObject)
                    {
                        report.actionName = $"Install: {bestItem.displayName} ({bestItem.goldCost}g)";
                        report.description = $"Place {bestItem.displayName} (+{bestItem.estimatedNeedFulfillment * 100:F0}% Comfort) to permanently accelerate recovery.";
                    }
                }
                else
                {
                    // No affordable item in this category -> Veto
                    report.isVetoed = true;
                    report.finalUtilityScore = 0f;
                    return report;
                }
            }

            if (considerations == null || considerations.Count == 0)
            {
                report.finalUtilityScore = 0f;
                return report;
            }

            // Multiplicative aggregation
            float totalScore = 1.0f;
            int count = considerations.Count;

            for (int i = 0; i < count; i++)
            {
                if (considerations[i] == null) continue;

                ConsiderationReport cReport = considerations[i].Evaluate(context);
                report.considerationBreakdowns.Add(cReport);

                totalScore *= cReport.finalContribution;

                if (Mathf.Approximately(cReport.finalContribution, 0f))
                {
                    report.isVetoed = true;
                    report.finalUtilityScore = 0f;
                    return report;
                }
            }

            float geometricScore = Mathf.Pow(totalScore, 1.0f / count);
            report.finalUtilityScore = Mathf.Clamp01(geometricScore * baseWeight);
            return report;
        }
    }
}