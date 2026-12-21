using UnityEngine;

public class SmartObject : MonoBehaviour
{
    public ActionData[] actions;
    public Transform interactionPoint;

    public HeroSim occupant;

    public bool IsFree => occupant == null;

    public string ApproachingDisplayText;
    public string UsingDisplayText;
}
