using DungeonHousehold.Stats;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DungeonHousehold.UI
{
    // The merchant: pick a card, press BUY. Selling happens from the inventory while this tab is open.
    public class ShopUI : MonoBehaviour
    {
        [SerializeField] private PlayerInventoryComponent player;
        [Tooltip("Optional: the inventory's item info box, to compare shop items with what you wear")]
        [SerializeField] private ItemDetailsUI details;

        [Header("Stock")]
        [SerializeField] private ItemData[] stock;
        [Tooltip("The grid object; its ShopCardUI children are found automatically")]
        [SerializeField] private Transform cardParent;

        [Header("Footer")]
        [SerializeField] private TMP_Text descriptionText;
        [SerializeField] private Button buyButton;
        [SerializeField] private TMP_Text buyButtonText;

        ShopCardUI[] cards;
        ShopCardUI selectedCard;

        private void Start()
        {
            if (player == null || cardParent == null)
            {
                Debug.LogWarning("ShopUI: assign Player and Card Parent", this);
                return;
            }

            cards = cardParent.GetComponentsInChildren<ShopCardUI>(true);
            for (int i = 0; i < cards.Length; i++)
            {
                cards[i].SetData(stock != null && i < stock.Length ? stock[i] : null);
                cards[i].Clicked += Select;
                cards[i].HoverStarted += Preview;
            }

            if (buyButton != null) buyButton.onClick.AddListener(Buy);

            player.Wallet.Changed += OnGoldChanged;
            player.Inventory.Changed += UpdateBuyButton;

            Select(FirstUsedCard());
        }

        private void OnDestroy()
        {
            if (buyButton != null) buyButton.onClick.RemoveListener(Buy);

            if (player != null && player.Wallet != null)
            {
                player.Wallet.Changed -= OnGoldChanged;
                player.Inventory.Changed -= UpdateBuyButton;
            }

            if (cards == null) return;
            foreach (var card in cards)
            {
                card.Clicked -= Select;
                card.HoverStarted -= Preview;
            }
        }

        void Select(ShopCardUI card)
        {
            if (selectedCard != null) selectedCard.SetSelected(false);
            selectedCard = card;
            if (selectedCard != null) selectedCard.SetSelected(true);

            if (descriptionText != null)
            {
                var data = selectedCard != null ? selectedCard.Data : null;
                descriptionText.text = data == null ? "" :
                    string.IsNullOrEmpty(data.description) ? data.itemName : $"{data.itemName} - {data.description}";
            }

            UpdateBuyButton();
        }

        // Hovering a card shows how it compares with what the hero wears now
        void Preview(ShopCardUI card)
        {
            if (details == null || card.Data == null) return;

            Item previewItem = card.Data.CreateItem();
            var compare = previewItem.IsConsumable ? CompareMode.NONE : CompareMode.EQUIP;
            details.Show(previewItem, $"BUY FOR {card.Data.price} G", compare);
        }

        void Buy()
        {
            if (selectedCard == null || selectedCard.Data == null) return;

            var data = selectedCard.Data;
            if (player.Inventory.IsFull) return;
            if (!player.Wallet.TrySpend(data.price)) return;

            player.Inventory.Add(data.CreateItem());
        }

        void OnGoldChanged(int gold) => UpdateBuyButton();

        void UpdateBuyButton()
        {
            var data = selectedCard != null ? selectedCard.Data : null;

            bool canBuy = data != null && !player.Inventory.IsFull && player.Wallet.CanAfford(data.price);
            if (buyButton != null) buyButton.interactable = canBuy;

            if (buyButtonText == null) return;

            if (data == null) buyButtonText.text = "BUY";
            else if (player.Inventory.IsFull) buyButtonText.text = "BAG FULL";
            else buyButtonText.text = $"BUY {data.price} G";
        }

        ShopCardUI FirstUsedCard()
        {
            foreach (var card in cards)
                if (card.Data != null) return card;
            return null;
        }
    }
}
