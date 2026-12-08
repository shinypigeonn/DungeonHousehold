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

        [Header("Considerations")]
        [SerializeField] private List<UtilityConsideration> considerations = new List<UtilityConsideration>();

        public string ActionName => actionName;
        public string ActionDescription => actionDescription;
        public IReadOnlyList<UtilityConsideration> Considerations => considerations;

        /// <summary>
        /// Evaluates all considerations and returns an audit report with the final utility score.
        /// </summary>
        public virtual ActionEvaluationReport Evaluate(in AdvisorContext context)
        {
            var report = new ActionEvaluationReport
            {
                actionName = string.IsNullOrEmpty(actionName) ? name : actionName,
                description = actionDescription,
                isVetoed = false
            };

            if (considerations == null || considerations.Count == 0)
            {
                report.finalUtilityScore = 0f;
                return report;
            }

            // Dave Mark Multiplicative Aggregation:
            // FinalScore = (c1 * c2 * ... * cn) * compensationFactor * baseWeight
            float totalScore = 1.0f;
            int count = considerations.Count;

            for (int i = 0; i < count; i++)
            {
                if (considerations[i] == null) continue;

                ConsiderationReport cReport = considerations[i].Evaluate(context);
                report.considerationBreakdowns.Add(cReport);

                totalScore *= cReport.finalContribution;

                // Veto check: If any consideration drops to 0, entire action is vetoed
                if (Mathf.Approximately(cReport.finalContribution, 0f))
                {
                    report.isVetoed = true;
                    report.finalUtilityScore = 0f;
                    return report;
                }
            }

            // Dave Mark Modification Factor / Compensation:
            // Prevents actions with many considerations from being mathematically crushed vs actions with 1 consideration.
            // Formula: ModFactor = 1.0 - (1.0 / count)
            // CompensatedScore = totalScore + (1.0 - totalScore) * ModFactor (or geometric mean)
            // Here I use Geometric Mean (score^(1/N)) which normalizes dimensionality perfectly to [0..1]
            float geometricScore = Mathf.Pow(totalScore, 1.0f / count);

            report.finalUtilityScore = Mathf.Clamp01(geometricScore * baseWeight);
            return report;
        }
    }
}