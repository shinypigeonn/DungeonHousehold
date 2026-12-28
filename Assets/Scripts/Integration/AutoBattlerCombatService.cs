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
    /// <summary>What an adventure is expected to look like (shown by the doctor / usable by UIs).</summary>
    public struct AdventureForecast
    {
        public int stagesCleared;
        public int maxStages;
        public double xp;
        public int gold;
        public float endHealthFraction;
        public int potionsUsed;
    }

    /// <summary>
    /// The advisor's eyes on the combat system, built on the teammate's REAL combat code (Battle / Enemy / PlayerBattler).
    ///
    ///  * Forecasts (ICombatOddsEstimator): replays the adventure on a hidden COPY of the hero, stage by stage, exactly like
    ///    the BattleManager does (same enemy selection, same scaling, level-ups between stages). The real hero is never touched.
    ///    Their combat is deterministic, so the answer is turned into a CONFIDENCE: the run is repeated with a weaker hero
    ///    (90/80/70/60%) and comfortable margins score higher. Lost: below 0.45, barely won: 0.55, safe win: up to 1.0.
    ///  * Instant execution (IDungeonCombatService): the same simulation returned as an ExpeditionResult, used by the autopilot
    ///    and when no BattleManager playback is wanted. (With playback, BattleManagerExpeditionRunner drives the real BattleManager.)
    ///  * A "tier" is a milestone: clearing the tier's last stage. Tiers without bands mean "the whole ladder".
    ///  * The hero's prep for a run is its potions (PotionStock): PrepQuality 1 = it carries 'Potions Per Run' of them.
    /// </summary>
    public class AutoBattlerCombatService : MonoBehaviour, IDungeonCombatService, ICombatOddsEstimator, IAdventureLengthProvider, ICombatForecast
    {
        private IRewardScaler resources;
        private IHeroStatsLink statsLink;
        [Header("Combat system")]
        [SerializeField] private AutoBattler.PlayerBattler player;
        [Tooltip("Source of the combat settings (enemy list, difficulty curve, adventure length, seed).")]
        [SerializeField] private AutoBattler.BattleManager battleManager;

        [Header("Potions (the hero's prep for a run)")]
        [Tooltip("How many health potions a fully prepared hero carries (PrepQuality 1). The advisor buys potions until the hero has this many.")]
        [SerializeField, Min(0), UnityEngine.Serialization.FormerlySerializedAs("rationHealthPotions")] private int potionsPerRun = 3;

        public AutoBattler.PlayerBattler Player => player;
        [Header("Cost of a run")]
        [Tooltip("Energy an expedition costs the hero (0..1).")]
        [SerializeField, Range(0f, 1f)] private float energyPerRun = 0.30f;

        public int PotionsPerRun => potionsPerRun;
        /// <summary>Energy an expedition costs the hero (0..1).</summary>
        public float EnergyPerRun => energyPerRun;
        public int StagesPerAdventure => GetMirror().StagesPerAdventure;
        public string MirrorWarning => GetMirror().Warning;
        public int EnemyDataCount => GetMirror().Enemies == null ? 0 : GetMirror().Enemies.Length;

        /// <summary>Raised with every battle (and all of its rounds) of the last INSTANT expedition, for playback UIs.</summary>
        public event Action<IReadOnlyList<AutoBattler.Battle.BattleResult>> OnExpeditionSimulated;
        public IReadOnlyList<AutoBattler.Battle.BattleResult> LastBattleResults { get; private set; } = new List<AutoBattler.Battle.BattleResult>();

        private const int MaxCacheEntries = 256;
        private static readonly float[] MarginSteps = { 0.9f, 0.8f, 0.7f, 0.6f };

        private BattleManagerMirror mirror;
        private int mirrorStages = -1;
        private int instantAdventureCounter;
        private GameObject ghostRoot;
        private AutoBattler.PlayerBattler ghostPlayer;
        private AutoBattler.Enemy ghostEnemy;
        private readonly Dictionary<string, float> estimateCache = new Dictionary<string, float>();

        private struct SimOutcome
        {
            public int stagesCleared;
            public bool reachedTarget;
            public double xp;
            public int gold;
            public double endHealth;
            public double endMaxHealth;
            public int healthPotionsUsed;
            public int manaPotionsUsed;
            public double lastEnemyHpFraction;
            public List<AutoBattler.Battle.BattleResult> battles;
        }

        private void Awake()
        {
            if (player == null) player = FindAnyObjectByType<AutoBattler.PlayerBattler>();
            if (battleManager == null) battleManager = FindAnyObjectByType<AutoBattler.BattleManager>();
            if (statsLink == null) statsLink = DungeonHousehold.Loop.SceneServices.Find<IHeroStatsLink>();
            if (resources == null) resources = DungeonHousehold.Loop.SceneServices.Find<IRewardScaler>();
        }

        private void OnDestroy()
        {
            if (ghostRoot != null) Destroy(ghostRoot);
        }

        private BattleManagerMirror GetMirror()
        {
            int stages = battleManager != null ? battleManager.MaxStages : 0;
            if (mirror == null || stages != mirrorStages)
            {
                mirror = BattleManagerMirror.Read(battleManager);
                mirrorStages = stages;
                estimateCache.Clear();
                if (!string.IsNullOrEmpty(mirror.Warning)) Debug.LogWarning("[AutoBattlerCombatService] " + mirror.Warning, this);
            }
            return mirror;
        }

        private bool EnsureReady()
        {
            if (player == null)
            {
                Debug.LogError("[AutoBattlerCombatService] No PlayerBattler assigned!", this);
                return false;
            }

            if (statsLink != null) statsLink.Flush();

            if (ghostPlayer == null || ghostEnemy == null)
            {
                ghostRoot = new GameObject("AutoBattlerCombatService_Ghosts") { hideFlags = HideFlags.HideAndDontSave };
                ghostPlayer = ghostRoot.AddComponent<AutoBattler.PlayerBattler>();
                ghostEnemy = ghostRoot.AddComponent<AutoBattler.Enemy>();
            }
            return true;
        }

        /// <summary>The seed the NEXT adventure will use (the BattleManager advances it after every real adventure).</summary>
        private int CurrentSeed => (battleManager != null ? battleManager.ExpeditionSeed : 1) + instantAdventureCounter;

        public float EstimateWinProbability(in AdventurerSnapshot adventurer, in DungeonTierInfo tier, float prepQuality)
        {
            if (!EnsureReady()) return 0f;

            BattleManagerMirror m = GetMirror();
            int targetStages = tier.lastStage > 0 ? Math.Min(tier.lastStage, m.StagesPerAdventure) : m.StagesPerAdventure;
            int seed = CurrentSeed;

            AutoBattler.PlayerBattler.PlayerSnapshot start = BuildStart(adventurer, prepQuality);
            string key = MakeKey(targetStages, seed, start);
            if (estimateCache.TryGetValue(key, out float cached)) return cached;

            SimOutcome baseline = Simulate(start, targetStages, seed, 1f, false);
            float confidence;

            if (baseline.reachedTarget)
            {
                float smallestWinningFactor = 1f;
                for (int i = 0; i < MarginSteps.Length; i++)
                {
                    if (Simulate(start, targetStages, seed, MarginSteps[i], false).reachedTarget) smallestWinningFactor = MarginSteps[i];
                    else break;
                }

                float margin = 1f / smallestWinningFactor;
                float maxMargin = 1f / MarginSteps[MarginSteps.Length - 1];
                confidence = 0.55f + 0.45f * Mathf.Clamp01((margin - 1f) / (maxMargin - 1f));
            }
            else
            {
                float partial = (baseline.stagesCleared + (1f - (float)baseline.lastEnemyHpFraction)) / targetStages;
                confidence = 0.45f * Mathf.Clamp01(partial);
            }

            if (estimateCache.Count >= MaxCacheEntries) estimateCache.Clear();
            estimateCache[key] = confidence;
            return confidence;
        }

        /// <summary>What the next full adventure is expected to do with the hero as it is (carrying the potions its prep says).</summary>
        public AdventureForecast Forecast(in AdventurerSnapshot hero, float prepQuality)
        {
            if (!EnsureReady()) return default;

            AutoBattler.PlayerBattler.PlayerSnapshot start = BuildStart(hero, prepQuality);
            SimOutcome o = Simulate(start, GetMirror().StagesPerAdventure, CurrentSeed, 1f, false);

            return new AdventureForecast
            {
                stagesCleared = o.stagesCleared,
                maxStages = GetMirror().StagesPerAdventure,
                xp = o.xp,
                gold = o.gold,
                endHealthFraction = o.endMaxHealth > 0.0 ? (float)(o.endHealth / o.endMaxHealth) : 0f,
                potionsUsed = o.healthPotionsUsed + o.manaPotionsUsed
            };
        }

        /// <summary>Stages a full adventure would clear from an exact hero snapshot with an exact seed (used for drift checks).</summary>
        public int ForecastStagesCleared(AutoBattler.PlayerBattler.PlayerSnapshot start, int seed)
        {
            if (!EnsureReady()) return -1;
            return Simulate(start, GetMirror().StagesPerAdventure, seed, 1f, false).stagesCleared;
        }

        public ExpeditionResult ExecuteExpedition(ExpeditionRequest request)
        {
            var result = new ExpeditionResult();
            if (!EnsureReady())
            {
                result.combatLog = "[AutoBattlerCombatService] No PlayerBattler assigned - nothing happened.";
                return result;
            }

            BattleManagerMirror m = GetMirror();
            float prep = Mathf.Clamp01(request.prepQualityNormalized);
            AutoBattler.PlayerBattler.PlayerSnapshot start = BuildStart(request.adventurerSnapshot, prep);
            int seed = CurrentSeed;
            SimOutcome o = Simulate(start, m.StagesPerAdventure, seed, 1f, true);
            instantAdventureCounter++; // the BattleManager would advance its seed after a real adventure

            double startFraction = start.MaxHealth > 0.0 ? start.Health / start.MaxHealth : 1.0;
            double endFraction = o.endMaxHealth > 0.0 ? o.endHealth / o.endMaxHealth : 0.0;
            int armorAfter = m.ArmorAfter(start.ArmorIntegrity, o.stagesCleared, seed);

            result.stagesCleared = o.stagesCleared;
            result.roomsCleared = o.stagesCleared;
            result.highestStageReached = Math.Min(m.StagesPerAdventure, o.stagesCleared + (o.stagesCleared >= m.StagesPerAdventure ? 0 : 1));
            result.survived = o.stagesCleared >= m.StagesPerAdventure;
            result.goldEarned = o.gold;
            result.xpEarned = o.xp;
            result.lootItemCount = 0;
            result.healthLost = Mathf.Clamp01((float)(startFraction - endFraction));
            result.durabilityLost = Mathf.Clamp01((start.ArmorIntegrity - armorAfter) / 100f);
            result.energyConsumed = EnergyPerRun;
            result.healthPotionsConsumed = o.healthPotionsUsed;
            result.manaPotionsConsumed = o.manaPotionsUsed;
            result.stateAlreadyApplied = false;
            result.combatLog = BuildLog(o, m.StagesPerAdventure);

            LastBattleResults = o.battles;
            OnExpeditionSimulated?.Invoke(o.battles);
            return result;
        }

        /// <summary>Hero state for a fight: the real hero with the requested health and armor, carrying the potions its prep says.</summary>
        private AutoBattler.PlayerBattler.PlayerSnapshot BuildStart(in AdventurerSnapshot a, float prepQuality)
        {
            AutoBattler.PlayerBattler.PlayerSnapshot s = player.CreateSnapshot();
            double maxHealth = Math.Max(1.0, s.MaxHealth);
            s.Health = Mathf.Clamp01(a.healthNormalized) * maxHealth;
            s.IsAlive = true;
            s.Mana = s.MaxMana;
            s.ArmorIntegrity = Mathf.Clamp(Mathf.RoundToInt(a.gearDurabilityNormalized * 100f), 0, 100);

            s.HealthPotions = Mathf.RoundToInt(potionsPerRun * Mathf.Clamp01(prepQuality));
            return s;
        }

        private SimOutcome Simulate(AutoBattler.PlayerBattler.PlayerSnapshot start, int stagesToRun, int seed, float handicap, bool recordBattles)
        {
            BattleManagerMirror m = GetMirror();

            if (!Mathf.Approximately(handicap, 1f))
            {
                start.MaxHealth *= handicap;
                start.Health *= handicap;
                start.BaseAttack *= handicap;
                start.BaseMagAttack *= handicap;
                start.BaseDefense *= handicap;
                start.BaseMagDefense *= handicap;
            }

            ghostPlayer.PotionHeal = player.PotionHeal;
            ghostPlayer.RestoreFromSnapshot(start);

            var outcome = new SimOutcome { lastEnemyHpFraction = 1.0, battles = recordBattles ? new List<AutoBattler.Battle.BattleResult>() : null };

            for (int stage = 1; stage <= stagesToRun; stage++)
            {
                AutoBattler.EnemyData data = m.PickEnemy(stage, seed);
                ghostEnemy.InitializeForStage(data, stage, m.Multiplier(stage, data));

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
                    outcome.stagesCleared++;
                    outcome.xp += result.XPEarned;
                    outcome.gold += result.GoldEarned;
                    ghostPlayer.AddXP(result.XPEarned);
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

            if (resources != null)
            {
                outcome.xp = resources.ScaleXp(outcome.xp);
                outcome.gold = resources.ScaleGold(outcome.gold);
            }

            outcome.reachedTarget = outcome.stagesCleared >= stagesToRun;
            outcome.endHealth = ghostPlayer.CurrentHealth;
            outcome.endMaxHealth = ghostPlayer.CurrentMaxHealth;
            return outcome;
        }

        private static string MakeKey(int stages, int seed, in AutoBattler.PlayerBattler.PlayerSnapshot s)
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

            return $"{stages}|{seed}|{s.Level}|{s.XP:R}|{s.Health:R}|{s.MaxHealth:R}|{s.Mana:R}|{s.MaxMana:R}|{s.BaseAttack:R}|{s.BaseMagAttack:R}|{s.BaseDefense:R}|{s.BaseMagDefense:R}|{s.ArmorIntegrity}|{s.HealthPotions}|{s.ManaPotions}|{gearAtk:R}|{gearMag:R}|{gearDef:R}|{gearMdef:R}";
        }

        private static string BuildLog(SimOutcome o, int maxStages)
        {
            var log = new StringBuilder();
            log.AppendLine($"--- Expedition ({maxStages} stages max) ---");

            foreach (AutoBattler.Battle.BattleResult b in o.battles)
            {
                string verdict = b.PlayerWon ? "<color=green>Defeated</color>" : "<color=red>Was defeated by</color>";
                log.AppendLine($"Stage {b.StageNumber}: {verdict} {b.EnemyName} in {b.TurnsTaken} turn(s) (damage taken {b.DamageTakenByPlayer:F1}, potions used {b.PotionsUsed})");
            }

            if (o.stagesCleared >= maxStages)
                log.AppendLine($"<color=green>DUNGEON CLEARED! Looted {o.gold} Gold and {o.xp:F1} XP.</color>");
            else
                log.AppendLine($"<color=orange>Retreated after clearing {o.stagesCleared}/{maxStages} stages. Escaped with {o.gold} Gold and {o.xp:F1} XP.</color>");

            return log.ToString();
        }
    }
}
