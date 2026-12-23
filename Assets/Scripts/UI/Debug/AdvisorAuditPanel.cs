using UnityEngine;
using DungeonHousehold.Advisor.Data;

namespace DungeonHousehold.UI
{
    /// <summary>
    /// Reusable "why did the advisor pick that?" panel. It only needs an AdvisorRecommendationReport,
    /// so the UI teammate can drop it into the real game UI unchanged. Call Draw() from OnGUI.
    /// </summary>
    public sealed class AdvisorAuditPanel
    {
        private Vector2 actionsScroll;
        private Vector2 considerationsScroll;
        private string selectedActionId;

        public void Draw(AdvisorRecommendationReport report, DebugGuiStyles s)
        {
            if (report == null || report.rankedActions == null || report.rankedActions.Count == 0)
            {
                GUILayout.Label("Advisor calculating...", s.header);
                return;
            }

            GUILayout.Label("AI ADVISOR - REASONING & UTILITY AUDIT", s.header);
            GUILayout.Label($"Evaluated on Day {report.day} with {report.gold}g", s.metric);
            GUILayout.Space(4);

            ActionEvaluationReport best = report.bestAction;
            if (best != null)
            {
                GUI.color = report.usedFallback ? new Color(1f, 0.7f, 0.2f, 0.25f) : new Color(0.2f, 1f, 0.4f, 0.2f);
                GUILayout.BeginVertical(s.box);
                GUI.color = Color.white;
                GUILayout.Label($"TOP RECOMMENDATION: <b>{best.actionName}</b>  (Utility: <b>{best.finalUtilityScore:F3}</b>)", s.subHeader);
                GUILayout.Label($"Objective: {best.description}", s.metric);
                GUILayout.Label($"Why: {best.explanation}", s.metric);
                GUILayout.Label(CostLine(best), s.metric);
                GUILayout.EndVertical();
            }

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();

            // ---- left: ranked list ----
            float rankingWidth = Mathf.Clamp(Screen.width * 0.22f, 260f, 380f);
            GUILayout.BeginVertical(GUILayout.Width(rankingWidth));
            GUILayout.Label("Ranked Catalogue:", s.subHeader);
            actionsScroll = GUILayout.BeginScrollView(actionsScroll, s.box);

            int selectedIndex = FindSelectedIndex(report);
            for (int i = 0; i < report.rankedActions.Count; i++)
            {
                ActionEvaluationReport action = report.rankedActions[i];
                string prefix = i == selectedIndex ? "▶ " : "   ";
                string vetoTag = action.isVetoed ? " <color=red>[VETO]</color>" : "";
                GUIStyle style = action.isVetoed ? s.rankVeto : (action == best ? s.rankWon : s.button);

                if (GUILayout.Button($"{prefix}{action.actionName} ({action.finalUtilityScore:F2}){vetoTag}", style))
                {
                    selectedActionId = action.actionId;
                    selectedIndex = i;
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(8);

            // right: consideration breakdown
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            ActionEvaluationReport current = report.rankedActions[selectedIndex];
            GUILayout.Label($"Reasoning: <b>{current.actionName}</b> (Utility: {current.finalUtilityScore:F3})", s.subHeader);

            if (current.isVetoed)
                GUILayout.Label($"<color=red>VETOED</color> by <b>{current.vetoedBy}</b>: {current.vetoReason}", s.metric);
            else
                GUILayout.Label(current.explanation, s.metric);

            considerationsScroll = GUILayout.BeginScrollView(considerationsScroll, s.box);

            float colW = 60f * s.Scale;
            float nameW = 160f * s.Scale;

            GUILayout.BeginHorizontal();
            GUILayout.Label("Consideration", s.subHeader, GUILayout.Width(nameW));
            GUILayout.Label("Raw", s.subHeader, GUILayout.Width(colW));
            GUILayout.Label("Norm", s.subHeader, GUILayout.Width(colW));
            GUILayout.Label("Curve", s.subHeader, GUILayout.Width(colW));
            GUILayout.Label("Weight", s.subHeader, GUILayout.Width(colW));
            GUILayout.Label("Contribution", s.subHeader, GUILayout.Width(colW * 1.5f));
            GUILayout.EndHorizontal();

            GUILayout.Box("", GUILayout.Height(1), GUILayout.ExpandWidth(true));

            foreach (ConsiderationReport c in current.considerationBreakdowns)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(c.considerationName, s.metric, GUILayout.Width(nameW));

                if (c.isHardVeto)
                {
                    Color old = GUI.color;
                    GUI.color = Color.red;
                    GUILayout.Label($"VETO: {c.vetoReason}", s.metric);
                    GUI.color = old;
                }
                else
                {
                    GUILayout.Label($"{c.rawInput:F2}", s.metric, GUILayout.Width(colW));
                    GUILayout.Label($"{c.normalizedInput:F2}", s.metric, GUILayout.Width(colW));
                    GUILayout.Label($"{c.curveScore:F2}", s.metric, GUILayout.Width(colW));
                    GUILayout.Label($"x{c.weight:F1}", s.metric, GUILayout.Width(colW));

                    Color old = GUI.color;
                    if (c.finalContribution <= UtilityConsiderationEpsilon) GUI.color = Color.red;
                    else if (c.finalContribution >= 0.7f) GUI.color = Color.green;
                    GUILayout.Label($"<b>{c.finalContribution:F3}</b>", s.metric, GUILayout.Width(colW * 1.5f));
                    GUI.color = old;
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(6);
            GUILayout.Label("<i>Contribution = curve(input)^weight.  Utility = geometric mean of contributions × BaseWeight.  Any veto (or contribution ≈ 0) forces utility to 0.</i>", s.metric);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
        }

        private const float UtilityConsiderationEpsilon = 0.05f;

        private int FindSelectedIndex(AdvisorRecommendationReport report)
        {
            // Selection follows the action's stable id, so it survives the list being re-sorted.
            if (!string.IsNullOrEmpty(selectedActionId))
            {
                for (int i = 0; i < report.rankedActions.Count; i++)
                    if (report.rankedActions[i].actionId == selectedActionId) return i;
            }
            return 0;
        }

        private static string CostLine(ActionEvaluationReport a)
        {
            string gold = a.goldCost > 0 ? $"{a.goldCost}g" : "no purchase";
            string time = a.timeCostDays > 0 ? $"{a.timeCostDays} day(s) of upkeep" : "no time passes";
            return $"Cost: {gold}, {time}";
        }
    }
}
