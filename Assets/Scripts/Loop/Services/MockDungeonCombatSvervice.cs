using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;
using UnityEngine;

namespace DungeonHousehold.Loop.Services
{
    public class MockDungeonCombatService : MonoBehaviour, IDungeonCombatService
    {
        public ExpeditionResult ExecuteExpedition(ExpeditionRequest request)
        {
            var snap = request.adventurerSnapshot;
            float totalPower = snap.attackPower + snap.defensePower;

            // Prep supplies give a 20% effective power boost and halve energy drain
            if (request.hasPrepSupplies)
            {
                totalPower *= 1.2f;
            }

            // Power targets: Tier 1 = 12, Tier 2 = 25, Tier 3 = 50
            float targetPower = request.tierIndex switch
            {
                1 => 12f,
                2 => 25f,
                3 => 50f,
                _ => 15f
            };

            float powerRatio = totalPower / targetPower;
            var result = new ExpeditionResult();
            var log = new System.Text.StringBuilder();

            log.AppendLine($"--- Embarking on Tier {request.tierIndex} (3 Rooms) ---");
            if (request.hasPrepSupplies) log.AppendLine("[Prep Buff Active: Trail Rations Consumed]");

            int roomsCleared = 0;
            float accumulatedDamage = 0f;

            // Simulate 3 rooms against 1 enemy per room
            for (int room = 1; room <= 3; room++)
            {
                float roomDifficultyFactor = 0.8f + (room * 0.15f); // Room 1: 0.95x, Room 2: 1.1x, Room 3: 1.25x
                float winOdds = (powerRatio / roomDifficultyFactor) * snap.healthNormalized;

                // Stat roll with slight randomness
                float roll = Random.Range(0.85f, 1.15f) * winOdds;

                if (roll >= 0.75f)
                {
                    roomsCleared++;
                    float roomDamage = Mathf.Clamp(0.35f / powerRatio, 0.05f, 0.25f);
                    accumulatedDamage += roomDamage;
                    log.AppendLine($"Room {room}: Defeated enemy! (Damage taken: -{roomDamage * 100:F0}%)");
                }
                else
                {
                    accumulatedDamage += 0.4f;
                    log.AppendLine($"Room {room}: Defeated by enemy! Retreated from dungeon.");
                    break;
                }
            }

            result.roomsCleared = roomsCleared;
            result.survived = roomsCleared > 0 && (snap.healthNormalized - accumulatedDamage > 0.01f);
            result.healthLost = accumulatedDamage;
            result.energyConsumed = request.hasPrepSupplies ? 0.2f : 0.45f;

            // Gear can break if combat was rough
            result.gearDamaged = Random.value < 0.2f;

            if (result.survived && roomsCleared == 3)
            {
                result.goldEarned = request.tierIndex * 40 + Random.Range(5, 15);
                result.lootItemCount = Random.Range(1, 3);
                log.AppendLine($"<color=green>DUNGEON CLEARED! Looted {result.goldEarned} Gold and {result.lootItemCount} item(s).</color>");
            }
            else
            {
                result.goldEarned = roomsCleared * 10;
                result.lootItemCount = 0;
                log.AppendLine($"<color=orange>EXPEDITION FAILED. Escaped with {result.goldEarned} Gold.</color>");
            }

            result.combatLog = log.ToString();
            return result;
        }
    }
}