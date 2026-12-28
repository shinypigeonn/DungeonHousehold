using System;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(HeroSim), typeof(SimBrain))]
public class SimController : MonoBehaviour
{
    enum State { Meditation, Moving, Performing }

    public float emergency = 15f;
    public float idleMinutes = 10f;

    public float arriveRadius = 1.5f;
    public float commitMinutes = 10f;

    public SmartObject idleObject;

    [Tooltip("The need that sleeping restores (Energy). An action that raises it counts as sleeping: the game's day clock then runs faster " +
             "(HomePhaseTimer). Empty = only actions with 'sleep' in their name count.")]
    public NeedType restNeed;

    HeroSim sim;
    SimBrain brain;

    State state;
    Choice currentChoice;
    float minutesInState;
    const float minutesPerSecond = 10f;

    // True while the hero lies in bed
    public bool IsSleeping => state == State.Performing && currentChoice.action != null && IsSleepAction(currentChoice.action);

    bool IsSleepAction(ActionData action)
    {
        if (restNeed != null && action.Ads != null)
        {
            foreach (var ad in action.Ads)
                if (ad.need == restNeed && ad.gain > 0f) return true;
            return false;
        }
        return action.displayName != null && action.displayName.IndexOf("sleep", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    bool arrived => Vector3.Distance(transform.position, currentChoice.smartObj.interactionPoint.position) <= arriveRadius;

    private void Awake()
    {
        sim = GetComponent<HeroSim>();
        brain = GetComponent<SimBrain>();
    }

    void ChangeAction(string newAction)
    {
        sim.CurrentAction = newAction;
    }
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        Pick();
    }

    // Update is called once per frame
    void Update()
    {
        float min = Time.deltaTime * minutesPerSecond;

        sim.Decay(min);
        minutesInState += min;

        switch (state)
        {
            case State.Meditation:

                if (minutesInState >= idleMinutes) Pick();
                break;
            case State.Moving:
                if (Arrived())
                {
                    Enter(State.Performing);
                    ChangeAction(currentChoice.smartObj.UsingDisplayText != "" ? currentChoice.smartObj.UsingDisplayText : "Unknown");
                }
                else
                {
                    MoveTowardObject(currentChoice.smartObj);
                } 
                break;
            case State.Performing:
                sim.Apply(currentChoice.action, min);
                bool done = minutesInState >= currentChoice.action.durationMinutes;
                bool interrupt = minutesInState >= commitMinutes && Interrupt();
                
                if (done || interrupt) Pick();
                
                break;
        }
    }

    void MoveTowardObject(SmartObject sObj)
    {
        transform.position = Vector3.MoveTowards(transform.position, sObj.interactionPoint.position, Time.deltaTime * 2f);
    }
    void Enter(State s)
    {
        state = s;
        minutesInState = 0;
    }

    bool Interrupt()
    {
        foreach (var need in sim.needs)
        {
            if (need.Value < emergency &&
                (currentChoice.action == null ||
                Array.TrueForAll(currentChoice.action.Ads, a => a.need != need.Key)))
                return true;
        }

        return false;
    }

    bool Arrived()
    {
        if (arrived) return true;
        return false;
    }

    private void Release()
    {
        if (currentChoice.smartObj != null && currentChoice.smartObj.occupant == sim)
            currentChoice.smartObj.occupant = null;

        currentChoice = default;
    }

    void Pick()
    {
        var next = brain.Choose();

        if (next.HasValue
            && next.Value.smartObj == currentChoice.smartObj
            && next.Value.action == currentChoice.action)
        {
            if (state == State.Performing
                && minutesInState >= currentChoice.action.durationMinutes)
                minutesInState = 0f;
            return;
        }

        Release();

        if (next == null)
        {
            Enter(State.Meditation);
            ChangeAction("meditating (gains XP)");
            return;
        }

        currentChoice = next.Value;
        currentChoice.smartObj.occupant = sim;

        Debug.Log($"***NEW ACTION {currentChoice.smartObj.name} / {currentChoice.action.displayName}");
        ChangeAction(currentChoice.smartObj.ApproachingDisplayText != "" ? currentChoice.smartObj.ApproachingDisplayText : "Unknown");

        Enter(State.Moving);
    }
}