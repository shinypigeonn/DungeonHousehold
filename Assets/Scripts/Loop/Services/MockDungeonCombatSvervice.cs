using UnityEngine;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Loop.Services
{
    public class MockDungeonCombatService : MonoBehaviour, IDungeonCombatService
    {
        public ExpeditionResult ExecuteExpedition(ExpeditionRequest request)
        {
            var snap = request.adventurerSnapshot;
            float totalPower = snap.attackPower + snap.defensePower;

            // Continuous prep buff: 0.0 prep = +0% power, 1.0 prep = +25% power buffer
            float prepPowerMultiplier = 1.0f + (request.prepQualityNormalized * 0.25f);
            totalPower *= prepPowerMultiplier;

            // Power targets: Tier 1 = 15, Tier 2 = 28, Tier 3 = 52
            float targetPower = request.tierIndex switch
            {
                1 => 15f,
                2 => 28f,
                3 => 52f,
                _ => 20f
            };

            float powerRatio = totalPower / targetPower;
            var result = new ExpeditionResult();
            var log = new System.Text.StringBuilder();

            log.AppendLine($"--- Embarking on Tier {request.tierIndex} (3 Rooms) ---");
            if (request.prepQualityNormalized > 0.05f)
            {
                log.AppendLine($"[Prep Provisions Active: Quality {request.prepQualityNormalized * 100:F0}% | Power Buff: +{(prepPowerMultiplier - 1f) * 100:F0}%]");
            }

            int roomsCleared = 0;
            float accumulatedDamage = 0f;

            // Simulate 3 rooms against 1 enemy per room
            for (int room = 1; room <= 3; room++)
            {
                float roomDifficultyFactor = 0.85f + (room * 0.15f); // Room 1: 1.0x, Room 2: 1.15x, Room 3: 1.30x
                float winOdds = (powerRatio / roomDifficultyFactor) * snap.healthNormalized;

                // Roll with slight randomness
                float roll = Random.Range(0.85f, 1.15f) * winOdds;

                if (roll >= 0.75f)
                {
                    roomsCleared++;
                    float roomDamage = Mathf.Clamp(0.30f / powerRatio, 0.04f, 0.25f);
                    accumulatedDamage += roomDamage;
                    log.AppendLine($"Room {room}: Defeated enemy! (Damage: -{roomDamage * 100:F0}% HP)");
                }
                else
                {
                    accumulatedDamage += 0.35f;
                    log.AppendLine($"Room {room}: Defeated! Forced to retreat.");
                    break;
                }
            }

            result.roomsCleared = roomsCleared;
            result.survived = roomsCleared > 0 && (snap.healthNormalized - accumulatedDamage > 0.01f);
            result.healthLost = accumulatedDamage;

            // Continuous energy drain: 0.0 prep = 45% drain, 1.0 prep = 20% drain
            result.energyConsumed = Mathf.Lerp(0.45f, 0.20f, request.prepQualityNormalized);

            // Continuous gear durability loss: rougher fights and lower prep cause more wear and tear
            float wearAndTear = 0.12f + (accumulatedDamage * 0.35f) - (request.prepQualityNormalized * 0.06f);
            result.durabilityLost = Mathf.Clamp(wearAndTear, 0.05f, 0.40f);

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