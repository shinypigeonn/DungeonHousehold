using DungeonHousehold.Advisor.Data;
using UnityEngine;

namespace DungeonHousehold.Advisor.Framework
{
    public abstract class UtilityConsideration : ScriptableObject
    {
        [Header("Debug & Display")]
        [SerializeField] private string considerationName = "Generic Consideration";
        [TextArea(1, 2)]
        [SerializeField] private string description = "Explains why this consideration matters.";

        [Header("Utility Curve Settings")]
        [Tooltip("Maps normalized input (0-1) to utility desirability (0-1).")]
        [SerializeField] private AnimationCurve responseCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        [Range(0.1f, 3f)]
        [Tooltip("Weight modifier for this consideration's impact.")]
        [SerializeField] private float weight = 1.0f;

        public string ConsiderationName => considerationName;
        public float Weight => weight;

        /// <summary>
        /// Derived classes extract the raw metric (e.g. current gold, health %),
        /// normalize it between min/max, and return the raw & normalized value.
        /// </summary>
        protected abstract void GetInputValues(in AdvisorContext context, out float rawValue, out float normalizedValue);

        public ConsiderationReport Evaluate(in AdvisorContext context)
        {
            GetInputValues(context, out float rawValue, out float normalizedValue);

            // Clamp input to [0, 1] for safety
            normalizedValue = Mathf.Clamp01(normalizedValue);

            // Evaluate through response curve
            float curveScore = Mathf.Clamp01(responseCurve.Evaluate(normalizedValue));

            // Weight calculation: pulls score towards 1 if weight < 1, or pushes extremes if weight > 1
            // Dave Mark weight formula: score = score + (1 - score) * (1 - weight) or direct scaling
            float finalScore = Mathf.Clamp01(Mathf.Pow(curveScore, 1.0f / Mathf.Max(weight, 0.01f)));

            return new ConsiderationReport
            {
                considerationName = string.IsNullOrEmpty(considerationName) ? name : considerationName,
                rawInput = rawValue,
                normalizedInput = normalizedValue,
                curveScore = curveScore,
                weight = weight,
                finalContribution = finalScore
            };
        }
    }
}
