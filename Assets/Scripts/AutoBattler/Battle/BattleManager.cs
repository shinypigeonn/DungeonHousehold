using System;
using System.Collections.Generic;
using UnityEngine;

namespace AutoBattler
{
    public enum GamePhase
    {
        Preperation,
        Shop,
        Adventuring,
        ReturningToPrep
    }

    [Serializable]
    public struct AdventureSummary
    {
        public bool ClearedAllStages;
        public int StagesCleared;
        public int HighestStageReached;
        public int TotalBattles;
        public double TotalXPEarned;
        public int TotalGoldEarned;
        public int TotalPotionsUsed;
        public double FinalPlayerHealth;
        public double FinalPlayerMaxHealth;
    }

    /*
     * BattleManager (Adventure / Expedition Runner):
     * Pre-computes the entire Adventure deterministically into AdventureHistory when the Adventure phase starts,
     * then plays back each BattleRound on a timer so sprite animations (slash, spells, potions) can fire—
     * and supports FastForwardToFinalBattle() to skip straight to the climax (victory or defeat).
     */
    public class BattleManager : MonoBehaviour
    {
        [Header("References")]
        [SerializeField]
        private PlayerBattler Player;
        [SerializeField]
        private EnemyData[] EnemySos;
        [SerializeField]
        private Enemy CurrentEnemy;

        [Header("Adventure Configuration")]
        [SerializeField, Min(1)]
        private int StagesPerAdventure = 5;
        [SerializeField]
        private AnimationCurve DifficultyCurve = AnimationCurve.Linear(1f, 1f, 10f, 3f);
        [SerializeField]
        private float SecondsPerTurn = 0.75f;
        [SerializeField, Min(1)]
        private int FastForwardRemainingRounds = 2;

        [Header("Testing")]
        [SerializeField]
        private bool AutoStartOnPlay = false;
        [SerializeField]
        private bool LogPlaybackToConsole = true;

        [Header("Runtime State (Inspector View)")]
        [SerializeField]
        private GamePhase CurrentPhase = GamePhase.Preperation;
        [SerializeField]
        private List<Battle.BattleRound> AdventureHistory = new List<Battle.BattleRound>();

        private readonly List<Battle.BattleResult> battleResults = new List<Battle.BattleResult>();
        private AdventureSummary lastAdventureSummary;

        private int HighestStageReached = 0;
        private int playbackIndex = 0;
        private int lastPlayedStage = -1;
        private int playedBattleIndex = 0;
        private bool isPlayingBack = false;
        private float turnTimer = 0f;

        public PlayerBattler CurrentPlayer => Player;
        public GamePhase Phase => CurrentPhase;
        public bool IsPlayingBack => isPlayingBack;
        public AdventureSummary LastAdventureSummary => lastAdventureSummary;

        // --- Events for UI, Sprite Animations, and Teammates' Phase Managers ---
        public event Action<int> OnStageStarted;
        public event Action<string, Sprite> OnEnemyVisualChanged;
        public event Action<Battle.BattleRound> OnRoundPlayed;
        public event Action<Battle.BattleResult> OnBattleFinished;
        public event Action<AdventureSummary> OnAdventureEnded;

        void Start()
        {
            if (AutoStartOnPlay)
            {
                StartAdventure();
            }
        }

        void Update()
        {
            if (!isPlayingBack) return;

            turnTimer += Time.deltaTime;
            if (turnTimer >= SecondsPerTurn)
            {
                turnTimer = 0f;
                PlayNextRecordedRound();
            }
        }

        // --- Adventure Flow (Pre-Compute + Playback) ---

        [ContextMenu("Test Start Adventure")]
        public void StartAdventure()
        {
            if (Player == null)
            {
                Debug.LogError("[BattleManager] No PlayerBattler assigned!");
                return;
            }

            if (!Player.CheckAlive)
            {
                Player.RestAtBase();
            }

            CurrentPhase = GamePhase.Adventuring;
            AdventureHistory.Clear();
            battleResults.Clear();

            // 1. Pre-compute the entire adventure immediately
            lastAdventureSummary = RunAdventureSimulation(recordHistory: true);

            if (lastAdventureSummary.HighestStageReached > HighestStageReached)
            {
                HighestStageReached = lastAdventureSummary.HighestStageReached;
            }

            if (LogPlaybackToConsole)
            {
                Debug.Log($"[BattleManager] Adventure pre-computed: {battleResults.Count} battle(s), " +
                          $"{AdventureHistory.Count} total round(s). Cleared all: {lastAdventureSummary.ClearedAllStages}");
            }

            // 2. Start playing back the recorded history from round 0
            playbackIndex = 0;
            lastPlayedStage = -1;
            playedBattleIndex = 0;
            turnTimer = SecondsPerTurn; // Play first round immediately on next frame
            isPlayingBack = AdventureHistory.Count > 0;

            if (!isPlayingBack)
            {
                FinishPlayback();
            }
        }

