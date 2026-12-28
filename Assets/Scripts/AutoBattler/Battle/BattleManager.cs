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
        public int FinalArmorHealthPercent;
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
        private int StagesPerAdventure = 50;
        [SerializeField, Min(1)]
        [Tooltip("How many of the most recently unlocked enemy tiers can randomly appear on a stage.")]
        private int MaxRecentEnemyTiers = 4;
        [SerializeField]
        [Tooltip("Maps stage progress to scaling. Supports both 0..1 Ease-In presets and 1..50 stage curves.")]
        private AnimationCurve DifficultyCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField]
        [Tooltip("Max scale multiplier at the final stage when DifficultyCurve is a 0..1 normalized preset.")]
        private double MaxNormalizedCurveMultiplier = 3.5;
        [SerializeField]
        private float SecondsPerTurn = 0.75f;
        [SerializeField, Min(1)]
        private int FastForwardRemainingRounds = 2;

        [Header("Testing")]
        [SerializeField]
        private bool AutoStartOnPlay = false;
        [SerializeField]
        private bool LogPlaybackToConsole = true;
        [SerializeField]
        [Tooltip("When checked, uses CurrentExpeditionSeed from the Inspector for repeatable testing/balancing. When unchecked, rolls a random seed at startup and after each expedition.")]
        private bool UseCustomSeed = true;
        [SerializeField]
        private int CurrentExpeditionSeed = 1;

        [Header("Runtime State")]
        [SerializeField]
        private GamePhase CurrentPhase = GamePhase.Preperation;
        [SerializeField]
        private List<Battle.BattleRound> AdventureHistory = new List<Battle.BattleRound>();

        private readonly List<Battle.BattleResult> battleResults = new List<Battle.BattleResult>();
        private AdventureSummary lastAdventureSummary;

        private int HighestStageReached = 0;
        private int adventureNumber = 0;
        private int playbackIndex = 0;
        private int lastPlayedStage = -1;
        private int playedBattleIndex = 0;
        private bool isPlayingBack = false;
        private bool isPaused = false;
        private float turnTimer = 0f;

        public PlayerBattler CurrentPlayer => Player;
        public GamePhase Phase => CurrentPhase;
        public bool IsPlayingBack => isPlayingBack;
        public bool IsPaused => isPaused;
        public int AdventureNumber => adventureNumber;
        public int ExpeditionSeed => CurrentExpeditionSeed;
        public int MaxStages => StagesPerAdventure;

        // Read-only view of the adventure settings
        public IReadOnlyList<EnemyData> EnemyPool => EnemySos;
        public int RecentEnemyTierWindow => MaxRecentEnemyTiers;
        public AnimationCurve DifficultyScaling => DifficultyCurve;
        public double NormalizedCurveMaxMultiplier => MaxNormalizedCurveMultiplier;
        public bool StartsAdventureOnPlay => AutoStartOnPlay;

        // Lets the loop start adventures and give the manager its hero
        public void AssignPlayer(PlayerBattler player) { Player = player; }
        public void DisableAutoStartOnPlay() { AutoStartOnPlay = false; }
        public float TurnDuration => SecondsPerTurn;
        public AdventureSummary LastAdventureSummary => lastAdventureSummary;

        // Events for UI, Sprite Animations, and Teammates' Phase Managers
        public event Action<double, double, double, double> OnAdventurePlaybackStarted;
        public event Action<int> OnStageStarted;
        public event Action<string, Sprite> OnEnemyVisualChanged;
        public event Action<Battle.BattleRound> OnRoundPlayed;
        public event Action<Battle.BattleResult> OnBattleFinished;
        public event Action<AdventureSummary> OnAdventureEnded;
        public event Action<bool> OnPauseChanged;

        void Awake()
        {
            if (!UseCustomSeed)
            {
                RollRandomSeed();
            }
        }

        void Start()
        {
            if (AutoStartOnPlay)
            {
                StartAdventure();
            }
        }

        void Update()
        {
            if (!isPlayingBack || isPaused) return;

            turnTimer += Time.deltaTime;
            if (turnTimer >= SecondsPerTurn)
            {
                turnTimer = 0f;
                PlayNextRecordedRound();
            }
        }

        public void TogglePause()
        {
            SetPaused(!isPaused);
        }

        public void SetPaused(bool paused)
        {
            if (isPaused == paused) return;
            isPaused = paused;
            OnPauseChanged?.Invoke(isPaused);

            if (LogPlaybackToConsole)
            {
                Debug.Log(isPaused ? "[BattleManager] Playback paused." : "[BattleManager] Playback resumed.");
            }
        }

        // Adventure Flow (Pre-Compute + Playback)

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

            adventureNumber++;
            SetPaused(false);
            CurrentPhase = GamePhase.Adventuring;
            AdventureHistory.Clear();
            battleResults.Clear();

            // Capture starting vitals before simulation mutates Player so UI bars start accurately
            double startHP = Player.CurrentHealth;
            double startMaxHP = Player.CurrentMaxHealth;
            double startMP = Player.CurrentMana;
            double startMaxMP = Player.CurrentMaxMana;
            int startArmor = Player.CurrentArmorIntegrity;

            // Pre-compute the entire adventure immediately
            lastAdventureSummary = RunAdventureSimulation(recordHistory: true);

            if (lastAdventureSummary.HighestStageReached > HighestStageReached)
            {
                HighestStageReached = lastAdventureSummary.HighestStageReached;
            }

            if (LogPlaybackToConsole)
            {
                Debug.Log($"[BattleManager] Adventure #{adventureNumber} (Seed: {CurrentExpeditionSeed}) pre-computed: {battleResults.Count} battle(s), " +
                          $"{AdventureHistory.Count} total round(s). Cleared all: {lastAdventureSummary.ClearedAllStages}, " +
                          $"Armor: {startArmor}% -> {lastAdventureSummary.FinalArmorHealthPercent}%");
            }

            // Start playing back the recorded history from round 0
            playbackIndex = 0;
            lastPlayedStage = -1;
            playedBattleIndex = 0;
            turnTimer = SecondsPerTurn; // Play first round immediately on next frame
            isPlayingBack = AdventureHistory.Count > 0;

            OnAdventurePlaybackStarted?.Invoke(startHP, startMaxHP, startMP, startMaxMP);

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
            if (!isPlayingBack || isPaused || AdventureHistory.Count == 0) return;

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

                EnemyData data = PickEnemyDataForStage(stage, CurrentExpeditionSeed);
                double multiplier = EvaluateDifficultyMultiplier(stage, data);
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

            // Calculate armor degradation deterministically (seeded per expedition + stages cleared)
            float progress = Mathf.Clamp01((float)stagesCleared / StagesPerAdventure);
            float baseIntegrity = Mathf.Lerp(70.0f, 5.0f, progress);
            System.Random armorRng = new System.Random(CurrentExpeditionSeed * 48271 + stagesCleared * 97);
            float jitter = (float)(armorRng.NextDouble() * 14.0 - 7.0);
            int rolledArmor = Mathf.RoundToInt(Mathf.Clamp(baseIntegrity + jitter, 5.0f, 70.0f));
            int finalArmorPercent = Math.Min(Player.CurrentArmorIntegrity, rolledArmor);
            Player.SetArmorIntegrity(finalArmorPercent);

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
                FinalPlayerMaxHealth = Player.CurrentMaxHealth,
                FinalArmorHealthPercent = finalArmorPercent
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
            SetPaused(false);
            CurrentPhase = GamePhase.ReturningToPrep;
            AdvanceExpeditionSeed(); // Roll a fresh enemy mix for the next expedition

            if (LogPlaybackToConsole)
            {
                Debug.Log($"[BattleManager] Adventure Ended! Cleared {lastAdventureSummary.StagesCleared}/{StagesPerAdventure} stages. " +
                          $"Earned {lastAdventureSummary.TotalXPFormatted()} XP, {lastAdventureSummary.TotalGoldEarned} Gold. Returning to Prep.");
            }

            OnAdventureEnded?.Invoke(lastAdventureSummary);
        }

        private void AdvanceExpeditionSeed()
        {
            if (UseCustomSeed)
            {
                CurrentExpeditionSeed++;
            }
            else
            {
                RollRandomSeed();
            }
        }

        private void RollRandomSeed()
        {
            CurrentExpeditionSeed = Guid.NewGuid().GetHashCode();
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

        private EnemyData PickEnemyDataForStage(int stage, int seed)
        {
            if (EnemySos == null || EnemySos.Length == 0)
            {
                EnemySos = Resources.LoadAll<EnemyData>("AutoBattler/SOs/Enemies");
                if (EnemySos == null || EnemySos.Length == 0) return null;
            }

            List<EnemyData> eligible = new List<EnemyData>();
            List<EnemyData> debutEnemies = new List<EnemyData>();

            foreach (EnemyData data in EnemySos)
            {
                if (data == null || data.MinStage > stage) continue;

                eligible.Add(data);
                if (data.MinStage == stage)
                {
                    debutEnemies.Add(data);
                }
            }

            if (eligible.Count == 0) return EnemySos[0];

            // Seeded RNG per expedition + stage so SimulateAdventure() and StartAdventure() stay deterministic
            System.Random rng = new System.Random(seed * 31337 + stage * 7919);

            // Showcase newly unlocked enemies on their exact MinStage (guarantees Blue Slime on Stage 1!)
            if (debutEnemies.Count > 0)
            {
                return debutEnemies[rng.Next(debutEnemies.Count)];
            }

            // Sort by MinStage ascending and pick randomly from the most recent unlocked tiers
            eligible.Sort((a, b) => a.MinStage.CompareTo(b.MinStage));
            int windowStart = Math.Max(0, eligible.Count - MaxRecentEnemyTiers);
            int pickedIndex = rng.Next(windowStart, eligible.Count);
            return eligible[pickedIndex];
        }

        private double EvaluateDifficultyMultiplier(int stage, EnemyData data)
        {
            // When an enemy appears at its own MinStage, use its exact SO stats (1.0x)
            if (data != null && stage <= data.MinStage)
            {
                return 1.0;
            }

            double stageCurve = EvaluateRawCurve(stage);
            if (data == null)
            {
                return stageCurve;
            }

            // Scale earlier enemies smoothly up from their MinStage to the current stage
            double minStageCurve = Math.Max(0.1, EvaluateRawCurve(data.MinStage));
            return Math.Max(1.0, stageCurve / minStageCurve);
        }

        private double EvaluateRawCurve(int stage)
        {
            if (DifficultyCurve != null && DifficultyCurve.length > 0)
            {
                float maxKeyTime = DifficultyCurve.keys[DifficultyCurve.length - 1].time;

                // Handle Unity's built-in 0..1 Ease-In / Ease-In-Out presets cleanly across Stages 1..StagesPerAdventure
                if (maxKeyTime <= 1.01f)
                {
                    float denom = Math.Max(1, StagesPerAdventure - 1);
                    float normalizedStage = Mathf.Clamp01((stage - 1) / denom);
                    float curveValue = Mathf.Clamp01(DifficultyCurve.Evaluate(normalizedStage));
                    return 1.0 + curveValue * (MaxNormalizedCurveMultiplier - 1.0);
                }

                return Math.Max(0.1, DifficultyCurve.Evaluate(stage));
            }

            // Fallback curve if no AnimationCurve keys exist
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