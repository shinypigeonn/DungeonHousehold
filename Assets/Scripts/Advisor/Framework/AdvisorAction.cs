using System.Collections.Generic;
using UnityEngine;
using DungeonHousehold.Advisor.Data;

namespace DungeonHousehold.Advisor.Framework
{
    /// <summary>
    /// One thing the advisor can recommend, as DATA: a name, the considerations that score it, the command that carries it out and
    /// (optionally) what it targets. There is no code that knows about specific actions: a new action is a new asset, and a new kind of
    /// action is a new <see cref="Interfaces.IAdvisorCommand"/> that the asset names. Existing advisor code never changes.
    /// </summary>
    [CreateAssetMenu(fileName = "NewAdvisorAction", menuName = "Advisor/Action")]
    public class AdvisorAction : ScriptableObject
    {
        [Header("Action Info")]
        [SerializeField] private string actionName = "New Action";
        [TextArea(2, 3)]
        [SerializeField] private string actionDescription = "Description of what this recommendation will achieve.";

        [Header("What This Action Does")]
        [Tooltip("The id of the command that carries the recommendation out (the game loop ships: rest, embark, buy-item, equip-item, buy-potion).")]
        [SerializeField] private string commandId = "rest";
        [Tooltip("What the command needs: a dungeon tier, the best item of a shop category, the supplies price, or nothing.")]
        [SerializeField] private AdvisorTargetKind targetKind = AdvisorTargetKind.None;
        [Tooltip("DungeonTier targets: which tier.")]
        [SerializeField] private int targetTierIndex = 1;
        [Tooltip("ShopItem targets: the item category to pick from (gear, gear-in-bag, home, or any id a shop uses).")]
        [SerializeField] private string targetCategory = "";
        [Tooltip("ShopItem targets, optional: while an item of THIS category is available this action is vetoed (e.g. wear the gear in the bag before buying more).")]
        [SerializeField] private string blockedByCategory = "";
        [Tooltip("In-game days this action consumes. Every day costs upkeep.")]
        [SerializeField, Min(0)] private int timeCostDays = 0;
        [Tooltip("If EVERY action is vetoed, the advisor falls back to this one (e.g. Rest).")]
        [SerializeField] private bool isFallbackAction = false;

        [Header("Texts (optional)")]
        [Tooltip("Shown instead of the name when a target is known. Tokens: {item} {cost} {bonus} {percent} {need} {tier} {stage}")]
        [SerializeField] private string nameFormat = "";
        [Tooltip("Shown instead of the description when a target is known. Tokens as above, and {description} for the text above.")]
        [SerializeField] private string descriptionFormat = "";
        [Tooltip("The veto reason when blockedByCategory applies. Tokens: {item}")]
        [SerializeField] private string blockedReasonFormat = "{item} comes first";

        [Header("Scoring Tuning")]
        [Tooltip("Priority multiplier applied after the geometric mean. Scores are NOT clamped to 1, so ordering is preserved.")]
        [Range(0f, 2f)]
        [SerializeField] private float baseWeight = 1.0f;

        [Header("Considerations")]
        [SerializeField] private List<UtilityConsideration> considerations = new List<UtilityConsideration>();

        public string ActionName => actionName;
        public string ActionDescription => actionDescription;
        public string CommandId => commandId;
        public AdvisorTargetKind TargetKind => targetKind;
        public int TargetTierIndex => targetTierIndex;
        public bool IsFallbackAction => isFallbackAction;
        public IReadOnlyList<UtilityConsideration> Considerations => considerations;

        public virtual ActionEvaluationReport Evaluate(in AdvisorContext context)
        {
            var report = new ActionEvaluationReport
            {
                actionId = name,
                actionName = string.IsNullOrEmpty(actionName) ? name : actionName,
                description = actionDescription,
                commandId = commandId,
                targetCategory = targetKind == AdvisorTargetKind.ShopItem ? targetCategory : null,
                targetTierIndex = targetKind == AdvisorTargetKind.DungeonTier ? targetTierIndex : 0,
                timeCostDays = timeCostDays,
                isFallback = isFallbackAction,
                isVetoed = false
            };

            switch (targetKind)
            {
                case AdvisorTargetKind.DungeonTier:
                    ResolveTier(context, report);
                    break;
                case AdvisorTargetKind.ShopItem:
                    ResolveShopItem(context, report);
                    break;
                case AdvisorTargetKind.Supplies:
                    if (context.Supplies != null) report.goldCost = context.Supplies.SupplyCost;
                    break;
            }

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

        private void ResolveTier(in AdvisorContext context, ActionEvaluationReport report)
        {
            if (context.Dungeon == null) return;

            DungeonTierInfo tier = context.Dungeon.GetTier(targetTierIndex);
            if (tier.tierIndex != targetTierIndex || tier.lastStage <= 0) return;

            report.actionName = Format(nameFormat, report.actionName, tier: tier);
            report.description = Format(descriptionFormat, report.description, tier: tier);
        }

        private void ResolveShopItem(in AdvisorContext context, ActionEvaluationReport report)
        {
            if (!string.IsNullOrEmpty(blockedByCategory) && ShopItemPicker.TryPickBest(blockedByCategory, context, out ShopItemInfo blocking, out _))
            {
                report.isVetoed = true;
                report.vetoedBy = "Shop";
                report.vetoReason = Format(blockedReasonFormat, blockedReasonFormat, item: blocking);
                return;
            }

            if (ShopItemPicker.TryPickBest(targetCategory, context, out ShopItemInfo item, out string failReason))
            {
                report.targetItemId = item.itemId;
                report.goldCost = item.goldCost;
                report.actionName = Format(nameFormat, report.actionName, item: item);
                report.description = Format(descriptionFormat, report.description, item: item);
            }
            else
            {
                report.isVetoed = true;
                report.vetoedBy = "Shop";
                report.vetoReason = failReason;
            }
        }

        private string Format(string format, string fallback, ShopItemInfo? item = null, DungeonTierInfo? tier = null)
        {
            if (string.IsNullOrEmpty(format)) return fallback;

            string text = format.Replace("{description}", actionDescription);
            if (item.HasValue)
            {
                ShopItemInfo i = item.Value;
                text = text.Replace("{item}", i.displayName)
                           .Replace("{cost}", i.goldCost.ToString())
                           .Replace("{bonus}", i.estimatedStatBonus.ToString("F0"))
                           .Replace("{percent}", (i.estimatedNeedFulfillment * 100f).ToString("F0"))
                           .Replace("{need}", i.homeNeedTarget.ToString());
            }
            if (tier.HasValue)
            {
                text = text.Replace("{tier}", tier.Value.tierName)
                           .Replace("{stage}", tier.Value.lastStage.ToString());
            }
            return text;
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
