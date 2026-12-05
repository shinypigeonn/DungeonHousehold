using UnityEngine;

namespace DungeonHousehold.Stats
{
    // TEMPORARY: put on any GameObject in your test scene, press Play, read the Console.
    public class StatsDebugTest : MonoBehaviour
    {
        void Start()
        {
            var warrior = new CharacterStats(CharacterStatsData.Warrior);
            var equipment = new Equipment(warrior);

            Log("Level 1 warrior", warrior);

            var sword = new Item("Iron Sword", EquipmentSlots.HAND_RIGHT)
                .AddFlat(StatType.STRENGTH, 5)
                .AddPercent(StatType.ATTACK, 20);

            equipment.Equip(sword);
            Log("With Iron Sword", warrior);

            warrior.LevelUp();
            Log("Level 2", warrior);

            equipment.Unequip(EquipmentSlots.HAND_RIGHT);
            Log("Sword removed", warrior);
        }

        static void Log(string title, CharacterStats s)
        {
            Debug.Log($"--- {title} ({s.ClassName}, level {s.Level}) ---\n" +
                      $"STR {s.Get(StatType.STRENGTH)}  MAG {s.Get(StatType.MAGIC)}  " +
                      $"AGI {s.Get(StatType.AGILITY)}  VIT {s.Get(StatType.VITALITY)}\n" +
                      $"HP {s.Health.Current}/{s.Get(StatType.MAX_HEALTH)}  " +
                      $"MP {s.Mana.Current}/{s.Get(StatType.MAX_MANA)}\n" +
                      $"ATK {s.Get(StatType.ATTACK)}  MATK {s.Get(StatType.MAGIC_ATTACK)}  " +
                      $"DEF {s.Get(StatType.DEFENSE)}  MDEF {s.Get(StatType.MAGIC_DEFENSE)}  " +
                      $"CRIT {s.Get(StatType.CRIT_CHANCE)}%  SPD {s.Get(StatType.SPEED)}");
        }
    }
}
