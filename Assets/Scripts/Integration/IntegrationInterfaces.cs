using System;
using DungeonHousehold.Stats;

namespace DungeonHousehold.Integration
{
    // The adapters talk to each other only through these small interfaces (and the loop's own interfaces), never through each
    // other's classes. Any of them can be swapped for another implementation without touching the others.

    /// <summary>Hero vitals at one moment (used to guarantee that a night of sleep always helps).</summary>
    public struct HeroVitalsSnapshot
    {
        public float healthPercent;   // 0..100
        public int armor;             // 0..100
        public float energy;          // 0..1
    }

    /// <summary>Keeps the stats system's hero and the fighter's hero in step (HP, XP, level, gear, bag).</summary>
    public interface IHeroStatsLink
    {
        event Action OnChanged;
        bool Locked { get; }
        StatsComponent Stats { get; }
        PlayerInventoryComponent Inventory { get; }
        bool IsLinked { get; }
        float HealthFraction { get; }
        int Level { get; }
        float TotalExperience { get; }
        void SetHealthFraction(float fraction);
        void RefillMana();
        void AddExperience(double amount);
        void Flush();
        void Push();
        void LockForExpedition();
        void PullAfterExpedition(double xpEarned);
        void ResetHero();
    }

    /// <summary>The fighter (the combat system's hero) as the rest of the integration sees it.</summary>
    public interface IHeroFighter
    {
        AutoBattler.PlayerBattler Player { get; }
        int HeroLevel { get; }
        double HeroTotalXp { get; }
        void SyncNow();
        void EnsureAlive();
        void RecoverOvernight(float restQuality, float maintenanceQuality, float recoveryMultiplier);
        HeroVitalsSnapshot CaptureVitals();
        void EnsureMinimumRecovery(in HeroVitalsSnapshot before, float restQuality, float maintenanceQuality, float recoveryMultiplier);
    }

    /// <summary>What the animated expedition asks the combat system: its forecast (to detect drift) and what a run costs the hero.</summary>
    public interface ICombatForecast
    {
        AutoBattler.PlayerBattler Player { get; }
        int ForecastStagesCleared(AutoBattler.PlayerBattler.PlayerSnapshot start, int seed);
        float EnergyPerRun { get; }
        /// <summary>How many potions a fully prepared run carries.</summary>
        int PotionsPerRun { get; }
    }
}
