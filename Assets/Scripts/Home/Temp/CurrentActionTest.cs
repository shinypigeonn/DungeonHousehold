using UnityEngine;

public class CurrentActionTest : MonoBehaviour
{
    HeroSim hero;
    void Awake()
    {
        hero = FindAnyObjectByType<HeroSim>();
    }

    private void OnEnable()
    {
        hero.OnCurrentActionChanged += ActionChanged;
    }

    private void OnDisable()
    {
        hero.OnCurrentActionChanged -= ActionChanged; 
    }

    void ActionChanged(string newAction)
    {
        Debug.Log("ACTIONCHANGED: " +  newAction);
    }
}
