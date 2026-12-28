using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using DungeonHousehold.Loop;
using DungeonHousehold.UI;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Services;
using DungeonHousehold.Stats;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// Plays through the WHOLE loop with the real systems and checks every step, so "is my part ready to be connected?"
    /// has a yes/no answer. It uses only the public loop API (the same calls a real UI makes):
    ///   providers resolved -> advisor reasoning -> buy potions / gear / home upgrade -> skip to morning -> home timer hook ->
    ///   the stats / wallet / shop connections, an ANIMATED expedition through the BattleManager (hero XP, HP, wallet, time, forecast drift) -> recovery at home ->
    ///   an instant expedition -> invalid commands are refused -> the autopilot plays a whole game -> new game restores everything.
    /// Run it from the context menu (Play Mode), the lab's Loop &amp; Run tab, or tick Run On Start.
    /// WARNING: it resets the run at the start and at the end.
    /// </summary>
    public class LoopSelfTest : MonoBehaviour
    {
        private IHeroStatsLink statsLink;
        private IHeroFighter adventurer;
        [SerializeField] private GameLoopCoordinator coordinator;
        [SerializeField] private AdvisorAutopilot autopilot;
        [SerializeField] private BattleManagerExpeditionRunner runner;
        [SerializeField] private GoldWalletBridge walletBridge;
        [SerializeField] private FurnitureHomeShop furnitureShop;
        [SerializeField] private bool runOnStart = false;
        [Tooltip("Run an expedition through the BattleManager's animated playback (it is fast-forwarded).")]
        [SerializeField] private bool includeAnimatedExpedition = true;
        [Tooltip("Let the autopilot play a complete game from a fresh start.")]
        [SerializeField] private bool includeFullAutopilotGame = true;
        [SerializeField, Min(10f)] private float expeditionTimeoutSeconds = 90f;

        public bool IsRunning { get; private set; }
        public string LastReport { get; private set; } = "The self-test has not run yet.";
        public int LastFailures { get; private set; } = -1;

        private readonly List<string> lines = new List<string>();
        private int passes, fails, warnings;
        private bool waitTimedOut;

        private void Awake()
        {
            if (coordinator == null) coordinator = FindAnyObjectByType<GameLoopCoordinator>();
            if (autopilot == null) autopilot = FindAnyObjectByType<AdvisorAutopilot>();
            if (runner == null) runner = FindAnyObjectByType<BattleManagerExpeditionRunner>();
            if (adventurer == null) adventurer = DungeonHousehold.Loop.SceneServices.Find<IHeroFighter>();
            if (statsLink == null) statsLink = DungeonHousehold.Loop.SceneServices.Find<IHeroStatsLink>();
            if (walletBridge == null) walletBridge = FindAnyObjectByType<GoldWalletBridge>();
            if (furnitureShop == null) furnitureShop = FindAnyObjectByType<FurnitureHomeShop>();
        }

        private IEnumerator Start()
        {
            if (!runOnStart) yield break;
            yield return new WaitForSeconds(1f);
            Begin();
        }

        [ContextMenu("Run Loop Self-Test (Play Mode)")]
        public void Begin()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[LoopSelfTest] Enter Play Mode first."); return; }
            if (IsRunning) return;
            StartCoroutine(RunAll());
        }

        private void Check(string name, bool ok, string detail = "")
        {
            if (ok) passes++; else fails++;
            lines.Add($"{(ok ? "<color=lime>PASS</color>" : "<color=red>FAIL</color>")}  {name}{(string.IsNullOrEmpty(detail) ? "" : "  - " + detail)}");
        }

        private void Warn(string name, string detail)
        {
            warnings++;
            lines.Add($"<color=orange>WARN</color>  {name}  - {detail}");
        }

        private void Section(string title) => lines.Add($"<color=cyan>--- {title} ---</color>");

        private bool GameIsOver => coordinator.CurrentPhase == GamePhase.GameOverVictory || coordinator.CurrentPhase == GamePhase.GameOverDefeat;

        /// <summary>Buys potions until the hero carries as many as a run is prepared with.</summary>
        private void StockPotions()
        {
            for (int i = 0; i < 12 && coordinator.PrepQuality < 1f; i++)
                if (!coordinator.TryBuyPotion(out _)) break;
        }

        private IEnumerator WaitUntilIdle(bool fastForward)
        {
            float waited = 0f;
            waitTimedOut = false;
            while ((coordinator.IsBusy || coordinator.CurrentPhase != GamePhase.ExpeditionPlanning) && !GameIsOver)
            {
                if (waited >= expeditionTimeoutSeconds) { waitTimedOut = true; yield break; }
                if (fastForward && runner != null && runner.IsRunning) runner.FastForward();
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        private IEnumerator RunAll()
        {
            if (coordinator == null) { Debug.LogError("[LoopSelfTest] No GameLoopCoordinator in the scene."); yield break; }

            IsRunning = true;
            lines.Clear();
            passes = fails = warnings = 0;
            coordinator.AutomationSuspended = true;

            try
            {
                ResourceManager res = coordinator.Resources;

                Section("0. Wiring");
                Check("Every interface is provided by a real system (no Mock)", !coordinator.ResolvedProviders.Contains("Mock"));
                Check("An expedition runner (BattleManager playback) is connected", runner != null && coordinator.HasExpeditionRunner);
                Check("The stats system is connected to the fighter (HeroStatsLink)", statsLink != null && statsLink.IsLinked);
                Check("The shop UI's wallet is connected to the loop's gold (GoldWalletBridge)", walletBridge != null && WalletMatches(res));

                coordinator.ResetRun();
                yield return null;

                int startGold = res.CurrentGold;
                int startPotions = coordinator.HealthPotions;
                int startUpkeep = res.DailyUpkeep;
                int startLevel = adventurer != null ? adventurer.HeroLevel : 0;
                int startBag = statsLink != null && statsLink.Inventory != null && statsLink.Inventory.Inventory != null ? statsLink.Inventory.Inventory.Count : 0;
                int shopCountAtStart = coordinator.ShopItems != null ? coordinator.ShopItems.Count : 0;

                Check("Clean start: planning phase, day 1, can act", coordinator.CurrentPhase == GamePhase.ExpeditionPlanning && res.CurrentDayOrTimeTick == 1 && coordinator.CanAct);
                Check("Dungeon tiers are sized to the adventure (stage bands)", HasBands(), DescribeTiers());

                Section("1. Advisor reasoning");
                coordinator.RunAdvisorPlanning();
                AdvisorRecommendationReport report = coordinator.LatestAdvisorReport;
                bool hasReport = report != null && report.bestAction != null && report.rankedActions.Count >= 5;
                Check("The advisor ranks the whole catalogue and picks a best action", hasReport,
                      hasReport ? $"{report.bestAction.actionName} ({report.bestAction.finalUtilityScore:F2})" : "no report");

                if (hasReport)
                {
                    bool scoresOk = true;
                    foreach (ActionEvaluationReport a in report.rankedActions)
                        if (float.IsNaN(a.finalUtilityScore) || float.IsInfinity(a.finalUtilityScore) || a.finalUtilityScore < 0f) scoresOk = false;
                    Check("All utility scores are valid numbers", scoresOk);
                    Check("The recommendation explains itself", !string.IsNullOrEmpty(report.bestAction.explanation), report.bestAction.explanation);

                    bool vetoesExplained = true;
                    foreach (ActionEvaluationReport a in report.rankedActions)
                        if (a.isVetoed && string.IsNullOrEmpty(a.vetoReason)) vetoesExplained = false;
                    Check("Every veto has a reason", vetoesExplained);

                    string unknownCommand = null;
                    foreach (ActionEvaluationReport a in report.rankedActions)
                        if (!coordinator.HasCommand(a.commandId)) unknownCommand = a.actionName + " -> '" + a.commandId + "'";
                    Check("Every advisor action names a command the loop can run", unknownCommand == null, unknownCommand ?? "");

                    bool gearConsidered = false;
                    string gearState = "no gear action in the report";
                    foreach (ActionEvaluationReport a in report.rankedActions)
                    {
                        if (a.commandId != LoopCommandIds.BuyItem || a.targetCategory != ShopCategories.Gear) continue;
                        gearConsidered = !a.isVetoed;
                        gearState = a.isVetoed ? $"vetoed: {a.vetoReason}" : $"score {a.finalUtilityScore:F2}";
                    }
                    Check($"The starting gold ({res.CurrentGold}g) is enough for the advisor to consider buying gear", gearConsidered, gearState);

                    var reasoning = AdvisorReportFormatter.Format(report);
                    Check("The full reasoning can be printed", !string.IsNullOrEmpty(reasoning) && reasoning.Contains("TOP RECOMMENDATION"));
                }

                Section("2. Prep phase purchases");
                int goldBefore = res.CurrentGold;
                int potionsBefore = coordinator.HealthPotions;
                var potionStock = FindAnyObjectByType<PotionStock>();
                bool potionOk = coordinator.TryBuyPotion(out string whyPotion);
                Check("Buy a potion", potionOk, potionOk ? "" : whyPotion);
                Check("The potion cost the listed price and is in the bag", !potionOk || (coordinator.HealthPotions == potionsBefore + 1 && potionStock != null && res.CurrentGold == goldBefore - potionStock.SupplyCost));
                Check("More potions raise the prep the advisor sees", !potionOk || coordinator.PrepQuality > 0f);

                res.AddGold(400);
                yield return null;

                ShopItemInfo gear = FindShopItem(ShopCategories.Gear);
                if (gear.itemId == null) Warn("Gear shop", "no gear on sale");
                else
                {
                    float powerBefore = coordinator.CurrentAdventurer.TotalPower;
                    int goldPre = res.CurrentGold;
                    bool bought = coordinator.TryBuyItem(gear.itemId, out string whyGear);
                    Check($"Buy gear '{gear.displayName}'", bought, bought ? "" : whyGear);
                    Check("Gold was spent", !bought || res.CurrentGold == goldPre - gear.goldCost);
                    Check("Bought gear gives no stats until it is equipped", !bought || Mathf.Approximately(coordinator.CurrentAdventurer.TotalPower, powerBefore),
                          $"power {powerBefore:F1} -> {coordinator.CurrentAdventurer.TotalPower:F1}");
                    Check("The bought item is no longer on sale", !bought || !ShopHas(gear.itemId, ShopCategories.Gear));

                    ShopItemInfo waiting = FindShopItem(ShopCategories.GearInBag);
                    Check("The advisor offers to equip the new gear", !bought || waiting.itemId == gear.itemId, waiting.itemId ?? "(nothing in the bag to equip)");
                    coordinator.RunAdvisorPlanning();
                    yield return null;
                    var advice = coordinator.LatestAdvisorReport?.bestAction;
                    Check("The advisor recommends equipping it", !bought || (advice != null && advice.commandId == LoopCommandIds.EquipItem),
                          advice != null ? advice.actionName : "no advice");
                    bool equipped = coordinator.TryEquipItem(gear.itemId, out string whyEquip);
                    Check("Equip the bought gear", !bought || equipped, equipped ? "" : whyEquip);
                    Check("The hero is stronger once it is equipped", !bought || coordinator.CurrentAdventurer.TotalPower > powerBefore,
                          $"power {powerBefore:F1} -> {coordinator.CurrentAdventurer.TotalPower:F1}");
                    Check("Nothing is left to equip (no advice loop)", !bought || FindShopItem(ShopCategories.GearInBag).itemId == null);
                    Check("The shop UI's wallet shows the same gold", !bought || WalletMatches(res), WalletText(res));
                    Check("The fighter was updated with the stats (attack matches)", !bought || FighterMatchesStats(), FighterText());
                }

                ShopItemInfo upgrade = FindShopItem(ShopCategories.HomeObject);
                if (upgrade.itemId == null) Warn("Home shop (advisor)", "no furniture in the catalogue improves the bed / repair bench yet, so 'Invest in Home' stays vetoed (the TV only helps the Fun need)");
                else
                {
                    HomeQualitySnapshot homeBefore = coordinator.CurrentHome;
                    bool bought = coordinator.TryBuyItem(upgrade.itemId, out string whyHome);
                    Check($"Buy home upgrade '{upgrade.displayName}'", bought, bought ? "" : whyHome);

                    HomeQualitySnapshot homeAfter = coordinator.CurrentHome;
                    float before = upgrade.homeNeedTarget == HomeNeedType.Maintenance ? homeBefore.maintenanceQualityNormalized : homeBefore.restQualityNormalized;
                    float after = upgrade.homeNeedTarget == HomeNeedType.Maintenance ? homeAfter.maintenanceQualityNormalized : homeAfter.restQualityNormalized;
                    Check("The home quality the advisor sees went up", !bought || after > before + 0.001f, $"{before:F2} -> {after:F2}");
                }

                FurnitureData piece = null;
                if (furnitureShop != null)
                    foreach (FurnitureData candidate in furnitureShop.ForSale)
                        if (!furnitureShop.IsOwned(candidate)) { piece = candidate; break; }

                if (piece != null)
                {
                    int placedBefore = furnitureShop.CountPlaced(piece);

                    int goldBeforeBuy = res.CurrentGold;
                    bool began = furnitureShop.TryBeginPurchase(piece, out string whyFurniture);
                    Check($"Buy furniture '{piece.displayName}' (player: pay, then place)", began, began ? "" : whyFurniture);
                    if (began)
                    {
                        Check("The gold is charged and the placement is waiting for the mouse", furnitureShop.Placing && res.CurrentGold == goldBeforeBuy - piece.cost);
                        furnitureShop.CancelPlacement();
                        Check("Cancelling the placement refunds the gold", !furnitureShop.Placing && res.CurrentGold == goldBeforeBuy);
                    }

                    int goldBeforePlace = res.CurrentGold;
                    bool placed = furnitureShop.TryPurchase(piece.name);
                    Check($"Buy and auto-place '{piece.displayName}' (advisor)", placed);
                    Check("It really stands in the home now", !placed || furnitureShop.CountPlaced(piece) == placedBefore + 1);
                    Check("Gold was spent for it", !placed || res.CurrentGold == goldBeforePlace - piece.cost);
                    if (placed)
                    {
                        bool again = furnitureShop.TryBeginPurchase(piece, out _);
                        if (again) furnitureShop.CancelPlacement();
                        Check("One of each: the same furniture cannot be bought twice", !again);
                    }
                    yield return null;
                    Check("The shop UI's wallet shows the same gold", WalletMatches(res), WalletText(res));
                }
                else
                {
                    Warn("Furniture shop", "nothing left for sale (no FurnitureHomeShop, no furniture with a price and a prefab, or the home has one of each already)");
                }

                var homeOffers = new List<ShopOffer>();
                int sources = 0;
                foreach (MonoBehaviour behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (behaviour is IShopOfferSource source) { sources++; source.CollectOffers(homeOffers); }
                if (sources == 0) Warn("Merchant HOME page", "no IShopOfferSource in the scene (add a FurnitureHomeShop next to the other adapters)");
                else
                {
                    Check("The merchant sells potions (GEAR page)", potionStock != null && potionStock.PotionData != null);
                    if (piece != null)
                        Check("A piece the home has is no longer on the HOME page", !homeOffers.Exists(o => o.Card != null && o.Card.itemName == piece.displayName) || !furnitureShop.IsOwned(piece));
                }

                Section("3. Time at home");
                int day0 = res.CurrentDayOrTimeTick;
                int gold0 = res.CurrentGold;
                bool rested = coordinator.TryRest(out string whyRest);
                Check("Skip to the next morning", rested, rested ? "" : whyRest);
                Check("A day passed and upkeep was paid", res.CurrentDayOrTimeTick == day0 + 1 && res.CurrentGold == gold0 - startUpkeep);
                Check("Back to planning, ready to act", coordinator.CurrentPhase == GamePhase.ExpeditionPlanning && coordinator.CanAct);

                day0 = res.CurrentDayOrTimeTick;
                gold0 = res.CurrentGold;
                bool hook = coordinator.NotifyHomeTimerElapsed();
                Check("Home-phase timer hook (NotifyHomeTimerElapsed)", hook && res.CurrentDayOrTimeTick == day0 + 1 && res.CurrentGold == gold0 - startUpkeep);

                if (includeAnimatedExpedition && runner != null)
                {
                    Section("4. Expedition with BattleManager playback");
                    StockPotions();
                    int potionsCarried = coordinator.HealthPotions;

                    int dayB = res.CurrentDayOrTimeTick;
                    int goldB = res.CurrentGold;
                    int levelB = adventurer != null ? adventurer.HeroLevel : 0;
                    double xpB = adventurer != null ? adventurer.HeroTotalXp : 0.0;

                    bool started = coordinator.TryEmbark(GoalTier(), out string whyEmbark);
                    Check("Send the hero out", started, started ? "" : whyEmbark);
                    if (started)
                    {
                        Check("The loop is in the dungeon phase while it plays", coordinator.CurrentPhase == GamePhase.DungeonRun || !coordinator.IsBusy);
                        if (coordinator.IsBusy) Check("Commands are refused while the expedition runs", !coordinator.TryRest(out _));

                        yield return WaitUntilIdle(fastForward: true);
                        Check("The expedition finished (playback reported back)", !waitTimedOut, waitTimedOut ? $"still running after {expeditionTimeoutSeconds:F0}s" : "");

                        if (!waitTimedOut)
                        {
                            ExpeditionResult r = coordinator.LatestExpeditionResult;
                            Check("A result was recorded", coordinator.HasExpeditionResult, $"{r.stagesCleared} stage(s), +{r.goldEarned}g, +{r.xpEarned:F0} XP");
                            Check("The potions that were drunk are gone from the bag", coordinator.HealthPotions == Mathf.Max(0, potionsCarried - r.healthPotionsConsumed), $"{potionsCarried} - {r.healthPotionsConsumed} = expected, have {coordinator.HealthPotions}");
                            Check("A day passed", res.CurrentDayOrTimeTick == dayB + 1);
                            Check("The loot reached the loop's wallet (gold + reward - upkeep)", res.CurrentGold == Mathf.Max(0, goldB + r.goldEarned - startUpkeep),
                                  $"{goldB} + {r.goldEarned} - {startUpkeep} = expected, have {res.CurrentGold}");

                            if (adventurer != null)
                            {
                                var hero = adventurer.Player;
                                Check("The hero is back, beaten not dead (HP >= 1, alive)", hero.CheckAlive && hero.CurrentHealth >= 1.0, $"HP {hero.CurrentHealth:F1}/{hero.CurrentMaxHealth:F1}");
                                Check("The hero gained the XP (stats system)", r.xpEarned <= 0.0 || adventurer.HeroLevel > levelB || adventurer.HeroTotalXp > xpB, $"level {levelB} -> {adventurer.HeroLevel}, +{r.xpEarned:F0} XP");
                                Check("The stats system's HP matches the fighter's after the fight", statsLink == null || StatsHpMatchesFighter(), FighterText());
                                Check("The stats system is unlocked again and the fighter follows it", statsLink == null || (!statsLink.Locked && FighterMatchesStats()), FighterText());
                                Check("The hero's own gold counter is not a second wallet", hero.CurrentGold == 0);
                            }

                            string drift = runner.LastDriftMessage;
                            if (string.IsNullOrEmpty(drift)) Warn("Forecast check", "no forecast was compared");
                            else if (drift.StartsWith("Forecast matched")) Check("The advisor's forecast matched the real adventure", true, drift);
                            else Check("The advisor's forecast matched the real adventure", false, drift);

                            if (!GameIsOver)
                            {
                                AdventurerSnapshot hurt = coordinator.CurrentAdventurer;
                                bool slept = coordinator.TryRest(out string whySleep);
                                AdventurerSnapshot healed = coordinator.CurrentAdventurer;
                                Check("Resting after the fight works", slept, slept ? "" : whySleep);
                                Check("The hero recovers at home (HP and armor do not go down)",
                                      healed.healthNormalized >= hurt.healthNormalized - 0.001f && healed.gearDurabilityNormalized >= hurt.gearDurabilityNormalized - 0.001f,
                                      $"HP {hurt.healthNormalized * 100:F0}% -> {healed.healthNormalized * 100:F0}%, armor {hurt.gearDurabilityNormalized * 100:F0}% -> {healed.gearDurabilityNormalized * 100:F0}%");
                            }
                        }
                    }
                }
                else if (includeAnimatedExpedition)
                {
                    Warn("Animated expedition", "no BattleManagerExpeditionRunner: skipped");
                }

                if (!GameIsOver)
                {
                    Section("5. Instant expedition (simulation)");
                    StockPotions();
                    int dayI = res.CurrentDayOrTimeTick;
                    coordinator.ForceInstantMode = true;
                    bool ok = coordinator.TryEmbark(GoalTier(), out string whyInstant);
                    coordinator.ForceInstantMode = false;

                    Check("Instant expedition runs", ok, ok ? "" : whyInstant);
                    if (ok)
                    {
                        ExpeditionResult r = coordinator.LatestExpeditionResult;
                        Check("It completes in the same frame and the loop is ready again", !coordinator.IsBusy && (coordinator.CurrentPhase == GamePhase.ExpeditionPlanning || GameIsOver));
                        Check("A day passed", res.CurrentDayOrTimeTick == dayI + 1);
                        Check("The simulation applied the result to the hero itself", !r.stateAlreadyApplied);
                        if (adventurer != null) Check("The hero survived (HP >= 1)", adventurer.Player.CurrentHealth >= 1.0);
                    }
                }

                Section("6. Invalid commands are refused");
                if (!GameIsOver)
                {
                    Check("Embark to a tier that does not exist", !coordinator.TryEmbark(99, out string w1), w1);
                    Check("Buy an item that does not exist", !coordinator.TryBuyItem("no_such_item", out string w2), w2);
                }

                if (includeFullAutopilotGame && autopilot != null)
                {
                    Section("7. A whole game with the autopilot");
                    coordinator.ResetRun();
                    yield return null;
                    autopilot.PlayToEnd();

                    AutopilotGameSummary summary = autopilot.LastSummary;
                    bool ended = summary != null && (summary.outcome == AutopilotOutcome.Victory || summary.outcome == AutopilotOutcome.Defeat);
                    Check("The game reaches a Victory or a Defeat (no stall, no failed action)", ended,
                          summary == null ? "no summary" : $"{summary.outcome} after {summary.steps} steps / day {summary.days}. {summary.lastMessage}");
                    if (summary != null && summary.outcome == AutopilotOutcome.Victory) Check("Tier 3 cleared on victory", coordinator.HighestTierCleared >= 3);
                    if (GameIsOver)
                        Check("After the game is over every command is refused", !coordinator.TryEmbark(1, out string over) && !coordinator.TryRest(out _), over);
                }
                else if (includeFullAutopilotGame)
                {
                    Warn("Autopilot game", "no AdvisorAutopilot in the scene: skipped");
                }

                Section("8. New game restores everything");
                coordinator.ResetRun();
                yield return null;

                Check("Planning phase, day 1", coordinator.CurrentPhase == GamePhase.ExpeditionPlanning && res.CurrentDayOrTimeTick == 1);
                Check("Starting gold restored", res.CurrentGold == startGold, $"{res.CurrentGold} (expected {startGold})");
                Check("Back to the starting potions, no tier progress", coordinator.HealthPotions == startPotions && coordinator.HighestTierCleared == 0, $"{coordinator.HealthPotions} potion(s), expected {startPotions}");
                Check("Only the first dungeon tier is unlocked", OnlyFirstTierUnlocked());
                if (adventurer != null && adventurer.Player != null)
                {
                    Check("The hero is back to its starting level", adventurer.HeroLevel == startLevel, $"level {adventurer.HeroLevel}");
                    if (statsLink != null && statsLink.Inventory != null)
                        Check("The bag and the gear are back to the start", statsLink.Inventory.Inventory.Count == startBag && !AnythingEquipped(), $"bag {statsLink.Inventory.Inventory.Count} (expected {startBag})");
                    Check("The shop UI's wallet is back to the starting gold", WalletMatches(res), WalletText(res));
                    Check("The hero is at full health", coordinator.CurrentAdventurer.healthNormalized > 0.99f);
                }
                int shopNow = coordinator.ShopItems != null ? coordinator.ShopItems.Count : 0;
                Check("The shop is restocked", shopNow == shopCountAtStart, $"{shopNow} items (expected {shopCountAtStart})");
            }
            finally
            {
                coordinator.ForceInstantMode = false;
                coordinator.AutomationSuspended = false;
                IsRunning = false;
            }

            Finish();
        }

        private void Finish()
        {
            var sb = new StringBuilder();
            sb.AppendLine("<color=cyan>====== LOOP SELF-TEST ======</color>");
            foreach (string line in lines) sb.AppendLine(line);
            sb.AppendLine(fails == 0
                ? $"<color=lime>ALL CLEAR: {passes} checks passed, {warnings} warning(s). The loop is ready to be connected to the final systems.</color>"
                : $"<color=red>{fails} CHECK(S) FAILED</color>, {passes} passed, {warnings} warning(s).");

            LastFailures = fails;
            LastReport = sb.ToString();
            Debug.Log(LastReport);
        }

        private bool WalletMatches(ResourceManager res)
        {
            PlayerInventoryComponent inv = statsLink != null ? statsLink.Inventory : FindAnyObjectByType<PlayerInventoryComponent>();
            return inv != null && inv.Wallet != null && res != null && inv.Wallet.Gold == res.CurrentGold;
        }

        private string WalletText(ResourceManager res)
        {
            PlayerInventoryComponent inv = statsLink != null ? statsLink.Inventory : null;
            return inv != null && inv.Wallet != null ? $"wallet {inv.Wallet.Gold}g, loop {res.CurrentGold}g" : "no wallet";
        }

        private bool FighterMatchesStats()
        {
            if (statsLink == null || !statsLink.IsLinked || adventurer == null || adventurer.Player == null) return true;
            statsLink.Flush();
            CharacterStats c = statsLink.Stats.Stats;
            return Mathf.Abs((float)adventurer.Player.CalculateAttack() - c.Get(StatType.ATTACK)) < 0.01f && (int)adventurer.Player.CurrentLevel == c.Level;
        }

        private bool StatsHpMatchesFighter()
        {
            if (statsLink == null || !statsLink.IsLinked || adventurer == null || adventurer.Player == null) return true;
            CharacterStats c = statsLink.Stats.Stats;
            return Mathf.Abs((float)adventurer.Player.CurrentHealth - c.Health.Current) < 0.5f;
        }

        private string FighterText()
        {
            if (statsLink == null || !statsLink.IsLinked || adventurer == null || adventurer.Player == null) return "";
            CharacterStats c = statsLink.Stats.Stats;
            return $"stats: level {c.Level}, HP {c.Health.Current:F1}/{c.Health.Max.Value:F1}, ATK {c.Get(StatType.ATTACK):F1}   fighter: level {adventurer.Player.CurrentLevel}, HP {adventurer.Player.CurrentHealth:F1}/{adventurer.Player.CurrentMaxHealth:F1}, ATK {adventurer.Player.CalculateAttack():F1}";
        }

        private bool AnythingEquipped()
        {
            if (statsLink == null || statsLink.Stats == null) return false;
            foreach (EquipmentSlots slot in System.Enum.GetValues(typeof(EquipmentSlots)))
                if (statsLink.Stats.Equipment.Get(slot) != null) return true;
            return false;
        }

        private bool HasBands()
        {
            var tiers = coordinator.Tiers;
            if (tiers == null || tiers.Count == 0) return false;
            for (int i = 0; i < tiers.Count; i++) if (tiers[i].lastStage <= 0) return false;
            return true;
        }

        private string DescribeTiers()
        {
            var tiers = coordinator.Tiers;
            var sb = new StringBuilder();
            for (int i = 0; tiers != null && i < tiers.Count; i++) sb.Append($"T{tiers[i].tierIndex}: stage {tiers[i].lastStage}  ");
            return sb.ToString();
        }

        private bool OnlyFirstTierUnlocked()
        {
            var tiers = coordinator.Tiers;
            if (tiers == null || tiers.Count == 0) return false;
            for (int i = 0; i < tiers.Count; i++)
            {
                bool unlocked = tiers[i].IsUnlocked;
                if (unlocked != (i == 0)) return false;
            }
            return true;
        }

        private int GoalTier()
        {
            int goal = 1;
            var tiers = coordinator.Tiers;
            for (int i = 0; tiers != null && i < tiers.Count; i++)
                if (tiers[i].IsUnlocked) goal = Mathf.Max(goal, tiers[i].tierIndex);
            return goal;
        }

        private ShopItemInfo FindShopItem(string category)
        {
            var items = coordinator.ShopItems;
            for (int i = 0; items != null && i < items.Count; i++)
                if (items[i].category == category) return items[i];
            return default;
        }

        private bool ShopHas(string itemId, string category)
        {
            var items = coordinator.ShopItems;
            for (int i = 0; items != null && i < items.Count; i++)
                if (items[i].itemId == itemId && items[i].category == category) return true;
            return false;
        }
    }
}
