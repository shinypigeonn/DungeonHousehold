using System.Collections.Generic;
using DungeonHousehold.Advisor.Data;

namespace DungeonHousehold.Advisor.Interfaces
{
    //  READ-ONLY contracts the advisor evaluates against.
    //  The Advisor assembly must never reference the Loop assembly:
    //  everything it needs is expressed through these interfaces.

    /// <summary>Implemented by the stats system: derived stats -> normalized snapshot.</summary>
    public interface IAdventurerDataProvider
    {
        AdventurerSnapshot GetAdventurerSnapshot();
    }

    /// <summary>Implemented by the smart-object / home system.</summary>
    public interface IHomeStateProvider
    {
        HomeQualitySnapshot GetHomeSnapshot();
    }

    public interface IDungeonDataProvider
    {
        IReadOnlyList<DungeonTierInfo> GetAvailableDungeons();
        DungeonTierInfo GetTier(int tierIndex);
    }

    public interface IShopDataProvider
    {
        /// <summary>Only items that can still be bought (already-owned items must be excluded).</summary>
        IReadOnlyList<ShopItemInfo> GetAvailablePurchases();
    }

    public interface IResourceEconomyProvider
    {
        int CurrentGold { get; }
        int CurrentDayOrTimeTick { get; }
        /// <summary>Gold charged for every day that passes (food/rent). This is the "time pressure".</summary>
        int DailyUpkeep { get; }
        /// <summary>Gold the advisor tries never to dip below when recommending purchases.</summary>
        int SafetyReserve { get; }
        bool CanAfford(int cost);
    }

    public interface IPrepSupplyProvider
    {
        bool HasPrepSupplies { get; }
        int SupplyCost { get; }
        /// <summary>0 = no prep, 1 = fully provisioned.</summary>
        float PrepQuality { get; }
    }

    /// <summary>
    /// Lets the advisor ask the combat system "what are my odds?" so the advice always matches
    /// how combat is really resolved. Optional: a heuristic is used if nobody implements it.
    /// Returns the probability (0-1) of clearing all three rooms.
    /// </summary>
    public interface ICombatOddsEstimator
    {
        float EstimateWinProbability(in AdventurerSnapshot adventurer, in DungeonTierInfo tier, float prepQuality);
    }
}
