using System.Collections.Generic;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Interfaces;

namespace DungeonHousehold.Loop.Services
{
    /// <summary>
    /// Merges every shop in the scene (gear shop, home-object shop, mock...) into one catalogue for the advisor.
    /// Duplicated item ids are listed once (first source wins). Purchases go to whichever shop listed the item.
    /// </summary>
    public sealed class CompositeShop : IShopDataProvider, IShopPurchaseService
    {
        private readonly IShopDataProvider[] providers;
        private readonly IShopPurchaseService[] buyers;
        private readonly List<ShopItemInfo> merged = new List<ShopItemInfo>();
        private readonly HashSet<string> seen = new HashSet<string>();

        public int ProviderCount => providers.Length;

        public CompositeShop(IShopDataProvider[] providers, IShopPurchaseService[] buyers)
        {
            this.providers = providers ?? new IShopDataProvider[0];
            this.buyers = buyers ?? new IShopPurchaseService[0];
        }

        public IReadOnlyList<ShopItemInfo> GetAvailablePurchases()
        {
            merged.Clear();
            seen.Clear();

            for (int p = 0; p < providers.Length; p++)
            {
                IReadOnlyList<ShopItemInfo> list = providers[p].GetAvailablePurchases();
                for (int i = 0; i < list.Count; i++)
                {
                    if (seen.Add(list[i].itemId)) merged.Add(list[i]);
                }
            }
            return merged;
        }

        public bool TryPurchase(string itemId)
        {
            // Ask the shop that actually lists the item first (reads each shop's own list, not the merged one).
            for (int p = 0; p < providers.Length; p++)
            {
                IReadOnlyList<ShopItemInfo> list = providers[p].GetAvailablePurchases();
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].itemId != itemId) continue;
                    if (providers[p] is IShopPurchaseService owner) return owner.TryPurchase(itemId);
                    goto fallback;
                }
            }

        fallback:
            for (int b = 0; b < buyers.Length; b++)
            {
                if (buyers[b].TryPurchase(itemId)) return true;
            }
            return false;
        }
    }
}
