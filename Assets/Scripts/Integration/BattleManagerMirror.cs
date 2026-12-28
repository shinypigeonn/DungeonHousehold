using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// A read-only copy of how the teammate's BattleManager chooses enemies, scales them and wears down armor,
    /// so the advisor can forecast an adventure WITHOUT touching the real hero or firing any events.
    ///
    /// The settings are read from the live BattleManager through its public read-only properties (enemy pool, difficulty curve,
    /// adventure length ...). The runner also compares every forecast with the real result and warns when they drift apart,
    /// so a change on the combat side never goes unnoticed.
    /// If the BattleManager's selection/scaling code changes, mirror it in this one file.
    /// </summary>
    public sealed class BattleManagerMirror
    {
        public AutoBattler.EnemyData[] Enemies = new AutoBattler.EnemyData[0];
        public int StagesPerAdventure = 50;
        public int MaxRecentEnemyTiers = 4;
        public AnimationCurve DifficultyCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        public double MaxNormalizedCurveMultiplier = 3.5;
        public string Warning;

        public static BattleManagerMirror Read(AutoBattler.BattleManager bm)
        {
            var mirror = new BattleManagerMirror();
            if (bm == null)
            {
                mirror.Warning = "No BattleManager: using default combat settings.";
                mirror.Enemies = Resources.LoadAll<AutoBattler.EnemyData>("AutoBattler/SOs/Enemies");
                return mirror;
            }

            mirror.StagesPerAdventure = Math.Max(1, bm.MaxStages);
            if (bm.EnemyPool != null)
            {
                var pool = new List<AutoBattler.EnemyData>(bm.EnemyPool);
                mirror.Enemies = pool.ToArray();
            }
            mirror.MaxRecentEnemyTiers = Math.Max(1, bm.RecentEnemyTierWindow);
            if (bm.DifficultyScaling != null) mirror.DifficultyCurve = bm.DifficultyScaling;
            mirror.MaxNormalizedCurveMultiplier = bm.NormalizedCurveMaxMultiplier;

            if (mirror.Enemies == null || mirror.Enemies.Length == 0)
                mirror.Enemies = Resources.LoadAll<AutoBattler.EnemyData>("AutoBattler/SOs/Enemies");

            return mirror;
        }

        public AutoBattler.EnemyData PickEnemy(int stage, int seed)
        {
            if (Enemies == null || Enemies.Length == 0) return null;

            var eligible = new List<AutoBattler.EnemyData>();
            var debut = new List<AutoBattler.EnemyData>();
            foreach (AutoBattler.EnemyData data in Enemies)
            {
                if (data == null || data.MinStage > stage) continue;

                eligible.Add(data);
                if (data.MinStage == stage) debut.Add(data);
            }

            if (eligible.Count == 0) return Enemies[0];

            var rng = new System.Random(seed * 31337 + stage * 7919);
            if (debut.Count > 0) return debut[rng.Next(debut.Count)];

            eligible.Sort((a, b) => a.MinStage.CompareTo(b.MinStage));
            int windowStart = Math.Max(0, eligible.Count - MaxRecentEnemyTiers);
            return eligible[rng.Next(windowStart, eligible.Count)];
        }

        public double Multiplier(int stage, AutoBattler.EnemyData data)
        {
            if (data != null && stage <= data.MinStage) return 1.0;

            double stageCurve = RawCurve(stage);
            if (data == null) return stageCurve;

            double minStageCurve = Math.Max(0.1, RawCurve(data.MinStage));
            return Math.Max(1.0, stageCurve / minStageCurve);
        }

        private double RawCurve(int stage)
        {
            if (DifficultyCurve != null && DifficultyCurve.length > 0)
            {
                float maxKeyTime = DifficultyCurve.keys[DifficultyCurve.length - 1].time;
                if (maxKeyTime <= 1.01f)
                {
                    float denom = Math.Max(1, StagesPerAdventure - 1);
                    float normalizedStage = Mathf.Clamp01((stage - 1) / denom);
                    float curveValue = Mathf.Clamp01(DifficultyCurve.Evaluate(normalizedStage));
                    return 1.0 + curveValue * (MaxNormalizedCurveMultiplier - 1.0);
                }
                return Math.Max(0.1, DifficultyCurve.Evaluate(stage));
            }
            return Math.Pow(stage, 1.2);
        }

        public int ArmorAfter(int currentArmorPercent, int stagesCleared, int seed)
        {
            float progress = Mathf.Clamp01((float)stagesCleared / StagesPerAdventure);
            float baseIntegrity = Mathf.Lerp(70.0f, 5.0f, progress);
            var armorRng = new System.Random(seed * 48271 + stagesCleared * 97);
            float jitter = (float)(armorRng.NextDouble() * 14.0 - 7.0);
            int rolled = Mathf.RoundToInt(Mathf.Clamp(baseIntegrity + jitter, 5.0f, 70.0f));
            return Math.Min(currentArmorPercent, rolled);
        }
    }
}
