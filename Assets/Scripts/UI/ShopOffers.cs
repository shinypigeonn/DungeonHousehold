using System;
using System.Collections.Generic;
using DungeonHousehold.Stats;

namespace DungeonHousehold.UI
{
    /// <summary>
    /// One card on the merchant's HOME page: something that is sold for gold but is not an inventory item
    /// (a piece of furniture). The card itself is a plain ItemData (name, icon, price, short description).
    /// </summary>
    public sealed class ShopOffer
    {
        public ItemData Card;
        /// <summary>null = can be bought right now, otherwise the (short) reason that is shown on the BUY button, e.g. "NO GOLD".</summary>
        public Func<string> Unavailable;
        /// <summary>Does the purchase and charges the gold. Returns true when it worked.</summary>
        public Func<bool> Buy;
        /// <summary>Furniture is placed in the home after buying, so the menu closes to let the player click a spot.</summary>
        public bool CloseMenuAfterBuy;
    }

    /// <summary>Anything that sells things on the merchant's HOME page. ShopUI finds all sources in the scene by itself.</summary>
    public interface IShopOfferSource
    {
        /// <summary>Raised when the list or the availability of the offers changed.</summary>
        event Action OffersChanged;
        /// <summary>Adds the offers that are on sale right now (sold-out things are left out).</summary>
        void CollectOffers(List<ShopOffer> into);
    }
}
