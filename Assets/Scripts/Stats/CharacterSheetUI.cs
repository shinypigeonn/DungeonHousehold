using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DungeonHousehold.Stats
{
    // Shows one character's stats. Only listens and displays - never calculates.
    // Every slot is optional, so the same script also works for the small HUD header.
    public class CharacterSheetUI : MonoBehaviour
    {
        [SerializeField] private StatsComponent target;

        [Header("Header")]
        [SerializeField] private TMP_Text classText;
        [SerializeField] private TMP_Text levelText;

        [Header("Vitals")]
        [SerializeField] private TMP_Text healthText;
        [SerializeField] private TMP_Text manaText;
        [Tooltip("Optional: an Image with Image Type = Filled")]
        [SerializeField] private Image healthFill;
        [Tooltip("Optional: an Image with Image Type = Filled")]
        [SerializeField] private Image manaFill;

        [Header("Experience (optional)")]
        [SerializeField] private TMP_Text experienceText;
        [SerializeField] private Image experienceFill;

        [Header("Attributes")]
        [SerializeField] private TMP_Text strengthText;
        [SerializeField] private TMP_Text magicText;
        [SerializeField] private TMP_Text agilityText;
        [SerializeField] private TMP_Text vitalityText;

        [Header("Combat")]
        [SerializeField] private TMP_Text attackText;
        [SerializeField] private TMP_Text magicAttackText;
        [SerializeField] private TMP_Text defenseText;
        [SerializeField] private TMP_Text magicDefenseText;
        [SerializeField] private TMP_Text critText;
        [SerializeField] private TMP_Text speedText;

        CharacterStats stats;
        bool needsRefresh;

        // What was last drawn (so the sheet never shows an old value)
        int shownLevel = -1;
        float shownExperience = -1f;
        float shownHealth = -1f;

        // Start (not Awake/OnEnable): every Awake has run, so target.Stats exists
        private void Start() => TryBind();

        // True once the sheet follows a character (looks up the hero if no target is set)
        private bool TryBind()
        {
            if (target == null) target = FindAnyObjectByType<StatsComponent>(FindObjectsInactive.Include);
            if (target == null || target.Stats == null) return false;
            if (stats == target.Stats) return true;

            Unsubscribe();
            stats = target.Stats;

            stats.StatChanged += OnStatChanged;
            stats.LevelChanged += OnLevelChanged;
            stats.ExperienceChanged += OnExperienceChanged;
            stats.Health.Changed += OnVitalChanged;
            stats.Mana.Changed += OnVitalChanged;

            needsRefresh = true;
            return true;
        }

        private void Unsubscribe()
        {
            if (stats == null) return;

            stats.StatChanged -= OnStatChanged;
            stats.LevelChanged -= OnLevelChanged;
            stats.ExperienceChanged -= OnExperienceChanged;
            stats.Health.Changed -= OnVitalChanged;
            stats.Mana.Changed -= OnVitalChanged;
        }

        // Always sign off again, or a destroyed UI gets called later
        private void OnDestroy() => Unsubscribe();

        // Events only raise a flag - many events in one frame = one redraw
        private void OnStatChanged(Stat stat) => needsRefresh = true;
        private void OnLevelChanged(int level) => needsRefresh = true;
        private void OnExperienceChanged(float experience) => needsRefresh = true;
        private void OnVitalChanged(Vital vital) => needsRefresh = true;

        // A panel that was hidden missed some events: redraw when it's shown again
        private void OnEnable() => needsRefresh = true;

        private void LateUpdate()
        {
            if (!TryBind()) return;

            // Polls the three values next to the events
            if (stats.Level != shownLevel || !Mathf.Approximately(stats.Experience, shownExperience) ||
                !Mathf.Approximately(stats.Health.Current, shownHealth))
                needsRefresh = true;

            if (!needsRefresh) return;

            needsRefresh = false;
            Refresh();
        }

        private void Refresh()
        {
            shownLevel = stats.Level;
            shownExperience = stats.Experience;
            shownHealth = stats.Health.Current;

            Set(classText, stats.ClassName.ToUpper());
            Set(levelText, $"Lv {stats.Level}");

            float maxHealth = stats.Get(StatType.MAX_HEALTH);
            float maxMana = stats.Get(StatType.MAX_MANA);

            Set(healthText, $"{Round(stats.Health.Current)}/{Round(maxHealth)}");
            Set(manaText, $"{Round(stats.Mana.Current)}/{Round(maxMana)}");
            SetFill(healthFill, stats.Health.Current, maxHealth);
            SetFill(manaFill, stats.Mana.Current, maxMana);

            Set(experienceText, $"XP {Round(stats.Experience)}/{Round(stats.ExperienceToNextLevel)}");
            SetFill(experienceFill, stats.Experience, stats.ExperienceToNextLevel);

            Set(strengthText, Round(stats.Get(StatType.STRENGTH)));
            Set(magicText, Round(stats.Get(StatType.MAGIC)));
            Set(agilityText, Round(stats.Get(StatType.AGILITY)));
            Set(vitalityText, Round(stats.Get(StatType.VITALITY)));

            Set(attackText, Round(stats.Get(StatType.ATTACK)));
            Set(magicAttackText, Round(stats.Get(StatType.MAGIC_ATTACK)));
            Set(defenseText, Round(stats.Get(StatType.DEFENSE)));
            Set(magicDefenseText, Round(stats.Get(StatType.MAGIC_DEFENSE)));
            Set(critText, $"{Round(stats.Get(StatType.CRIT_CHANCE))}%");
            Set(speedText, Round(stats.Get(StatType.SPEED)));
        }

        // Display rounding only - the real values keep their decimals
        private static string Round(float value) => Mathf.RoundToInt(value).ToString();

        // Skips empty slots so a missing label doesn't crash the whole sheet
        private static void Set(TMP_Text label, string text)
        {
            if (label != null) label.text = text;
        }

        private static void SetFill(Image fill, float current, float max)
        {
            if (fill != null) fill.fillAmount = max > 0f ? Mathf.Clamp01(current / max) : 0f;
        }
    }
}