        /// <summary>
        /// Skips playback straight to the end of the final battle so the player sees the
        /// last couple of rounds and the winning/losing hit.
        /// </summary>
        [ContextMenu("Test Fast Forward")]
        public void FastForwardToFinalBattle()
        {
            if (!isPlayingBack || AdventureHistory.Count == 0) return;

            int finalStage = AdventureHistory[AdventureHistory.Count - 1].StageNumber;

            // Find the start of the final battle
            int finalBattleStartIndex = AdventureHistory.Count - 1;
            while (finalBattleStartIndex > 0 && AdventureHistory[finalBattleStartIndex - 1].StageNumber == finalStage)
            {
                finalBattleStartIndex--;
            }

            // Jump to the last N rounds of the final battle (clamped to the start of that final battle)
            int targetIndex = Math.Max(finalBattleStartIndex, AdventureHistory.Count - FastForwardRemainingRounds);

            if (targetIndex > playbackIndex)
            {
                playbackIndex = targetIndex;
                playedBattleIndex = Math.Max(0, battleResults.Count - 1);
                lastPlayedStage = -1; // Force stage/background & enemy sprite refresh
                turnTimer = SecondsPerTurn;

                if (LogPlaybackToConsole)
                {
                    Debug.Log($"[BattleManager] Fast-forwarding to final battle (Stage {finalStage}, Round index {playbackIndex}/{AdventureHistory.Count - 1})!");
                }
            }
        }

        /// <summary>
        /// Dry-run simulation for the Prep-phase Utility AI.
        /// Runs the exact same deterministic adventure math without mutating the real PlayerBattler
        /// or triggering live playback.
        /// </summary>
        [ContextMenu("Test Simulate (Utility AI Dry Run)")]
        public AdventureSummary SimulateAdventure()
        {
            if (Player == null)
            {
                Debug.LogError("[BattleManager] No PlayerBattler assigned for simulation!");
                return default;
            }

            PlayerBattler.PlayerSnapshot snapshot = Player.CreateSnapshot();
            AdventureSummary forecast = RunAdventureSimulation(recordHistory: false);
            Player.RestoreFromSnapshot(snapshot);

            if (LogPlaybackToConsole)
            {
                Debug.Log($"[BattleManager] Utility AI Forecast -> StagesCleared: {forecast.StagesCleared}/{StagesPerAdventure}, " +
                          $"ClearedAll: {forecast.ClearedAllStages}, RemainingHP: {forecast.FinalPlayerHealth:F1}/{forecast.FinalPlayerMaxHealth:F1}, " +
                          $"PotionsUsed: {forecast.TotalPotionsUsed}, Gold: {forecast.TotalGoldEarned}");
            }

            return forecast;
        }


        private AdventureSummary RunAdventureSimulation(bool recordHistory)
        {
            EnsureEnemyInstance();

            int stagesCleared = 0;
            int highestReachedThisRun = 0;
            int totalBattles = 0;
            double totalXP = 0;
            int totalGold = 0;
            int totalPotions = 0;

            for (int stage = 1; stage <= StagesPerAdventure; stage++)
            {
                highestReachedThisRun = stage;
                totalBattles++;

                EnemyData data = PickEnemyDataForStage(stage);
                double multiplier = EvaluateDifficultyMultiplier(stage);
                CurrentEnemy.InitializeForStage(data, stage, multiplier);

                Battle battle = new Battle(Player, CurrentEnemy, stage);
                Battle.BattleResult result = battle.RunToCompletion();

                totalPotions += result.PotionsUsed;

                if (recordHistory)
                {
                    battleResults.Add(result);
                    AdventureHistory.AddRange(result.Rounds);
                }

                if (result.PlayerWon)
                {
                    stagesCleared++;
                    totalXP += result.XPEarned;
                    totalGold += result.GoldEarned;
                    Player.AddXP(result.XPEarned);
                    Player.AddGold(result.GoldEarned);
                }
                else
                {
                    break;
                }
            }

            return new AdventureSummary
            {
                ClearedAllStages = stagesCleared >= StagesPerAdventure,
                StagesCleared = stagesCleared,
                HighestStageReached = highestReachedThisRun,
                TotalBattles = totalBattles,
                TotalXPEarned = totalXP,
                TotalGoldEarned = totalGold,
                TotalPotionsUsed = totalPotions,
                FinalPlayerHealth = Player.CurrentHealth,
                FinalPlayerMaxHealth = Player.CurrentMaxHealth
            };
        }

