using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using UnityEngine;

namespace DungeonHousehold.Advisor.Considerations
{
    public enum AdventurerMetricType
    {
        HealthNormalized,          // 0 to 1
        EnergyNormalized,          // 0 to 1
        VitalityDeficit,           // max(1 - Health, 1 - Energy). 0 = perfect condition, 1 = near death/exhaustion
        HasBrokenGear              // 0 or 1
    }

    [CreateAssetMenu(fileName = "Consideration_AdventurerMetric", menuName = "Advisor/Considerations/Adventurer Metric")]
    public class AdventurerMetricConsideration : UtilityConsideration
    {
        [SerializeField] private AdventurerMetricType metricType = AdventurerMetricType.HealthNormalized;

        protected override void GetInputValues(in AdvisorContext context, out float rawValue, out float normalizedValue)
        {
            var snap = context.Adventurer.GetAdventurerSnapshot();

            switch (metricType)
            {
                case AdventurerMetricType.HealthNormalized:
                    rawValue = snap.healthNormalized;
                    normalizedValue = snap.healthNormalized;
                    break;

                case AdventurerMetricType.EnergyNormalized:
                    rawValue = snap.energyNormalized;
                    normalizedValue = snap.energyNormalized;
                    break;

                case AdventurerMetricType.VitalityDeficit:
                    // Measures the greatest need: if health is 0.05, deficit is 0.95
                    float healthDeficit = 1.0f - snap.healthNormalized;
                    float energyDeficit = 1.0f - snap.energyNormalized;
                    rawValue = Mathf.Max(healthDeficit, energyDeficit);
                    normalizedValue = rawValue;
                    break;

                case AdventurerMetricType.HasBrokenGear:
                    rawValue = snap.hasBrokenGear ? 1f : 0f;
                    normalizedValue = rawValue;
                    break;

                default:
                    rawValue = 0f;
                    normalizedValue = 0f;
                    break;
            }
        }
    }
}