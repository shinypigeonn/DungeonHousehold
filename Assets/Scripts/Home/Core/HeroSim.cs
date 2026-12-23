
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public class HeroSim : MonoBehaviour
{
    public NeedType[] needTypes;

    [SerializeField]
    public Dictionary<NeedType, float> needs = new Dictionary<NeedType, float>();

    public event System.Action<string> OnCurrentActionChanged;

    private string _currentAction;
    public string CurrentAction { get
        {
            return _currentAction;
        }
    set
        {
            if (value != _currentAction)
            {
                _currentAction = value;
                OnCurrentActionChanged?.Invoke(value);
            }
        }
    }
    void Awake()
    {
        foreach (NeedType needType in needTypes)
        {
            needs[needType] = needType.startValue;
        }
        ;
    }

    public void Decay(float minutes)
    {
        foreach (NeedType needType in needTypes)
        {
            needs[needType] = Mathf.Clamp(needs[needType] - needType.decayPerMinute * minutes, 0.0f, 100.0f);
        }
    }

    public void Apply(ActionData action, float minutes)
    {
        foreach (var ad in action.Ads)
        {
            needs[ad.need] = Mathf.Clamp(needs[ad.need] + ad.gain / action.durationMinutes * minutes, 0f, 100f);
        }
    }
}