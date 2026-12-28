using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Loop.Data;

namespace DungeonHousehold.Loop
{
    public enum AutopilotOutcome
    {
        Victory,
        Defeat,
        Stalled,        // advisor kept falling back (everything vetoed) -> probable soft-lock
        StepLimit,      // game didn't end within the step budget
        ActionFailed,   // the recommended action could not be executed (a bug worth investigating)
        NotInPlanning
    }

    public class AutopilotGameSummary
    {
        public AutopilotOutcome outcome;
        public int steps;
        public int days;
        public int gold;
        public int highestTier;
        public Dictionary<string, int> actionCounts = new Dictionary<string, int>(); // by action name
        public string lastMessage;
        public List<string> trace = new List<string>(); // what the advisor saw at the first and last steps (why it chose what it chose)
    }

    /// <summary>
    /// Plays the game by always FOLLOWING the advisor. Doubles as:
    ///  - a demo of the whole prep -> run -> loop cycle,
    ///  - an integration test (does the advisor ever soft-lock or fail to execute?),
    ///  - a balance harness (batch of seeded games -> win rate, days to win).
    /// Use the context menu entries or the buttons in AdvisorDebugUI.
    /// </summary>
    public class AdvisorAutopilot : MonoBehaviour
    {
        [SerializeField] private GameLoopCoordinator coordinator;

        [Header("Limits")]
        [SerializeField, Min(1)] private int maxStepsPerGame = 300;
        [Tooltip("Consecutive 'everything was vetoed' picks before the run is declared stalled.")]
        [SerializeField, Min(1)] private int stallThreshold = 12;
        [Tooltip("Consecutive 'Rest' picks before the run is declared stalled (a healthy loop rests a night or two, then goes out).")]
        [SerializeField, Min(2)] private int restStreakLimit = 10;

        [Header("Batch")]
        [SerializeField, Min(1)] private int batchGameCount = 25;
        [SerializeField] private int batchSeed = 1234;

        [Header("Logging")]
        [SerializeField] private bool logEveryStep = false;

        public string LastReport { get; private set; } = "Autopilot has not run yet.";
        public AutopilotGameSummary LastSummary { get; private set; }

        private void Awake()
        {
            if (coordinator == null) coordinator = FindAnyObjectByType<GameLoopCoordinator>();
        }

        /// <summary>Follow the advisor exactly once.</summary>
        [ContextMenu("Autopilot: Step Once")]
        public bool StepOnce()
        {
            if (coordinator == null) return false;

            coordinator.RunAdvisorPlanning();
            bool ok = coordinator.ExecuteRecommendedAction(out string message);
            LastReport = ok ? $"Followed advisor: {message}" : $"Could not follow advisor: {message}";
            return ok;
        }

        [ContextMenu("Autopilot: Play Current Game To The End")]
        public void PlayToEnd()
        {
            if (coordinator == null) { Debug.LogError("[Autopilot] Assign the GameLoopCoordinator."); return; }

            AutopilotGameSummary summary = PlayCurrentGame(logEveryStep);
            LastSummary = summary;
            LastReport = Format(summary);
            Debug.Log(LastReport);
        }

        [ContextMenu("Autopilot: Run Batch (resets the game each time)")]
        public void RunBatch()
        {
            if (coordinator == null) { Debug.LogError("[Autopilot] Assign the GameLoopCoordinator."); return; }

            var savedRandomState = UnityEngine.Random.state;
            int victories = 0, defeats = 0, stalls = 0, limits = 0, failures = 0;
            long winDays = 0;
            int firstProblemSeed = int.MinValue;
            var totalActions = new Dictionary<string, int>();

            for (int i = 0; i < batchGameCount; i++)
            {
                int seed = batchSeed + i;
                UnityEngine.Random.InitState(seed);
                coordinator.ResetRun();

                AutopilotGameSummary s = PlayCurrentGame(false);
                foreach (var count in s.actionCounts) totalActions[count.Key] = (totalActions.TryGetValue(count.Key, out int before) ? before : 0) + count.Value;

                switch (s.outcome)
                {
                    case AutopilotOutcome.Victory: victories++; winDays += s.days; break;
                    case AutopilotOutcome.Defeat: defeats++; break;
                    case AutopilotOutcome.Stalled: stalls++; if (firstProblemSeed == int.MinValue) firstProblemSeed = seed; break;
                    case AutopilotOutcome.StepLimit: limits++; if (firstProblemSeed == int.MinValue) firstProblemSeed = seed; break;
                    default: failures++; if (firstProblemSeed == int.MinValue) firstProblemSeed = seed; break;
                }
            }

            UnityEngine.Random.state = savedRandomState;
            coordinator.ResetRun();

            var sb = new StringBuilder();
            sb.AppendLine($"<color=cyan>====== AUTOPILOT BATCH: {batchGameCount} games (seeds {batchSeed}..{batchSeed + batchGameCount - 1}) ======</color>");
            sb.AppendLine($"Victories: {victories} | Defeats: {defeats} | Stalled (soft-lock?): {stalls} | Step limit: {limits} | Action failures: {failures}");
            if (victories > 0) sb.AppendLine($"Average days to win: {(float)winDays / victories:F1}");
            sb.Append("Total actions taken: ");
            foreach (var count in totalActions) sb.Append($"{count.Key}={count.Value}  ");
            if (firstProblemSeed != int.MinValue)
                sb.AppendLine($"\n<color=orange>First problem game used seed {firstProblemSeed} - set Batch Seed to it and Play To The End with logging to debug.</color>");

            LastReport = sb.ToString();
            Debug.Log(LastReport);
        }

