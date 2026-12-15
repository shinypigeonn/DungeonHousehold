using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using DungeonHousehold.Loop.Services;

namespace DungeonHousehold.Mocks
{
    /// <summary>Quick context-menu check: evaluate the advisor against the current mock state and print the reasoning.</summary>
    public class AdvisorTestRunner : MonoBehaviour
    {
        [SerializeField] private MockGameDataProvider mockData;
        [SerializeField] private MockDungeonCombatService combatService;
        [SerializeField] private ResourceManager resourceManager;
        [SerializeField] private AdvisorBrain advisorBrain;

        [ContextMenu("Evaluate Current State")]
        public void RunEvaluation()
        {
            if (mockData == null || resourceManager == null || advisorBrain == null)
            {
                Debug.LogError("Assign MockData, ResourceManager and AdvisorBrain references!");
                return;
            }

            // Same wiring the GameLoopCoordinator uses, so results here match the real loop.
            DungeonHousehold.Advisor.Interfaces.ICombatOddsEstimator odds = combatService != null ? combatService : null;
            var context = new AdvisorContext(mockData, mockData, mockData, mockData, resourceManager, resourceManager, odds);
            AdvisorRecommendationReport report = advisorBrain.EvaluateAll(context);
            Debug.Log(AdvisorReportFormatter.Format(report));
        }
    }
}
