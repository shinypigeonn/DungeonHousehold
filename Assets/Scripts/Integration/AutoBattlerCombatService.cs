using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// Runs a dungeon tier with the REAL combat code (AutoBattler.Battle / Enemy / PlayerBattler)
    /// and answers the advisor's "what are my odds?" question with the same code.
    ///
    ///  * One tier = 'stagesPerTier' consecutive battles; tier t uses stages (t-1)*N+1 ... t*N, so higher tiers meet
    ///    the stronger enemies of the BattleManager's difficulty curve.
    ///  * Fights are simulated on a hidden COPY of the hero ("ghost"), so the real hero is never touched.
    ///    The outcome is returned as an ExpeditionResult and applied by AutoBattlerAdventurerAdapter.
    ///  * Their combat is fully deterministic, so a plain win/lose would make the advisor's utility curves jump.
    ///    The estimate is therefore a CONFIDENCE: it re-runs the tier with a handicapped hero (90%, 80%, 70%, 60% strength)
    ///    and rewards comfortable margins. A tier that is lost scores below 0.45, one that is barely won ~0.55, a safe win up to 1.
    ///  * Prep supplies (rations) are modelled as potions lent to the hero for that run.
    ///  * Worn gear (low durability) weakens the hero's base attack/defense for the fight, down to -30%.
    /// </summary>
    public class AutoBattlerCombatService : MonoBehaviour, IDungeonCombatService, ICombatOddsEstimator
    {
        [Header("Hero (state is copied from here)")]
        [SerializeField] private AutoBattler.PlayerBattler player;

        [Header("Enemies (use the same EnemyData assets as the BattleManager)")]
        [SerializeField] private AutoBattler.EnemyData[] enemies;

        [Header("Tier -> stage mapping")]
        [SerializeField, Min(1)] private int stagesPerTier = 3;
        [Tooltip("Enemy strength multiplier by stage number (same default as the BattleManager).")]
        [SerializeField] private AnimationCurve difficultyCurve = AnimationCurve.Linear(1f, 1f, 10f, 3f);

        [Header("Rations (prep supplies) = potions lent to the hero for one run")]
        [SerializeField, Min(0)] private int rationHealthPotions = 3;
        [SerializeField, Min(0)] private int rationManaPotions = 1;

        public AutoBattler.PlayerBattler Player => player;
        public int EnemyDataCount => enemies == null ? 0 : enemies.Length;

        /// <summary>Raised with every battle (and all of its rounds) of the last executed expedition, for playback UIs.</summary>
        public event Action<IReadOnlyList<AutoBattler.Battle.BattleResult>> OnExpeditionSimulated;
        public IReadOnlyList<AutoBattler.Battle.BattleResult> LastBattleResults { get; private set; } = new List<AutoBattler.Battle.BattleResult>();

        private static readonly float[] MarginSteps = { 0.9f, 0.8f, 0.7f, 0.6f };
        private const int MaxCacheEntries = 256;

        private GameObject ghostRoot;
        private AutoBattler.PlayerBattler ghostPlayer;
        private AutoBattler.Enemy ghostEnemy;
        private readonly Dictionary<string, float> estimateCache = new Dictionary<string, float>();

        private struct SimOutcome
        {
            public int roomsCleared;
            public bool cleared;
            public double xp;
            public int gold;
            public double endHealth;
            public int healthPotionsUsed;
            public int manaPotionsUsed;
            public double lastEnemyHpFraction;
            public List<AutoBattler.Battle.BattleResult> battles;
        }

        private void Awake()
        {
            if (player == null) player = FindAnyObjectByType<AutoBattler.PlayerBattler>();
        }

        private void OnDestroy()
        {
            if (ghostRoot != null) Destroy(ghostRoot);
        }

        private bool EnsureReady()
        {
            if (player == null)
            {
                Debug.LogError("[AutoBattlerCombatService] No PlayerBattler assigned!", this);
                return false;
            }

            if (ghostPlayer == null || ghostEnemy == null)
            {
                ghostRoot = new GameObject("AutoBattlerCombatService_Ghosts") { hideFlags = HideFlags.HideAndDontSave };
                ghostPlayer = ghostRoot.AddComponent<AutoBattler.PlayerBattler>();
                ghostEnemy = ghostRoot.AddComponent<AutoBattler.Enemy>();
            }
            return true;
        }

        // ------------------------------------------------------------------ ICombatOddsEstimator

        public float EstimateWinProbability(in AdventurerSnapshot adventurer, in DungeonTierInfo tier, float prepQuality)
        {
            if (!EnsureReady()) return 0f;

            AutoBattler.PlayerBattler.PlayerSnapshot start = BuildStart(adventurer, prepQuality, out _, out _);
            string key = MakeKey(tier.tierIndex, start);
            if (estimateCache.TryGetValue(key, out float cached)) return cached;

            SimOutcome baseline = Simulate(start, tier.tierIndex, 1f, false);
            float confidence;

            if (baseline.cleared)
            {
                // Comfortable margin = still wins when the hero is weaker.
                float smallestWinningFactor = 1f;
                for (int i = 0; i < MarginSteps.Length; i++)
                {
                    if (Simulate(start, tier.tierIndex, MarginSteps[i], false).cleared) smallestWinningFactor = MarginSteps[i];
                    else break;
                }

                float margin = 1f / smallestWinningFactor;
                float maxMargin = 1f / MarginSteps[MarginSteps.Length - 1];
                confidence = 0.55f + 0.45f * Mathf.Clamp01((margin - 1f) / (maxMargin - 1f));
            }
            else
            {
                // Lost: how far did we get? (rooms cleared + damage dealt to the enemy that beat us)
                float partial = (baseline.roomsCleared + (1f - (float)baseline.lastEnemyHpFraction)) / stagesPerTier;
                confidence = 0.45f * Mathf.Clamp01(partial);
            }

            if (estimateCache.Count >= MaxCacheEntries) estimateCache.Clear();
            estimateCache[key] = confidence;
            return confidence;
        }

        // ------------------------------------------------------------------ IDungeonCombatService

        public ExpeditionResult ExecuteExpedition(ExpeditionRequest request)
        {
            var result = new ExpeditionResult();
            if (!EnsureReady())
            {
                result.combatLog = "[AutoBattlerCombatService] No PlayerBattler assigned - nothing happened.";
                return result;
            }

            float prep = Mathf.Clamp01(request.prepQualityNormalized);
            AutoBattler.PlayerBattler.PlayerSnapshot start = BuildStart(request.adventurerSnapshot, prep, out int loanedHealthPotions, out int loanedManaPotions);
            SimOutcome outcome = Simulate(start, request.tierIndex, 1f, true);

            double maxHealth = Math.Max(1.0, start.MaxHealth);
            float healthLost = Mathf.Clamp01((float)((start.Health - outcome.endHealth) / maxHealth));

            result.roomsCleared = outcome.roomsCleared;
            result.survived = outcome.cleared;
            result.goldEarned = outcome.gold;
            result.xpEarned = outcome.xp;
            result.lootItemCount = 0; // placeholder until the loot system exists
            result.healthLost = healthLost;
            result.healthPotionsConsumed = Math.Max(0, outcome.healthPotionsUsed - loanedHealthPotions);
            result.manaPotionsConsumed = Math.Max(0, outcome.manaPotionsUsed - loanedManaPotions);

            // Energy and gear wear are loop concepts the combat code doesn't model: same formulas as the mock.
            result.energyConsumed = Mathf.Lerp(0.45f, 0.20f, prep);
            float wear = 0.12f + (healthLost + (outcome.cleared ? 0f : 0.35f)) * 0.35f - prep * 0.06f;
            result.durabilityLost = Mathf.Clamp(wear, 0.05f, 0.40f);

            result.combatLog = BuildLog(request, outcome);

            LastBattleResults = outcome.battles;
            OnExpeditionSimulated?.Invoke(outcome.battles);
            return result;
        }

        // ------------------------------------------------------------------ simulation

        /// <summary>Hero state for a fight: the real hero's stats with the requested health, durability and rations applied.</summary>
        private AutoBattler.PlayerBattler.PlayerSnapshot BuildStart(in AdventurerSnapshot a, float prepQuality, out int loanedHealth, out int loanedMana)
        {
            AutoBattler.PlayerBattler.PlayerSnapshot s = player.CreateSnapshot();
            double maxHealth = Math.Max(1.0, s.MaxHealth);
            s.Health = Mathf.Clamp01(a.healthNormalized) * maxHealth;
            s.IsAlive = true;

            float wear = DurabilityPowerFactor(a.gearDurabilityNormalized);
            s.BaseAttack *= wear;
            s.BaseMagAttack *= wear;
            s.BaseDefense *= wear;
            s.BaseMagDefense *= wear;

            float prep = Mathf.Clamp01(prepQuality);
            loanedHealth = Mathf.RoundToInt(rationHealthPotions * prep);
            loanedMana = Mathf.RoundToInt(rationManaPotions * prep);
            s.HealthPotions += loanedHealth;
            s.ManaPotions += loanedMana;
            return s;
        }

        /// <summary>Worn gear (below 50% durability) weakens you, down to -30%. Keep in sync with the mock.</summary>
        private static float DurabilityPowerFactor(float durability)
            => Mathf.Lerp(0.7f, 1f, Mathf.Clamp01(durability / 0.5f));

        private SimOutcome Simulate(AutoBattler.PlayerBattler.PlayerSnapshot start, int tierIndex, float handicap, bool recordBattles)
        {
            if (!Mathf.Approximately(handicap, 1f))
            {
                start.MaxHealth *= handicap;
                start.Health *= handicap;
                start.BaseAttack *= handicap;
                start.BaseMagAttack *= handicap;
                start.BaseDefense *= handicap;
                start.BaseMagDefense *= handicap;
            }

            ghostPlayer.RestoreFromSnapshot(start);

            var outcome = new SimOutcome { lastEnemyHpFraction = 1.0, battles = recordBattles ? new List<AutoBattler.Battle.BattleResult>() : null };
            int firstStage = (tierIndex - 1) * stagesPerTier + 1;

            for (int room = 0; room < stagesPerTier; room++)
            {
                int stage = firstStage + room;
                ghostEnemy.InitializeForStage(PickEnemyData(stage), stage, Difficulty(stage));

                var battle = new AutoBattler.Battle(ghostPlayer, ghostEnemy, stage);
                AutoBattler.Battle.BattleResult result = battle.RunToCompletion();

                for (int r = 0; r < result.Rounds.Count; r++)
                {
                    AutoBattler.ActionType potion = result.Rounds[r].PlayerPotionAction.Type;
                    if (potion == AutoBattler.ActionType.HealthPotion) outcome.healthPotionsUsed++;
                    else if (potion == AutoBattler.ActionType.ManaPotion) outcome.manaPotionsUsed++;
                }

                if (recordBattles) outcome.battles.Add(result);

                if (result.PlayerWon)
                {
                    outcome.roomsCleared++;
                    outcome.xp += result.XPEarned;
                    outcome.gold += result.GoldEarned;
                }
                else
                {
                    if (result.Rounds.Count > 0)
                    {
                        AutoBattler.TurnAction last = result.Rounds[result.Rounds.Count - 1].PlayerAction;
                        if (last.TargetMaxHealth > 0.0) outcome.lastEnemyHpFraction = last.TargetHealthAfter / last.TargetMaxHealth;
                    }
                    break;
                }
            }

            outcome.cleared = outcome.roomsCleared >= stagesPerTier;
            outcome.endHealth = ghostPlayer.CurrentHealth;
            return outcome;
        }

        private AutoBattler.EnemyData PickEnemyData(int stage)
        {
            if (enemies == null || enemies.Length == 0) return null; // Enemy falls back to built-in defaults

            var eligible = new List<AutoBattler.EnemyData>();
            for (int i = 0; i < enemies.Length; i++)
            {
                if (enemies[i] != null && enemies[i].MinStage <= stage) eligible.Add(enemies[i]);
            }

            if (eligible.Count == 0) return enemies[0];
            return eligible[(stage - 1) % eligible.Count]; // same deterministic pick as BattleManager
        }

        private double Difficulty(int stage)
        {
            if (difficultyCurve != null && difficultyCurve.length > 0)
                return Math.Max(0.1, difficultyCurve.Evaluate(stage));
            return Math.Pow(stage, 1.2);
        }

        private static string MakeKey(int tierIndex, in AutoBattler.PlayerBattler.PlayerSnapshot s)
        {
            double gearAtk = 0, gearMag = 0, gearDef = 0, gearMdef = 0;
            if (s.EquippedGearCopy != null)
            {
                for (int i = 0; i < s.EquippedGearCopy.Length; i++)
                {
                    gearAtk += s.EquippedGearCopy[i].AttackBoost;
                    gearMag += s.EquippedGearCopy[i].MagAttackBoost;
                    gearDef += s.EquippedGearCopy[i].DefenseBoost;
                    gearMdef += s.EquippedGearCopy[i].MagDefenseBoost;
                }
            }

            return $"{tierIndex}|{s.Level}|{s.Health:R}|{s.MaxHealth:R}|{s.Mana:R}|{s.MaxMana:R}|{s.BaseAttack:R}|{s.BaseMagAttack:R}|{s.BaseDefense:R}|{s.BaseMagDefense:R}|{s.HealthPotions}|{s.ManaPotions}|{gearAtk:R}|{gearMag:R}|{gearDef:R}|{gearMdef:R}";
        }

        private string BuildLog(ExpeditionRequest request, SimOutcome outcome)
        {
            var log = new StringBuilder();
            string tierName = string.IsNullOrEmpty(request.tier.tierName) ? "Tier " + request.tierIndex : request.tier.tierName;
            log.AppendLine($"--- Embarking on {tierName} ({stagesPerTier} Rooms) ---");

            if (request.prepQualityNormalized > 0.05f)
                log.AppendLine($"[Rations lent {Mathf.RoundToInt(rationHealthPotions * request.prepQualityNormalized)} health potion(s) for this run]");

            foreach (AutoBattler.Battle.BattleResult b in outcome.battles)
            {
                string verdict = b.PlayerWon ? "<color=green>Defeated</color>" : "<color=red>Was defeated by</color>";
                log.AppendLine($"Stage {b.StageNumber}: {verdict} {b.EnemyName} in {b.TurnsTaken} turn(s) (damage taken {b.DamageTakenByPlayer:F1}, potions used {b.PotionsUsed})");
            }

            if (outcome.cleared)
                log.AppendLine($"<color=green>DUNGEON CLEARED! Looted {outcome.gold} Gold and {outcome.xp:F1} XP.</color>");
            else
                log.AppendLine($"<color=orange>EXPEDITION FAILED after {outcome.roomsCleared}/{stagesPerTier} rooms. Escaped with {outcome.gold} Gold and {outcome.xp:F1} XP.</color>");

            return log.ToString();
        }
    }
}
