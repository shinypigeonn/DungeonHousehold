using UnityEngine;
using DungeonHousehold.Advisor.Interfaces;

namespace DungeonHousehold.Advisor.Data
{
    public readonly struct AdvisorContext
    {
        public readonly IAdventurerDataProvider Adventurer;
        public readonly IDungeonDataProvider Dungeon;
        public readonly IShopDataProvider Shop;
        public readonly IResourceEconomyProvider Economy;

        public AdvisorContext(
            IAdventurerDataProvider adventurer,
            IDungeonDataProvider dungeon,
            IShopDataProvider shop,
            IResourceEconomyProvider economy)
        {
            Adventurer = adventurer;
            Dungeon = dungeon;
            Shop = shop;
            Economy = economy;
        }
    }
}