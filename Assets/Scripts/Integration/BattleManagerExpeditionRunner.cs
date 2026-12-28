using System;
using UnityEngine;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// Runs an expedition with the teammate's BattleManager, INCLUDING its animated playback (BattleUI):
    ///   1. gives the fighter the potions of the hero's bag and refills mana,
    ///   2. calls BattleManager.StartAdventure() (it pre-simulates the whole adventure on the real hero, then plays it back),
    ///   3. waits for OnAdventureEnded and turns the BattleManager's summary into an ExpeditionResult for the loop.
    /// The BattleManager has ALREADY applied HP, XP, potions and armor wear to the hero when playback starts,
    /// so the result is flagged stateAlreadyApplied and the loop only adds what the combat code doesn't know about
    /// (gold in the loop's wallet, energy, the "beaten, not dead" rule).
    /// The forecast made just before the run is compared with the real outcome; a mismatch is logged as drift.
    /// </summary>
    public class BattleManagerExpeditionRunner : MonoBehaviour, IExpeditionRunner, IAdventureLengthProvider
    {
        private IPotionSupply potions;
        private IRewardScaler resources;
        private IHeroStatsLink statsLink;
        private ICombatForecast combat;
        private IHeroFighter adventurer;
        [SerializeField] private AutoBattler.BattleManager battleManager;
        [SerializeField] private AutoBattler.PlayerBattler player;

        public bool IsRunning { get; private set; }
        public int StagesPerAdventure => battleManager != null ? battleManager.MaxStages : 0;
        public string LastDriftMessage { get; private set; } = "";

        private Action<ExpeditionResult> pendingCallback;
        private AutoBattler.PlayerBattler.PlayerSnapshot before;
        private int forecastStagesCleared = -1;
        private int seedUsed;

        private void Awake()
        {
            if (battleManager == null) battleManager = FindAnyObjectByType<AutoBattler.BattleManager>();
            if (player == null) player = FindAnyObjectByType<AutoBattler.PlayerBattler>();
            if (adventurer == null) adventurer = DungeonHousehold.Loop.SceneServices.Find<IHeroFighter>();
            if (combat == null) combat = DungeonHousehold.Loop.SceneServices.Find<ICombatForecast>();
            if (statsLink == null) statsLink = DungeonHousehold.Loop.SceneServices.Find<IHeroStatsLink>();
            if (resources == null) resources = DungeonHousehold.Loop.SceneServices.Find<IRewardScaler>();
            if (potions == null) potions = DungeonHousehold.Loop.SceneServices.Find<IPotionSupply>();
            EnsureBattleManagerHasHero();
            DisableBattleManagerAutoStart();
        }

        /// <summary>
        /// 'Auto Start On Play' would launch an adventure by itself on Play and fight the loop for control of the hero.
        /// Awake runs before the BattleManager's Start, so switching it off here is in time.
        /// </summary>
        private void DisableBattleManagerAutoStart()
        {
            if (battleManager == null) return;

            if (!battleManager.StartsAdventureOnPlay) return;

            battleManager.DisableAutoStartOnPlay();
            Debug.LogWarning("[BattleManagerExpeditionRunner] BattleManager 'Auto Start On Play' was ON: switched it off for this session " +
                             "(the loop starts the adventures itself). Untick it in the Inspector to silence this.", this);
        }

        /// <summary>Jumps the playback to the final battle (what a 'skip' button should do).</summary>
        public void FastForward()
        {
            if (IsRunning && battleManager != null) battleManager.FastForwardToFinalBattle();
        }

        private void OnDestroy()
        {
            if (battleManager != null) battleManager.OnAdventureEnded -= HandleAdventureEnded;
        }

        /// <summary>The scene's BattleManager has no hero assigned by default: give it ours so StartAdventure() works.</summary>
        private void EnsureBattleManagerHasHero()
        {
            if (battleManager == null || player == null || battleManager.CurrentPlayer != null) return;

            battleManager.AssignPlayer(player);
            Debug.LogWarning("[BattleManagerExpeditionRunner] BattleManager.Player was empty - assigned the hero automatically (set it in the Inspector to silence this).", this);
        }

        public bool TryBegin(ExpeditionRequest request, Action<ExpeditionResult> onFinished, out string failReason)
        {
            failReason = null;
            if (battleManager == null || player == null) { failReason = "BattleManager or hero missing."; return false; }
            if (IsRunning) { failReason = "An adventure is already running."; return false; }

            EnsureBattleManagerHasHero();
            if (battleManager.CurrentPlayer == null) { failReason = "BattleManager has no hero assigned."; return false; }

            // The hero must be alive: the BattleManager would otherwise 'rest at base' and fully heal it for free.
            if (adventurer != null) adventurer.EnsureAlive();

            if (statsLink != null) statsLink.Flush();

            AutoBattler.PlayerBattler.PlayerSnapshot start = player.CreateSnapshot();
            if (potions != null) start.HealthPotions = potions.HealthPotions;
            player.RestoreFromSnapshot(start);
            before = player.CreateSnapshot();
            player.ChangeMana(player.CurrentMaxMana);

            seedUsed = battleManager.ExpeditionSeed;
            forecastStagesCleared = combat != null ? combat.ForecastStagesCleared(player.CreateSnapshot(), seedUsed) : -1;

            pendingCallback = onFinished;
            IsRunning = true;
            battleManager.OnAdventureEnded += HandleAdventureEnded;

            // From here the BattleManager owns the fighter: the stats must not be pushed over the running fight.
            if (statsLink != null) statsLink.LockForExpedition();

            battleManager.StartAdventure();
            return true;
        }

        public void Abort()
        {
            if (!IsRunning) return;
            Finish(battleManager.LastAdventureSummary);
        }

        private void HandleAdventureEnded(AutoBattler.AdventureSummary summary)
        {
            if (!IsRunning) return;
            Finish(summary);
        }

        private void Finish(AutoBattler.AdventureSummary summary)
        {
            battleManager.OnAdventureEnded -= HandleAdventureEnded;
            IsRunning = false;

            AutoBattler.PlayerBattler.PlayerSnapshot after = player.CreateSnapshot();

            int usedHealth = Math.Max(0, before.HealthPotions - after.HealthPotions);
            int usedMana = Math.Max(0, before.ManaPotions - after.ManaPotions);

            double xpPaid = resources != null ? resources.ScaleXp(summary.TotalXPEarned) : summary.TotalXPEarned;
            int goldPaid = resources != null ? resources.ScaleGold(summary.TotalGoldEarned) : summary.TotalGoldEarned;

            if (statsLink != null) statsLink.PullAfterExpedition(xpPaid);

            double startFraction = before.MaxHealth > 0.0 ? before.Health / before.MaxHealth : 1.0;
            double endFraction = after.MaxHealth > 0.0 ? after.Health / after.MaxHealth : 0.0;

            var result = new ExpeditionResult
            {
                stagesCleared = summary.StagesCleared,
                roomsCleared = summary.StagesCleared,
                highestStageReached = summary.HighestStageReached,
                survived = summary.ClearedAllStages,
                goldEarned = goldPaid,
                xpEarned = xpPaid,
                lootItemCount = 0,
                healthLost = Mathf.Clamp01((float)(startFraction - endFraction)),
                durabilityLost = Mathf.Clamp01((before.ArmorIntegrity - after.ArmorIntegrity) / 100f),
                energyConsumed = combat != null ? combat.EnergyPerRun : 0f,
                healthPotionsConsumed = usedHealth,
                manaPotionsConsumed = usedMana,
                stateAlreadyApplied = true,
                combatLog = summary.ClearedAllStages
                    ? $"<color=green>DUNGEON CLEARED!</color> {summary.StagesCleared}/{StagesPerAdventure} stages, +{goldPaid} gold, +{xpPaid:F1} XP."
                    : $"<color=orange>Retreated after clearing {summary.StagesCleared}/{StagesPerAdventure} stages.</color> +{goldPaid} gold, +{xpPaid:F1} XP."
            };

            CheckDrift(summary);

            Action<ExpeditionResult> callback = pendingCallback;
            pendingCallback = null;
            callback?.Invoke(result);
        }

        private void CheckDrift(AutoBattler.AdventureSummary summary)
        {
            if (forecastStagesCleared < 0) return;

            if (forecastStagesCleared == summary.StagesCleared)
            {
                LastDriftMessage = $"Forecast matched reality ({summary.StagesCleared} stages).";
                return;
            }

            LastDriftMessage = $"Forecast said {forecastStagesCleared} stage(s) but the BattleManager cleared {summary.StagesCleared} (seed {seedUsed}).";
            Debug.LogWarning("[BattleManagerExpeditionRunner] DRIFT: " + LastDriftMessage +
                             " The advisor's combat mirror differs from the BattleManager - update BattleManagerMirror.cs (enemy selection / scaling).", this);
        }
    }
}
