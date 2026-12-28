using System;
using System.Collections.Generic;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Loop.Services
{
    /// <summary>
    /// The dungeon tiers and their unlock state.
    /// An expedition (the BattleManager's adventure) always fights stage after stage until the hero loses or the
    /// ladder ends, so a "tier" is a MILESTONE on that ladder: tier k is cleared once an expedition clears its last stage.
    /// The bands are sized from the adventure length (so they follow whatever Stages Per Adventure the combat team uses):
    ///   e.g. 50 stages -> tier 1 = stage 28, tier 2 = stage 38, tier 3 = stage 50 (clearing it wins the game);
    ///        5 stages  -> tier 1 = stage 2,  tier 2 = stage 4,  tier 3 = stage 5.
    /// </summary>
    public class DungeonTierProvider : MonoBehaviour,
        IDungeonDataProvider, IDungeonProgression, IStageBandConfigurable, IStateChangeNotifier, IResettable
    {
        [SerializeField]
        private List<DungeonTierInfo> tiers = new List<DungeonTierInfo>
        {
            new DungeonTierInfo { tierIndex = 1, tierName = "Rat Cellar (Tier 1)",    threatLevel = 0.2f,  accessibilityNormalized = 1f },
            new DungeonTierInfo { tierIndex = 2, tierName = "Goblin Caves (Tier 2)",  threatLevel = 0.5f,  accessibilityNormalized = 0f },
            new DungeonTierInfo { tierIndex = 3, tierName = "Crypt of Lich (Tier 3)", threatLevel = 0.85f, accessibilityNormalized = 0f }
        };

        [Tooltip("Where each tier ends, as a fraction of the adventure length. The last tier always ends at the final stage.")]
        [SerializeField] private float[] clearFractions = { 0.56f, 0.76f, 1f };

        public event Action OnStateChanged;

        public IReadOnlyList<DungeonTierInfo> GetAvailableDungeons() => tiers;

        public DungeonTierInfo GetTier(int tierIndex) => tiers.Find(t => t.tierIndex == tierIndex);

        public void UnlockTier(int tierIndex) => SetAccessibility(tierIndex, 1f);

        public void ConfigureStageBands(int maxStages)
        {
            maxStages = Mathf.Max(1, maxStages);
            int previousLast = 0;

            for (int i = 0; i < tiers.Count; i++)
            {
                float fraction = clearFractions != null && i < clearFractions.Length ? clearFractions[i] : 1f;
                int minLast = Mathf.Min(previousLast + 1, maxStages);
                int last = i == tiers.Count - 1
                    ? maxStages
                    : Mathf.Clamp(Mathf.CeilToInt(maxStages * fraction), minLast, maxStages);

                DungeonTierInfo tier = tiers[i];
                tier.firstStage = minLast;
                tier.lastStage = last;
                tiers[i] = tier;
                previousLast = last;
            }
            OnStateChanged?.Invoke();
        }

        public void ResetState()
        {
            for (int i = 0; i < tiers.Count; i++)
            {
                DungeonTierInfo tier = tiers[i];
                tier.accessibilityNormalized = tier.tierIndex == 1 ? 1f : 0f;
                tiers[i] = tier;
            }
            OnStateChanged?.Invoke();
        }

        private void SetAccessibility(int tierIndex, float value)
        {
            for (int i = 0; i < tiers.Count; i++)
            {
                if (tiers[i].tierIndex != tierIndex) continue;

                DungeonTierInfo tier = tiers[i];
                tier.accessibilityNormalized = Mathf.Clamp01(value);
                tiers[i] = tier;
                break;
            }
            OnStateChanged?.Invoke();
        }
    }
}
