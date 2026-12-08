using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonHousehold.Advisor.Framework
{
    public class AdvisorBrain : MonoBehaviour
    {
        [Header("Action Catalogue")]
        [Tooltip("The library of possible actions the advisor can choose from.")]
        [SerializeField] private List<AdvisorAction> actionCatalogue = new List<AdvisorAction>();

        public AdvisorRecommendationReport EvaluateAll(in AdvisorContext context)
        {
            var report = new AdvisorRecommendationReport
            {
                evaluationTimestamp = DateTime.Now
            };

            if (actionCatalogue == null || actionCatalogue.Count == 0)
            {
                Debug.LogWarning("[AdvisorBrain] No actions assigned to catalogue!");
                return report;
            }

            for (int i = 0; i < actionCatalogue.Count; i++)
            {
                AdvisorAction action = actionCatalogue[i];
                if (action == null) continue;

                ActionEvaluationReport actionReport = action.Evaluate(context);
                report.rankedActions.Add(actionReport);
            }

            // Sort descending: Highest utility score at index 0
            report.rankedActions.Sort((a, b) => b.finalUtilityScore.CompareTo(a.finalUtilityScore));

            if (report.rankedActions.Count > 0)
            {
                report.bestAction = report.rankedActions[0];
            }

            return report;
        }

        public void RegisterAction(AdvisorAction action)
        {
            if (!actionCatalogue.Contains(action))
                actionCatalogue.Add(action);
        }
    }
}
