using TMPro;
using UnityEngine;

namespace DungeonHousehold.UI
{
    // Shows one of the hero's needs (Satiation, Energy, Fun, Armour...) on a SegmentedBar.
    // The needs change every frame, so this simply reads the value in Update.
    public class NeedBarUI : MonoBehaviour
    {
        [Header("Data")]
        [SerializeField] private HeroSim hero;
        [SerializeField] private NeedType need;
        [SerializeField] private float maxValue = 100f;

        [Header("Display")]
        [SerializeField] private SegmentedBar bar;
        [Tooltip("Optional, shows e.g. 64%")]
        [SerializeField] private TMP_Text valueText;

        [Header("Low warning")]
        [SerializeField] private float lowThreshold = 25f;
        [SerializeField] private Color lowColor = new Color32(0xD0, 0x47, 0x3F, 0xFF);
        [Tooltip("Optional, e.g. 'LOW - REPAIR AT HOME'. Shown only when the need is low")]
        [SerializeField] private GameObject lowWarning;

        int shownPercent = -1;

        private void Start()
        {
            // The HUD is a prefab and can't store the scene's hero, so find it when the game starts
            if (hero == null)
                hero = FindFirstObjectByType<HeroSim>();

            if (hero == null || need == null || bar == null)
                Debug.LogWarning("NeedBarUI: Hero, Need or Bar is missing.", this);
        }

        private void Update()
        {
            if (hero == null || need == null || bar == null) return;

            // TryGetValue: a need missing from the hero's list shows an empty bar instead of an error every frame
            float value = hero.needs.TryGetValue(need, out float current) ? current : 0f;

            bar.SetValue(value, maxValue);
            UpdateWarning(value);
            UpdateText(value);
        }

        void UpdateWarning(float value)
        {
            bool isLow = value <= lowThreshold;

            if (isLow) bar.SetFillColor(lowColor);
            else bar.ResetFillColor();

            if (lowWarning != null && lowWarning.activeSelf != isLow)
                lowWarning.SetActive(isLow);
        }

        // Only rewrites the text when the whole-number percent changes
        void UpdateText(float value)
        {
            if (valueText == null) return;

            int percent = Mathf.RoundToInt(value / maxValue * 100f);
            if (percent == shownPercent) return;

            shownPercent = percent;
            valueText.text = $"{percent}%";
        }
    }
}