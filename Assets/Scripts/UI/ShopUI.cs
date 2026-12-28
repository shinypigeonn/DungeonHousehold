using System.Collections.Generic;
using DungeonHousehold.Stats;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DungeonHousehold.UI
{
    // The merchant: pick a card, press BUY. Selling happens from the inventory while this tab is open.
    // GEAR page: the items in Stock. HOME page: furniture from the IShopOfferSource components in the scene.
    public class ShopUI : MonoBehaviour
    {
        [SerializeField] private PlayerInventoryComponent player;
        [Tooltip("Optional: the inventory's item info box, to compare shop items with what you wear")]
        [SerializeField] private ItemDetailsUI details;

        [Header("Stock")]
        [Tooltip("Everything the merchant sells. The cards show the first few items that are still worth buying (see Rolling Stock).")]
        [SerializeField] private ItemData[] stock;
        // Everything the merchant sells.
        public IReadOnlyList<ItemData> Stock => stock;
        [Tooltip("The grid only has a few cards, so it lists what is still useful: items you already own or wear, and gear worse than what you wear, are skipped and the next ones move up.")]
        [SerializeField] private bool rollingStock = true;
        [Tooltip("The grid object; its ShopCardUI children are found automatically")]
        [SerializeField] private Transform cardParent;

        [Header("Footer")]
        [SerializeField] private TMP_Text descriptionText;
        [SerializeField] private Button buyButton;
        [SerializeField] private TMP_Text buyButtonText;

        ShopCardUI[] cards;
        ShopCardUI selectedCard;
        StatsComponent heroStats;
        readonly List<ItemData> visibleBuffer = new List<ItemData>();

        enum Page { Gear, Home }
        Page page = Page.Gear;
        readonly List<IShopOfferSource> offerSources = new List<IShopOfferSource>();
        readonly List<ShopOffer> offerBuffer = new List<ShopOffer>();
        readonly Dictionary<ItemData, ShopOffer> offerByCard = new Dictionary<ItemData, ShopOffer>();
        MenuController menu;
        Button gearPageButton, homePageButton;
        Color pageOnColor, pageOffColor = new Color32(0x2B, 0x20, 0x38, 0xFF);
        Color pageOnText, pageOffText = new Color32(0xB9, 0xA6, 0xC9, 0xFF);
        float nextPoll;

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
                cards[i].Clicked += Select;
                cards[i].HoverStarted += Preview;
            }

            heroStats = FindAnyObjectByType<StatsComponent>(FindObjectsInactive.Include);
            menu = FindAnyObjectByType<MenuController>(FindObjectsInactive.Include);
            FindOfferSources();
            BuildPageButtons();
            RefreshCards();

            if (buyButton != null) buyButton.onClick.AddListener(Buy);

            player.Wallet.Changed += OnGoldChanged;
            player.Inventory.Changed += OnInventoryChanged;
            if (heroStats != null && heroStats.Equipment != null) heroStats.Equipment.Changed += OnEquipmentChanged;

            Select(FirstUsedCard());
        }

        private void OnDestroy()
        {
            if (buyButton != null) buyButton.onClick.RemoveListener(Buy);

            if (player != null && player.Wallet != null)
            {
                player.Wallet.Changed -= OnGoldChanged;
                player.Inventory.Changed -= OnInventoryChanged;
            }
            if (heroStats != null && heroStats.Equipment != null) heroStats.Equipment.Changed -= OnEquipmentChanged;
            foreach (var source in offerSources) if (source != null) source.OffersChanged -= OnOffersChanged;

            if (cards == null) return;
            foreach (var card in cards)
            {
                card.Clicked -= Select;
                card.HoverStarted -= Preview;
            }
        }

        // The HOME page re-checks its offers regularly so the BUY button text stays right
        private void Update()
        {
            if (page != Page.Home || Time.unscaledTime < nextPoll) return;
            nextPoll = Time.unscaledTime + 0.25f;
            UpdateBuyButton();
        }

        void OnOffersChanged() { if (page == Page.Home) RefreshCards(); UpdateBuyButton(); }


        void FindOfferSources()
        {
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (behaviour is IShopOfferSource source)
                {
                    offerSources.Add(source);
                    source.OffersChanged += OnOffersChanged;
                }
            }
        }

        // GEAR | HOME page buttons, copied from the BUY button
        void BuildPageButtons()
        {
            if (offerSources.Count == 0 || buyButton == null) return;

            var buyRect = (RectTransform)buyButton.transform;
            var buyImage = buyButton.targetGraphic as Image;
            var buyLabel = buyButton.GetComponentInChildren<TMP_Text>(true);
            pageOnColor = buyImage != null ? buyImage.color : new Color32(0xF8, 0xAC, 0x30, 0xFF);
            pageOnText = buyLabel != null ? buyLabel.color : Color.white;

            const float width = 112f, gap = 8f;
            float homeX = buyRect.anchoredPosition.x - buyRect.sizeDelta.x * buyRect.pivot.x - gap - width * (1f - buyRect.pivot.x);
            float gearX = homeX - width - gap;
            gearPageButton = MakePageButton("GEAR", gearX, width, buyRect, () => SwitchPage(Page.Gear));
            homePageButton = MakePageButton("HOME", homeX, width, buyRect, () => SwitchPage(Page.Home));

            if (descriptionText != null)
            {
                var text = (RectTransform)descriptionText.transform;
                float left = text.anchoredPosition.x - text.sizeDelta.x * text.pivot.x;
                float right = gearX - width * buyRect.pivot.x - gap;
                float newWidth = right - left;
                if (newWidth > 100f && newWidth < text.sizeDelta.x)
                {
                    text.sizeDelta = new Vector2(newWidth, text.sizeDelta.y);
                    text.anchoredPosition = new Vector2(left + newWidth * text.pivot.x, text.anchoredPosition.y);
                }
            }

            ShowPageLook();
        }

        Button MakePageButton(string label, float x, float width, RectTransform like, UnityEngine.Events.UnityAction onClick)
        {
            GameObject copy = Instantiate(buyButton.gameObject, like.parent);
            copy.name = label + " Page";
            var rect = (RectTransform)copy.transform;
            rect.anchorMin = like.anchorMin;
            rect.anchorMax = like.anchorMax;
            rect.pivot = like.pivot;
            rect.sizeDelta = new Vector2(width, like.sizeDelta.y);
            rect.anchoredPosition = new Vector2(x, like.anchoredPosition.y);

            var button = copy.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(onClick);
            button.interactable = true;

            var text = copy.GetComponentInChildren<TMP_Text>(true);
            if (text != null) text.text = label;
            return button;
        }

        void ShowPageLook()
        {
            StylePageButton(gearPageButton, page == Page.Gear);
            StylePageButton(homePageButton, page == Page.Home);
        }

        void StylePageButton(Button button, bool on)
        {
            if (button == null) return;
            if (button.targetGraphic is Image image) image.color = on ? pageOnColor : pageOffColor;
            var text = button.GetComponentInChildren<TMP_Text>(true);
            if (text != null) text.color = on ? pageOnText : pageOffText;
        }

        void SwitchPage(Page next)
        {
            if (page == next) return;
            page = next;
            ShowPageLook();
            RefreshCards();
            Select(FirstUsedCard());
        }

        void OnInventoryChanged() { RefreshCards(); UpdateBuyButton(); }
        void OnEquipmentChanged(EquipmentSlots slot, Item item) { RefreshCards(); UpdateBuyButton(); }

        // Puts the items worth buying on the cards
        void RefreshCards()
        {
            if (cards == null) return;

            visibleBuffer.Clear();
            offerByCard.Clear();
            if (page == Page.Home)
            {
                offerBuffer.Clear();
                foreach (var source in offerSources) if (source != null) source.CollectOffers(offerBuffer);
                foreach (var offer in offerBuffer)
                {
                    if (offer == null || offer.Card == null) continue;
                    visibleBuffer.Add(offer.Card);
                    offerByCard[offer.Card] = offer;
                }
            }
            else if (stock != null)
            {
                foreach (var data in stock)
                    if (data != null && (!rollingStock || IsStillUseful(data))) visibleBuffer.Add(data);
            }

            ShopCardUI previous = selectedCard;
            ItemData previousData = previous != null ? previous.Data : null;
            for (int i = 0; i < cards.Length; i++)
                cards[i].SetData(i < visibleBuffer.Count ? visibleBuffer[i] : null);

            if (previousData != null && previous.Data != previousData) Select(FirstUsedCard());
        }

        // Consumables are always on sale; gear only while it would be an upgrade
        bool IsStillUseful(ItemData data)
        {
            if (data.type != ItemType.EQUIPMENT) return true;

            if (player != null && player.Inventory != null)
                foreach (var held in player.Inventory.Items)
                    if (held.Data == data) return false;

            if (heroStats != null && heroStats.Equipment != null)
            {
                Item worn = heroStats.Equipment.Get(data.slot);
                if (worn != null && (worn.Data == data || worn.Data.price >= data.price)) return false;
            }
            return true;
        }

        void Select(ShopCardUI card)
        {
            if (selectedCard != null) selectedCard.SetSelected(false);
            selectedCard = card;
            if (selectedCard != null) selectedCard.SetSelected(true);

            if (descriptionText != null)
            {
                var data = selectedCard != null ? selectedCard.Data : null;
                descriptionText.text = data == null ? (page == Page.Home ? "Sold out - the home has one of each." : "") :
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
            if (offerByCard.TryGetValue(data, out ShopOffer offer)) { BuyOffer(offer); return; }
            if (player.Inventory.IsFull) return;
            if (!player.Wallet.TrySpend(data.price)) return;

            player.Inventory.Add(data.CreateItem());
        }

        // Furniture is placed in the home next, so the menu closes
        void BuyOffer(ShopOffer offer)
        {
            if (offer.Unavailable != null && offer.Unavailable() != null) return;
            if (offer.Buy != null && offer.Buy() && offer.CloseMenuAfterBuy && menu != null) menu.Close();
            UpdateBuyButton();
        }

        void OnGoldChanged(int gold) => UpdateBuyButton();

        void UpdateBuyButton()
        {
            var data = selectedCard != null ? selectedCard.Data : null;

            if (data != null && offerByCard.TryGetValue(data, out ShopOffer offer))
            {
                string reason = offer.Unavailable != null ? offer.Unavailable() : null;
                if (buyButton != null) buyButton.interactable = reason == null;
                if (buyButtonText != null) buyButtonText.text = reason ?? $"BUY {data.price} G";
                return;
            }

            bool canBuy = data != null && !player.Inventory.IsFull && player.Wallet.CanAfford(data.price);
            if (buyButton != null) buyButton.interactable = canBuy;

            if (buyButtonText == null) return;

            if (data == null) buyButtonText.text = "BUY";
            else if (player.Inventory.IsFull) buyButtonText.text = "BAG FULL";
            else buyButtonText.text = $"BUY {data.price} G";
        }

        ShopCardUI FirstUsedCard()
        {
            if (cards == null) return null;
            foreach (var card in cards)
                if (card.Data != null) return card;
            return null;
        }
    }
}
