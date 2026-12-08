using DungeonHousehold.Advisor.Data;
using System;
using UnityEngine;

namespace DungeonHousehold.Loop.Data
{
    public enum GamePhase
    {
        HomePrep,           // Adventurer autonomous at home, player manages gear/objects
        ExpeditionPlanning, // Advisor calculates recommendation, player decides
        DungeonRun,         // Automated 3-room combat
        ExpeditionPayout,   // Loot awarded, needs decayed, loop resets
        GameOverVictory,    // Cleared Tier 3
        GameOverDefeat      // 0 Gold + Broken adventurer
    }

    [Serializable]
    public struct ExpeditionRequest
    {
        public int tierIndex;
        public AdventurerSnapshot adventurerSnapshot;
        public bool hasPrepSupplies; // Did player buy rations/potions before leaving?
    }

    [Serializable]
    public struct ExpeditionResult
    {
        public bool survived;
        public int roomsCleared;       // 0 to 3
        public int goldEarned;
        public int lootItemCount;
        [Range(0f, 1f)] public float healthLost;
        [Range(0f, 1f)] public float energyConsumed;
        public bool gearDamaged;
        public string combatLog;
    }
}