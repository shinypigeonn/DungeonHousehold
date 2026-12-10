using System;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;
using DungeonHousehold.Loop.Services;

namespace DungeonHousehold.Loop
{
    public class GameLoopCoordinator : MonoBehaviour
    {
        [Header("System Dependencies")]
        [SerializeField] private AdvisorBrain advisorBrain;
        [SerializeField] private ResourceManager resourceManager;
        [SerializeField] private GameObject combatServiceSource;
        [SerializeField] private GameObject dataProviderSource;

        [Header("Loop State")]
        [SerializeField] private GamePhase currentPhase = GamePhase.HomePrep;
        [SerializeField] private int highestTierCleared = 0;

        public GamePhase CurrentPhase => currentPhase;
        public AdvisorRecommendationReport LatestAdvisorReport { get; private set; }

        public event Action<GamePhase> OnPhaseChanged;
        public event Action<ExpeditionResult> OnExpeditionCompleted;
        public event Action<AdvisorRecommendationReport> OnAdvisorUpdated;

        private IDungeonCombatService combatService;
        private IAdventurerDataProvider adventurerData;
        private IHomeStateProvider homeState;
        private IDungeonDataProvider dungeonData;
        private IShopDataProvider shopData;

        private void Awake()
        {
            if (combatServiceSource == null) combatServiceSource = gameObject;
            if (dataProviderSource == null) dataProviderSource = gameObject;
            if (advisorBrain == null) advisorBrain = GetComponent<AdvisorBrain>();
            if (resourceManager == null) resourceManager = GetComponent<ResourceManager>();

            combatService = combatServiceSource.GetComponent<IDungeonCombatService>();
            adventurerData = dataProviderSource.GetComponent<IAdventurerDataProvider>();
            homeState = dataProviderSource.GetComponent<IHomeStateProvider>();
            dungeonData = dataProviderSource.GetComponent<IDungeonDataProvider>();
            shopData = dataProviderSource.GetComponent<IShopDataProvider>();

            bool missingAny = false;
            if (combatService == null) { Debug.LogError("[GameLoopCoordinator] Missing IDungeonCombatService!"); missingAny = true; }
            if (adventurerData == null) { Debug.LogError("[GameLoopCoordinator] Missing IAdventurerDataProvider!"); missingAny = true; }
            if (dungeonData == null) { Debug.LogError("[GameLoopCoordinator] Missing IDungeonDataProvider!"); missingAny = true; }
            if (shopData == null) { Debug.LogError("[GameLoopCoordinator] Missing IShopDataProvider!"); missingAny = true; }

            if (missingAny)
            {
                enabled = false;
                return;
            }

            Debug.Log("<color=green>[GameLoopCoordinator] All interfaces cleanly connected!</color>");
        }

        private void Start() => TransitionToPhase(GamePhase.ExpeditionPlanning);

        public void TransitionToPhase(GamePhase newPhase)
        {
            currentPhase = newPhase;
            OnPhaseChanged?.Invoke(currentPhase);

            switch (currentPhase)
            {
                case GamePhase.ExpeditionPlanning:
                    RunAdvisorPlanning();
                    break;
                case GamePhase.GameOverVictory:
                    Debug.Log("<color=green>====== VICTORY! Tier 3 Cleared! ======</color>");
                    break;
                case GamePhase.GameOverDefeat:
                    Debug.Log("<color=red>====== GAME OVER! Out of gold with broken gear/vitality! ======</color>");
                    break;
            }
        }

        [ContextMenu("Re-evaluate Planning")]
        public void RunAdvisorPlanning()
        {
            var context = new AdvisorContext(adventurerData, dungeonData, shopData, resourceManager);
            LatestAdvisorReport = advisorBrain.EvaluateAll(context);
            OnAdvisorUpdated?.Invoke(LatestAdvisorReport);
        }

        // Action: Rest at home utilizing Home Objects
        [ContextMenu("Action: Rest at Home")]
        public void ExecuteRest()
        {
            resourceManager.AdvanceTime(1);

            if (homeState != null)
            {
                var snap = adventurerData.GetAdventurerSnapshot();
                homeState.PerformHomeRestCycle(ref snap);
                Debug.Log($"<color=yellow>[Home Rest]</color> Recovered vitality via smart objects! HP: {snap.healthNormalized * 100:F0}%, Energy: {snap.energyNormalized * 100:F0}%, Gear: {snap.gearDurabilityNormalized * 100:F0}%");
            }

            TransitionToPhase(GamePhase.ExpeditionPlanning);
        }

        // Action: Embark on Dungeon Run
        public void ExecuteEmbark(int tierIndex)
        {
            TransitionToPhase(GamePhase.DungeonRun);

            var request = new ExpeditionRequest
            {
                tierIndex = tierIndex,
                adventurerSnapshot = adventurerData.GetAdventurerSnapshot(),
                prepQualityNormalized = resourceManager.HasPrepSupplies ? 1.0f : 0.0f
            };

            ExpeditionResult result = combatService.ExecuteExpedition(request);
            resourceManager.ConsumePrepSupplies();
            resourceManager.AddGold(result.goldEarned);
            resourceManager.AdvanceTime(1);

            // Apply combat results
            if (adventurerData is DungeonHousehold.Advisor.Mocks.MockGameDataProvider mock)
            {
                var snap = adventurerData.GetAdventurerSnapshot();
                mock.SetHealth(snap.healthNormalized - result.healthLost);
                mock.SetEnergy(snap.energyNormalized - result.energyConsumed);
                mock.SetDurability(snap.gearDurabilityNormalized - result.durabilityLost);
            }

            if (result.survived && result.roomsCleared == 3)
            {
                if (tierIndex > highestTierCleared)
                {
                    highestTierCleared = tierIndex;
                }

                int nextTier = tierIndex + 1;
                if (nextTier <= 3 && adventurerData is DungeonHousehold.Advisor.Mocks.MockGameDataProvider mockProvider)
                {
                    mockProvider.SetTierAccessibility(nextTier, 1.0f);
                    Debug.Log($"<color=cyan>====== PROGRESSION: Unlocked Dungeon Tier {nextTier}! ======</color>");
                }
            }

            Debug.Log(result.combatLog);
            OnExpeditionCompleted?.Invoke(result);

            // Win / Defeat check
            var currentSnap = adventurerData.GetAdventurerSnapshot();
            if (resourceManager.CheckVictoryCondition(highestTierCleared))
            {
                TransitionToPhase(GamePhase.GameOverVictory);
            }
            else if (resourceManager.CheckDefeatCondition(currentSnap.healthNormalized, currentSnap.gearDurabilityNormalized <= 0.05f))
            {
                TransitionToPhase(GamePhase.GameOverDefeat);
            }
            else
            {
                TransitionToPhase(GamePhase.ExpeditionPlanning);
            }
        }
    }
}