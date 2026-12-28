using UnityEngine;

[CreateAssetMenu(fileName = "Need", menuName = "Sims/Need")]
public class NeedType : ScriptableObject
{
    public float startValue = 60f;
    public float needBound = 70f; // If the need stat is above this value, it will not be considered for action scoring
    public float decayPerMinute = 0.15f;
    public AnimationCurve urgencyCurve;

    public float Urgency(float value)
    {
        float lack = Mathf.Clamp01(value / 100f);
        if (value >= needBound) return 0f;

        // An empty urgency curve falls back to a quadratic ramp
        if (urgencyCurve == null || urgencyCurve.length == 0) return Mathf.Pow(1f - lack, 2f);

        return urgencyCurve.Evaluate(lack);
    }
}

public enum UrgencyCurve { Linear, Quadratic }