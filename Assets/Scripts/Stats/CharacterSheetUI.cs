using UnityEngine;
using TMPro;

namespace DungeonHousehold.Stats
{
    public class CharacterSheetUI : MonoBehaviour
    {
        [SerializeField] private StatsComponent target;
        
        // --- HEADER text fields ---
        [Header("Character info")]
 		[SerializeField] private TMP_Text classText;
        [SerializeField] private TMP_Text levelText;

		[Header("Vitals")]
        [SerializeField] private TMP_Text healthText;
        [SerializeField] private TMP_Text manaText;

        // --- Attributes ---
        [Header("Attributes")] 
		[SerializeField] private TMP_Text strengthText;
        [SerializeField] private TMP_Text magicText;
        [SerializeField] private TMP_Text vitalityText;
        [SerializeField] private TMP_Text agilityText;

        // --- Combat ---
		[Header("Combat")]
        [SerializeField] private TMP_Text attackText;
        [SerializeField] private TMP_Text magicAttackText;
        [SerializeField] private TMP_Text defenseText;
        [SerializeField] private TMP_Text magicDefenseText;
        [SerializeField] private TMP_Text critText;
        [SerializeField] private TMP_Text speedText;
	
        CharacterStats stats;
        bool needsRefresh;

		private void Start()
        {
            if (target == null)
            {
                Debug.LogWarning("CharacterSheetUI: no target assigned", this);
                return;
            }

            stats = target.Stats;

            stats.StatChanged += OnStatChanged;
            stats.LevelChanged += OnLevelChanged;
            stats.Health.Changed += OnVitalChanged;
            stats.Mana.Changed += OnVitalChanged;

            needsRefresh = true;
        }

        // Always sign off again, or a destroyed UI gets called later
        private void OnDestroy()
        {
            if (stats == null) return;

            stats.StatChanged -= OnStatChanged;
            stats.LevelChanged -= OnLevelChanged;
            stats.Health.Changed -= OnVitalChanged;
            stats.Mana.Changed -= OnVitalChanged;
        }

        // Events only raise a flag - many events in one frame = one redraw
        private void OnStatChanged(Stat stat) => needsRefresh = true;
        private void OnLevelChanged(int level) => needsRefresh = true;
        private void OnVitalChanged(Vital vital) => needsRefresh = true;

        private void LateUpdate()
        {
            if (!needsRefresh || stats == null) return;

            needsRefresh = false;
            Refresh();
        }

        private void Refresh()
        {
            Set(classText, stats.ClassName);
            Set(levelText, $"Level {stats.Level}");

            Set(healthText, $"{Round(stats.Health.Current)} / {Round(stats.Get(StatType.MAX_HEALTH))}");
            Set(manaText, $"{Round(stats.Mana.Current)} / {Round(stats.Get(StatType.MAX_MANA))}");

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
    }
}