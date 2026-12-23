using System;
using UnityEngine;

namespace AutoBattler
{
    /*
     * Enemy: A deterministic opponent spawned for a specific Adventure stage.
     * Inherits core stats and damage handling from Battler.
     * Adds stage-based scaling, rewards, and deterministic setup from EnemyData.
     */
    public class Enemy : Battler
    {
        [Header("Runtime Enemy Identity & Rewards")]
        [SerializeField]
        private string enemyName = "Goblin";
        [SerializeField]
        private Sprite icon;
        [SerializeField]
        private DamageType preferredDamageType = DamageType.PHYSICAL;
        [SerializeField]
        private double xpReward = 10;
        [SerializeField]
        private int goldReward = 5;

        public string EnemyName => enemyName;
        public Sprite Icon => icon;
        public DamageType PreferredDamageType => preferredDamageType;
        public double XPReward => xpReward;
        public int GoldReward => goldReward;
        public EnemyData SourceData { get; private set; }

        /// <summary>
        /// Deterministically configures this enemy for a given stage using an EnemyData ScriptableObject
        /// (or sensible defaults if data is null so testing works out of the box).
        /// </summary>
        public void InitializeForStage(EnemyData data, int stageNumber, double difficultyMultiplier)
        {
            SourceData = data;
            double mult = Math.Max(0.1, difficultyMultiplier);
            Level = (ulong)Math.Max(1, stageNumber);

            if (data != null)
            {
                enemyName = data.EnemyName;
                icon = data.Icon;
                preferredDamageType = data.PreferredDamageType;
                SpellTurnInterval = data.SpellTurnInterval;

                MaxHealth = Math.Round(data.BaseHealth * mult, 1);
                MaxMana = Math.Round(data.BaseMana * mult, 1);
                BaseAttack = Math.Round(data.BaseAttack * mult, 1);
                BaseMagAttack = Math.Round(data.BaseMagAttack * mult, 1);
                BaseDefense = Math.Round(data.BaseDefense * mult, 1);
                BaseMagDefense = Math.Round(data.BaseMagDefense * mult, 1);

                xpReward = Math.Round(data.XPReward * mult, 1);
                goldReward = Math.Max(1, (int)Math.Round(data.GoldReward * mult));
            }
            else
            {
                // Fallback defaults so BattleManager can be tested even before creating EnemyData assets
                enemyName = $"Stage {stageNumber} Monster";
                icon = null;
                preferredDamageType = DamageType.PHYSICAL;
                SpellTurnInterval = (stageNumber % 3 == 0) ? 2 : 0;

                MaxHealth = Math.Round(8.0 * mult, 1);
                MaxMana = Math.Round(6.0 * mult, 1);
                BaseAttack = Math.Round(2.5 * mult, 1);
                BaseMagAttack = Math.Round(1.5 * mult, 1);
                BaseDefense = Math.Round(0.5 * mult, 1);
                BaseMagDefense = Math.Round(0.5 * mult, 1);

                xpReward = Math.Round(10.0 * mult, 1);
                goldReward = Math.Max(1, (int)Math.Round(5.0 * mult));
            }

            if (AllSpells == null || AllSpells.Length == 0)
            {
                PopulateAllSpells();
            }

            ResetVitals();
        }
    }
}