        private AutopilotGameSummary PlayCurrentGame(bool verbose)
        {
            var summary = new AutopilotGameSummary { outcome = AutopilotOutcome.StepLimit };

            bool savedInstant = coordinator.ForceInstantMode;
            bool savedLogging = coordinator.LogActions;
            coordinator.ForceInstantMode = true;
            coordinator.LogActions = verbose;

            int stalled = 0;
            int restStreak = 0;
            bool ended = false;

            for (int step = 0; step < maxStepsPerGame && !ended; step++)
            {
                GamePhase phase = coordinator.CurrentPhase;
                if (phase == GamePhase.GameOverVictory || phase == GamePhase.GameOverDefeat) break;
                if (phase != GamePhase.ExpeditionPlanning || coordinator.IsBusy)
                {
                    summary.outcome = AutopilotOutcome.NotInPlanning;
                    ended = true;
                    break;
                }

                coordinator.RunAdvisorPlanning();
                ActionEvaluationReport best = coordinator.LatestAdvisorReport?.bestAction;
                if (best == null)
                {
                    summary.outcome = AutopilotOutcome.ActionFailed;
                    summary.lastMessage = "Advisor returned no recommendation (empty catalogue?).";
                    ended = true;
                    break;
                }

                restStreak = best.commandId == LoopCommandIds.Rest ? restStreak + 1 : 0;
                summary.trace.Add(DescribeStep(summary.steps, coordinator.CurrentDay, coordinator.CurrentGold, coordinator.LatestAdvisorReport, best));
                if (restStreak >= restStreakLimit)
                {
                    summary.outcome = AutopilotOutcome.Stalled;
                    summary.lastMessage = $"The advisor chose '{best.actionName}' {restStreak}x in a row and never went out - see the trace below for what vetoed everything else.";
                    ended = true;
                    break;
                }

                stalled = best.isVetoed ? stalled + 1 : 0;
                if (stalled >= stallThreshold)
                {
                    summary.outcome = AutopilotOutcome.Stalled;
                    summary.lastMessage = $"Fallback '{best.actionName}' chosen {stalled}x in a row: {best.vetoReason}";
                    ended = true;
                    break;
                }

                if (!coordinator.ExecuteRecommendedAction(out string message))
                {
                    summary.outcome = AutopilotOutcome.ActionFailed;
                    summary.lastMessage = message;
                    ended = true;
                    break;
                }

                summary.steps++;
                summary.actionCounts[best.actionId] = (summary.actionCounts.TryGetValue(best.actionId, out int taken) ? taken : 0) + 1;
                summary.lastMessage = message;
            }

            if (!ended)
            {
                if (coordinator.CurrentPhase == GamePhase.GameOverVictory) summary.outcome = AutopilotOutcome.Victory;
                else if (coordinator.CurrentPhase == GamePhase.GameOverDefeat) summary.outcome = AutopilotOutcome.Defeat;
                else summary.outcome = AutopilotOutcome.StepLimit;
            }

            summary.days = coordinator.CurrentDay;
            summary.gold = coordinator.CurrentGold;
            summary.highestTier = coordinator.HighestTierCleared;

            coordinator.ForceInstantMode = savedInstant;
            coordinator.LogActions = savedLogging;
            return summary;
        }

        private static string DescribeStep(int step, int day, int gold, AdvisorRecommendationReport report, ActionEvaluationReport best)
        {
            var sb = new StringBuilder();
            sb.Append($"#{step} day {day}, {gold}g -> {best.actionName} ({best.finalUtilityScore:F2})");
            if (report != null)
            {
                for (int i = 0; i < report.rankedActions.Count; i++)
                {
                    ActionEvaluationReport a = report.rankedActions[i];
                    if (ReferenceEquals(a, best)) continue;
                    sb.Append(a.isVetoed ? $"\n      x {a.actionName}: {a.vetoedBy} - {a.vetoReason}" : $"\n      . {a.actionName}: {a.finalUtilityScore:F2}");
                }
            }
            return sb.ToString();
        }

        private static string Format(AutopilotGameSummary s)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"<color=cyan>====== AUTOPILOT GAME: {s.outcome} ======</color>");
            sb.AppendLine($"Steps: {s.steps} | Day: {s.days} | Gold: {s.gold}g | Highest tier cleared: {s.highestTier}");
            sb.Append("Actions: ");
            foreach (var count in s.actionCounts) sb.Append($"{count.Key}={count.Value}  ");
            if (!string.IsNullOrEmpty(s.lastMessage)) sb.Append($"\nLast: {s.lastMessage}");

            if (s.outcome != AutopilotOutcome.Victory && s.outcome != AutopilotOutcome.Defeat && s.trace.Count > 0)
            {
                sb.Append("\n<color=orange>--- Advisor trace (first steps ... last steps) ---</color>");
                int n = s.trace.Count;
                for (int i = 0; i < n; i++)
                {
                    if (i == 12 && n > 20) { sb.Append($"\n   ... {n - 20} steps skipped ..."); i = n - 8; }
                    sb.Append("\n  ").Append(s.trace[i]);
                }
            }
            return sb.ToString();
        }
    }
}
