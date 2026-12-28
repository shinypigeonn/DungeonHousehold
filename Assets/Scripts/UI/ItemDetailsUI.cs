using System;
using System.Collections.Generic;
using DungeonHousehold.Stats;
using TMPro;
using UnityEngine;

namespace DungeonHousehold.UI
{
    public enum CompareMode
    {
        NONE,       // just list the item's bonuses
        EQUIP,      // "what if I put this on?" (replacing what's in its slot)
        UNEQUIP     // "what if I take this off?"
    }

    // The item info box under the inventory: name, slot + price, stat lines, action hint.
    public class ItemDetailsUI : MonoBehaviour
    {
        [Serializable]
        private class StatRow
        {
            public GameObject root;   // the row object (hidden when unused)
            public TMP_Text label;    // left text, e.g. DEF
            public TMP_Text value;    // right text, e.g. 16 -> 19 +3
        }

        [SerializeField] private StatsComponent hero;

        [Header("Texts")]
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private TMP_Text infoText;        // e.g. HEAD - 30 G
        [SerializeField] private TMP_Text descriptionText; // optional
        [SerializeField] private TMP_Text actionText;      // e.g. CLICK TO EQUIP
        [SerializeField] private StatRow[] statRows;

        [Header("Look")]
        [SerializeField] private string emptyMessage = "Hover an item";
        [SerializeField] private Color betterColor = new Color32(0x7F, 0xD1, 0x8B, 0xFF);
        [SerializeField] private Color worseColor = new Color32(0xFF, 0x8A, 0x80, 0xFF);

        public Item ShownItem { get; private set; }

        readonly List<(string label, string value)> lines = new List<(string, string)>();

        private void Start()
        {
            if (ShownItem == null) Clear();
        }

        public void Show(Item item, string action, CompareMode compare)
        {
            if (item == null)
            {
                Clear();
                return;
            }

            ShownItem = item;

            SetText(nameText, item.Name);
            SetText(infoText, item.IsConsumable
                ? $"ITEM - {item.Price} G"
                : $"{StatNames.Slot(item.Slot)} - {item.Price} G");
            SetText(descriptionText, item.Description);
            SetText(actionText, action);

            BuildLines(item, compare);
            FillRows();
        }

        public void Clear()
        {
            ShownItem = null;

            SetText(nameText, emptyMessage);
            SetText(infoText, "");
            SetText(descriptionText, "");
            SetText(actionText, "");

            lines.Clear();
            FillRows();
        }

        // ---------- Building the stat lines ----------

        void BuildLines(Item item, CompareMode compare)
        {
            lines.Clear();

            if (item.IsConsumable)
            {
                if (item.HealAmount > 0f) lines.Add(("HEAL", $"+{Mathf.RoundToInt(item.HealAmount)} HP"));
                if (item.ManaAmount > 0f) lines.Add(("MANA", $"+{Mathf.RoundToInt(item.ManaAmount)} MP"));
                return;
            }

            if (compare != CompareMode.NONE && hero != null && hero.Stats != null)
            {
                AddComparisonLines(item, compare);
                if (lines.Count > 0) return;
            }

            AddPlainModifierLines(item);
        }

        // Compares EVERY stat, so derived changes show too (+5 STR also raises ATK)
        void AddComparisonLines(Item item, CompareMode compare)
        {
            CharacterStats current = hero.Stats;
            CharacterStats preview = compare == CompareMode.EQUIP
                ? current.CreatePreview(item, hero.Equipment.Get(item.Slot))
                : current.CreatePreview(null, item);

            // Attack, defense and health go first when there are fewer rows than changed stats
            foreach (StatType type in OrderedForRows(StatNames.DisplayOrder))
            {
                float before = current.Get(type);
                float after = preview.Get(type);

                int difference = Mathf.RoundToInt(after) - Mathf.RoundToInt(before);
                if (difference == 0) continue;

                string sign = difference > 0 ? "+" : "";
                string colour = ColorUtility.ToHtmlStringRGB(difference > 0 ? betterColor : worseColor);
                string value = $"{StatNames.Value(type, before)} -> {StatNames.Value(type, after)} " +
                               $"<color=#{colour}>{sign}{difference}</color>";

                lines.Add((StatNames.Short(type), value));
            }
        }

        static readonly StatType[] Priority =
        {
            StatType.ATTACK, StatType.DEFENSE, StatType.MAGIC_DEFENSE, StatType.MAX_HEALTH, StatType.MAGIC_ATTACK,
            StatType.STRENGTH, StatType.VITALITY, StatType.MAGIC, StatType.AGILITY
        };

        IEnumerable<StatType> OrderedForRows(IEnumerable<StatType> normalOrder)
        {
            if (statRows == null || statRows.Length >= 8) return normalOrder;

            var ordered = new List<StatType>(Priority);
            foreach (StatType type in normalOrder) if (!ordered.Contains(type)) ordered.Add(type);
            return ordered;
        }

        // Fallback: the item's own bonuses, e.g. "+5" STR, "+20%" ATK
        void AddPlainModifierLines(Item item)
        {
            foreach (var mod in item.Modifiers)
            {
                string value = "";
                if (mod.FlatValue != 0f) value += $"{(mod.FlatValue > 0 ? "+" : "")}{Mathf.RoundToInt(mod.FlatValue)} ";
                if (mod.PercentValue != 0f) value += $"{(mod.PercentValue > 0 ? "+" : "")}{Mathf.RoundToInt(mod.PercentValue)}%";

                lines.Add((StatNames.Short(mod.Type), value.Trim()));
            }
        }

        void FillRows()
        {
            if (statRows == null) return;

            for (int i = 0; i < statRows.Length; i++)
            {
                var row = statRows[i];
                bool used = i < lines.Count;

                if (row.root != null) row.root.SetActive(used);
                if (!used) continue;

                SetText(row.label, lines[i].label);
                SetText(row.value, lines[i].value);
            }
        }

        static void SetText(TMP_Text label, string text)
        {
            if (label != null) label.text = text;
        }
    }
}
