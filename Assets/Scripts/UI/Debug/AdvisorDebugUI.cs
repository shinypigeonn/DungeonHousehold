using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Loop;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Services;
using DungeonHousehold.Mocks;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DungeonHousehold.UI
{
    /// <summary>
    /// Debug lab. Works with the mock OR the real adapters: everything it shows comes from the coordinator.
    /// Mock-only sliders/scenarios appear only while the mock is the active adventurer provider.
    /// The advisor re-evaluates itself automatically when state changes.
    /// </summary>
    public class AdvisorDebugUI : MonoBehaviour
    {
        [Header("System References (auto-found if empty)")]
        [SerializeField] private GameLoopCoordinator loopCoordinator;
        [Tooltip("Optional. Only needed for the mock sandbox controls.")]
        [SerializeField] private MockGameDataProvider mockData;
        [SerializeField] private ResourceManager resourceManager;
        [SerializeField] private AdvisorAutopilot autopilot;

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

        /// <summary>True while the mock (not a real adapter) provides the adventurer, so its sliders are meaningful.</summary>
        private bool MockIsActive => mockData != null && ReferenceEquals(loopCoordinator.ActiveAdventurerProvider, mockData);

        private void Awake()
        {
            var existing = FindObjectsByType<AdvisorDebugUI>(FindObjectsSortMode.None);
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] != this) Destroy(existing[i]);
            }

            if (loopCoordinator == null) loopCoordinator = FindAnyObjectByType<GameLoopCoordinator>();
            if (mockData == null) mockData = FindAnyObjectByType<MockGameDataProvider>();
            if (resourceManager == null && loopCoordinator != null) resourceManager = loopCoordinator.Resources;
            if (resourceManager == null) resourceManager = FindAnyObjectByType<ResourceManager>();
            if (autopilot == null) autopilot = FindAnyObjectByType<AdvisorAutopilot>();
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
            latestCombatSummary = $"Last Run: {(result.survived ? "<color=green>CLEARED</color>" : "<color=red>FAILED</color>")} | Rooms: {result.roomsCleared}/3 | Gold: +{result.goldEarned}g | XP: +{result.xpEarned:F0} | Dmg: -{result.healthLost * 100:F0}% HP | Gear: -{result.durabilityLost * 100:F0}%";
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

        public void ToggleVisibility() => showUI = !showUI;

        private void OnGUI()
        {
            if (loopCoordinator == null || resourceManager == null)
            {
                GUI.Label(new Rect(16, 16, 700, 30), "AdvisorDebugUI: assign the Loop Coordinator and Resource Manager references.");
                return;
            }

            styles.Refresh(uiScaleMultiplier);

            if (Event.current.isKey && Event.current.keyCode == KeyCode.Tab) Event.current.Use();

            float topBtnWidth = 180 * styles.Scale;
            float topBtnHeight = 30 * styles.Scale;
            string buttonText = showUI ? "Hide HUD [TAB/F1]" : "Show HUD [TAB/F1]";
            if (GUI.Button(new Rect(Screen.width - topBtnWidth - 16, 10, topBtnWidth, topBtnHeight), buttonText, styles.button))
                ToggleVisibility();

            if (!showUI) return;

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

        // ------------------------------------------------------------------ header & tabs

        private void DrawHeader()
        {
            AdventurerSnapshot snap = loopCoordinator.CurrentAdventurer;
            HomeQualitySnapshot home = loopCoordinator.CurrentHome;
            string source = MockIsActive ? "<color=orange>MOCK</color>" : "<color=lime>REAL SYSTEMS</color>";

            GUILayout.Label("DUNGEON HOUSEHOLD - LAB", styles.header);
            GUILayout.Label($"Hero data: {source} | Phase: <b>{loopCoordinator.CurrentPhase}</b> | Day: <b>{resourceManager.CurrentDayOrTimeTick}</b> | Gold: <b>{resourceManager.CurrentGold}g</b>", styles.subHeader);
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

        // ------------------------------------------------------------------ tabs

        private void DrawSlider(string label, float value, float min, float max, System.Action<float> setter)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, styles.metric, GUILayout.Width(130));
            float newValue = GUILayout.HorizontalSlider(value, min, max);
            if (!Mathf.Approximately(newValue, value)) setter(newValue);
            GUILayout.EndHorizontal();
        }

        private void DrawAdventurerTab()
        {
            AdventurerSnapshot snap = loopCoordinator.CurrentAdventurer;

            if (MockIsActive)
            {
                GUILayout.Label("--- Vitality & Durability (mock, continuous 0-1) ---", styles.subHeader);
                DrawSlider($"Health: {snap.healthNormalized * 100:F0}%", snap.healthNormalized, 0f, 1f, mockData.SetHealth);
                DrawSlider($"Energy: {snap.energyNormalized * 100:F0}%", snap.energyNormalized, 0f, 1f, mockData.SetEnergy);
                DrawSlider($"Gear: {snap.gearDurabilityNormalized * 100:F0}%", snap.gearDurabilityNormalized, 0f, 1f, mockData.SetDurability);

                GUILayout.Space(6);
                GUILayout.Label("--- Combat Attributes (mock stats) ---", styles.subHeader);
                DrawSlider($"Attack: {snap.attackPower:F0}", snap.attackPower, 5f, 60f, mockData.SetAttackPower);
                DrawSlider($"Defense: {snap.defensePower:F0}", snap.defensePower, 0f, 40f, mockData.SetDefensePower);
            }
            else
            {
                GUILayout.Label("--- Hero (read from the real systems) ---", styles.subHeader);
                GUILayout.Label($"Health: <b>{snap.healthNormalized * 100:F0}%</b>   Energy: <b>{snap.energyNormalized * 100:F0}%</b>   Gear: <b>{snap.gearDurabilityNormalized * 100:F0}%</b>", styles.metric);
                GUILayout.Label($"Attack: <b>{snap.attackPower:F1}</b>   Defense: <b>{snap.defensePower:F1}</b>", styles.metric);
                GUILayout.Label("<i> sliders are mock-only.</i>", styles.metric);
            }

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
                    GUI.color = new Color(0.2f, 1f, 0.4f, 0.25f);
                    GUILayout.BeginVertical(styles.box);
                    GUI.color = Color.white;
                    GUILayout.Label("★ RECOMMENDED BY ADVISOR ★", styles.rankWon);
                }

                string gain = item.category == ShopItemCategory.GearEquipment ? $" +{item.estimatedStatBonus:F1} power" : "";
                GUILayout.BeginHorizontal();
                GUILayout.Label(isAdvisorPick ? $"<b>{item.displayName}</b> ({item.goldCost}g){gain}" : $"{item.displayName} ({item.goldCost}g){gain}",
                    isAdvisorPick ? styles.rankWon : styles.metric, GUILayout.Width(260));

                GUI.enabled = loopCoordinator.CanAct && resourceManager.CanAfford(item.goldCost);
                Color oldBtnColor = GUI.backgroundColor;
                if (isAdvisorPick) GUI.backgroundColor = new Color(0.3f, 1f, 0.4f);

                if (GUILayout.Button($"Buy [{item.category}]", styles.button))
                {
                    loopCoordinator.TryBuyItem(item.itemId, out string why);
                    statusMessage = why ?? $"Bought {item.displayName}.";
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
            GUILayout.Label("--- Prep Supplies ---", styles.subHeader);
            if (!resourceManager.HasPrepSupplies)
            {
                GUI.enabled = loopCoordinator.CanAct && resourceManager.CanAfford(resourceManager.SupplyCost);
                if (GUILayout.Button($"Buy Trail Rations ({resourceManager.SupplyCost}g) [potions lent for the next run, less energy drain]", styles.button))
                {
                    loopCoordinator.TryBuySupplies(out string why);
                    statusMessage = why ?? "Bought trail rations.";
                }
                GUI.enabled = true;
            }
            else
            {
                GUILayout.Label("<color=green>✓ Trail Rations Stocked for Next Run</color>", styles.subHeader);
            }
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

            GUILayout.Space(8);
            GUILayout.Label("--- Dungeon Tiers ---", styles.subHeader);
            var tiers = loopCoordinator.Tiers;
            for (int i = 0; tiers != null && i < tiers.Count; i++)
            {
                DungeonTierInfo tier = tiers[i];
                bool unlocked = tier.accessibilityNormalized > 0.5f;
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{tier.tierName}: {(unlocked ? "<color=green>unlocked</color>" : "<color=red>locked</color>")}  (~{tier.expectedGoldReward}g)", styles.metric);
                if (!unlocked && GUILayout.Button("Cheat: unlock", styles.button, GUILayout.Width(110 * styles.Scale)))
                    loopCoordinator.DebugUnlockTier(tier.tierIndex);
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(10);
            GUILayout.Label("--- Manual Loop Actions ---", styles.subHeader);

            GUI.enabled = loopCoordinator.CanAct;
            if (GUILayout.Button($"Rest at Home (sleep until morning, costs {resourceManager.DailyUpkeep}g upkeep)", styles.button))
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
                GUI.enabled = loopCoordinator.CanAct && tier.accessibilityNormalized > 0.5f;
                if (GUILayout.Button($"Run Tier {tier.tierIndex}", styles.button))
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

            if (MockIsActive)
            {
                if (GUILayout.Button("Scenario 1: Critical Injury (Health 5%)", styles.button))
                {
                    mockData.SetHealth(0.05f);
                    mockData.SetEnergy(0.8f);
                }

                if (GUILayout.Button("Scenario 2: Gear Degraded to 10% (Rest should repair it)", styles.button))
                {
                    mockData.SetHealth(0.9f);
                    mockData.SetEnergy(0.9f);
                    mockData.SetDurability(0.10f);
                }

                if (GUILayout.Button("Scenario 3: Ready for Tier 1 Run", styles.button))
                {
                    mockData.SetHealth(1f);
                    mockData.SetEnergy(1f);
                    mockData.SetDurability(1f);
                    mockData.SetAttackPower(10f);
                    mockData.SetDefensePower(5f);
                }

                if (GUILayout.Button("Scenario 4: Ready for Tier 3 Boss", styles.button))
                {
                    mockData.SetHealth(1f);
                    mockData.SetEnergy(1f);
                    mockData.SetDurability(1f);
                    loopCoordinator.DebugUnlockTier(3);
                    mockData.SetAttackPower(35f);
                    mockData.SetDefensePower(25f);
                }

                if (GUILayout.Button("Scenario 5: Broke & Broken (rest twice -> defeat)", styles.button))
                {
                    mockData.SetHealth(0.02f);
                    mockData.SetDurability(0.0f);
                    resourceManager.TrySpendGold(resourceManager.CurrentGold);
                }
            }
            else
            {
                GUILayout.Label("<i>Hero scenarios need the mock adventurer. With the real systems, play the loop or use the Autopilot.</i>", styles.metric);
            }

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
