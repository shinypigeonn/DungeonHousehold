using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Integration;
using DungeonHousehold.Loop;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Services;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DungeonHousehold.UI
{
    /// <summary>
    /// Debug lab (Tab / F1; works in the editor and in builds). Everything it shows comes from the coordinator.
    /// The advisor re-evaluates itself automatically when state changes.
    /// </summary>
    public class AdvisorDebugUI : MonoBehaviour
    {
        [Header("System References (auto-found if empty)")]
        [SerializeField] private GameLoopCoordinator loopCoordinator;
        [SerializeField] private ResourceManager resourceManager;
        [SerializeField] private AdvisorAutopilot autopilot;
        [SerializeField] private LoopSelfTest selfTest;

        [Header("UI Scaling")]
        [Range(1.0f, 2.2f)]
        [SerializeField] private float uiScaleMultiplier = 1.25f;
        [SerializeField] private bool showUI = true;

        private enum ControlTab { AdventurerAndGear, ShopMarket, DungeonsAndLoop, Scenarios }
        private ControlTab currentTab = ControlTab.AdventurerAndGear;

        private readonly DebugGuiStyles styles = new DebugGuiStyles();
        private readonly AdvisorAuditPanel auditPanel = new AdvisorAuditPanel();

        private string latestCombatSummary = "No combat run yet.";
        private string statusMessage = "";

        /// <summary>True while the debug lab is on screen (the always-visible advisor card steps aside).</summary>
        public static bool LabVisible { get; private set; }

        private void Awake()
        {
            LabVisible = showUI;
            var existing = FindObjectsByType<AdvisorDebugUI>();
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] != this) Destroy(existing[i]);
            }

            if (loopCoordinator == null) loopCoordinator = FindAnyObjectByType<GameLoopCoordinator>();
            if (resourceManager == null && loopCoordinator != null) resourceManager = loopCoordinator.Resources;
            if (resourceManager == null) resourceManager = FindAnyObjectByType<ResourceManager>();
            if (autopilot == null) autopilot = FindAnyObjectByType<AdvisorAutopilot>();
            if (selfTest == null) selfTest = FindAnyObjectByType<LoopSelfTest>();
        }

        private void OnEnable()
        {
            if (loopCoordinator != null) loopCoordinator.OnExpeditionCompleted += HandleExpeditionCompleted;
        }

        private void OnDisable()
        {
            if (loopCoordinator != null) loopCoordinator.OnExpeditionCompleted -= HandleExpeditionCompleted;
        }

        private void HandleExpeditionCompleted(ExpeditionResult result)
        {
            latestCombatSummary = $"Last Run: {(result.survived ? "<color=green>CLEARED</color>" : "<color=red>FAILED</color>")} | Stages: {Mathf.Max(result.roomsCleared, result.stagesCleared)} | Gold: +{result.goldEarned}g | XP: +{result.xpEarned:F0} | Dmg: -{result.healthLost * 100:F0}% HP | Gear: -{result.durabilityLost * 100:F0}%";
        }

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && (Keyboard.current.tabKey.wasPressedThisFrame || Keyboard.current.f1Key.wasPressedThisFrame))
                ToggleVisibility();
#else
            if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.F1))
                ToggleVisibility();
