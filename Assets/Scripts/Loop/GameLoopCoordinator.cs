using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;
using DungeonHousehold.Loop.Services;

namespace DungeonHousehold.Loop
{
    /// <summary>
    /// Drives the prep -> planning -> dungeon -> payout -> repeat loop.
    /// It only talks to interfaces, so swapping the mocks for the real systems needs no code change here.
    ///
    /// Phases:  ExpeditionPlanning --(Rest)--> HomePrep --> ExpeditionPlanning
    ///          ExpeditionPlanning --(Embark)--> DungeonRun --> ExpeditionPayout --> ExpeditionPlanning | GameOver
    /// </summary>
    public class GameLoopCoordinator : MonoBehaviour
    {
        public const int RoomsPerDungeon = 3;

        [Header("System Dependencies")]
        [SerializeField] private AdvisorBrain advisorBrain;
        [SerializeField] private ResourceManager resourceManager;
        [Tooltip("GameObject holding the combat service component. Defaults to this object.")]
        [SerializeField] private GameObject combatServiceSource;
        [Tooltip("GameObject holding the stats / home / shop / dungeon components. Defaults to this object.")]
        [SerializeField] private GameObject dataProviderSource;
        [Tooltip("Extra GameObjects searched IN ORDER for every interface. The FIRST component implementing an interface wins, " +
                 "so put real adapters before mocks. All shops, state notifiers and resettables are merged from every source.")]
        [SerializeField] private GameObject[] providerSources;

        [Header("Presentation Timing (0 = resolve instantly)")]
        [SerializeField, Min(0f)] private float dungeonRunSeconds = 0f;
        [SerializeField, Min(0f)] private float payoutSeconds = 0f;

        [Header("Diagnostics")]
        [Tooltip("Print the full advisor reasoning to the console on every evaluation.")]
        [SerializeField] private bool logAdvisorReasoning = false;
        [SerializeField] private bool logActions = true;

        [Header("Loop State (runtime)")]
        [SerializeField] private GamePhase currentPhase = GamePhase.ExpeditionPlanning;
        [SerializeField] private int highestTierCleared = 0;

        public GamePhase CurrentPhase => currentPhase;
        public int HighestTierCleared => highestTierCleared;
        public bool IsBusy { get; private set; }
        public bool CanAct => interfacesReady && !IsBusy && currentPhase == GamePhase.ExpeditionPlanning;
        public int CurrentDay => resourceManager != null ? resourceManager.CurrentDayOrTimeTick : 0;
        public int CurrentGold => resourceManager != null ? resourceManager.CurrentGold : 0;
        public AdvisorRecommendationReport LatestAdvisorReport { get; private set; }
        public ExpeditionResult LatestExpeditionResult { get; private set; }
        public bool HasExpeditionResult { get; private set; }

        // Read access for UIs, so they never need to know which provider (mock or real) is active
        public ResourceManager Resources => resourceManager;
        public AdventurerSnapshot CurrentAdventurer => interfacesReady ? adventurerData.GetAdventurerSnapshot() : default;
        public HomeQualitySnapshot CurrentHome => interfacesReady ? homeState.GetHomeSnapshot() : default;
        public IReadOnlyList<DungeonTierInfo> Tiers => interfacesReady ? dungeonData.GetAvailableDungeons() : null;
        public IReadOnlyList<ShopItemInfo> ShopItems => interfacesReady ? shopData.GetAvailablePurchases() : null;
        public object ActiveAdventurerProvider => adventurerData;
        /// <summary>Which component provides each interface (set at Awake). Handy for diagnosing wiring mistakes.</summary>
        public string ResolvedProviders { get; private set; } = "(not resolved yet)";

        /// <summary>Resolve expeditions in a single frame regardless of the presentation timings (used by the autopilot).</summary>
        public bool ForceInstantMode { get; set; }
        public bool LogActions { get => logActions; set => logActions = value; }

        public event Action<GamePhase> OnPhaseChanged;
        public event Action<ExpeditionResult> OnExpeditionCompleted;
        public event Action<AdvisorRecommendationReport> OnAdvisorUpdated;
        public event Action<bool> OnGameOver; // true = victory

