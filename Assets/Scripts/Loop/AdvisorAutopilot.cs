using System;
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
        public int[] actionCounts = new int[Enum.GetValues(typeof(AdvisorActionType)).Length];
        public string lastMessage;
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

        [Header("Batch")]
        [SerializeField, Min(1)] private int batchGameCount = 25;
        [SerializeField] private int batchSeed = 1234;

        [Header("Logging")]
        [SerializeField] private bool logEveryStep = false;

        public string LastReport { get; private set; } = "Autopilot has not run yet.";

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
            var totalActions = new int[Enum.GetValues(typeof(AdvisorActionType)).Length];

            for (int i = 0; i < batchGameCount; i++)
            {
                int seed = batchSeed + i;
                UnityEngine.Random.InitState(seed);
                coordinator.ResetRun();

                AutopilotGameSummary s = PlayCurrentGame(false);
                for (int a = 0; a < totalActions.Length; a++) totalActions[a] += s.actionCounts[a];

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
            for (int a = 0; a < totalActions.Length; a++) sb.Append($"{(AdvisorActionType)a}={totalActions[a]}  ");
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
                summary.actionCounts[(int)best.actionType]++;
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

        private static string Format(AutopilotGameSummary s)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"<color=cyan>====== AUTOPILOT GAME: {s.outcome} ======</color>");
            sb.AppendLine($"Steps: {s.steps} | Day: {s.days} | Gold: {s.gold}g | Highest tier cleared: {s.highestTier}");
            sb.Append("Actions: ");
            for (int a = 0; a < s.actionCounts.Length; a++) sb.Append($"{(AdvisorActionType)a}={s.actionCounts[a]}  ");
            if (!string.IsNullOrEmpty(s.lastMessage)) sb.Append($"\nLast: {s.lastMessage}");
            return sb.ToString();
        }
    }
}
