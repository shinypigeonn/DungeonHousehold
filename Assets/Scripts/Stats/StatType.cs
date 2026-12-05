namespace DungeonHousehold.Stats
{
    public enum StatType
    {
        // Primary (base attributes) - set by class + level
        STRENGTH,
        MAGIC,
        AGILITY,
        VITALITY,

        // Derived - calculated from the primaries, can also get modifiers from items
        MAX_HEALTH,
        MAX_MANA,
        ATTACK,
        MAGIC_ATTACK,
        DEFENSE,
        MAGIC_DEFENSE,
        CRIT_CHANCE, // in percent, 10 = 10%
        SPEED        // turn order in the auto battler
    }
}