        private IDungeonCombatService combatService;
        private IAdventurerDataProvider adventurerData;
        private IHomeStateProvider homeState;
        private IDungeonDataProvider dungeonData;
        private IShopDataProvider shopData;
        private IHomeSimulation homeSimulation;
        private IAdventurerStateWriter stateWriter;
        private IDungeonProgression progression;
        private IShopPurchaseService purchaseService;
        private ICombatOddsEstimator oddsEstimator;   // optional
        private IStateChangeNotifier[] notifiers = Array.Empty<IStateChangeNotifier>();
        private IResettable[] resettables = Array.Empty<IResettable>();

        private bool interfacesReady;
        private bool advisorDirty;

        // ------------------------------------------------------------------ setup

        private void Awake()
        {
            if (combatServiceSource == null) combatServiceSource = gameObject;
            if (dataProviderSource == null) dataProviderSource = gameObject;
            if (advisorBrain == null) advisorBrain = GetComponent<AdvisorBrain>();
            if (resourceManager == null) resourceManager = GetComponent<ResourceManager>();

            bool allFound = true;
            if (advisorBrain == null) { Debug.LogError("[GameLoopCoordinator] Missing AdvisorBrain!", this); allFound = false; }
            if (resourceManager == null) { Debug.LogError("[GameLoopCoordinator] Missing ResourceManager!", this); allFound = false; }

            List<GameObject> sources = BuildSourceList();
            var resolved = new StringBuilder("[GameLoopCoordinator] Resolved providers:\n");

            combatService = Require<IDungeonCombatService>(sources, resolved, ref allFound);
            adventurerData = Require<IAdventurerDataProvider>(sources, resolved, ref allFound);
            homeState = Require<IHomeStateProvider>(sources, resolved, ref allFound);
            dungeonData = Require<IDungeonDataProvider>(sources, resolved, ref allFound);
            homeSimulation = Require<IHomeSimulation>(sources, resolved, ref allFound);
            stateWriter = Require<IAdventurerStateWriter>(sources, resolved, ref allFound);
            progression = Require<IDungeonProgression>(sources, resolved, ref allFound);

            // Shops are MERGED: a gear shop and a home-object shop can live side by side.
            IShopDataProvider[] shops = CollectAll<IShopDataProvider>(sources);
            IShopPurchaseService[] buyers = CollectAll<IShopPurchaseService>(sources);
            if (shops.Length == 0 || buyers.Length == 0)
            {
                Debug.LogError($"[GameLoopCoordinator] No shop found (IShopDataProvider: {shops.Length}, IShopPurchaseService: {buyers.Length}). Searched: {SourceNames(sources)}", this);
                allFound = false;
            }
            var compositeShop = new CompositeShop(shops, buyers);
            shopData = compositeShop;
            purchaseService = compositeShop;
            resolved.AppendLine($"  IShopDataProvider/IShopPurchaseService -> merged from {shops.Length} shop(s)");

            // Optional: the combat system may expose accurate win odds.
            oddsEstimator = FindFirst<IDungeonCombatService, ICombatOddsEstimator>(sources, combatService, out string oddsOwner);
            resolved.AppendLine(oddsEstimator != null
                ? $"  ICombatOddsEstimator -> {oddsOwner}"
                : "  ICombatOddsEstimator -> (none: generic heuristic odds will be used)");

            notifiers = CollectAll<IStateChangeNotifier>(sources);
            resettables = CollectAll<IResettable>(sources);

            ResolvedProviders = resolved.ToString();

            if (!allFound)
            {
                enabled = false;
                return;
            }

            interfacesReady = true;
            Debug.Log("<color=green>[GameLoopCoordinator] All interfaces cleanly connected!</color>\n" + resolved);
        }

        private List<GameObject> BuildSourceList()
        {
            var list = new List<GameObject>();
            void AddUnique(GameObject go)
            {
                if (go != null && !list.Contains(go)) list.Add(go);
            }

            if (providerSources != null)
            {
                for (int i = 0; i < providerSources.Length; i++) AddUnique(providerSources[i]);
            }
            AddUnique(dataProviderSource);
            AddUnique(combatServiceSource);
            AddUnique(gameObject);
            return list;
        }

        private static string SourceNames(List<GameObject> sources)
        {
            var names = new StringBuilder();
            for (int i = 0; i < sources.Count; i++)
            {
                if (i > 0) names.Append(", ");
                names.Append('\'').Append(sources[i].name).Append('\'');
            }
            return names.ToString();
        }