        private void PlayNextRecordedRound()
        {
            if (playbackIndex >= AdventureHistory.Count)
            {
                FinishPlayback();
                return;
            }

            Battle.BattleRound round = AdventureHistory[playbackIndex];
            playbackIndex++;

            // Notify stage & enemy visual swap when entering a new battle
            if (round.StageNumber != lastPlayedStage)
            {
                lastPlayedStage = round.StageNumber;
                OnStageStarted?.Invoke(round.StageNumber);
                OnEnemyVisualChanged?.Invoke(round.EnemyName, round.EnemyIcon);

                if (LogPlaybackToConsole)
                {
                    Debug.Log($"=== Stage {round.StageNumber}: {round.EnemyName} appears! ===");
                }
            }

            // Fire round event for sprite animations (potions, physical slash, element spell)
            OnRoundPlayed?.Invoke(round);

            if (LogPlaybackToConsole)
            {
                LogRound(round);
            }

            if (round.EndBattle)
            {
                if (playedBattleIndex < battleResults.Count)
                {
                    OnBattleFinished?.Invoke(battleResults[playedBattleIndex]);
                    playedBattleIndex++;
                }

                if (LogPlaybackToConsole)
                {
                    // TODO: Animate round actions
                    string outcome = round.PlayerWon ? $"Player defeated {round.EnemyName}!" : $"Player was defeated by {round.EnemyName}!";
                    Debug.Log($"--- Stage {round.StageNumber} Complete: {outcome} ---");
                }
            }

            if (playbackIndex >= AdventureHistory.Count)
            {
                FinishPlayback();
            }
        }

        private void FinishPlayback()
        {
            isPlayingBack = false;
            CurrentPhase = GamePhase.ReturningToPrep;

            if (LogPlaybackToConsole)
            {
                Debug.Log($"[BattleManager] Adventure Ended! Cleared {lastAdventureSummary.StagesCleared}/{StagesPerAdventure} stages. " +
                          $"Earned {lastAdventureSummary.TotalXPFormatted()} XP, {lastAdventureSummary.TotalGoldEarned} Gold. Returning to Prep.");
            }

            OnAdventureEnded?.Invoke(lastAdventureSummary);
        }

        private void EnsureEnemyInstance()
        {
            if (CurrentEnemy == null)
            {
                GameObject enemyObj = new GameObject("RuntimeEnemy");
                enemyObj.transform.SetParent(transform);
                CurrentEnemy = enemyObj.AddComponent<Enemy>();
            }
        }

        private EnemyData PickEnemyDataForStage(int stage)
        {
            if (EnemySos == null || EnemySos.Length == 0) return null;

            List<EnemyData> eligible = new List<EnemyData>();
            foreach (EnemyData data in EnemySos)
            {
                if (data != null && data.MinStage <= stage)
                {
                    eligible.Add(data);
                }
            }

            if (eligible.Count == 0) return EnemySos[0];

            // Deterministic pick based on stage number
            return eligible[(stage - 1) % eligible.Count];
        }

        private double EvaluateDifficultyMultiplier(int stage)
        {
            if (DifficultyCurve != null && DifficultyCurve.length > 0)
            {
                return Math.Max(0.1, DifficultyCurve.Evaluate(stage));
            }

            // Fallback curve if no AnimationCurve
            return Math.Pow(stage, 1.2);
        }

        private void LogRound(Battle.BattleRound round)
        {
            if (round.PlayerPotionAction.Type == ActionType.HealthPotion)
            {
                Debug.Log($"  [Turn {round.TurnNumber}] Player drinks Health Potion (+{round.PlayerPotionAction.Amount:F1} HP -> {round.PlayerPotionAction.ActorHealthAfter:F1}/{round.PlayerPotionAction.ActorMaxHealth:F1})");
            }
            else if (round.PlayerPotionAction.Type == ActionType.ManaPotion)
            {
                Debug.Log($"  [Turn {round.TurnNumber}] Player drinks Mana Potion (+{round.PlayerPotionAction.Amount:F1} MP -> {round.PlayerPotionAction.ActorManaAfter:F1}/{round.PlayerPotionAction.ActorMaxMana:F1})");
            }

            if (round.PlayerAction.Type != ActionType.None)
            {
                string attackDesc = round.PlayerAction.HasSpell
                    ? $"casts {round.PlayerAction.SpellUsed}"
                    : "strikes physically";
                Debug.Log($"  [Turn {round.TurnNumber}] Player {attackDesc} for {round.PlayerAction.Amount:F1} dmg! ({round.EnemyName} HP: {round.PlayerAction.TargetHealthAfter:F1}/{round.PlayerAction.TargetMaxHealth:F1})");
            }

            if (round.EnemyAction.Type != ActionType.None)
            {
                string attackDesc = round.EnemyAction.HasSpell
                    ? $"casts {round.EnemyAction.SpellUsed}"
                    : "strikes physically";
                Debug.Log($"  [Turn {round.TurnNumber}] {round.EnemyName} {attackDesc} for {round.EnemyAction.Amount:F1} dmg! (Player HP: {round.EnemyAction.TargetHealthAfter:F1}/{round.EnemyAction.TargetMaxHealth:F1})");
            }
        }
    }

    internal static class AdventureSummaryExtensions
    {
        public static string TotalXPFormatted(this AdventureSummary summary) => summary.TotalXPEarned.ToString("F1");
    }
}