#endif
        }

        public void ToggleVisibility() { showUI = !showUI; LabVisible = showUI; }

        private void OnDestroy() { LabVisible = false; }

        private void OnGUI()
        {
            if (loopCoordinator == null || resourceManager == null)
            {
                GUI.Label(new Rect(16, 16, 700, 30), "AdvisorDebugUI: assign the Loop Coordinator and Resource Manager references.");
                return;
            }

            styles.Refresh(uiScaleMultiplier);

            if (Event.current.isKey && Event.current.keyCode == KeyCode.Tab) Event.current.Use();

            if (!showUI) return;

            float topBtnWidth = 180 * styles.Scale;
            float topBtnHeight = 30 * styles.Scale;
            if (GUI.Button(new Rect(Screen.width - topBtnWidth - 16, 10, topBtnWidth, topBtnHeight), "Hide lab [TAB/F1]", styles.button))
                ToggleVisibility();

            float padding = 16f;
            GUILayout.BeginArea(new Rect(padding, padding, Screen.width - padding * 2, Screen.height - padding * 2));
            GUILayout.BeginHorizontal();

            float leftColWidth = Mathf.Clamp(Screen.width * 0.35f, 440f, 660f);
            GUILayout.BeginVertical(styles.box, GUILayout.Width(leftColWidth), GUILayout.ExpandHeight(true));
            DrawHeader();
            DrawTabSelector();

            switch (currentTab)
            {
                case ControlTab.AdventurerAndGear: DrawAdventurerTab(); break;
                case ControlTab.ShopMarket: DrawShopTab(); break;
                case ControlTab.DungeonsAndLoop: DrawDungeonLoopTab(); break;
                case ControlTab.Scenarios: DrawScenariosTab(); break;
            }
            GUILayout.EndVertical();

            GUILayout.Space(12);

            GUILayout.BeginVertical(styles.box, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            auditPanel.Draw(loopCoordinator.LatestAdvisorReport, styles);
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawHeader()
        {
            AdventurerSnapshot snap = loopCoordinator.CurrentAdventurer;
            HomeQualitySnapshot home = loopCoordinator.CurrentHome;

            GUILayout.Label("DUNGEON HOUSEHOLD - LAB", styles.header);
            GUILayout.Label($"Phase: <b>{loopCoordinator.CurrentPhase}</b> | Day: <b>{resourceManager.CurrentDayOrTimeTick}</b> | Gold: <b>{resourceManager.CurrentGold}g</b>", styles.subHeader);
            GUILayout.Label($"Upkeep: <b>{resourceManager.DailyUpkeep}g/day</b> | Safety reserve: <b>{resourceManager.SafetyReserve}g</b> | Unpaid streak: <b>{resourceManager.UnpaidStreak}</b>", styles.metric);
            GUILayout.Label($"Hero Power: <b>{snap.TotalPower:F1}</b> | Home rest quality: <b>{home.restQualityNormalized * 100:F0}%</b> | maintenance: <b>{home.maintenanceQualityNormalized * 100:F0}%</b>", styles.metric);

            if (!string.IsNullOrEmpty(statusMessage))
                GUILayout.Label($"<i>{statusMessage}</i>", styles.metric);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"UI Scale: {uiScaleMultiplier:F2}x", styles.metric, GUILayout.Width(110));
            uiScaleMultiplier = GUILayout.HorizontalSlider(uiScaleMultiplier, 1.0f, 2.0f);
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
        }

        private void DrawTabSelector()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(currentTab == ControlTab.AdventurerAndGear, "Adventurer", styles.button)) currentTab = ControlTab.AdventurerAndGear;
            if (GUILayout.Toggle(currentTab == ControlTab.ShopMarket, "Shop", styles.button)) currentTab = ControlTab.ShopMarket;
            if (GUILayout.Toggle(currentTab == ControlTab.DungeonsAndLoop, "Loop & Run", styles.button)) currentTab = ControlTab.DungeonsAndLoop;
            if (GUILayout.Toggle(currentTab == ControlTab.Scenarios, "Scenarios", styles.button)) currentTab = ControlTab.Scenarios;
            GUILayout.EndHorizontal();
            GUILayout.Space(8);
        }

        private void DrawAdventurerTab()
        {
            AdventurerSnapshot snap = loopCoordinator.CurrentAdventurer;

            GUILayout.Label("--- Hero (read from the real systems) ---", styles.subHeader);
            GUILayout.Label($"Health: <b>{snap.healthNormalized * 100:F0}%</b>   Energy: <b>{snap.energyNormalized * 100:F0}%</b>   Gear: <b>{snap.gearDurabilityNormalized * 100:F0}%</b>", styles.metric);
            GUILayout.Label($"Attack: <b>{snap.attackPower:F1}</b>   Defense: <b>{snap.defensePower:F1}</b>", styles.metric);

            GUILayout.Space(8);
            GUILayout.Label("--- Economy Adjusters ---", styles.subHeader);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+30 Gold", styles.button)) resourceManager.AddGold(30);
            if (GUILayout.Button("+100 Gold", styles.button)) resourceManager.AddGold(100);
            if (GUILayout.Button("Set Gold to 0", styles.button)) resourceManager.TrySpendGold(resourceManager.CurrentGold);
            GUILayout.EndHorizontal();
        }

        private void DrawShopTab()
        {
            GUILayout.Label("--- Market (everything the advisor can see) ---", styles.subHeader);

            var purchases = loopCoordinator.ShopItems;
            string recommendedItemId = loopCoordinator.LatestAdvisorReport?.bestAction?.targetItemId;

            if (purchases == null || purchases.Count == 0)
                GUILayout.Label("Nothing left to buy!", styles.metric);

            for (int i = 0; purchases != null && i < purchases.Count; i++)
            {
                ShopItemInfo item = purchases[i];
                bool isAdvisorPick = !string.IsNullOrEmpty(recommendedItemId) && item.itemId == recommendedItemId;

                if (isAdvisorPick)
                {
                    GUILayout.BeginVertical(styles.cardBox);
                    GUILayout.Label("★ RECOMMENDED BY ADVISOR ★", styles.rankWon);
                }

                bool inBag = item.category == ShopCategories.GearInBag;
                string gain = item.category == ShopCategories.Gear || inBag ? $" +{item.estimatedStatBonus:F1} power" : "";
                GUILayout.BeginHorizontal();
                GUILayout.Label(isAdvisorPick ? $"<b>{item.displayName}</b> ({(inBag ? "in bag" : item.goldCost + "g")}){gain}" : $"{item.displayName} ({(inBag ? "in bag" : item.goldCost + "g")}){gain}",
                    isAdvisorPick ? styles.rankWon : styles.metric, GUILayout.Width(260));

                GUI.enabled = loopCoordinator.CanAct && (inBag || resourceManager.CanAfford(item.goldCost));
                Color oldBtnColor = GUI.backgroundColor;
                if (isAdvisorPick) GUI.backgroundColor = new Color(0.3f, 1f, 0.4f);

                if (GUILayout.Button(inBag ? "Equip" : $"Buy [{item.category}]", styles.button))
                {
                    bool done = inBag ? loopCoordinator.TryEquipItem(item.itemId, out string why) : loopCoordinator.TryBuyItem(item.itemId, out why);
                    statusMessage = done ? (inBag ? $"Equipped {item.displayName}." : $"Bought {item.displayName}.") : why;
                }

                GUI.backgroundColor = oldBtnColor;
                GUI.enabled = true;
                GUILayout.EndHorizontal();

                if (isAdvisorPick)
                {
                    GUILayout.EndVertical();
                    GUILayout.Space(4);
                }
            }

            GUILayout.Space(12);
            GUILayout.Label("--- Potions (the prep for a run) ---", styles.subHeader);
            GUILayout.Label($"Carrying {loopCoordinator.HealthPotions} potion(s), prep {loopCoordinator.PrepQuality * 100f:F0}%", styles.metric);
            GUI.enabled = loopCoordinator.CanAct;
            if (GUILayout.Button("Buy a potion", styles.button))
            {
                bool bought = loopCoordinator.TryBuyPotion(out string why);
                statusMessage = bought ? "Bought a potion." : why;
            }
            GUI.enabled = true;
        }

        private void DrawDungeonLoopTab()
        {
            GUILayout.Label("--- Follow the Advisor ---", styles.subHeader);
            var best = loopCoordinator.LatestAdvisorReport?.bestAction;
            GUI.enabled = loopCoordinator.CanAct && best != null;
            if (GUILayout.Button($"Follow Advisor: {(best != null ? best.actionName : "...")}", styles.button))
            {
                bool ok = loopCoordinator.ExecuteRecommendedAction(out string message);
                statusMessage = ok ? $"Followed advisor: {message}" : $"Couldn't follow advisor: {message}";
            }
            GUI.enabled = true;

            if (autopilot != null)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Autopilot: Play To End", styles.button)) { autopilot.PlayToEnd(); statusMessage = "Autopilot finished - see console."; }
                if (GUILayout.Button("Autopilot: Batch Test", styles.button)) { autopilot.RunBatch(); statusMessage = "Batch finished - see console."; }
                GUILayout.EndHorizontal();
            }

            if (selfTest != null)
            {
                GUI.enabled = !selfTest.IsRunning;
                if (GUILayout.Button(selfTest.IsRunning ? "Self-test running..." : "Run Loop Self-Test (resets the run)", styles.button))
                    selfTest.Begin();
                GUI.enabled = true;

                if (selfTest.LastFailures >= 0)
                    GUILayout.Label(selfTest.LastFailures == 0
                        ? "<color=lime>Last self-test: ALL CLEAR</color> (details in the console)"
                        : $"<color=red>Last self-test: {selfTest.LastFailures} FAILED</color> (details in the console)", styles.metric);
            }

            GUILayout.Space(8);
            GUILayout.Label("--- Dungeon Tiers ---", styles.subHeader);
            var tiers = loopCoordinator.Tiers;
            for (int i = 0; tiers != null && i < tiers.Count; i++)
            {
                DungeonTierInfo tier = tiers[i];
                bool unlocked = tier.IsUnlocked;
                GUILayout.BeginHorizontal();
                string band = tier.lastStage > 0 ? $"stages {tier.firstStage}-{tier.lastStage}" : "sandbox tier";
                string cleared = loopCoordinator.HighestTierCleared >= tier.tierIndex ? " <color=cyan>CLEARED</color>" : "";
                GUILayout.Label($"{tier.tierName}: {(unlocked ? "<color=green>unlocked</color>" : "<color=red>locked</color>")}  ({band}){cleared}", styles.metric);
                if (!unlocked && GUILayout.Button("Cheat: unlock", styles.button, GUILayout.Width(110 * styles.Scale)))
                    loopCoordinator.DebugUnlockTier(tier.tierIndex);
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(10);
            GUILayout.Label("--- Manual Loop Actions ---", styles.subHeader);

            GUI.enabled = loopCoordinator.CanAct;
            if (GUILayout.Button($"Skip to next morning (hero recovers at home, costs {resourceManager.DailyUpkeep}g upkeep)", styles.button))
            {
                loopCoordinator.TryRest(out string why);
                statusMessage = why ?? "Slept until morning.";
            }

            GUILayout.Space(4);
            GUILayout.Label("Embark on Dungeon:", styles.metric);
            GUILayout.BeginHorizontal();
            for (int i = 0; tiers != null && i < tiers.Count; i++)
            {
                DungeonTierInfo tier = tiers[i];
                GUI.enabled = loopCoordinator.CanAct && tier.IsUnlocked;
                if (GUILayout.Button(tier.lastStage > 0 ? $"Embark (goal: Tier {tier.tierIndex})" : $"Run Tier {tier.tierIndex}", styles.button))
                {
                    loopCoordinator.TryEmbark(tier.tierIndex, out string why);
                    statusMessage = why ?? $"Embarked on tier {tier.tierIndex}.";
                }
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.Space(10);
            GUILayout.Label("--- Combat History ---", styles.subHeader);
            GUILayout.Label(latestCombatSummary, styles.metric);
        }

        private void DrawScenariosTab()
        {
            GUILayout.Label("--- Quick Scenarios ---", styles.subHeader);

            if (GUILayout.Button("Scenario: Broke but healthy (advisor should push you to earn gold)", styles.button))
            {
                resourceManager.TrySpendGold(resourceManager.CurrentGold);
                resourceManager.AddGold(8);
            }

            GUILayout.Space(8);
            if (GUILayout.Button("Reset Everything (new game)", styles.button))
            {
                loopCoordinator.ResetRun();
                latestCombatSummary = "No combat run yet.";
                statusMessage = "Game reset.";
            }
        }
    }
}