        /// <summary>First component (in source order) implementing T. Logs where it came from.</summary>
        private T Require<T>(List<GameObject> sources, StringBuilder log, ref bool allFound) where T : class
        {
            for (int i = 0; i < sources.Count; i++)
            {
                if (sources[i].TryGetComponent(out T found))
                {
                    log.AppendLine($"  {typeof(T).Name} -> {found.GetType().Name} on '{sources[i].name}'");
                    return found;
                }
            }

            Debug.LogError($"[GameLoopCoordinator] No component implementing {typeof(T).Name} found on: {SourceNames(sources)}", this);
            allFound = false;
            return null;
        }

        /// <summary>Finds an optional TOther, preferring the same object that provided 'preferredHost'.</summary>
        private static TOther FindFirst<THost, TOther>(List<GameObject> sources, THost preferredHost, out string owner)
            where THost : class where TOther : class
        {
            owner = null;
            if (preferredHost is TOther same)
            {
                owner = preferredHost.GetType().Name;
                return same;
            }

            for (int i = 0; i < sources.Count; i++)
            {
                if (sources[i].TryGetComponent(out TOther found))
                {
                    owner = $"{found.GetType().Name} on '{sources[i].name}'";
                    return found;
                }
            }
            return null;
        }

        private static T[] CollectAll<T>(List<GameObject> sources) where T : class
        {
            var all = new List<T>();
            for (int i = 0; i < sources.Count; i++)
            {
                T[] found = sources[i].GetComponents<T>();
                for (int j = 0; j < found.Length; j++)
                {
                    if (!all.Contains(found[j])) all.Add(found[j]);
                }
            }
            return all.ToArray();
        }

        private void OnEnable()
        {
            if (resourceManager != null)
            {
                resourceManager.OnGoldChanged += HandleGoldChanged;
                resourceManager.OnSuppliesChanged += HandleSuppliesChanged;
                resourceManager.OnDayAdvanced += HandleDayAdvanced;
            }
            for (int i = 0; i < notifiers.Length; i++) notifiers[i].OnStateChanged += MarkAdvisorDirty;
        }

        private void OnDisable()
        {
            if (resourceManager != null)
            {
                resourceManager.OnGoldChanged -= HandleGoldChanged;
                resourceManager.OnSuppliesChanged -= HandleSuppliesChanged;
                resourceManager.OnDayAdvanced -= HandleDayAdvanced;
            }
            for (int i = 0; i < notifiers.Length; i++) notifiers[i].OnStateChanged -= MarkAdvisorDirty;
        }

        private void HandleGoldChanged(int _) => MarkAdvisorDirty();
        private void HandleSuppliesChanged(bool _) => MarkAdvisorDirty();
        private void HandleDayAdvanced(int _) => MarkAdvisorDirty();

        private void Start()
        {
            if (interfacesReady) TransitionToPhase(GamePhase.ExpeditionPlanning);
        }

        /// <summary>The advisor re-evaluates automatically (once per frame at most) whenever the world changes.</summary>
        private void LateUpdate()
        {
            if (advisorDirty && interfacesReady && currentPhase == GamePhase.ExpeditionPlanning)
                RunAdvisorPlanning();
        }

        public void MarkAdvisorDirty() => advisorDirty = true;

