using UnityEngine;

namespace AutoBattler
{
    [CreateAssetMenu(fileName = "NewEnemyData", menuName = "AutoBattler/Enemy Data")]
    public class EnemyData : ScriptableObject
    {
        [Header("Identity")]
        public string EnemyName;
        public Sprite Icon;
        [Min(1)]
        public int MinStage = 1;

        [Header("Base Stats")]
        public double BaseHealth = 10;
        public double BaseMana = 10;
        public double BaseAttack = 2;
        public double BaseMagAttack = 1;
        public double BaseDefense = 1;
        public double BaseMagDefense = 1;

        [Header("Combat Behavior")]
        public DamageType PreferredDamageType = DamageType.PHYSICAL;
        [Tooltip("Cast a spell every N turns. Set to 0 for physical-only enemies.")]
        [Min(0)]
        public int SpellTurnInterval = 0;

        [Header("Rewards")]
        public double XPReward = 10;
        public int GoldReward = 5;
    }
}
