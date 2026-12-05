namespace DungeonHousehold.Stats
{
    public class StatModifier
    {
        public readonly StatType Type;

        public readonly float FlatValue;
        public readonly float PercentValue; // 20 = +20%
        public readonly object Source;      // who added it (an item, a buff...) so it can be removed later

        public float TimeLeft; // 0 = permanent

        public bool IsTimed => TimeLeft > 0f;

        public StatModifier(StatType type, float flatValue, float percentValue, object source, float duration = 0f)
        {
            Type = type;
            FlatValue = flatValue;
            PercentValue = percentValue;
            Source = source;
            TimeLeft = duration;
        }

        public static StatModifier Flat(StatType type, float value, object source, float duration = 0f)
        {
            return new StatModifier(type, value, 0f, source, duration);
        }

        public static StatModifier Percent(StatType type, float percent, object source, float duration = 0f)
        {
            return new StatModifier(type, 0f, percent, source, duration);
        }
    }
}
