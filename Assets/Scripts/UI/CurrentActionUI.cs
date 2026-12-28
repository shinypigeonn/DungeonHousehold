using TMPro;
using UnityEngine;

namespace DungeonHousehold.UI
{
    // Shows what the hero is doing right now, e.g. "WALKING TO BED".
    // Listens to HeroSim.OnCurrentActionChanged, so it only updates when the action changes.
    public class CurrentActionUI : MonoBehaviour
    {
        [SerializeField] private HeroSim hero;
        [SerializeField] private TMP_Text actionText;
        [SerializeField] private string idleText = "IDLE";
        [SerializeField] private bool upperCase = false;
        [Tooltip("{0} is replaced by the action, e.g. \"NOW: {0}\"")]
        [SerializeField] private string format = "NOW: {0}";

        private void Start()
        {
            if (hero == null)
                hero = FindFirstObjectByType<HeroSim>();

            if (hero == null || actionText == null)
            {
                Debug.LogWarning("CurrentActionUI: Hero or Action Text is missing.", this);
                return;
            }

            hero.OnCurrentActionChanged += Show;
            Show(hero.CurrentAction);
        }

        private void OnDestroy()
        {
            if (hero != null)
                hero.OnCurrentActionChanged -= Show;
        }

        private void Show(string action)
        {
            string text = string.IsNullOrEmpty(action) ? idleText : action;
            if (upperCase) text = text.ToUpper();
            actionText.text = string.Format(format, text);
        }
    }
}