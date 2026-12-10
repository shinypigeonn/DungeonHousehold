using UnityEngine;

namespace DungeonHousehold.Stats
{
    public enum CharacterClass
    {
        WARRIOR,
        GOBLIN,
        MAGE,
        ROGUE
    }

    public class StatsComponent : MonoBehaviour
    {
        [SerializeField] private CharacterClass characterClass = CharacterClass.WARRIOR;
        [SerializeField, Range(1, 20)] private int startingLevel;
        
        // Other scripts read from these, not changing them though
        public CharacterStats Stats { get; private set; }
        public Equipment Equipment { get; private set; }
        
        // We set the stats before the game starts so they exsist before the other scripts read them
        private void Awake()
        {
            CharacterStatsData data = GetData(characterClass);

            Stats = new CharacterStats(data, startingLevel);
            Equipment = new Equipment(Stats);
        }

        private static CharacterStatsData GetData(CharacterClass characterClass)
        {
            switch (characterClass)
            {
                case CharacterClass.WARRIOR: return CharacterStatsData.Warrior;
                case CharacterClass.GOBLIN:  return CharacterStatsData.Goblin;
                case CharacterClass.MAGE:    return CharacterStatsData.Mage;
                case CharacterClass.ROGUE:   return CharacterStatsData.Rogue;
                default:                     return CharacterStatsData.Default;
            }
        }
    }
}