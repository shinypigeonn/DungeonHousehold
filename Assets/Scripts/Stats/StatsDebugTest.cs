using UnityEngine;

namespace DungeonHousehold.Stats
{
    // TEMPORARY: drag a GameObject with a StatsComponent into the Target slot, press Play, read the Console.
    public class StatsDebugTest : MonoBehaviour
    {
        [SerializeField] private StatsComponent target;

        void Start()
        {
            if (target == null)
            {
                Debug.LogWarning("StatsDebugTest: no target assigned");
                return;
            }

            var stats = target.Stats;
            var equipment = target.Equipment;

            Log($"{target.name} at start", stats);

            var sword = new Item("Iron Sword", EquipmentSlots.HAND_RIGHT)
                .AddFlat(StatType.STRENGTH, 5)
                .AddPercent(StatType.ATTACK, 20);

            equipment.Equip(sword);
            Log("With Iron Sword", stats);

            stats.LevelUp();
            Log("After level up", stats);

            equipment.Unequip(EquipmentSlots.HAND_RIGHT);
            Log("Sword removed", stats);
        }

        static void Log(string title, CharacterStats s)
        {
            Debug.Log($"--- {title} ({s.ClassName}, level {s.Level}) ---\n" +
                      $"STR {s.Get(StatType.STRENGTH)}  MAG {s.Get(StatType.MAGIC)}  " +
                      $"AGI {s.Get(StatType.AGILITY)}  VIT {s.Get(StatType.VITALITY)}\n" +
                      $"HP {s.Health.Current}/{s.Get(StatType.MAX_HEALTH)}  " +
                      $"MP {s.Mana.Current}/{s.Get(StatType.MAX_MANA)}\n" +
                      $"ATK {s.Get(StatType.ATTACK):0.#}  MATK {s.Get(StatType.MAGIC_ATTACK)}  " +
                      $"DEF {s.Get(StatType.DEFENSE)}  MDEF {s.Get(StatType.MAGIC_DEFENSE)}  " +
                      $"CRIT {s.Get(StatType.CRIT_CHANCE)}%  SPD {s.Get(StatType.SPEED)}");
        }
    }
}