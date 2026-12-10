using System.Collections.Generic;
using DungeonHousehold.Advisor.Data;

namespace DungeonHousehold.Advisor.Interfaces
{
    public interface IAdventurerDataProvider
    {
        AdventurerSnapshot GetAdventurerSnapshot();
    }

    public interface IHomeStateProvider
    {
        HomeQualitySnapshot GetHomeSnapshot();
        void PerformHomeRestCycle(ref AdventurerSnapshot adventurer);
    }

    public interface IDungeonDataProvider
    {
        IReadOnlyList<DungeonTierInfo> GetAvailableDungeons();
        DungeonTierInfo GetTier(int tierIndex);
    }

    public interface IShopDataProvider
    {
        IReadOnlyList<ShopItemInfo> GetAvailablePurchases();
    }

    public interface IResourceEconomyProvider
    {
        int CurrentGold { get; }
        int CurrentDayOrTimeTick { get; }
        bool CanAfford(int cost);
        bool TrySpendGold(int cost);
        void AddGold(int amount);
        void AdvanceTime(int ticks);
    }
}