using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Mocks
{
    /// <summary>
    /// TEMPORARY stand-in for the stats-driven combat resolver.
    /// It also implements ICombatOddsEstimator using the SAME maths as the simulation, so the advisor's
    /// win probability is exactly what a run will roll. 
    /// </summary>
    public class MockDungeonCombatService : MonoBehaviour, IDungeonCombatService, ICombatOddsEstimator
    {
        private const int RoomsPerDungeon = 3;
        private const float PrepPowerBonus = 0.25f;     // +25% power at full prep
        private const float RollMin = 0.85f;
        private const float RollMax = 1.15f;
        private const float ClearThreshold = 0.75f;     // a room is cleared when roll * winOdds >= this

        private static float DurabilityPowerFactor(float durability)
            => Mathf.Lerp(0.7f, 1f, Mathf.Clamp01(durability / 0.5f)); // worn gear (<50%) weakens you, down to -30%

        private static float PowerRatio(in AdventurerSnapshot a, float targetPower, float prepQuality)
        {
            float power = a.TotalPower
                          * (1f + Mathf.Clamp01(prepQuality) * PrepPowerBonus)
                          * DurabilityPowerFactor(a.gearDurabilityNormalized);
            return power / targetPower;
        }

        private static float RoomDifficulty(int room) => 0.85f + room * 0.15f; // 1.00x, 1.15x, 1.30x

        // Note: health is the health at the START of the run for every room (damage taken is applied afterwards).
        private static float RoomWinOdds(float powerRatio, int room, float health)
            => (powerRatio / RoomDifficulty(room)) * health;

        /// <summary>Exact probability that roll(U[0.85,1.15]) * winOdds reaches the clear threshold.</summary>
        private static float RoomClearProbability(float winOdds)
        {
            if (winOdds <= 0f) return 0f;
            float neededRoll = ClearThreshold / winOdds;
            return Mathf.Clamp01((RollMax - neededRoll) / (RollMax - RollMin));
        }

        // ICombatOddsEstimator

        public float EstimateWinProbability(in AdventurerSnapshot adventurer, in DungeonTierInfo tier, float prepQuality)
        {
            if (tier.recommendedCombatPower <= 0f) return 0f;

            float ratio = PowerRatio(adventurer, tier.recommendedCombatPower, prepQuality);
            float probability = 1f;
            for (int room = 1; room <= RoomsPerDungeon; room++)
                probability *= RoomClearProbability(RoomWinOdds(ratio, room, adventurer.healthNormalized));
            return probability;
        }

        // IDungeonCombatService

        public ExpeditionResult ExecuteExpedition(ExpeditionRequest request)
        {
            AdventurerSnapshot snap = request.adventurerSnapshot;
            float prep = Mathf.Clamp01(request.prepQualityNormalized);
            float targetPower = request.tier.recommendedCombatPower > 0f ? request.tier.recommendedCombatPower : 20f;
            float powerRatio = PowerRatio(snap, targetPower, prep);

            var result = new ExpeditionResult();
            var log = new System.Text.StringBuilder();

            log.AppendLine($"--- Embarking on {(string.IsNullOrEmpty(request.tier.tierName) ? "Tier " + request.tierIndex : request.tier.tierName)} ({RoomsPerDungeon} Rooms) ---");
            if (prep > 0.05f)
                log.AppendLine($"[Prep Provisions Active: Quality {prep * 100:F0}% | Power Buff: +{prep * PrepPowerBonus * 100:F0}%]");

            int roomsCleared = 0;
            float accumulatedDamage = 0f;

            for (int room = 1; room <= RoomsPerDungeon; room++)
            {
                float winOdds = RoomWinOdds(powerRatio, room, snap.healthNormalized);
                float roll = Random.Range(RollMin, RollMax) * winOdds;

                if (roll >= ClearThreshold)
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
            result.healthLost = Mathf.Clamp01(accumulatedDamage);

            // Continuous energy drain: no prep = 45% drain, full prep = 20% drain
            result.energyConsumed = Mathf.Lerp(0.45f, 0.20f, prep);

            // Continuous gear wear: rougher fights and lower prep cause more wear and tear
            float wearAndTear = 0.12f + (accumulatedDamage * 0.35f) - (prep * 0.06f);
            result.durabilityLost = Mathf.Clamp(wearAndTear, 0.05f, 0.40f);

            if (result.survived && roomsCleared == RoomsPerDungeon)
            {
                int baseGold = request.tier.expectedGoldReward > 0 ? request.tier.expectedGoldReward : request.tierIndex * 40;
                result.goldEarned = Mathf.RoundToInt(baseGold * Random.Range(0.9f, 1.1f));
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
