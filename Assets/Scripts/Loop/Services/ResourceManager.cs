using System;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Loop.Services
{
    /// <summary>
    /// Single authority for gold and time (days). (The hero's prep for a run is its potions: see PotionStock.)
    /// Time has a price: every day that passes costs upkeep. If it can't be paid the adventurer
    /// recovers more slowly.
    /// </summary>
    public class ResourceManager : MonoBehaviour, IResourceLedger, IRewardScaler, IResettable
    {
        [Header("Starting Economy")]
        [SerializeField, Min(0)] private int startingGold = 120;

        [Header("Reward Tuning (balance)")]
        [Tooltip("The combat rewards are tuned for a 50-stage dungeon crawl; this scales the GOLD an expedition pays out so gear prices matter.")]
        [SerializeField, Min(0f)] private float goldRewardScale = 0.08f;
        [Tooltip("Scales the XP an expedition pays out so levels come at a pace the game loop can keep up with.")]
        [SerializeField, Min(0f)] private float xpRewardScale = 0.07f;

        [Header("Time Pressure (Upkeep)")]
        [Tooltip("Gold charged for every day that passes (food & rent).")]
        [SerializeField, Min(0)] private int dailyUpkeep = 2;
        [Tooltip("The advisor won't recommend purchases that leave less than (upkeep x this) gold.")]
        [SerializeField, Min(0)] private int reserveDays = 3;
        [Tooltip("Overnight recovery multiplier on days the upkeep could not be paid.")]
        [Range(0f, 1f)]
        [SerializeField] private float unpaidRecoveryMultiplier = 0.25f;

        [Header("Win / Lose")]
        [SerializeField, Min(1)] private int finalTier = 3;
        [Tooltip("Health or gear durability at/below this counts as 'broken'.")]
        [Range(0f, 0.5f)]
        [SerializeField] private float brokenThreshold = 0.25f;
        [Tooltip("Defeat needs this many consecutive unpaid days while broke and broken.")]
        [SerializeField, Min(1)] private int defeatUnpaidStreak = 2;

        [Header("State (Runtime)")]
        [SerializeField] private int currentGold;
        [SerializeField] private int currentDay = 1;
        [SerializeField] private int unpaidStreak;
        [SerializeField] private bool lastUpkeepPaid = true;

        public event Action<int> OnGoldChanged;
        public event Action<int> OnDayAdvanced;
        /// <summary>(paidInFull, amountActuallyPaid)</summary>
        public event Action<bool, int> OnUpkeepCharged;

        public int CurrentGold => currentGold;
        public float GoldRewardScale => goldRewardScale;
        public float XpRewardScale => xpRewardScale;

        /// <summary>Gold paid for a raw combat reward (at least 1 when anything was earned).</summary>
        public int ScaleGold(int raw) => raw <= 0 ? 0 : Mathf.Max(1, Mathf.RoundToInt(raw * goldRewardScale));
        /// <summary>XP paid for a raw combat reward.</summary>
        public double ScaleXp(double raw) => raw <= 0.0 ? 0.0 : System.Math.Round(raw * xpRewardScale, 1);
        public int CurrentDayOrTimeTick => currentDay;
        public int DailyUpkeep => dailyUpkeep;
        public int SafetyReserve => dailyUpkeep * reserveDays;
        public bool CanAfford(int cost) => currentGold >= cost;

        public int FinalTier => finalTier;
        public int UnpaidStreak => unpaidStreak;
        public bool LastUpkeepPaid => lastUpkeepPaid;
        /// <summary>Pass to IHomeSimulation.SleepUntilMorning: 1 when fed, reduced when upkeep was unpaid.</summary>
        public float WellFedMultiplier => lastUpkeepPaid ? 1f : unpaidRecoveryMultiplier;

        private void Awake()
        {
            ResetState();
        }

        public void ResetState()
        {
            currentGold = startingGold;
            currentDay = 1;
            unpaidStreak = 0;
            lastUpkeepPaid = true;

            OnGoldChanged?.Invoke(currentGold);
            OnDayAdvanced?.Invoke(currentDay);
        }

        public bool TrySpendGold(int cost)
        {
            if (cost < 0 || !CanAfford(cost)) return false;
            currentGold -= cost;
            OnGoldChanged?.Invoke(currentGold);
            return true;
        }

        public void AddGold(int amount)
        {
            if (amount <= 0) return;
            currentGold += amount;
            OnGoldChanged?.Invoke(currentGold);
        }

        /// <summary>Advances time. Every day that passes charges upkeep.</summary>
        public void AdvanceTime(int days = 1)
        {
            for (int i = 0; i < days; i++)
            {
                currentDay++;
                ChargeUpkeep();
            }
            OnDayAdvanced?.Invoke(currentDay);
        }

        private void ChargeUpkeep()
        {
            if (dailyUpkeep <= 0)
            {
                lastUpkeepPaid = true;
                unpaidStreak = 0;
                return;
            }

            if (currentGold >= dailyUpkeep)
            {
                currentGold -= dailyUpkeep;
                lastUpkeepPaid = true;
                unpaidStreak = 0;
                OnGoldChanged?.Invoke(currentGold);
                OnUpkeepCharged?.Invoke(true, dailyUpkeep);
            }
            else
            {
                int paid = currentGold;
                currentGold = 0;
                lastUpkeepPaid = false;
                unpaidStreak++;
                OnGoldChanged?.Invoke(currentGold);
                OnUpkeepCharged?.Invoke(false, paid);
            }
        }

        public bool CheckVictoryCondition(int highestTierCleared) => highestTierCleared >= finalTier;

        /// <summary>
        /// Rubric: "run out of gold with a broken adventurer". Here that means: no gold, upkeep already
        /// missed several days in a row, and the adventurer is still broken (health or gear at/below threshold).
        /// Because a free rest would otherwise always rescue the player, the upkeep streak is what makes this a real loss.
        /// </summary>
        public bool CheckDefeatCondition(in AdventurerSnapshot adventurer)
        {
            bool broke = currentGold <= 0;
            bool starving = unpaidStreak >= defeatUnpaidStreak;
            bool broken = adventurer.healthNormalized <= brokenThreshold || adventurer.gearDurabilityNormalized <= brokenThreshold;
            return broke && starving && broken;
        }

        private void OnValidate()
        {
            startingGold = Mathf.Max(0, startingGold);
            dailyUpkeep = Mathf.Max(0, dailyUpkeep);
        }
    }
}
