using System;
using System.Collections.Generic;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Loop.Services
{
    /// <summary>
    /// The production dungeon-tier list and unlock state (replaces the mock's tiers).
    /// With a real combat estimator, 'recommendedCombatPower' is informational only: the advisor asks the
    /// combat system for the real odds. Gold/threat values are used for display.
    /// </summary>
    public class DungeonTierProvider : MonoBehaviour, IDungeonDataProvider, IDungeonProgression, IStateChangeNotifier, IResettable
    {
        [SerializeField]
        private List<DungeonTierInfo> tiers = new List<DungeonTierInfo>
        {
            new DungeonTierInfo { tierIndex = 1, tierName = "Rat Cellar (Tier 1)",    recommendedCombatPower = 8f,  expectedGoldReward = 18, threatLevel = 0.2f,  accessibilityNormalized = 1f },
            new DungeonTierInfo { tierIndex = 2, tierName = "Goblin Caves (Tier 2)",  recommendedCombatPower = 16f, expectedGoldReward = 27, threatLevel = 0.5f,  accessibilityNormalized = 0f },
            new DungeonTierInfo { tierIndex = 3, tierName = "Crypt of Lich (Tier 3)", recommendedCombatPower = 28f, expectedGoldReward = 39, threatLevel = 0.85f, accessibilityNormalized = 0f }
        };

        public event Action OnStateChanged;

        public IReadOnlyList<DungeonTierInfo> GetAvailableDungeons() => tiers;

        public DungeonTierInfo GetTier(int tierIndex) => tiers.Find(t => t.tierIndex == tierIndex);

        public void UnlockTier(int tierIndex) => SetAccessibility(tierIndex, 1f);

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
