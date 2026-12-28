using UnityEngine;
using DungeonHousehold.Advisor.Data;

namespace DungeonHousehold.Advisor.Framework
{
    /// <summary>
    /// One shared rule for "which shop item would the advisor point at?".
    /// Used by both AdvisorAction (to name the item) and the metric considerations (to score it),
    /// so the two can never disagree. Respects the gold safety reserve.
    /// </summary>
    public static class ShopItemPicker
    {
        public static bool TryPickBest(string category, in AdvisorContext ctx, out ShopItemInfo best, out string failReason)
        {
            best = default;
            failReason = null;

            var purchases = ctx.Shop.GetAvailablePurchases();
            int gold = ctx.Gold;
            int reserve = ctx.Economy.SafetyReserve;
            int budget = gold - reserve;

            bool anyInCategory = false;
            bool anyUseful = false;
            bool anyAffordable = false;
            float bestValue = -1f;

            for (int i = 0; i < purchases.Count; i++)
            {
                ShopItemInfo item = purchases[i];
                if (item.category != category) continue;
                anyInCategory = true;

                float value = ScoreItem(item, ctx);
                if (value > 0f) anyUseful = true;

                if (item.goldCost > 0 && item.goldCost > budget) continue;
                anyAffordable = true;
                if (value <= 0f) continue;

                bool better = value > bestValue + 0.0001f;
                bool tieButCheaper = Mathf.Abs(value - bestValue) <= 0.0001f && item.goldCost < best.goldCost;
                if (better || tieButCheaper)
                {
                    best = item;
                    bestValue = value;
                }
            }

            if (bestValue > 0f) return true;

            if (!anyInCategory) failReason = "Nothing left to buy in this category";
            else if (!anyUseful) failReason = "Nothing in this category would help right now";
            else if (!anyAffordable) failReason = $"Can't afford anything without dipping below the {reserve}g safety reserve (have {gold}g)";
            else failReason = "No affordable item would help right now";
            return false;
        }

        /// <summary>
        /// How valuable the item is to the adventurer right now (0 = useless): the combat power it adds, plus the home need it
        /// fills weighted by how badly that need is lacking. Every item states its own numbers, so a new kind of item needs no change here.
        /// </summary>
        public static float ScoreItem(in ShopItemInfo item, in AdvisorContext ctx)
        {
            float need = item.estimatedNeedFulfillment > 0f ? item.estimatedNeedFulfillment * ctx.HomeSnapshot.GetDeficit(item.homeNeedTarget) : 0f;
            return Mathf.Max(0f, item.estimatedStatBonus) + need;
        }
    }
}
