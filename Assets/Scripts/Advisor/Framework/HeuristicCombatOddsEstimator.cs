using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;

namespace DungeonHousehold.Advisor.Framework
{
    /// <summary>
    /// Generic fallback used when the combat system does not implement ICombatOddsEstimator.
    /// It is only an approximation: the real combat resolver should expose its own estimate
    /// so the advisor's advice always matches how fights are actually resolved.
    /// </summary>
    public sealed class HeuristicCombatOddsEstimator : ICombatOddsEstimator
    {
        public static readonly HeuristicCombatOddsEstimator Instance = new HeuristicCombatOddsEstimator();

        private const float PrepPowerBonus = 0.25f;
        private static readonly float[] RoomDifficulty = { 1.00f, 1.15f, 1.30f };

        public float EstimateWinProbability(in AdventurerSnapshot adventurer, in DungeonTierInfo tier, float prepQuality)
        {
            if (tier.recommendedCombatPower <= 0f) return 0f;

            float durabilityFactor = Mathf.Lerp(0.7f, 1f, Mathf.Clamp01(adventurer.gearDurabilityNormalized / 0.5f));
            float power = adventurer.TotalPower * (1f + Mathf.Clamp01(prepQuality) * PrepPowerBonus) * durabilityFactor;
            float ratio = power / tier.recommendedCombatPower;

            float odds = 1f;
            for (int i = 0; i < RoomDifficulty.Length; i++)
                odds *= Mathf.Clamp01(ratio / RoomDifficulty[i] * adventurer.healthNormalized);
            return odds;
        }
    }
}
