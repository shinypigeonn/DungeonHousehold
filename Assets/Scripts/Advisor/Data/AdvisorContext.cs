using DungeonHousehold.Advisor.Interfaces;

namespace DungeonHousehold.Advisor.Data
{
    /// <summary>
    /// Everything the advisor needs for ONE evaluation. State is captured once at construction,
    /// so every consideration sees the exact same world (and providers are only polled once).
    /// </summary>
    public readonly struct AdvisorContext
    {
        public readonly IAdventurerDataProvider Adventurer;
        public readonly IHomeStateProvider Home;
        public readonly IDungeonDataProvider Dungeon;
        public readonly IShopDataProvider Shop;
        public readonly IResourceEconomyProvider Economy;
        public readonly IPrepSupplyProvider Supplies;
        public readonly ICombatOddsEstimator Odds;

        // Cached state for this evaluation
        public readonly AdventurerSnapshot Snapshot;
        public readonly HomeQualitySnapshot HomeSnapshot;
        public readonly int Gold;
        public readonly float PrepQuality;

        public bool HasPrepSupplies => Supplies != null && Supplies.HasPrepSupplies;

        public AdvisorContext(
            IAdventurerDataProvider adventurer,
            IHomeStateProvider home,
            IDungeonDataProvider dungeon,
            IShopDataProvider shop,
            IResourceEconomyProvider economy,
            IPrepSupplyProvider supplies,
            ICombatOddsEstimator odds)
        {
            Adventurer = adventurer;
            Home = home;
            Dungeon = dungeon;
            Shop = shop;
            Economy = economy;
            Supplies = supplies;
            Odds = odds ?? throw new System.ArgumentNullException(nameof(odds), "The advisor needs a combat odds estimator (the combat service).");

            Snapshot = adventurer.GetAdventurerSnapshot();
            HomeSnapshot = home != null
                ? home.GetHomeSnapshot()
                : new HomeQualitySnapshot { restQualityNormalized = 0.5f, maintenanceQualityNormalized = 0.5f };
            Gold = economy.CurrentGold;
            PrepQuality = supplies != null ? supplies.PrepQuality : 0f;
        }
    }
}
