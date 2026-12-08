using DungeonHousehold.Advisor.Interfaces;
using System;
using UnityEngine;

namespace DungeonHousehold.Loop.Services
{
    public class ResourceManager : MonoBehaviour, IResourceEconomyProvider
    {
        [Header("Starting Economy")]
        [SerializeField] private int startingGold = 60;
        [SerializeField] private int supplyCost = 15;

        [Header("State (Runtime)")]
        [SerializeField] private int currentGold;
        [SerializeField] private int currentDay = 1;
        [SerializeField] private bool hasPrepSupplies = false;

        public event Action<int> OnGoldChanged;
        public event Action<int> OnDayAdvanced;
        public event Action<bool> OnSuppliesChanged;

        public int CurrentGold => currentGold;
        public int CurrentDayOrTimeTick => currentDay;
        public int SupplyCost => supplyCost;
        public bool HasPrepSupplies => hasPrepSupplies;

        private void Awake()
        {
            currentGold = startingGold;
        }

        public bool CanAfford(int cost) => currentGold >= cost;

        public bool TrySpendGold(int cost)
        {
            if (!CanAfford(cost)) return false;
            currentGold -= cost;
            OnGoldChanged?.Invoke(currentGold);
            return true;
        }

        public void AddGold(int amount)
        {
            currentGold += amount;
            OnGoldChanged?.Invoke(currentGold);
        }

        public void AdvanceTime(int days = 1)
        {
            currentDay += days;
            OnDayAdvanced?.Invoke(currentDay);
        }

        // Prep phase resource action: Buying Trail Rations
        public bool TryBuyPrepSupplies()
        {
            if (hasPrepSupplies) return false;
            if (TrySpendGold(supplyCost))
            {
                hasPrepSupplies = true;
                OnSuppliesChanged?.Invoke(true);
                return true;
            }
            return false;
        }

        public void ConsumePrepSupplies()
        {
            hasPrepSupplies = false;
            OnSuppliesChanged?.Invoke(false);
        }

        // Win/Loss evaluations
        public bool CheckVictoryCondition(int highestTierCleared) => highestTierCleared >= 3;

        public bool CheckDefeatCondition(float adventurerHealth, bool hasBrokenGear)
        {
            // Loss condition from rubric: run out of gold with a broken adventurer
            bool adventurerBroken = adventurerHealth <= 0.05f || hasBrokenGear;
            return currentGold <= 0 && adventurerBroken;
        }
    }
}