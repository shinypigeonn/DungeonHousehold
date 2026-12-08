using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Framework;
using UnityEngine;

namespace DungeonHousehold.Advisor.Considerations
{
    [CreateAssetMenu(fileName = "Consideration_CategoryAffordability", menuName = "Advisor/Considerations/Category Affordability")]
    public class CategoryAffordabilityConsideration : UtilityConsideration
    {
        [SerializeField] private ShopItemCategory targetCategory = ShopItemCategory.GearEquipment;

        [Tooltip("Minimum gold reserve we want to maintain after purchase.")]
        [SerializeField] private int desiredGoldBuffer = 15;

        protected override void GetInputValues(in AdvisorContext context, out float rawValue, out float normalizedValue)
        {
            var shop = context.Shop;
            var purchases = shop.GetAvailablePurchases();
            int currentGold = context.Economy.CurrentGold;

            // Find cheapest affordable item in this category
            int cheapestCost = int.MaxValue;
            bool foundAny = false;

            for (int i = 0; i < purchases.Count; i++)
            {
                var item = purchases[i];
                if (item.category == targetCategory)
                {
                    foundAny = true;
                    if (item.goldCost < cheapestCost)
                    {
                        cheapestCost = item.goldCost;
                    }
                }
            }

            if (!foundAny || cheapestCost > currentGold)
            {
                // Cannot afford anything in category
                rawValue = 0f;
                normalizedValue = 0f;
                return;
            }

            // Raw value is remaining gold after purchase
            rawValue = currentGold - cheapestCost;

            // If remaining gold >= desired buffer, normalized = 1.0; if remaining gold == 0, normalized = 0.1
            normalizedValue = Mathf.Clamp01((float)rawValue / Mathf.Max(desiredGoldBuffer * 2, 1));
        }
    }
}