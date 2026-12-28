using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Loop;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Services;
using DungeonHousehold.Loop.Interfaces;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DungeonHousehold.UI
{
    /// <summary>
    /// The ONLY always-visible UI of the resource loop: the ADVISOR card, as normal uGUI (Canvas, Image, Button, TextMeshPro) in the
    /// stats teammate's look, so it behaves the same in the editor and in a build.
    ///
    ///   * what the advisor recommends right now, why, what else it considered, and the day timer,
    ///   * a button / key to open the full reasoning window (every consideration behind the recommendation),
    ///   * a button / key to follow the advice.
    ///
    /// Everything else (SEND OUT, tiers, rest, shop, furniture, results, game over) is the stats teammate's HUD + menus and the
    /// uGUI panel in <see cref="HomeActionsUI"/>. The big debug lab is a separate window behind [Tab] / [F1].
    ///
    /// Keys: [A] reasoning, [F] follow the advice, [Esc] close the reasoning. The card hides itself while the character menu, the
    /// SEND OUT panel, a result popup, furniture placement, an expedition or the debug lab is on screen.
    /// Everything is built in code when the game starts, so there is nothing to lay out in the scene.
    /// </summary>
    public class LoopOverlayUI : MonoBehaviour
    {
        [SerializeField] private GameLoopCoordinator coordinator;
        [SerializeField] private HomePhaseTimer timer;
        [SerializeField] private HomeActionsUI actions;
        [Tooltip("The stats teammate's menu (equip / stats / shop tabs). While it is open the card hides and the keys are ignored.")]
        [SerializeField] private MenuController menu;
        [SerializeField] private bool visible = true;
        [SerializeField] private int sortingOrder = 9;
        [Tooltip("Optional. Headings use PressStart2P and body text VT323 like the rest of the UI. Found automatically when left empty.")]
        [SerializeField] private TMP_FontAsset headingFont;
        [SerializeField] private TMP_FontAsset bodyFont;

        private const float ConsiderationEpsilon = 0.05f;

        private Canvas canvas;

        // advisor card
        private RectTransform card;
        private TMP_Text timerText, titleText, explanationText, costText, othersText;
        private Button followButton, reasoningButton;
        private TMP_Text reasoningButtonLabel;

        // reasoning window
        private RectTransform reasoning;
        private TMP_Text reasoningSubtitle;
        private RectTransform topBox;
        private Image topBoxImage;
        private TMP_Text topText;
        private RectTransform rankedContent, detailContent;
        private ScrollRect rankedScroll, detailScroll;
        private TMP_Text detailTitle, detailStatus;

        private bool reasoningOpen;
        private string selectedActionId;
        private AdvisorRecommendationReport builtReport;
        private string builtSelection;
        private float nextRebuild;
        private string cardSignature;

        public bool ReasoningOpen => reasoningOpen;

        private void Awake()
        {
            if (coordinator == null) coordinator = FindAnyObjectByType<GameLoopCoordinator>();
            if (timer == null) timer = FindAnyObjectByType<HomePhaseTimer>();
            if (actions == null) actions = FindAnyObjectByType<HomeActionsUI>();
            if (menu == null) menu = FindAnyObjectByType<MenuController>(FindObjectsInactive.Include);

            LoopUiKit.ResolveFonts(headingFont, bodyFont);
            LoopUiKit.EnsureEventSystem();
            Build();
        }

        private bool MenuOpen => menu != null && menu.IsOpen;

        /// <summary>True when something else owns the screen and the card should stay out of the way.</summary>
        private bool Covered
        {
            get
            {
                if (coordinator == null) return true;
                GamePhase phase = coordinator.CurrentPhase;
                if (phase == GamePhase.DungeonRun || phase == GamePhase.ExpeditionPayout ||
                    phase == GamePhase.GameOverVictory || phase == GamePhase.GameOverDefeat) return true;
                if (MenuOpen) return true;
                if (actions != null && actions.ModalOpen) return true;
                if (coordinator.Placement != null && coordinator.Placement.Placing) return true;
                if (AdvisorDebugUI.LabVisible) return true;
                return false;
            }
        }

        public void ToggleReasoning() => reasoningOpen = !reasoningOpen;

        public void FollowAdvice()
        {
            if (coordinator == null) return;
            bool ok = coordinator.ExecuteRecommendedAction(out string message);
            string text = ok ? $"Followed the advisor: {message}" : message;
            if (actions != null) actions.Toast(text);
        }

        private void Update()
        {
            if (canvas == null) return;

            bool covered = Covered;
            bool showCard = visible && !covered;
            if (covered) reasoningOpen = false;

            if (!covered)
            {
                bool advisor = false, follow = false, escape = false;
#if ENABLE_INPUT_SYSTEM
                Keyboard kb = Keyboard.current;
                if (kb != null)
                {
                    advisor = kb.aKey.wasPressedThisFrame;
                    follow = kb.fKey.wasPressedThisFrame;
                    escape = kb.escapeKey.wasPressedThisFrame;
                }
#else
                advisor = Input.GetKeyDown(KeyCode.A);
                follow = Input.GetKeyDown(KeyCode.F);
                escape = Input.GetKeyDown(KeyCode.Escape);
#endif
                if (escape) reasoningOpen = false;
                if (advisor) reasoningOpen = !reasoningOpen;
                if (follow && coordinator.CanAct) FollowAdvice();
            }

            SetActive(card, showCard);
            SetActive(reasoning, showCard && reasoningOpen);

            if (showCard) RefreshCard();
            if (showCard && reasoningOpen) RefreshReasoning();
        }

        private static void SetActive(RectTransform rect, bool active)
        {
            if (rect != null && rect.gameObject.activeSelf != active) rect.gameObject.SetActive(active);
        }

        private void RefreshCard()
        {
            AdvisorRecommendationReport report = coordinator.LatestAdvisorReport;
            ActionEvaluationReport best = report?.bestAction;

            string time = timer != null ? $"Day {coordinator.CurrentDay} ends in {Mathf.CeilToInt(Mathf.Max(0f, timer.RemainingSeconds))}s" : $"Day {coordinator.CurrentDay}";

            string title, explanation = "", cost = "", others = "";
            if (best == null)
            {
                title = "Thinking...";
            }
            else
            {
                title = $"{best.actionName}\n<size=70%><color=#{LoopUiKit.GoldHex}>utility {best.finalUtilityScore:F2}</color></size>";
                explanation = best.explanation;
                if (best.goldCost > 0 || best.timeCostDays > 0)
                    cost = $"Cost: {(best.goldCost > 0 ? best.goldCost + "g" : "no purchase")}, {(best.timeCostDays > 0 ? best.timeCostDays + " day(s)" : "no time")}";

                var sb = new StringBuilder();
                int shown = 0;
                var ranked = report.rankedActions;
                for (int i = 0; i < ranked.Count && shown < 3; i++)
                {
                    if (ranked[i] == best || ranked[i].isVetoed) continue;
                    sb.AppendLine($"  {ranked[i].actionName}  ({ranked[i].finalUtilityScore:F2})");
                    shown++;
                }
                if (shown > 0) others = "Also considered:\n" + sb.ToString().TrimEnd();
            }

            string signature = time + "|" + title + "|" + explanation + "|" + cost + "|" + others;
            if (signature != cardSignature)
            {
                cardSignature = signature;
                timerText.text = time;
                titleText.text = title;
                SetText(explanationText, explanation);
                SetText(costText, cost);
                SetText(othersText, others);
            }

            followButton.gameObject.SetActive(best != null);
            followButton.interactable = coordinator.CanAct;
            string label = reasoningOpen ? "HIDE REASONING [A]" : "SHOW REASONING [A]";
            if (reasoningButtonLabel.text != label) reasoningButtonLabel.text = label;
        }

        private static void SetText(TMP_Text text, string value)
        {
            bool has = !string.IsNullOrEmpty(value);
            if (text.gameObject.activeSelf != has) text.gameObject.SetActive(has);
            if (has) text.text = value;
        }

        private void RefreshReasoning()
        {
            AdvisorRecommendationReport report = coordinator.LatestAdvisorReport;
            if (report == null || report.rankedActions == null || report.rankedActions.Count == 0)
            {
                if (builtReport != null || reasoningSubtitle.text != "Advisor calculating...")
                {
                    builtReport = null;
                    builtSelection = null;
                    reasoningSubtitle.text = "Advisor calculating...";
                    topBox.gameObject.SetActive(false);
                    LoopUiKit.ClearChildren(rankedContent);
                    LoopUiKit.ClearChildren(detailContent);
                }
                return;
            }

            int selectedIndex = FindSelectedIndex(report);
            string selection = report.rankedActions[selectedIndex].actionId;
            if (ReferenceEquals(report, builtReport) && selection == builtSelection) return;
            if (selection == builtSelection && builtReport != null && Time.unscaledTime < nextRebuild) return;
            nextRebuild = Time.unscaledTime + 0.4f;

            builtReport = report;
            builtSelection = selection;
            Build(report, selectedIndex);
        }

        private int FindSelectedIndex(AdvisorRecommendationReport report)
        {
            if (!string.IsNullOrEmpty(selectedActionId))
            {
                for (int i = 0; i < report.rankedActions.Count; i++)
                    if (report.rankedActions[i].actionId == selectedActionId) return i;
            }
            return 0;
        }

        private void Build(AdvisorRecommendationReport report, int selectedIndex)
        {
            ActionEvaluationReport best = report.bestAction;
            ActionEvaluationReport current = report.rankedActions[selectedIndex];

            reasoningSubtitle.text = $"Evaluated on Day {report.day} with {report.gold}g";

            if (best != null)
            {
                topBox.gameObject.SetActive(true);
                topBoxImage.color = report.usedFallback ? LoopUiKit.WarnColor : LoopUiKit.CardColor;
                topText.text = $"<color=#{LoopUiKit.GoldHex}>TOP RECOMMENDATION:</color> {best.actionName}  (utility {best.finalUtilityScore:F3})\n" +
                               $"Objective: {best.description}\nWhy: {best.explanation}\n{CostLine(best)}";
            }
            else topBox.gameObject.SetActive(false);

            float rankedScrollPos = rankedScroll.verticalNormalizedPosition;
            LoopUiKit.ClearChildren(rankedContent);
            for (int i = 0; i < report.rankedActions.Count; i++)
            {
                ActionEvaluationReport action = report.rankedActions[i];
                string mark = i == selectedIndex ? "> " : "  ";
                string veto = action.isVetoed ? $" <color=#{LoopUiKit.BadHex}>[VETO]</color>" : "";
                Color text = action.isVetoed ? LoopUiKit.BadText : (action == best ? LoopUiKit.GoldText : LoopUiKit.BodyText);
                Color background = i == selectedIndex ? LoopUiKit.ButtonSelectedColor : LoopUiKit.ButtonColor;

                string id = action.actionId;
                LoopUiKit.AddButton(rankedContent, $"{mark}{action.actionName} ({action.finalUtilityScore:F2}){veto}", background, text, 44f,
                    () => selectedActionId = id, 20f, false, TextAlignmentOptions.MidlineLeft);
            }

            detailTitle.text = $"Reasoning: {current.actionName}  (utility {current.finalUtilityScore:F3})";
            detailStatus.text = current.isVetoed
                ? $"<color=#{LoopUiKit.BadHex}>VETOED</color> by {current.vetoedBy}: {current.vetoReason}"
                : current.explanation;

            float detailScrollPos = detailScroll.verticalNormalizedPosition;
            LoopUiKit.ClearChildren(detailContent);

            AddRow(detailContent, "Consideration", "Raw", "Norm", "Curve", "Wt", "Result", LoopUiKit.GoldText, LoopUiKit.GoldText, true);
            foreach (ConsiderationReport c in current.considerationBreakdowns)
            {
                if (c.isHardVeto)
                {
                    RectTransform row = NewRow(detailContent);
                    TMP_Text name = LoopUiKit.AddLabel(row, c.considerationName, 20f, LoopUiKit.BodyText);
                    LoopUiKit.SetSize(name, preferredWidth: 250f);
                    TMP_Text why = LoopUiKit.AddLabel(row, $"VETO: {c.vetoReason}", 20f, LoopUiKit.BadText);
                    LoopUiKit.SetSize(why, flexibleWidth: 1f);
                    continue;
                }

                Color result = c.finalContribution <= ConsiderationEpsilon ? LoopUiKit.BadText
                             : c.finalContribution >= 0.7f ? LoopUiKit.GoodText : LoopUiKit.BodyText;
                AddRow(detailContent, c.considerationName, $"{c.rawInput:F2}", $"{c.normalizedInput:F2}", $"{c.curveScore:F2}", $"x{c.weight:F1}",
                       $"{c.finalContribution:F3}", LoopUiKit.BodyText, result, false);
            }

            TMP_Text note = LoopUiKit.AddLabel(detailContent,
                "Result = curve(input)^weight.  Utility = geometric mean of the results x BaseWeight.  Any veto (or a result near 0) makes the utility 0.",
                18f, LoopUiKit.BodyText, FontStyles.Italic);
            LoopUiKit.SetSize(note, flexibleWidth: 1f);

            Canvas.ForceUpdateCanvases();
            rankedScroll.verticalNormalizedPosition = Mathf.Clamp01(rankedScrollPos);
            detailScroll.verticalNormalizedPosition = Mathf.Clamp01(detailScrollPos);
        }

        private static string CostLine(ActionEvaluationReport a)
        {
            string gold = a.goldCost > 0 ? $"{a.goldCost}g" : "no purchase";
            string time = a.timeCostDays > 0 ? $"{a.timeCostDays} day(s) of upkeep" : "no time passes";
            return $"Cost: {gold}, {time}";
        }

        private static RectTransform NewRow(RectTransform parent)
        {
            RectTransform row = LoopUiKit.NewRect("Row", parent);
            LoopUiKit.AddHorizontal(row, 8, false);
            return row;
        }

        private static void AddRow(RectTransform parent, string name, string raw, string norm, string curve, string weight, string result,
                                   Color textColor, Color resultColor, bool heading)
        {
            RectTransform row = NewRow(parent);
            FontStyles style = heading ? FontStyles.Bold : FontStyles.Normal;
            float size = heading ? 20f : 20f;

            LoopUiKit.SetSize(LoopUiKit.AddLabel(row, name, size, textColor, style), preferredWidth: 250f, flexibleWidth: 1f);
            LoopUiKit.SetSize(LoopUiKit.AddLabel(row, raw, size, textColor, style, TextAlignmentOptions.TopRight), preferredWidth: 72f);
            LoopUiKit.SetSize(LoopUiKit.AddLabel(row, norm, size, textColor, style, TextAlignmentOptions.TopRight), preferredWidth: 80f);
            LoopUiKit.SetSize(LoopUiKit.AddLabel(row, curve, size, textColor, style, TextAlignmentOptions.TopRight), preferredWidth: 80f);
            LoopUiKit.SetSize(LoopUiKit.AddLabel(row, weight, size, textColor, style, TextAlignmentOptions.TopRight), preferredWidth: 80f);
            LoopUiKit.SetSize(LoopUiKit.AddLabel(row, result, size, resultColor, style, TextAlignmentOptions.TopRight), preferredWidth: 100f);
        }

        private void Build()
        {
            canvas = LoopUiKit.NewCanvas("AdvisorCanvas", transform, sortingOrder);
            Transform root = canvas.transform;

            BuildCard(root);
            BuildReasoning(root);
        }

        private void BuildCard(Transform root)
        {
            card = LoopUiKit.NewRect("AdvisorCard", root);
            card.anchorMin = card.anchorMax = new Vector2(1f, 1f);
            card.pivot = new Vector2(1f, 1f);
            card.sizeDelta = new Vector2(460f, 0f);
            card.anchoredPosition = new Vector2(-24f, -150f);
            LoopUiKit.AddImage(card, LoopUiKit.PanelColor);
            LoopUiKit.AddVertical(card, 20, 10, true);

            LoopUiKit.AddLabel(card, "ADVISOR", 32f, LoopUiKit.GoldText, FontStyles.Bold);
            timerText = LoopUiKit.AddLabel(card, "", 22f, LoopUiKit.BodyText);
            titleText = LoopUiKit.AddLabel(card, "Thinking...", 26f, LoopUiKit.AccentColor, FontStyles.Bold);
            explanationText = LoopUiKit.AddLabel(card, "", 22f, LoopUiKit.BodyText);
            costText = LoopUiKit.AddLabel(card, "", 20f, LoopUiKit.BodyText, FontStyles.Italic);
            othersText = LoopUiKit.AddLabel(card, "", 20f, LoopUiKit.BodyText);

            followButton = LoopUiKit.AddButton(card, "FOLLOW ADVICE [F]", LoopUiKit.AccentColor, LoopUiKit.DarkText, 56f, FollowAdvice, 24f);
            reasoningButton = LoopUiKit.AddButton(card, "SHOW REASONING [A]", LoopUiKit.ButtonColor, LoopUiKit.GoldText, 56f, ToggleReasoning, 24f);
            reasoningButtonLabel = reasoningButton.GetComponentInChildren<TMP_Text>();
        }

        private void BuildReasoning(Transform root)
        {
            reasoning = LoopUiKit.NewRect("ReasoningWindow", root);
            reasoning.anchorMin = Vector2.zero;
            reasoning.anchorMax = Vector2.one;
            reasoning.offsetMin = new Vector2(40f, 40f);
            reasoning.offsetMax = new Vector2(-520f, -40f);
            LoopUiKit.AddImage(reasoning, LoopUiKit.PanelColor);
            LoopUiKit.AddVertical(reasoning, 22, 10, false);

            LoopUiKit.AddLabel(reasoning, "AI ADVISOR - REASONING & UTILITY AUDIT", 26f, LoopUiKit.GoldText, FontStyles.Bold);
            reasoningSubtitle = LoopUiKit.AddLabel(reasoning, "Advisor calculating...", 22f, LoopUiKit.BodyText);

            topBox = LoopUiKit.NewRect("TopRecommendation", reasoning);
            topBoxImage = LoopUiKit.AddImage(topBox, LoopUiKit.CardColor, false);
            LoopUiKit.AddVertical(topBox, 14, 4, false);
            topText = LoopUiKit.AddLabel(topBox, "", 22f, LoopUiKit.BodyText);

            RectTransform columns = LoopUiKit.NewRect("Columns", reasoning);
            LoopUiKit.AddHorizontal(columns, 14, true);
            LoopUiKit.SetSize(columns, flexibleHeight: 1f, preferredHeight: 200f);

            RectTransform left = LoopUiKit.NewRect("Ranked", columns);
            LoopUiKit.AddVertical(left, 0, 6, false).childForceExpandHeight = false;
            LoopUiKit.SetSize(left, preferredWidth: 480f, flexibleHeight: 1f);
            LoopUiKit.AddLabel(left, "Ranked catalogue", 22f, LoopUiKit.GoldText, FontStyles.Bold);
            rankedScroll = LoopUiKit.AddScroll(left, out rankedContent, LoopUiKit.InsetColor);

            RectTransform right = LoopUiKit.NewRect("Detail", columns);
            LoopUiKit.AddVertical(right, 0, 6, false);
            LoopUiKit.SetSize(right, flexibleWidth: 1f, flexibleHeight: 1f);
            detailTitle = LoopUiKit.AddLabel(right, "", 22f, LoopUiKit.GoldText, FontStyles.Bold);
            detailStatus = LoopUiKit.AddLabel(right, "", 22f, LoopUiKit.BodyText);
            detailScroll = LoopUiKit.AddScroll(right, out detailContent, LoopUiKit.InsetColor);

            LoopUiKit.AddButton(reasoning, "CLOSE [A / ESC]", LoopUiKit.ButtonColor, LoopUiKit.GoldText, 50f, () => reasoningOpen = false, 20f);
            reasoning.gameObject.SetActive(false);
        }
    }
}
