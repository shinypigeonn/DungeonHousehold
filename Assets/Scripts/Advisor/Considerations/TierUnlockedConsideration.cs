using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using UnityEngine;

namespace DungeonHousehold.Advisor.Considerations
{
    [CreateAssetMenu(fileName = "Consideration_TierUnlocked", menuName = "Advisor/Considerations/Tier Unlocked")]
    public class TierUnlockedConsideration : UtilityConsideration
    {
        [SerializeField] private int tierIndex = 1;

        protected override void GetInputValues(in AdvisorContext context, out float rawValue, out float normalizedValue)
        {
            var tier = context.Dungeon.GetTier(tierIndex);
            rawValue = tier.isUnlocked ? 1f : 0f;
            normalizedValue = rawValue;
        }
    }
}