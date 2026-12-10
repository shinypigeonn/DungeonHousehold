namespace DungeonHousehold.Stats
{
    // TEMPORARY mock data. Can become a ScriptableObject later so designers edit it in the Inspector.
    public class CharacterStatsData
    {
        public string ClassName;

        public float Strength;
        public float Magic;
        public float Agility;
        public float Vitality;

        public float StrengthPerLevel;
        public float MagicPerLevel;
        public float AgilityPerLevel;
        public float VitalityPerLevel;

        public static CharacterStatsData Default => new CharacterStatsData
        {
            ClassName = "Adventurer",
            Strength = 10, Magic = 10, Agility = 10, Vitality = 10,
            StrengthPerLevel = 1, MagicPerLevel = 1, AgilityPerLevel = 1, VitalityPerLevel = 1
        };

        public static CharacterStatsData Warrior => new CharacterStatsData
        {
            ClassName = "Warrior",
            Strength = 14, Magic = 4, Agility = 8, Vitality = 14,
            StrengthPerLevel = 2, MagicPerLevel = 0, AgilityPerLevel = 1, VitalityPerLevel = 2
        };

        public static CharacterStatsData Mage => new CharacterStatsData
        {
            ClassName = "Mage",
            Strength = 4, Magic = 16, Agility = 8, Vitality = 8,
            StrengthPerLevel = 0, MagicPerLevel = 3, AgilityPerLevel = 1, VitalityPerLevel = 1
        };

        public static CharacterStatsData Rogue => new CharacterStatsData
        {
            ClassName = "Rogue",
            Strength = 10, Magic = 6, Agility = 16, Vitality = 10,
            StrengthPerLevel = 1, MagicPerLevel = 0, AgilityPerLevel = 2, VitalityPerLevel = 1
        };

        public static CharacterStatsData Goblin => new CharacterStatsData
        {
            ClassName = "Goblin",
            Strength = 8, Magic = 2, Agility = 10, Vitality = 6,
            StrengthPerLevel = 1, MagicPerLevel = 0, AgilityPerLevel = 1, VitalityPerLevel = 1
        };
    }
}
