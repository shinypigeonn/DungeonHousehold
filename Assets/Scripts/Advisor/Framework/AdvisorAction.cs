using System.Collections.Generic;
using UnityEngine;
using DungeonHousehold.Advisor.Data;

namespace DungeonHousehold.Advisor.Framework
{
    [CreateAssetMenu(fileName = "NewAdvisorAction", menuName = "Advisor/Action")]
    public class AdvisorAction : ScriptableObject
    {
        [Header("Action Info")]
        [SerializeField] private string actionName = "New Action";
        [TextArea(2, 3)]
        [SerializeField] private string actionDescription = "Description of what this recommendation will achieve.";

        [Header("What This Action Does")]
        [Tooltip("The loop executes the recommendation based on this - no string matching.")]
        [SerializeField] private AdvisorActionType actionType = AdvisorActionType.Rest;
        [Tooltip("Embark actions only: which dungeon tier to run.")]
        [SerializeField] private int targetTierIndex = 1;
        [Tooltip("In-game days this action consumes. Every day costs upkeep.")]
        [SerializeField, Min(0)] private int timeCostDays = 0;
        [Tooltip("If EVERY action is vetoed, the advisor falls back to this one (e.g. Rest).")]
        [SerializeField] private bool isFallbackAction = false;

        [Header("Scoring Tuning")]
        [Tooltip("Priority multiplier applied after the geometric mean. Scores are NOT clamped to 1, so ordering is preserved.")]
        [Range(0f, 2f)]
        [SerializeField] private float baseWeight = 1.0f;

        [Header("Considerations")]
        [SerializeField] private List<UtilityConsideration> considerations = new List<UtilityConsideration>();

        public string ActionName => actionName;
        public string ActionDescription => actionDescription;
        public AdvisorActionType ActionType => actionType;
        public int TargetTierIndex => targetTierIndex;
        public bool IsFallbackAction => isFallbackAction;
        public IReadOnlyList<UtilityConsideration> Considerations => considerations;

        private bool RequiresShopItem => actionType == AdvisorActionType.BuyGear || actionType == AdvisorActionType.BuyHomeObject;

        public virtual ActionEvaluationReport Evaluate(in AdvisorContext context)
        {
            var report = new ActionEvaluationReport
            {
                actionId = name,
                actionName = string.IsNullOrEmpty(actionName) ? name : actionName,
                description = actionDescription,
                actionType = actionType,
                targetTierIndex = actionType == AdvisorActionType.Embark ? targetTierIndex : 0,
                timeCostDays = timeCostDays,
                isFallback = isFallbackAction,
                isVetoed = false
            };

            // Resolve the specific item this action points at (gear / furniture) 
            if (RequiresShopItem)
            {
                ShopItemCategory category = actionType == AdvisorActionType.BuyGear
                    ? ShopItemCategory.GearEquipment
                    : ShopItemCategory.HomeObject;

                if (ShopItemPicker.TryPickBest(category, context, out ShopItemInfo item, out string failReason))
                {
                    report.targetItemId = item.itemId;
                    report.goldCost = item.goldCost;

                    if (category == ShopItemCategory.GearEquipment)
                    {
                        report.actionName = $"Buy Gear: {item.displayName} ({item.goldCost}g)";
                        report.description = $"Equip {item.displayName} (+{item.estimatedStatBonus:F0} Power) to prepare for upcoming dungeon tiers.";
                    }
                    else
                    {
                        report.actionName = $"Install: {item.displayName} ({item.goldCost}g)";
                        report.description = $"Place {item.displayName} (+{item.estimatedNeedFulfillment * 100:F0}% {item.homeNeedTarget}) to permanently improve recovery at home.";
                    }
                }
                else
                {
                    report.isVetoed = true;
                    report.vetoedBy = "Shop";
                    report.vetoReason = failReason;
                }
            }
            else if (actionType == AdvisorActionType.BuySupplies && context.Supplies != null)
            {
                report.goldCost = context.Supplies.SupplyCost;
            }

            // Evaluate EVERY consideration (even after a veto) so the audit shows the full picture 
            float product = 1f;
            int evaluated = 0;

            for (int i = 0; i < considerations.Count; i++)
            {
                UtilityConsideration consideration = considerations[i];
                if (consideration == null) continue;

                ConsiderationReport cReport = consideration.Evaluate(context);
                report.considerationBreakdowns.Add(cReport);
                evaluated++;
                product *= cReport.finalContribution;

                bool isVeto = cReport.isHardVeto || cReport.finalContribution <= UtilityConsideration.VetoEpsilon;
                if (isVeto && !report.isVetoed)
                {
                    report.isVetoed = true;
                    report.vetoedBy = cReport.considerationName;
                    report.vetoReason = cReport.isHardVeto
                        ? cReport.vetoReason
                        : $"{cReport.considerationName} is too low (input {cReport.normalizedInput:F2} -> score {cReport.finalContribution:F2})";
                }
            }

            // Aggregate: geometric mean of contributions x priority weight
            if (report.isVetoed)
            {
                report.finalUtilityScore = 0f;
            }
            else if (evaluated == 0)
            {
                report.finalUtilityScore = baseWeight;
            }
            else
            {
                float geometric = Mathf.Pow(product, 1.0f / evaluated);
                report.finalUtilityScore = geometric * baseWeight;
            }

            report.explanation = BuildExplanation(report);
            return report;
        }

        private static string BuildExplanation(ActionEvaluationReport report)
        {
            if (report.isVetoed)
                return $"Not available: {report.vetoReason}";

            var list = report.considerationBreakdowns;
            if (list.Count == 0) return "Always available.";
            if (list.Count == 1) return $"Driven entirely by {list[0].considerationName} ({list[0].finalContribution:F2}).";

            ConsiderationReport strongest = list[0];
            ConsiderationReport weakest = list[0];
            for (int i = 1; i < list.Count; i++)
            {
                if (list[i].finalContribution > strongest.finalContribution) strongest = list[i];
                if (list[i].finalContribution < weakest.finalContribution) weakest = list[i];
            }

            return $"Strongest factor: {strongest.considerationName} ({strongest.finalContribution:F2}). " +
                   $"Held back by: {weakest.considerationName} ({weakest.finalContribution:F2}).";
        }
    }
}
