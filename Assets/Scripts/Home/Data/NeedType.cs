using UnityEngine;

[CreateAssetMenu(fileName = "Need", menuName = "Sims/Need")]
public class NeedType : ScriptableObject
{
    public float startValue = 60f;
    public float needBound = 70f; // If the need stat is above this value, it will not be considered for action scoring
    public float decayPerMinute = 0.15f;
    public UrgencyCurve urgencyCurve = UrgencyCurve.Linear;

    public float Urgency(float value)
    {
        float lack = Mathf.Clamp01(value / 100f);
        if (value >= needBound) return 0f;

        switch (urgencyCurve)
        {
            case UrgencyCurve.Linear:
                return lack;
            case UrgencyCurve.Quadratic:
                return lack * lack;
            default:
                return lack;
        }
    }
}

public enum UrgencyCurve { Linear, Quadratic }