namespace DungeonHousehold.Stats
{
    // Short display names for the UI, all in one place
    public static class StatNames
    {
        // The order stats are listed in tooltips
        public static readonly StatType[] DisplayOrder =
        {
            StatType.STRENGTH, StatType.MAGIC, StatType.AGILITY, StatType.VITALITY,
            StatType.MAX_HEALTH, StatType.MAX_MANA,
            StatType.ATTACK, StatType.MAGIC_ATTACK,
            StatType.DEFENSE, StatType.MAGIC_DEFENSE,
            StatType.CRIT_CHANCE, StatType.SPEED
        };

        public static string Short(StatType type)
        {
            switch (type)
            {
                case StatType.STRENGTH: return "STR";
                case StatType.MAGIC: return "MAG";
                case StatType.AGILITY: return "AGI";
                case StatType.VITALITY: return "VIT";
                case StatType.MAX_HEALTH: return "MAX HP";
                case StatType.MAX_MANA: return "MAX MP";
                case StatType.ATTACK: return "ATK";
                case StatType.MAGIC_ATTACK: return "M.ATK";
                case StatType.DEFENSE: return "DEF";
                case StatType.MAGIC_DEFENSE: return "M.DEF";
                case StatType.CRIT_CHANCE: return "CRIT";
                case StatType.SPEED: return "SPD";
                default: return type.ToString();
            }
        }

        public static string Slot(EquipmentSlots slot)
        {
            switch (slot)
            {
                case EquipmentSlots.HEAD: return "HEAD";
                case EquipmentSlots.CHEST: return "CHEST";
                case EquipmentSlots.HAND_LEFT: return "L.HAND";
                case EquipmentSlots.HAND_RIGHT: return "R.HAND";
                case EquipmentSlots.LEGS: return "LEGS";
                case EquipmentSlots.FEET: return "FEET";
                default: return slot.ToString();
            }
        }

        // Rounded for display; crit gets a % sign
        public static string Value(StatType type, float value)
        {
            int rounded = (int)System.Math.Round(value);
            return type == StatType.CRIT_CHANCE ? $"{rounded}%" : rounded.ToString();
        }
    }
}
