using System;
using System.Collections.Generic;

namespace DungeonHousehold.Advisor.Data
{
    [Serializable]
    public struct ConsiderationReport
    {
        public string considerationName;
        public float rawInput;
        public float normalizedInput;
        public float curveScore;
        public float weight;
        public float finalContribution;
        public bool isHardVeto;
        public string vetoReason;

        public override string ToString()
        {
            if (isHardVeto)
                return $"[{considerationName}] VETO: {vetoReason}";
            return $"[{considerationName}] Raw: {rawInput:F2} -> Norm: {normalizedInput:F2} -> Curve: {curveScore:F2} (Weight: {weight:F1}) = {finalContribution:F2}";
        }
    }

    [Serializable]
    public class ActionEvaluationReport
    {
        public string actionId;            // Stable key (asset name) - use this for UI selection, not actionName
        public string actionName;
        public string description;
        public string commandId;           // which command executes it (see IAdvisorCommand)
        public int targetTierIndex;        // Embark actions
        public string targetCategory;      // shop actions: the item category the action looks at
        public string targetItemId;        // shop actions: the specific item the advisor picked
        public int goldCost;               // Purchase price (0 for non-purchases)
        public int timeCostDays;           // Days this action consumes (each day costs upkeep)

        public float finalUtilityScore;
        public bool isVetoed;
        public string vetoedBy;            // Name of the first consideration (or "Shop") that vetoed
        public string vetoReason;          // Human-readable reason
        public bool isFallback;            // Marked as the "if nothing else is possible" action
        public string explanation;         // One-line summary of why it scored the way it did
        public int catalogueIndex;         // Original order, used for deterministic tie-breaks

        public List<ConsiderationReport> considerationBreakdowns = new List<ConsiderationReport>();

        public override string ToString()
        {
            string veto = isVetoed ? $" | VETOED: {vetoReason}" : "";
            return $"{actionName} | Utility: {finalUtilityScore:F3}{veto}";
        }
    }

    [Serializable]
    public class AdvisorRecommendationReport
    {
        public ActionEvaluationReport bestAction;
        public List<ActionEvaluationReport> rankedActions = new List<ActionEvaluationReport>();
        public DateTime evaluationTimestamp;
        public int day;
        public int gold;
        public bool usedFallback;          // True when every action was vetoed
    }
}
