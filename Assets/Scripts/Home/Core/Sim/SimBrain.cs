using UnityEngine;

[RequireComponent (typeof(HeroSim))]
public class SimBrain : MonoBehaviour
{
    HeroSim sim;

    public float minAcceptableScore = 5f;
    public float distanceFalloff = 0.1f;

    private void Awake()
    {
        sim = GetComponent<HeroSim>();
    }

    public float ScoreAction(ActionData action)
    {
        if (action == null || action.Ads == null) return float.MinValue;

        float score = 0;

        foreach (var ad in action.Ads)
        {
            // Skip actions that advertise a need the hero doesn't have
            if (ad.need == null || !sim.needs.ContainsKey(ad.need)) return float.MinValue;

            float value = sim.needs[ad.need];
            float gain = ad.gain > 0 ? Mathf.Min(ad.gain, 100f - value) : ad.gain;

            score += ad.need.Urgency(value) * gain;
        }

        return score;
    }

    public Choice? Choose()
    {
        Choice? best = null;
        float bestScore = minAcceptableScore;

        var smartObjects = FindObjectsByType<SmartObject>();

        foreach (SmartObject sObj in smartObjects)
        {
            if (sObj.gameObject == gameObject || !sObj.IsFree) continue;

            float dist = Vector3.Distance(transform.position, sObj.interactionPoint.position);

            foreach (var action in sObj.actions)
            {
                float score = ScoreAction(action) / (1f + dist * distanceFalloff);

                if (score > bestScore)
                {
                    bestScore = score;
                    best = new Choice { smartObj = sObj, action = action, score = score };
                }
            }
        }

        return best;
    }
}

public struct Choice
{
    public SmartObject smartObj;
    public ActionData action;
    public float score;
}