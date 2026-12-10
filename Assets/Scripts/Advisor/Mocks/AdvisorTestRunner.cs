using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using UnityEngine;

namespace DungeonHousehold.Advisor.Mocks
{
    public class AdvisorTestRunner : MonoBehaviour
    {
        [SerializeField] private MockGameDataProvider mockData;
        [SerializeField] private AdvisorBrain advisorBrain;

        [ContextMenu("Evaluate Current State")]
        public void RunEvaluation()
        {
            if (mockData == null || advisorBrain == null)
            {
                Debug.LogError("Assign MockData and AdvisorBrain references!");
                return;
            }

            var context = new AdvisorContext(mockData, mockData, mockData, mockData);
            AdvisorRecommendationReport report = advisorBrain.EvaluateAll(context);

            Debug.Log($"<color=cyan>====== ADVISOR EVALUATION at {report.evaluationTimestamp:HH:mm:ss} ======</color>");
            Debug.Log($"<color=yellow>TOP RECOMMENDATION: {report.bestAction.actionName} (Utility: {report.bestAction.finalUtilityScore:F3})</color>");
            Debug.Log($"Description: {report.bestAction.description}");

            Debug.Log("--- All Ranked Options ---");
            foreach (var action in report.rankedActions)
            {
                string vetoTag = action.isVetoed ? "<color=red>[VETOED]</color> " : "";
                Debug.Log($"{vetoTag}{action.actionName}: <b>{action.finalUtilityScore:F3}</b>");
                foreach (var c in action.considerationBreakdowns)
                {
                    Debug.Log($"   -> {c}");
                }
            }
        }
    }
}