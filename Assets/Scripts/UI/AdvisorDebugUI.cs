using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Mocks;
using DungeonHousehold.Loop;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Services;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DungeonHousehold.UI
{
    public class AdvisorDebugUI : MonoBehaviour
    {
        [Header("System References")]
        [SerializeField] private GameLoopCoordinator loopCoordinator;
        [SerializeField] private MockGameDataProvider mockData;
        [SerializeField] private ResourceManager resourceManager;

        [Header("UI Scaling")]
        [Range(1.0f, 2.2f)]
        [SerializeField] private float uiScaleMultiplier = 1.25f;
        [SerializeField] private bool showUI = true;

        private enum ControlTab { AdventurerAndGear, ShopMarket, DungeonsAndLoop, Scenarios }
        private ControlTab currentTab = ControlTab.AdventurerAndGear;

        private int selectedActionIndex = 0;
        private Vector2 actionsScrollPos;
        private Vector2 considerationsScrollPos;
        private string latestCombatSummary = "No combat run yet.";

        private GUIStyle headerStyle;
        private GUIStyle subHeaderStyle;
        private GUIStyle boxStyle;
        private GUIStyle rankWonStyle;
        private GUIStyle rankVetoStyle;
        private GUIStyle metricLabelStyle;
        private GUIStyle buttonStyle;
        private float lastCalculatedScale = -1f;

        private void Awake()
        {
            var existingInstances = FindObjectsByType<AdvisorDebugUI>(FindObjectsSortMode.None);
            if (existingInstances.Length > 1)
            {
                for (int i = 0; i < existingInstances.Length; i++)
                {
                    if (existingInstances[i] != this) Destroy(existingInstances[i]);
                }
            }

            if (loopCoordinator == null) loopCoordinator = FindAnyObjectByType<GameLoopCoordinator>();
            if (mockData == null) mockData = FindAnyObjectByType<MockGameDataProvider>();
            if (resourceManager == null) resourceManager = FindAnyObjectByType<ResourceManager>();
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
            latestCombatSummary = $"Last Run: {(result.survived ? "<color=green>SURVIVED</color>" : "<color=red>FAILED</color>")} | Rooms: {result.roomsCleared}/3 | Gold: +{result.goldEarned}g | Dmg: -{result.healthLost * 100:F0}% HP | Gear: -{result.durabilityLost * 100:F0}%";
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

        private void UpdateDynamicStyles()
        {
            float baseScale = Mathf.Clamp(Screen.height / 1080f * uiScaleMultiplier, 1.0f, 2.5f);
            if (Mathf.Approximately(baseScale, lastCalculatedScale)) return;
            lastCalculatedScale = baseScale;

            headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(17 * baseScale),
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(1f, 0.85f, 0.35f) }
            };

            subHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(13 * baseScale),
                fontStyle = FontStyle.Bold,
                normal = { textColor = Color.white }
            };

            boxStyle = new GUIStyle(GUI.skin.box)
            {
                padding = new RectOffset(Mathf.RoundToInt(8 * baseScale), Mathf.RoundToInt(8 * baseScale), Mathf.RoundToInt(8 * baseScale), Mathf.RoundToInt(8 * baseScale))
            };

            rankWonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.RoundToInt(12 * baseScale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(0.35f, 1f, 0.45f) }
            };

            rankVetoStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.RoundToInt(12 * baseScale),
                fontStyle = FontStyle.Italic,
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = new Color(1f, 0.4f, 0.4f) }
            };

            metricLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(12 * baseScale),
                normal = { textColor = new Color(0.9f, 0.9f, 0.9f) }
            };

            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.RoundToInt(12 * baseScale)
            };
        }

        private void OnGUI()
        {
            UpdateDynamicStyles();

            if (Event.current.isKey && Event.current.keyCode == KeyCode.Tab) Event.current.Use();

            float topBtnWidth = 180 * (Screen.height / 1080f * uiScaleMultiplier);
            float topBtnHeight = 30 * (Screen.height / 1080f * uiScaleMultiplier);
            string buttonText = showUI ? "Hide HUD [TAB/F1]" : "Show HUD [TAB/F1]";

            if (GUI.Button(new Rect(Screen.width - topBtnWidth - 16, 10, topBtnWidth, topBtnHeight), buttonText, buttonStyle))
                ToggleVisibility();

            if (!showUI) return;

            float padding = 16f;
            GUILayout.BeginArea(new Rect(padding, padding, Screen.width - (padding * 2), Screen.height - (padding * 2)));
            GUILayout.BeginHorizontal();

            float leftColWidth = Mathf.Clamp(Screen.width * 0.35f, 440f, 660f);
            GUILayout.BeginVertical(boxStyle, GUILayout.Width(leftColWidth), GUILayout.ExpandHeight(true));
            DrawSandboxHeader();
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

            GUILayout.BeginVertical(boxStyle, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            DrawAdvisorAudit();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawSandboxHeader()
        {
            GUILayout.Label("DUNGEON HOUSEHOLD - LAB", headerStyle);
            var snap = mockData.GetAdventurerSnapshot();
            var home = mockData.GetHomeSnapshot();
            GUILayout.Label($"Phase: <b>{loopCoordinator.CurrentPhase}</b> | Day: <b>{resourceManager.CurrentDayOrTimeTick}</b> | Gold: <b>{resourceManager.CurrentGold}g</b>", subHeaderStyle);
            GUILayout.Label($"Adventurer Power: <b>{(snap.attackPower + snap.defensePower):F0}</b> | Bed Rest Efficiency: <b>{home.restQualityNormalized * 100:F0}%</b>", metricLabelStyle);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"UI Scale: {uiScaleMultiplier:F2}x", metricLabelStyle, GUILayout.Width(110));
            uiScaleMultiplier = GUILayout.HorizontalSlider(uiScaleMultiplier, 1.0f, 2.0f);
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
        }

        private void DrawTabSelector()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(currentTab == ControlTab.AdventurerAndGear, "Adventurer", buttonStyle)) currentTab = ControlTab.AdventurerAndGear;
            if (GUILayout.Toggle(currentTab == ControlTab.ShopMarket, "Shop", buttonStyle)) currentTab = ControlTab.ShopMarket;
            if (GUILayout.Toggle(currentTab == ControlTab.DungeonsAndLoop, "Loop & Run", buttonStyle)) currentTab = ControlTab.DungeonsAndLoop;
            if (GUILayout.Toggle(currentTab == ControlTab.Scenarios, "Scenarios", buttonStyle)) currentTab = ControlTab.Scenarios;
            GUILayout.EndHorizontal();
            GUILayout.Space(8);
        }

        private void DrawAdventurerTab()
        {
            var snap = mockData.GetAdventurerSnapshot();
            GUILayout.Label("--- Vitality & Durability (Continuous 0-1) ---", subHeaderStyle);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Health: {snap.healthNormalized * 100:F0}%", metricLabelStyle, GUILayout.Width(110));
            float newHp = GUILayout.HorizontalSlider(snap.healthNormalized, 0f, 1f);
            if (!Mathf.Approximately(newHp, snap.healthNormalized)) { mockData.SetHealth(newHp); loopCoordinator.RunAdvisorPlanning(); }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Energy: {snap.energyNormalized * 100:F0}%", metricLabelStyle, GUILayout.Width(110));
            float newEn = GUILayout.HorizontalSlider(snap.energyNormalized, 0f, 1f);
            if (!Mathf.Approximately(newEn, snap.energyNormalized)) { mockData.SetEnergy(newEn); loopCoordinator.RunAdvisorPlanning(); }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Gear Condition: {snap.gearDurabilityNormalized * 100:F0}%", metricLabelStyle, GUILayout.Width(110));
            float newDur = GUILayout.HorizontalSlider(snap.gearDurabilityNormalized, 0f, 1f);
            if (!Mathf.Approximately(newDur, snap.gearDurabilityNormalized)) { mockData.SetDurability(newDur); loopCoordinator.RunAdvisorPlanning(); }
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.Label("--- Combat Attributes ---", subHeaderStyle);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Attack: {snap.attackPower:F0}", metricLabelStyle, GUILayout.Width(110));
            float newAtk = GUILayout.HorizontalSlider(snap.attackPower, 5f, 60f);
            if (!Mathf.Approximately(newAtk, snap.attackPower)) { mockData.SetAttackPower(newAtk); loopCoordinator.RunAdvisorPlanning(); }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Defense: {snap.defensePower:F0}", metricLabelStyle, GUILayout.Width(110));
            float newDef = GUILayout.HorizontalSlider(snap.defensePower, 0f, 40f);
            if (!Mathf.Approximately(newDef, snap.defensePower)) { mockData.SetDefensePower(newDef); loopCoordinator.RunAdvisorPlanning(); }
            GUILayout.EndHorizontal();

            GUILayout.Space(8);
            GUILayout.Label("--- Economy Adjusters ---", subHeaderStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+30 Gold", buttonStyle)) { resourceManager.AddGold(30); loopCoordinator.RunAdvisorPlanning(); }
            if (GUILayout.Button("+100 Gold", buttonStyle)) { resourceManager.AddGold(100); loopCoordinator.RunAdvisorPlanning(); }
            if (GUILayout.Button("Set Gold to 0", buttonStyle)) { resourceManager.TrySpendGold(resourceManager.CurrentGold); loopCoordinator.RunAdvisorPlanning(); }
            GUILayout.EndHorizontal();
        }

        private void DrawShopTab()
        {
            var home = mockData.GetHomeSnapshot();
            GUILayout.Label($"--- Market Purchases (Bed Quality: {home.restQualityNormalized * 100:F0}%) ---", subHeaderStyle);
            var purchases = mockData.GetAvailablePurchases();

            // Check if the advisor's top recommendation is pointing to a specific item
            string recommendedItemId = loopCoordinator.LatestAdvisorReport?.bestAction?.targetItemId;

            for (int i = 0; i < purchases.Count; i++)
            {
                var item = purchases[i];
                bool isAdvisorPick = !string.IsNullOrEmpty(recommendedItemId) && item.itemId == recommendedItemId;

                // Highlight Advisor's Pick with a glowing green banner
                if (isAdvisorPick)
                {
                    GUI.color = new Color(0.2f, 1f, 0.4f, 0.25f);
                    GUILayout.BeginVertical(boxStyle);
                    GUI.color = Color.white;
                    GUILayout.Label("★ RECOMMENDED BY ADVISOR ★", rankWonStyle);
                }

                GUILayout.BeginHorizontal();

                string itemLabel = isAdvisorPick ? $"<b>{item.displayName}</b> ({item.goldCost}g)" : $"{item.displayName} ({item.goldCost}g)";
                GUILayout.Label(itemLabel, isAdvisorPick ? rankWonStyle : metricLabelStyle, GUILayout.Width(220));

                GUI.enabled = resourceManager.CanAfford(item.goldCost);

                Color oldBtnColor = GUI.backgroundColor;
                if (isAdvisorPick) GUI.backgroundColor = new Color(0.3f, 1f, 0.4f);

                if (GUILayout.Button($"Buy [{item.category}]", buttonStyle))
                {
                    if (mockData.PurchaseShopItem(item)) loopCoordinator.RunAdvisorPlanning();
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
            GUILayout.Label("--- Prep Supplies ---", subHeaderStyle);
            if (!resourceManager.HasPrepSupplies)
            {
                GUI.enabled = resourceManager.CanAfford(resourceManager.SupplyCost);
                if (GUILayout.Button($"Buy Trail Rations ({resourceManager.SupplyCost}g) [+20% Power Buffer]", buttonStyle))
                {
                    if (resourceManager.TryBuyPrepSupplies()) loopCoordinator.RunAdvisorPlanning();
                }
                GUI.enabled = true;
            }
            else
            {
                GUILayout.Label("<color=green>✓ Trail Rations Stocked for Next Run</color>", subHeaderStyle);
            }
        }

        private void DrawDungeonLoopTab()
        {
            GUILayout.Label("--- Dungeon Progression Unlocks ---", subHeaderStyle);
            var t2 = mockData.GetTier(2);
            var t3 = mockData.GetTier(3);

            bool unlockT2 = GUILayout.Toggle(t2.accessibilityNormalized > 0.5f, " Unlock Tier 2 (Goblin Caves)");
            if (unlockT2 != (t2.accessibilityNormalized > 0.5f)) { mockData.SetTierAccessibility(2, unlockT2 ? 1f : 0f); loopCoordinator.RunAdvisorPlanning(); }

            bool unlockT3 = GUILayout.Toggle(t3.accessibilityNormalized > 0.5f, " Unlock Tier 3 (Crypt of Lich)");
            if (unlockT3 != (t3.accessibilityNormalized > 0.5f)) { mockData.SetTierAccessibility(3, unlockT3 ? 1f : 0f); loopCoordinator.RunAdvisorPlanning(); }

            GUILayout.Space(10);
            GUILayout.Label("--- Step Loop Actions ---", subHeaderStyle);
            if (GUILayout.Button("Action: Rest at Home (Advance Day, Uses Bed & Home Objects)", buttonStyle))
            {
                loopCoordinator.ExecuteRest();
            }

            GUILayout.Space(4);
            GUILayout.Label("Embark on Dungeon:", metricLabelStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Run Tier 1", buttonStyle)) loopCoordinator.ExecuteEmbark(1);
            GUI.enabled = t2.accessibilityNormalized > 0.5f;
            if (GUILayout.Button("Run Tier 2", buttonStyle)) loopCoordinator.ExecuteEmbark(2);
            GUI.enabled = t3.accessibilityNormalized > 0.5f;
            if (GUILayout.Button("Run Tier 3", buttonStyle)) loopCoordinator.ExecuteEmbark(3);
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.Space(10);
            GUILayout.Label("--- Combat History ---", subHeaderStyle);
            GUILayout.Label(latestCombatSummary, metricLabelStyle);
        }

        private void DrawScenariosTab()
        {
            GUILayout.Label("--- Quick Scenarios ---", subHeaderStyle);

            if (GUILayout.Button("Scenario 1: Critical Injury (Health 5%)", buttonStyle))
            {
                mockData.SetHealth(0.05f);
                mockData.SetEnergy(0.8f);
                loopCoordinator.RunAdvisorPlanning();
            }

            if (GUILayout.Button("Scenario 2: Gear Degraded to 10% (Vetoes Run)", buttonStyle))
            {
                mockData.SetHealth(0.9f);
                mockData.SetEnergy(0.9f);
                mockData.SetDurability(0.10f);
                loopCoordinator.RunAdvisorPlanning();
            }

            if (GUILayout.Button("Scenario 3: Ready for Tier 1 Run", buttonStyle))
            {
                mockData.SetHealth(1f);
                mockData.SetEnergy(1f);
                mockData.SetDurability(1f);
                mockData.SetAttackPower(10f);
                mockData.SetDefensePower(5f);
                loopCoordinator.RunAdvisorPlanning();
            }

            if (GUILayout.Button("Scenario 4: Ready for Tier 3 Boss", buttonStyle))
            {
                mockData.SetHealth(1f);
                mockData.SetEnergy(1f);
                mockData.SetDurability(1f);
                mockData.SetTierAccessibility(3, 1f);
                mockData.SetAttackPower(35f);
                mockData.SetDefensePower(25f);
                loopCoordinator.RunAdvisorPlanning();
            }

            if (GUILayout.Button("Scenario 5: Defeat (0g + Broken)", buttonStyle))
            {
                mockData.SetHealth(0.02f);
                mockData.SetDurability(0.0f);
                resourceManager.TrySpendGold(resourceManager.CurrentGold);
                loopCoordinator.RunAdvisorPlanning();
            }

            GUILayout.Space(8);
            if (GUILayout.Button("Reset Everything to Default", buttonStyle))
            {
                mockData.ResetFullMockState();
                resourceManager.AddGold(60 - resourceManager.CurrentGold);
                loopCoordinator.RunAdvisorPlanning();
            }
        }

        private void DrawAdvisorAudit()
        {
            var report = loopCoordinator.LatestAdvisorReport;
            if (report == null || report.rankedActions == null || report.rankedActions.Count == 0)
            {
                GUILayout.Label("Advisor calculating...", headerStyle);
                return;
            }

            var best = report.bestAction;
            GUILayout.Label("AI ADVISOR - REASONING & UTILITY AUDIT", headerStyle);
            GUILayout.Space(4);

            GUI.color = new Color(0.2f, 1f, 0.4f, 0.2f);
            GUILayout.BeginVertical(boxStyle);
            GUI.color = Color.white;
            GUILayout.Label($"TOP RECOMMENDATION: <b>{best.actionName}</b>  (Utility: <b>{best.finalUtilityScore:F3}</b>)", subHeaderStyle);
            GUILayout.Label($"Objective: {best.description}", metricLabelStyle);
            GUILayout.EndVertical();

            GUILayout.Space(6);

            GUILayout.BeginHorizontal();

            float rankingWidth = Mathf.Clamp(Screen.width * 0.22f, 260f, 380f);
            GUILayout.BeginVertical(GUILayout.Width(rankingWidth));
            GUILayout.Label("Ranked Catalogue:", subHeaderStyle);
            actionsScrollPos = GUILayout.BeginScrollView(actionsScrollPos, boxStyle);

            for (int i = 0; i < report.rankedActions.Count; i++)
            {
                var action = report.rankedActions[i];
                bool isSelected = (i == selectedActionIndex);
                string prefix = isSelected ? "▶ " : "   ";
                string vetoTag = action.isVetoed ? " <color=red>[VETO]</color>" : "";

                GUIStyle styleToUse = action.isVetoed ? rankVetoStyle : (i == 0 ? rankWonStyle : buttonStyle);

                if (GUILayout.Button($"{prefix}{action.actionName} ({action.finalUtilityScore:F2}){vetoTag}", styleToUse))
                    selectedActionIndex = i;
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(8);

            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            if (selectedActionIndex >= 0 && selectedActionIndex < report.rankedActions.Count)
            {
                var currentAction = report.rankedActions[selectedActionIndex];
                GUILayout.Label($"Reasoning: <b>{currentAction.actionName}</b> (Utility: {currentAction.finalUtilityScore:F3})", subHeaderStyle);

                considerationsScrollPos = GUILayout.BeginScrollView(considerationsScrollPos, boxStyle);

                float colW = 60f * (Screen.height / 1080f * uiScaleMultiplier);
                float nameW = 160f * (Screen.height / 1080f * uiScaleMultiplier);

                GUILayout.BeginHorizontal();
                GUILayout.Label("Consideration", subHeaderStyle, GUILayout.Width(nameW));
                GUILayout.Label("Raw", subHeaderStyle, GUILayout.Width(colW));
                GUILayout.Label("Norm", subHeaderStyle, GUILayout.Width(colW));
                GUILayout.Label("Curve", subHeaderStyle, GUILayout.Width(colW));
                GUILayout.Label("Weight", subHeaderStyle, GUILayout.Width(colW));
                GUILayout.Label("Contribution", subHeaderStyle, GUILayout.Width(colW * 1.5f));
                GUILayout.EndHorizontal();

                GUILayout.Box("", GUILayout.Height(1), GUILayout.ExpandWidth(true));

                foreach (var c in currentAction.considerationBreakdowns)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(c.considerationName, metricLabelStyle, GUILayout.Width(nameW));
                    GUILayout.Label($"{c.rawInput:F2}", metricLabelStyle, GUILayout.Width(colW));
                    GUILayout.Label($"{c.normalizedInput:F2}", metricLabelStyle, GUILayout.Width(colW));
                    GUILayout.Label($"{c.curveScore:F2}", metricLabelStyle, GUILayout.Width(colW));
                    GUILayout.Label($"x{c.weight:F1}", metricLabelStyle, GUILayout.Width(colW));

                    Color old = GUI.color;
                    if (c.finalContribution <= 0.05f) GUI.color = Color.red;
                    else if (c.finalContribution >= 0.7f) GUI.color = Color.green;
                    GUILayout.Label($"<b>{c.finalContribution:F3}</b>", metricLabelStyle, GUILayout.Width(colW * 1.5f));
                    GUI.color = old;

                    GUILayout.EndHorizontal();
                }

                GUILayout.Space(6);
                GUILayout.Label("<i>Formula: GeometricMean(∏ Contributions) × BaseWeight</i>", metricLabelStyle);
                GUILayout.EndScrollView();
            }
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
        }
    }
}