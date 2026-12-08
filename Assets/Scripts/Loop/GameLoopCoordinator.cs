using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;
using DungeonHousehold.Loop.Services;
using System;
using UnityEngine;

namespace DungeonHousehold.Loop
{
    public class GameLoopCoordinator : MonoBehaviour
    {
        [Header("System Dependencies")]
        [SerializeField] private AdvisorBrain advisorBrain;
        [SerializeField] private ResourceManager resourceManager;

        [Tooltip("The GameObject holding the IDungeonCombatService component (defaults to this GameObject if empty)")]
        [SerializeField] private GameObject combatServiceSource;

        [Tooltip("The GameObject holding Adventurer, Dungeon, and Shop data providers (defaults to this GameObject if empty)")]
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
        private IDungeonDataProvider dungeonData;
        private IShopDataProvider shopData;

        private void Awake()
        {
            // Auto-fallback to this GameObject if fields were left unassigned
            if (combatServiceSource == null) combatServiceSource = gameObject;
            if (dataProviderSource == null) dataProviderSource = gameObject;
            if (advisorBrain == null) advisorBrain = GetComponent<AdvisorBrain>();
            if (resourceManager == null) resourceManager = GetComponent<ResourceManager>();

            // Resolve interfaces from GameObjects
            combatService = combatServiceSource.GetComponent<IDungeonCombatService>();
            adventurerData = dataProviderSource.GetComponent<IAdventurerDataProvider>();
            dungeonData = dataProviderSource.GetComponent<IDungeonDataProvider>();
            shopData = dataProviderSource.GetComponent<IShopDataProvider>();

            bool missingAny = false;
            if (combatService == null) { Debug.LogError($"[GameLoopCoordinator] No component on '{combatServiceSource.name}' implements IDungeonCombatService!"); missingAny = true; }
            if (adventurerData == null) { Debug.LogError($"[GameLoopCoordinator] No component on '{dataProviderSource.name}' implements IAdventurerDataProvider!"); missingAny = true; }
            if (dungeonData == null) { Debug.LogError($"[GameLoopCoordinator] No component on '{dataProviderSource.name}' implements IDungeonDataProvider!"); missingAny = true; }
            if (shopData == null) { Debug.LogError($"[GameLoopCoordinator] No component on '{dataProviderSource.name}' implements IShopDataProvider!"); missingAny = true; }
            if (advisorBrain == null) { Debug.LogError($"[GameLoopCoordinator] AdvisorBrain reference is missing!"); missingAny = true; }
            if (resourceManager == null) { Debug.LogError($"[GameLoopCoordinator] ResourceManager reference is missing!"); missingAny = true; }

            if (missingAny)
            {
                enabled = false;
                return;
            }

            Debug.Log("<color=green>[GameLoopCoordinator] All interfaces successfully bound and verified!</color>");
        }

        private void Start()
        {
            TransitionToPhase(GamePhase.ExpeditionPlanning);
        }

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
                    Debug.Log("<color=green>====== VICTORY! Dungeon Tier 3 Cleared! ======</color>");
                    break;

                case GamePhase.GameOverDefeat:
                    Debug.Log("<color=red>====== GAME OVER! Out of gold with a broken adventurer! ======</color>");
                    break;
            }
        }

        [ContextMenu("Re-evaluate Planning")]
        public void RunAdvisorPlanning()
        {
            var context = new AdvisorContext(adventurerData, dungeonData, shopData, resourceManager);
            LatestAdvisorReport = advisorBrain.EvaluateAll(context);
            OnAdvisorUpdated?.Invoke(LatestAdvisorReport);

            if (LatestAdvisorReport.bestAction != null)
            {
                Debug.Log($"<color=cyan>[Expedition Planning]</color> Advisor recommends: <b>{LatestAdvisorReport.bestAction.actionName}</b> (Utility: {LatestAdvisorReport.bestAction.finalUtilityScore:F2})");
            }
        }

        // Action: Rest at home for a time tick
        [ContextMenu("Action: Rest at Home")]
        public void ExecuteRest()
        {
            resourceManager.AdvanceTime(1);

            // Resting restores 50% health and 60% energy (Applied to mock provider)
            if (adventurerData is DungeonHousehold.Advisor.Mocks.MockGameDataProvider mock)
            {
                var snap = adventurerData.GetAdventurerSnapshot();
                mock.SetHealth(snap.healthNormalized + 0.5f);
                mock.SetEnergy(snap.energyNormalized + 0.6f);
                mock.SetBrokenGear(false);
            }

            Debug.Log("<color=yellow>[Home Phase]</color> Adventurer rested and recovered vitality.");
            TransitionToPhase(GamePhase.ExpeditionPlanning);
        }

        // Action: Embark on a Dungeon Tier
        public void ExecuteEmbark(int tierIndex)
        {
            TransitionToPhase(GamePhase.DungeonRun);

            var request = new ExpeditionRequest
            {
                tierIndex = tierIndex,
                adventurerSnapshot = adventurerData.GetAdventurerSnapshot(),
                hasPrepSupplies = resourceManager.HasPrepSupplies
            };

            // Combat resolution
            ExpeditionResult result = combatService.ExecuteExpedition(request);
            resourceManager.ConsumePrepSupplies(); // Rations consumed

            // Apply resolution outcomes
            resourceManager.AddGold(result.goldEarned);
            resourceManager.AdvanceTime(1);

            // Apply damage and energy consumption
            if (adventurerData is DungeonHousehold.Advisor.Mocks.MockGameDataProvider mock)
            {
                var snap = adventurerData.GetAdventurerSnapshot();
                mock.SetHealth(snap.healthNormalized - result.healthLost);
                mock.SetEnergy(snap.energyNormalized - result.energyConsumed);
                if (result.gearDamaged) mock.SetBrokenGear(true);
            }

            if (result.survived && result.roomsCleared == 3 && tierIndex > highestTierCleared)
            {
                highestTierCleared = tierIndex;
            }

            Debug.Log(result.combatLog);
            OnExpeditionCompleted?.Invoke(result);

            // Check Win / Loss conditions
            var currentSnap = adventurerData.GetAdventurerSnapshot();
            if (resourceManager.CheckVictoryCondition(highestTierCleared))
            {
                TransitionToPhase(GamePhase.GameOverVictory);
            }
            else if (resourceManager.CheckDefeatCondition(currentSnap.healthNormalized, currentSnap.hasBrokenGear))
            {
                TransitionToPhase(GamePhase.GameOverDefeat);
            }
            else
            {
                TransitionToPhase(GamePhase.ExpeditionPlanning);
            }
        }

        [ContextMenu("Embark: Tier 1")] public void EmbarkTier1() => ExecuteEmbark(1);
        [ContextMenu("Embark: Tier 2")] public void EmbarkTier2() => ExecuteEmbark(2);
        [ContextMenu("Embark: Tier 3")] public void EmbarkTier3() => ExecuteEmbark(3);
    }
}