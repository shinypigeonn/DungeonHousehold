using UnityEngine;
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

        public override string ToString()
        {
            return $"[{considerationName}] Raw: {rawInput:F2} -> Norm: {normalizedInput:F2} -> Curve: {curveScore:F2} (Weight: {weight:F1}) = {finalContribution:F2}";
        }
    }

    [Serializable]
    public class ActionEvaluationReport
    {
        public string actionName;
        public string description;
        public float finalUtilityScore;
        public bool isVetoed;
        public string targetItemId; // Specific item ID recommended by the advisor
        public List<ConsiderationReport> considerationBreakdowns = new List<ConsiderationReport>();

        public override string ToString()
        {
            return $"{actionName} | Utility: {finalUtilityScore:F3} | Considerations: {considerationBreakdowns.Count}";
        }
    }

    [Serializable]
    public class AdvisorRecommendationReport
    {
        public ActionEvaluationReport bestAction;
        public List<ActionEvaluationReport> rankedActions = new List<ActionEvaluationReport>();
        public DateTime evaluationTimestamp;
    }
}
