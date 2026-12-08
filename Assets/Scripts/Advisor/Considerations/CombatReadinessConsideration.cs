using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using UnityEngine;

namespace DungeonHousehold.Advisor.Considerations
{
    [CreateAssetMenu(fileName = "Consideration_CombatReadiness", menuName = "Advisor/Considerations/Combat Readiness")]
    public class CombatReadinessConsideration : UtilityConsideration
    {
        [Tooltip("Dungeon Tier to evaluate (1, 2, or 3)")]
        [SerializeField] private int targetTierIndex = 1;

        [Tooltip("Power ratio (AdventurerPower / TierRecommendedPower) that maps to normalized 0.0")]
        [SerializeField] private float minExpectedRatio = 0.2f;

        [Tooltip("Power ratio that maps to normalized 1.0 (overpowered/ready)")]
        [SerializeField] private float maxExpectedRatio = 1.6f;

        protected override void GetInputValues(in AdvisorContext context, out float rawValue, out float normalizedValue)
        {
            var snap = context.Adventurer.GetAdventurerSnapshot();
            var tier = context.Dungeon.GetTier(targetTierIndex);

            if (!tier.isUnlocked || tier.recommendedCombatPower <= 0f)
            {
                rawValue = 0f;
                normalizedValue = 0f;
                return;
            }

            float currentCombatPower = snap.attackPower + snap.defensePower;
            rawValue = currentCombatPower / tier.recommendedCombatPower; // example: 15 / 12 = 1.25

            // Normalize ratio between min and max bounds
            normalizedValue = Mathf.InverseLerp(minExpectedRatio, maxExpectedRatio, rawValue);
        }
    }
}