using System.Text;
using DungeonHousehold.Advisor.Data;

namespace DungeonHousehold.Advisor.Framework
{
    /// <summary>Turns a report into console text so the reasoning can always be printed.</summary>
    public static class AdvisorReportFormatter
    {
        public static string Format(AdvisorRecommendationReport report)
        {
            if (report == null) return "[Advisor] No report available.";

            var sb = new StringBuilder(1024);
            sb.AppendLine($"<color=cyan>====== ADVISOR EVALUATION | Day {report.day} | {report.gold}g | {report.evaluationTimestamp:HH:mm:ss} ======</color>");

            if (report.bestAction != null)
            {
                sb.AppendLine($"<color=yellow>TOP RECOMMENDATION: {report.bestAction.actionName} (Utility {report.bestAction.finalUtilityScore:F3})</color>");
                sb.AppendLine($"  Why: {report.bestAction.explanation}");
                if (report.usedFallback) sb.AppendLine("  <color=orange>(fallback - everything else was vetoed)</color>");
            }

            sb.AppendLine("--- All Ranked Options ---");
            for (int i = 0; i < report.rankedActions.Count; i++)
            {
                ActionEvaluationReport a = report.rankedActions[i];
                string tag = a.isVetoed ? "<color=red>[VETOED]</color> " : "";
                sb.AppendLine($"{i + 1}. {tag}{a.actionName}: <b>{a.finalUtilityScore:F3}</b>");
                if (a.isVetoed) sb.AppendLine($"     veto: {a.vetoReason}");
                for (int c = 0; c < a.considerationBreakdowns.Count; c++)
                    sb.AppendLine($"     -> {a.considerationBreakdowns[c]}");
            }

            return sb.ToString();
        }
    }
}
