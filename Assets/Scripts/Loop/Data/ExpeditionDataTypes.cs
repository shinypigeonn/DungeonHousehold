using System;
using DungeonHousehold.Advisor.Data;
using UnityEngine;

namespace DungeonHousehold.Loop.Data
{
    public enum GamePhase
    {
        HomePrep,            // Overnight at home (adventurer rests / home simulation runs)
        ExpeditionPlanning,  // Advisor is open, player decides what to do
        DungeonRun,          // Combat is being resolved
        ExpeditionPayout,    // Results / loot are shown
        GameOverVictory,
        GameOverDefeat
    }

    [Serializable]
    public struct ExpeditionRequest
    {
        public int tierIndex;
        public DungeonTierInfo tier;                 // Full tier data so the combat service has no hard-coded numbers
        public AdventurerSnapshot adventurerSnapshot;
        [Range(0f, 1f)] public float prepQualityNormalized; // 0 = none, 1.0 = trail rations & prep buffs
    }

    [Serializable]
    public struct ExpeditionResult
    {
        public bool survived;
        public int roomsCleared;       // 0 to 3
        public int goldEarned;
        public int lootItemCount;      // Placeholder: the loot/stats system will replace this with real item instances
        public double xpEarned;                // Applied to the hero by IAdventurerStateWriter
        public int healthPotionsConsumed;      // From the hero's OWN stock (potions lent by rations are already subtracted)
        public int manaPotionsConsumed;
        [Range(0f, 1f)] public float healthLost;
        [Range(0f, 1f)] public float energyConsumed;
        [Range(0f, 1f)] public float durabilityLost; // Continuous gear wear & tear
        public string combatLog;
    }
}
