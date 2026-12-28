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
    /// Drives the prep -> planning -> expedition -> payout -> repeat loop.
    /// It only talks to interfaces, so swapping systems (mock <-> real) needs no code change here.
    ///
    /// Phases:  ExpeditionPlanning --(Rest)--> HomePrep --> ExpeditionPlanning
    ///          ExpeditionPlanning --(Embark)--> DungeonRun --> ExpeditionPayout --> ExpeditionPlanning | GameOver
    ///
    /// Embark has three flavours, picked automatically:
    ///   * IExpeditionRunner present (the BattleManager with its animated playback): the loop waits in DungeonRun until it ends;
    ///   * otherwise, or in ForceInstantMode (autopilot), the instant IDungeonCombatService simulation is used.
    /// </summary>
    public class GameLoopCoordinator : MonoBehaviour, IGamePhaseSource
    {
        public const int RoomsPerDungeon = 3; // legacy sandbox rule (tiers without stage bands)

        [Header("System Dependencies")]
        [SerializeField] private AdvisorBrain advisorBrain;
        [SerializeField] private ResourceManager resourceManager;
        [Tooltip("Extra GameObjects searched IN ORDER for every interface. The FIRST component implementing an interface wins, " +
                 "so put real adapters before mocks. All shops, state notifiers and resettables are merged from every source.")]
        [SerializeField] private GameObject[] providerSources;

        [Header("Presentation Timing")]
        [Tooltip("Only used for instant (non-BattleManager) expeditions: seconds the DungeonRun phase stays visible.")]
        [SerializeField, Min(0f)] private float dungeonRunSeconds = 0f;
        [Tooltip("Seconds the payout phase stays on screen after an expedition ends.")]
        [SerializeField, Min(0f)] private float payoutSeconds = 0f;
        [Tooltip("Safety net: if the expedition presentation never reports back, finish it after this many seconds.")]
        [SerializeField, Min(10f)] private float maxExpeditionSeconds = 300f;
        [Tooltip("The advisor never re-evaluates more often than this (the home needs change every frame).")]
        [SerializeField, Min(0f)] private float minSecondsBetweenAdvisorRuns = 0.25f;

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

        // Read access for UIs, so they never need to know which provider is active
        public ResourceManager Resources => resourceManager;
        public AdventurerSnapshot CurrentAdventurer => interfacesReady ? adventurerData.GetAdventurerSnapshot() : default;
        public HomeQualitySnapshot CurrentHome => interfacesReady ? homeState.GetHomeSnapshot() : default;
        /// <summary>0..1: how well the hero's potions prepare it for a run (potions carried / potions a run needs).</summary>
        public float PrepQuality => potions != null ? potions.PrepQuality : 0f;
        public int HealthPotions => potions != null ? potions.HealthPotions : 0;
        public IReadOnlyList<DungeonTierInfo> Tiers => interfacesReady ? dungeonData.GetAvailableDungeons() : null;
        public IReadOnlyList<ShopItemInfo> ShopItems => interfacesReady ? shopData.GetAvailablePurchases() : null;
        public object ActiveAdventurerProvider => adventurerData;
        /// <summary>Which component provides each interface (set at Awake). Handy for diagnosing wiring mistakes.</summary>
        public string ResolvedProviders { get; private set; } = "(not resolved yet)";
        public bool HasExpeditionRunner => runner != null;
        /// <summary>True while an animated expedition is playing (the player may skip to its final battle).</summary>
        public bool ExpeditionIsPlaying => runner != null && runner.IsRunning;
        /// <summary>Furniture that is being placed right now (null when nothing can be placed).</summary>
        public IPlacementSession Placement => placementSession;
        public void FastForwardExpedition() { if (runner != null) runner.FastForward(); }
        /// <summary>The combat system's own forecast (what the advisor uses), for UIs that show win chances.</summary>
        public float EstimateWinProbability(in AdventurerSnapshot adventurer, in DungeonTierInfo tier, float prepQuality) =>
            oddsEstimator != null ? oddsEstimator.EstimateWinProbability(adventurer, tier, prepQuality) : 0f;

        /// <summary>Set by tests/tools to stop automatic things (a home timer, auto-actions) from interfering.</summary>
        public bool AutomationSuspended { get; set; }

        /// <summary>Resolve expeditions in a single frame with the instant simulation (used by the autopilot).</summary>
        public bool ForceInstantMode { get; set; }
        public bool LogActions { get => logActions; set => logActions = value; }

        public event Action<GamePhase> OnPhaseChanged;
        public event Action<ExpeditionResult> OnExpeditionCompleted;
        public event Action<AdvisorRecommendationReport> OnAdvisorUpdated;
        public event Action<bool> OnGameOver; // true = victory

        private IDungeonCombatService combatService;
        private IExpeditionRunner runner;                 // optional: animated expedition (BattleManager)
        private IAdventureLengthProvider lengthProvider;  // optional
        private IStageBandConfigurable bandConfigurable;  // optional
        private IAdventurerDataProvider adventurerData;
        private IHomeStateProvider homeState;
        private IDungeonDataProvider dungeonData;
        private IShopDataProvider shopData;
        private IHomeSimulation homeSimulation;
        private IAdventurerStateWriter stateWriter;
        private IDungeonProgression progression;
        private IShopPurchaseService purchaseService;
        private ICombatOddsEstimator oddsEstimator;
        private IGearEquipService gearEquipper;           // optional: wears gear that was bought into the bag
        private IPotionSupply potions;                    // optional: the hero's potions are its prep for a run
        private IPlacementSession placementSession;       // optional: furniture being placed (the HUD waits for it)
        private readonly Dictionary<string, IAdvisorCommand> commands = new Dictionary<string, IAdvisorCommand>();
        private IStateChangeNotifier[] notifiers = Array.Empty<IStateChangeNotifier>();
        private IResettable[] resettables = Array.Empty<IResettable>();

        private bool interfacesReady;
        private bool advisorDirty;
        private float lastAdvisorRun = -999f;
        private Coroutine watchdog;

        private void Awake()
        {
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

            oddsEstimator = FindFirst<IDungeonCombatService, ICombatOddsEstimator>(sources, combatService, out string oddsOwner);
            if (oddsEstimator != null)
                resolved.AppendLine($"  ICombatOddsEstimator -> {oddsOwner}");
            else
            {
                Debug.LogError("[GameLoopCoordinator] No ICombatOddsEstimator found: the combat service must also implement it (the advisor cannot forecast fights without it).", this);
                resolved.AppendLine("  ICombatOddsEstimator -> MISSING");
                allFound = false;
            }

            runner = FindFirst<IDungeonCombatService, IExpeditionRunner>(sources, combatService, out string runnerOwner);
            resolved.AppendLine(runner != null
                ? $"  IExpeditionRunner -> {runnerOwner} (animated expeditions)"
                : "  IExpeditionRunner -> (none: expeditions are resolved instantly)");

            potions = FindFirst<IDungeonCombatService, IPotionSupply>(sources, combatService, out string potionOwner);
            resolved.AppendLine(potions != null ? $"  IPotionSupply -> {potionOwner}" : "  IPotionSupply -> (none: the hero has no prep for expeditions)");

            gearEquipper = FindFirst<IDungeonCombatService, IGearEquipService>(sources, combatService, out string equipOwner);
            resolved.AppendLine(gearEquipper != null ? $"  IGearEquipService -> {equipOwner}" : "  IGearEquipService -> (none: the advisor cannot equip gear)");

            lengthProvider = FindFirst<IDungeonCombatService, IAdventureLengthProvider>(sources, combatService, out _);
            bandConfigurable = FindFirst<IDungeonCombatService, IStageBandConfigurable>(sources, combatService, out _);

            placementSession = FindFirst<IDungeonCombatService, IPlacementSession>(sources, combatService, out _);

            RegisterCommands(sources, resolved);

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
                resourceManager.OnDayAdvanced += HandleDayAdvanced;
            }
            for (int i = 0; i < notifiers.Length; i++) notifiers[i].OnStateChanged += MarkAdvisorDirty;
        }

        private void OnDisable()
        {
            if (resourceManager != null)
            {
                resourceManager.OnGoldChanged -= HandleGoldChanged;
                resourceManager.OnDayAdvanced -= HandleDayAdvanced;
            }
            for (int i = 0; i < notifiers.Length; i++) notifiers[i].OnStateChanged -= MarkAdvisorDirty;
        }

        private void HandleGoldChanged(int _) => MarkAdvisorDirty();
        private void HandleDayAdvanced(int _) => MarkAdvisorDirty();

        private void Start()
        {
            if (!interfacesReady) return;

            ConfigureStageBands();
            TransitionToPhase(GamePhase.ExpeditionPlanning);
        }

        /// <summary>Sizes the dungeon tiers to the adventure length (an expedition is one ladder of stages).</summary>
        private void ConfigureStageBands()
        {
            int stages = lengthProvider != null ? lengthProvider.StagesPerAdventure : 0;
            if (stages > 0 && bandConfigurable != null)
            {
                bandConfigurable.ConfigureStageBands(stages);
                Log($"[GameLoopCoordinator] Dungeon tiers sized to a {stages}-stage adventure.");
            }
        }

        /// <summary>The advisor re-evaluates automatically (at most a few times a second) whenever the world changes.</summary>
        private void LateUpdate()
        {
            if (advisorDirty && interfacesReady && currentPhase == GamePhase.ExpeditionPlanning &&
                Time.unscaledTime - lastAdvisorRun >= minSecondsBetweenAdvisorRuns)
                RunAdvisorPlanning();
        }

        public void MarkAdvisorDirty() => advisorDirty = true;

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
                    Log("<color=green>====== VICTORY! The dungeon is cleared! ======</color>", force: true);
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
            lastAdvisorRun = Time.unscaledTime;

            var context = new AdvisorContext(adventurerData, homeState, dungeonData, shopData, resourceManager, potions, oddsEstimator);
            LatestAdvisorReport = advisorBrain.EvaluateAll(context);

            if (logAdvisorReasoning) Debug.Log(AdvisorReportFormatter.Format(LatestAdvisorReport));
            OnAdvisorUpdated?.Invoke(LatestAdvisorReport);
        }

        /// <summary>Executes whatever the advisor currently recommends (what the player's "Follow advice" button calls).</summary>
        public bool ExecuteRecommendedAction(out string message)
        {
            ActionEvaluationReport best = LatestAdvisorReport?.bestAction;
            if (best == null)
            {
                message = "The advisor has no recommendation yet.";
                return false;
            }

            if (!CheckCanAct(out string failReason))
            {
                message = failReason;
                return false;
            }
            if (string.IsNullOrEmpty(best.commandId) || !commands.TryGetValue(best.commandId, out IAdvisorCommand command))
            {
                message = $"No command '{best.commandId}' is registered for '{best.actionName}'.";
                return false;
            }

            bool ok = command.Execute(best, out failReason);
            message = ok ? best.actionName : failReason;
            return ok;
        }

        /// <summary>
        /// The commands advisor actions can name: the loop's own (rest, embark, buy-item, equip-item, buy-potion) plus every
        /// IAdvisorCommand found on the provider objects, so a new kind of action is just a new component.
        /// </summary>
        private void RegisterCommands(List<GameObject> sources, StringBuilder log)
        {
            commands.Clear();
            Register(new LoopCommand(LoopCommandIds.Rest, (ActionEvaluationReport r, out string why) => TryRest(out why)));
            Register(new LoopCommand(LoopCommandIds.Embark, (ActionEvaluationReport r, out string why) => TryEmbark(r.targetTierIndex, out why)));
            Register(new LoopCommand(LoopCommandIds.BuyItem, (ActionEvaluationReport r, out string why) => TryBuyItem(r.targetItemId, out why)));
            Register(new LoopCommand(LoopCommandIds.EquipItem, (ActionEvaluationReport r, out string why) => TryEquipItem(r.targetItemId, out why)));
            Register(new LoopCommand(LoopCommandIds.BuyPotion, (ActionEvaluationReport r, out string why) => TryBuyPotion(out why)));

            foreach (IAdvisorCommand extra in CollectAll<IAdvisorCommand>(sources))
            {
                if (string.IsNullOrEmpty(extra.CommandId)) continue;
                Register(extra);
                log.AppendLine($"  IAdvisorCommand '{extra.CommandId}' -> {extra.GetType().Name}");
            }
        }

        private void Register(IAdvisorCommand command) => commands[command.CommandId] = command;

        /// <summary>Adds (or replaces) the command an advisor action can name, at run time.</summary>
        public void RegisterCommand(IAdvisorCommand command)
        {
            if (command != null && !string.IsNullOrEmpty(command.CommandId)) Register(command);
        }

        public bool HasCommand(string commandId) => !string.IsNullOrEmpty(commandId) && commands.ContainsKey(commandId);

        /// <summary>Skip to the next morning: pays upkeep for the night, then the home simulation recovers the adventurer.</summary>
        public bool TryRest(out string failReason)
        {
            if (!CheckCanAct(out failReason)) return false;

            TransitionToPhase(GamePhase.HomePrep);

            resourceManager.AdvanceTime(1);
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
            if (!tier.IsUnlocked)
            {
                failReason = $"{tier.tierName} is still locked.";
                return false;
            }

            if (runner != null && !ForceInstantMode)
                return BeginRunnerExpedition(tier, out failReason);

            if (ForceInstantMode || (dungeonRunSeconds <= 0f && payoutSeconds <= 0f))
            {
                ExpeditionRequest request = BeginExpedition(tier);
                ExpeditionResult result = ResolveInstantExpedition(request);
                TransitionToPhase(GamePhase.ExpeditionPayout);
                FinishExpedition(result);
            }
            else
            {
                StartCoroutine(InstantExpeditionRoutine(tier));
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

        /// <summary>Wears gear that is waiting in the bag (free and instant, like EQUIP in the inventory screen).</summary>
        public bool TryEquipItem(string itemId, out string failReason)
        {
            if (!CheckCanAct(out failReason)) return false;

            if (gearEquipper == null) { failReason = "Nothing here can equip gear."; return false; }
            if (!gearEquipper.TryEquip(itemId, out failReason)) return false;

            Log($"<color=yellow>[Gear]</color> Equipped '{itemId}'.");
            MarkAdvisorDirty();
            return true;
        }

        /// <summary>Buys ONE potion for the hero (the advisor calls this until the hero carries as many as a run needs).</summary>
        public bool TryBuyPotion(out string failReason)
        {
            if (!CheckCanAct(out failReason)) return false;

            if (potions == null) { failReason = "There are no potions to buy."; return false; }
            if (!potions.TryBuyPotion(out failReason)) return false;

            Log($"<color=yellow>[Potions]</color> Bought a potion for {potions.SupplyCost}g ({potions.HealthPotions}/{potions.TargetPotions}).");
            return true;
        }

        /// <summary>
        /// HOOK FOR THE HOME PHASE TIMER: call this when the home phase's timer runs out.
        /// A day passes (upkeep is paid) and the advisor re-evaluates. Does nothing outside the planning phase.
        /// </summary>
        public bool NotifyHomeTimerElapsed()
        {
            if (!CheckCanAct(out _)) return false;

            resourceManager.AdvanceTime(1);
            Log($"<color=yellow>[Home]</color> The day is over (Day {resourceManager.CurrentDayOrTimeTick}).");

            if (!EvaluateGameOver()) RunAdvisorPlanning();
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

        private ExpeditionRequest BeginExpedition(DungeonTierInfo tier)
        {
            IsBusy = true;
            TransitionToPhase(GamePhase.DungeonRun);

            return new ExpeditionRequest
            {
                tierIndex = tier.tierIndex,
                tier = tier,
                adventurerSnapshot = adventurerData.GetAdventurerSnapshot(),
                prepQualityNormalized = PrepQuality
            };
        }

        private bool BeginRunnerExpedition(DungeonTierInfo tier, out string failReason)
        {
            ExpeditionRequest request = BeginExpedition(tier);

            if (!runner.TryBegin(request, result => OnRunnerFinished(request, result), out failReason))
            {
                IsBusy = false;
                TransitionToPhase(GamePhase.ExpeditionPlanning);
                return false;
            }

            if (IsBusy) watchdog = StartCoroutine(ExpeditionWatchdog());
            return true;
        }

        private void OnRunnerFinished(ExpeditionRequest request, ExpeditionResult result)
        {
            if (!IsBusy) return;

            if (watchdog != null)
            {
                StopCoroutine(watchdog);
                watchdog = null;
            }

            ApplyOutcome(request, result);
            TransitionToPhase(GamePhase.ExpeditionPayout);

            if (payoutSeconds > 0f) StartCoroutine(PayoutThenFinish(result));
            else FinishExpedition(result);
        }

        private IEnumerator PayoutThenFinish(ExpeditionResult result)
        {
            yield return new WaitForSecondsRealtime(payoutSeconds);
            FinishExpedition(result);
        }

        private IEnumerator ExpeditionWatchdog()
        {
            yield return new WaitForSecondsRealtime(maxExpeditionSeconds);
            if (IsBusy && runner != null)
            {
                Debug.LogWarning("[GameLoopCoordinator] The expedition presentation never reported back - finishing it now.", this);
                runner.Abort();
            }
        }

        private IEnumerator InstantExpeditionRoutine(DungeonTierInfo tier)
        {
            ExpeditionRequest request = BeginExpedition(tier);
            if (dungeonRunSeconds > 0f) yield return new WaitForSecondsRealtime(dungeonRunSeconds);

            ExpeditionResult result = ResolveInstantExpedition(request);
            TransitionToPhase(GamePhase.ExpeditionPayout);
            if (payoutSeconds > 0f) yield return new WaitForSecondsRealtime(payoutSeconds);

            FinishExpedition(result);
        }

        private ExpeditionResult ResolveInstantExpedition(in ExpeditionRequest request)
        {
            ExpeditionResult result = combatService.ExecuteExpedition(request);
            ApplyOutcome(request, result);
            return result;
        }

        /// <summary>Everything that follows an expedition, whoever ran it: wallet, hero, time, progression.</summary>
        private void ApplyOutcome(in ExpeditionRequest request, in ExpeditionResult result)
        {
            if (potions != null) potions.ConsumePotions(result.healthPotionsConsumed);
            resourceManager.AddGold(result.goldEarned);
            stateWriter.ApplyExpeditionResult(result);
            resourceManager.AdvanceTime(1);

            UpdateProgression(request, result);

            LatestExpeditionResult = result;
            HasExpeditionResult = true;
            Log(result.combatLog);
        }

        /// <summary>
        /// Tiers with stage bands are milestones: clearing a tier's last stage clears the tier and unlocks the next one.
        /// Tiers without bands (sandbox) use the old rule: clear all rooms of the tier you entered.
        /// </summary>
        private void UpdateProgression(in ExpeditionRequest request, in ExpeditionResult result)
        {
            IReadOnlyList<DungeonTierInfo> tiers = dungeonData.GetAvailableDungeons();
            bool banded = false;

            for (int i = 0; i < tiers.Count; i++)
            {
                DungeonTierInfo tier = tiers[i];
                if (tier.lastStage <= 0) continue;

                banded = true;
                if (result.stagesCleared >= tier.lastStage) MarkTierCleared(tier.tierIndex);
            }

            if (!banded && result.survived && result.roomsCleared >= RoomsPerDungeon)
                MarkTierCleared(request.tierIndex);
        }

        private void MarkTierCleared(int tierIndex)
        {
            if (tierIndex > highestTierCleared)
            {
                highestTierCleared = tierIndex;
                Log($"<color=cyan>====== PROGRESSION: Dungeon Tier {tierIndex} cleared! ======</color>");
            }

            int nextTier = tierIndex + 1;
            if (nextTier <= resourceManager.FinalTier && dungeonData.GetTier(nextTier).tierIndex == nextTier)
            {
                if (!dungeonData.GetTier(nextTier).IsUnlocked)
                {
                    progression.UnlockTier(nextTier);
                    Log($"<color=cyan>====== PROGRESSION: Unlocked Dungeon Tier {nextTier}! ======</color>");
                }
            }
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

        /// <summary>Restores every system to its starting state and re-opens planning.</summary>
        [ContextMenu("Reset Run")]
        public void ResetRun()
        {
            StopAllCoroutines();
            watchdog = null;
            IsBusy = false;
            if (runner != null && runner.IsRunning) runner.Abort();

            highestTierCleared = 0;
            HasExpeditionResult = false;
            LatestExpeditionResult = default;

            if (resourceManager != null) resourceManager.ResetState();
            for (int i = 0; i < resettables.Length; i++)
            {
                if (!ReferenceEquals(resettables[i], resourceManager)) resettables[i].ResetState();
            }

            ConfigureStageBands();
            TransitionToPhase(GamePhase.ExpeditionPlanning);
        }

        private void Log(string message, bool force = false)
        {
            if (logActions || force) Debug.Log(message);
        }
    }
}