        // ------------------------------------------------------------------ phases & advisor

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
                    Log("<color=green>====== VICTORY! Tier 3 Cleared! ======</color>", force: true);
                    OnGameOver?.Invoke(true);
                    break;
                case GamePhase.GameOverDefeat:
                    Log("<color=red>====== GAME OVER! Out of gold with a broken adventurer! ======</color>", force: true);
                    OnGameOver?.Invoke(false);
                    break;
            }
        }

        [ContextMenu("Re-evaluate Planning")]
        public void RunAdvisorPlanning()
        {
            if (!interfacesReady) return;

            advisorDirty = false;
            var context = new AdvisorContext(adventurerData, homeState, dungeonData, shopData, resourceManager, resourceManager, oddsEstimator);
            LatestAdvisorReport = advisorBrain.EvaluateAll(context);

            if (logAdvisorReasoning) Debug.Log(AdvisorReportFormatter.Format(LatestAdvisorReport));
            OnAdvisorUpdated?.Invoke(LatestAdvisorReport);
        }

        // ------------------------------------------------------------------ commands (all validated)

        /// <summary>Executes whatever the advisor currently recommends (what the player's "Follow advice" button calls).</summary>
        public bool ExecuteRecommendedAction(out string message)
        {
            ActionEvaluationReport best = LatestAdvisorReport?.bestAction;
            if (best == null)
            {
                message = "The advisor has no recommendation yet.";
                return false;
            }

            bool ok;
            string failReason = null;
            switch (best.actionType)
            {
                case AdvisorActionType.Rest:
                    ok = TryRest(out failReason);
                    break;
                case AdvisorActionType.Embark:
                    ok = TryEmbark(best.targetTierIndex, out failReason);
                    break;
                case AdvisorActionType.BuyGear:
                case AdvisorActionType.BuyHomeObject:
                    ok = TryBuyItem(best.targetItemId, out failReason);
                    break;
                case AdvisorActionType.BuySupplies:
                    ok = TryBuySupplies(out failReason);
                    break;
                default:
                    ok = false;
                    failReason = $"Unhandled action type {best.actionType}";
                    break;
            }

            message = ok ? best.actionName : failReason;
            return ok;
        }

        /// <summary>Sleep until morning. Pays upkeep for the night, then the home simulation recovers the adventurer.</summary>
        public bool TryRest(out string failReason)
        {
            if (!CheckCanAct(out failReason)) return false;

            TransitionToPhase(GamePhase.HomePrep);

            resourceManager.AdvanceTime(1); // charges upkeep
            homeSimulation.SleepUntilMorning(resourceManager.WellFedMultiplier);

            string fed = resourceManager.LastUpkeepPaid ? "" : " <color=orange>(couldn't pay upkeep - slept hungry, recovery reduced!)</color>";
            Log($"<color=yellow>[Home Rest]</color> Slept until morning (Day {resourceManager.CurrentDayOrTimeTick}).{fed}");

            if (!EvaluateGameOver()) TransitionToPhase(GamePhase.ExpeditionPlanning);
            return true;
        }

        public bool TryEmbark(int tierIndex, out string failReason)
        {
            if (!CheckCanAct(out failReason)) return false;

            DungeonTierInfo tier = dungeonData.GetTier(tierIndex);
            if (tier.tierIndex != tierIndex)
            {
                failReason = $"Dungeon tier {tierIndex} does not exist.";
                return false;
            }
            if (tier.accessibilityNormalized <= 0.5f)
            {
                failReason = $"{tier.tierName} is still locked.";
                return false;
            }

            if (ForceInstantMode || (dungeonRunSeconds <= 0f && payoutSeconds <= 0f))
            {
                ExpeditionRequest request = BeginExpedition(tier);
                ExpeditionResult result = ResolveExpedition(request);
                TransitionToPhase(GamePhase.ExpeditionPayout);
                FinishExpedition(result);
            }
            else
            {
                StartCoroutine(ExpeditionRoutine(tier));
            }
            return true;
        }

        public bool TryBuyItem(string itemId, out string failReason)
        {
            if (!CheckCanAct(out failReason)) return false;

            if (string.IsNullOrEmpty(itemId))
            {
                failReason = "No item selected.";
                return false;
            }
            if (!purchaseService.TryPurchase(itemId))
            {
                failReason = "Couldn't buy it (not enough gold, or it is no longer in stock).";
                return false;
            }

            Log($"<color=yellow>[Shop]</color> Purchased '{itemId}'.");
            MarkAdvisorDirty();
            return true;
        }

        public bool TryBuySupplies(out string failReason)
        {
            if (!CheckCanAct(out failReason)) return false;

            if (!resourceManager.TryBuyPrepSupplies())
            {
                failReason = resourceManager.HasPrepSupplies
                    ? "Trail rations are already stocked."
                    : $"Not enough gold for rations ({resourceManager.SupplyCost}g).";
                return false;
            }

            Log($"<color=yellow>[Supplies]</color> Bought trail rations for {resourceManager.SupplyCost}g.");
            return true;
        }

        // Convenience wrappers for ContextMenu / UnityEvents / quick tests
        [ContextMenu("Action: Rest at Home")]
        public void ExecuteRest()
        {
            if (!TryRest(out string why)) Debug.LogWarning($"[GameLoopCoordinator] Can't rest: {why}");
        }

        public void ExecuteEmbark(int tierIndex)
        {
            if (!TryEmbark(tierIndex, out string why)) Debug.LogWarning($"[GameLoopCoordinator] Can't embark: {why}");
        }

        private bool CheckCanAct(out string failReason)
        {
            failReason = null;
            if (!interfacesReady) failReason = "The loop isn't ready (missing interfaces - see console).";
            else if (IsBusy) failReason = "An expedition is in progress.";
            else if (currentPhase == GamePhase.GameOverVictory || currentPhase == GamePhase.GameOverDefeat) failReason = "The game is over. Reset to play again.";
            else if (currentPhase != GamePhase.ExpeditionPlanning) failReason = $"Not allowed during {currentPhase}.";
            return failReason == null;
        }

        // ------------------------------------------------------------------ expedition pipeline

        private IEnumerator ExpeditionRoutine(DungeonTierInfo tier)
        {
            ExpeditionRequest request = BeginExpedition(tier);
            if (dungeonRunSeconds > 0f) yield return new WaitForSeconds(dungeonRunSeconds);

            ExpeditionResult result = ResolveExpedition(request);
            TransitionToPhase(GamePhase.ExpeditionPayout);
            if (payoutSeconds > 0f) yield return new WaitForSeconds(payoutSeconds);

            FinishExpedition(result);
        }

        private ExpeditionRequest BeginExpedition(DungeonTierInfo tier)
        {
            IsBusy = true;
            TransitionToPhase(GamePhase.DungeonRun);

            return new ExpeditionRequest
            {
                tierIndex = tier.tierIndex,
                tier = tier,
                adventurerSnapshot = adventurerData.GetAdventurerSnapshot(),
                prepQualityNormalized = resourceManager.PrepQuality
            };
        }

        private ExpeditionResult ResolveExpedition(in ExpeditionRequest request)
        {
            ExpeditionResult result = combatService.ExecuteExpedition(request);

            resourceManager.ConsumePrepSupplies();
            resourceManager.AddGold(result.goldEarned);
            stateWriter.ApplyExpeditionResult(result);
            resourceManager.AdvanceTime(1); // the run takes a day (and costs upkeep)

            if (result.survived && result.roomsCleared >= RoomsPerDungeon)
            {
                if (request.tierIndex > highestTierCleared) highestTierCleared = request.tierIndex;

                int nextTier = request.tierIndex + 1;
                if (nextTier <= resourceManager.FinalTier)
                {
                    progression.UnlockTier(nextTier);
                    Log($"<color=cyan>====== PROGRESSION: Unlocked Dungeon Tier {nextTier}! ======</color>");
                }
            }

            LatestExpeditionResult = result;
            HasExpeditionResult = true;
            Log(result.combatLog);
            return result;
        }

        private void FinishExpedition(ExpeditionResult result)
        {
            IsBusy = false;
            OnExpeditionCompleted?.Invoke(result);
            if (!EvaluateGameOver()) TransitionToPhase(GamePhase.ExpeditionPlanning);
        }

        private bool EvaluateGameOver()
        {
            if (resourceManager.CheckVictoryCondition(highestTierCleared))
            {
                TransitionToPhase(GamePhase.GameOverVictory);
                return true;
            }

            AdventurerSnapshot snap = adventurerData.GetAdventurerSnapshot();
            if (resourceManager.CheckDefeatCondition(snap))
            {
                TransitionToPhase(GamePhase.GameOverDefeat);
                return true;
            }
            return false;
        }

        /// <summary>Debug/cheat: unlock a dungeon tier through whichever system owns progression.</summary>
        public void DebugUnlockTier(int tierIndex)
        {
            if (!interfacesReady) return;
            progression.UnlockTier(tierIndex);
            MarkAdvisorDirty();
        }

        // ------------------------------------------------------------------ reset

        /// <summary>Restores every system to its starting state and re-opens planning.</summary>
        [ContextMenu("Reset Run")]
        public void ResetRun()
        {
            StopAllCoroutines();
            IsBusy = false;
            highestTierCleared = 0;
            HasExpeditionResult = false;
            LatestExpeditionResult = default;

            if (resourceManager != null) resourceManager.ResetState();
            for (int i = 0; i < resettables.Length; i++)
            {
                if (!ReferenceEquals(resettables[i], resourceManager)) resettables[i].ResetState();
            }

            TransitionToPhase(GamePhase.ExpeditionPlanning);
        }

        private void Log(string message, bool force = false)
        {
            if (logActions || force) Debug.Log(message);
        }
    }
}
