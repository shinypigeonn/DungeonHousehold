using UnityEngine;
using DungeonHousehold.Advisor.Data;

namespace DungeonHousehold.Advisor.Framework
{
    /// <summary>
    /// What a consideration reads from the world. Either a value, or an explicit hard veto with a reason.
    /// </summary>
    public readonly struct ConsiderationInput
    {
        public readonly float Raw;
        public readonly float Normalized;
        public readonly string VetoReason;

        private ConsiderationInput(float raw, float normalized, string vetoReason)
        {
            Raw = raw;
            Normalized = normalized;
            VetoReason = vetoReason;
        }

        public bool IsVeto => VetoReason != null;

        public static ConsiderationInput Value(float raw, float normalized)
            => new ConsiderationInput(raw, normalized, null);

        public static ConsiderationInput Veto(string reason, float raw = 0f)
            => new ConsiderationInput(raw, 0f, string.IsNullOrEmpty(reason) ? "Vetoed" : reason);
    }

    public abstract class UtilityConsideration : ScriptableObject
    {
        /// <summary>A contribution at or below this counts as a veto.</summary>
        public const float VetoEpsilon = 0.001f;

        [Header("Debug & Display")]
        [SerializeField] private string considerationName = "Generic Consideration";
        [TextArea(1, 2)]
        [SerializeField] private string description = "Explains why this consideration matters.";

        [Header("Utility Curve Settings")]
        [Tooltip("Maps normalized input (0-1) to utility desirability (0-1).")]
        [SerializeField] private AnimationCurve responseCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        [Range(0.1f, 3f)]
        [Tooltip("Importance of this consideration. 1 = neutral. Higher = matters MORE (low scores hurt more). Lower = matters less (scores are softened towards 1).")]
        [SerializeField] private float weight = 1.0f;

        public string ConsiderationName => considerationName;
        public float Weight => weight;

        /// <summary>
        /// Derived classes read the world and return either a normalized 0-1 value
        /// or an explicit veto (with a human-readable reason).
        /// </summary>
        protected abstract ConsiderationInput GetInput(in AdvisorContext context);

        public ConsiderationReport Evaluate(in AdvisorContext context)
        {
            string displayName = string.IsNullOrEmpty(considerationName) ? name : considerationName;
            ConsiderationInput input = GetInput(context);

            if (input.IsVeto)
            {
                return new ConsiderationReport
                {
                    considerationName = displayName,
                    rawInput = input.Raw,
                    normalizedInput = 0f,
                    curveScore = 0f,
                    weight = weight,
                    finalContribution = 0f,
                    isHardVeto = true,
                    vetoReason = input.VetoReason
                };
            }

            float normalized = Mathf.Clamp01(input.Normalized);
            float curveScore = responseCurve != null ? Mathf.Clamp01(responseCurve.Evaluate(normalized)) : normalized;

            // Weight as an exponent: score^weight. weight 1 = unchanged, >1 punishes low scores harder,
            // <1 softens them. Higher weight == more influence on the final utility.
            float finalScore = Mathf.Clamp01(Mathf.Pow(curveScore, Mathf.Max(weight, 0.01f)));

            return new ConsiderationReport
            {
                considerationName = displayName,
                rawInput = input.Raw,
                normalizedInput = normalized,
                curveScore = curveScore,
                weight = weight,
                finalContribution = finalScore,
                isHardVeto = false,
                vetoReason = null
            };
        }
    }
}
