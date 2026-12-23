using System;
using DungeonHousehold.Stats;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DungeonHousehold.UI
{
    // One card in the merchant's grid: icon, name, price.
    public class ShopCardUI : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler
    {
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private TMP_Text priceText;
        [Tooltip("Optional: the card's border, highlighted when selected")]
        [SerializeField] private Image frame;
        [SerializeField] private Color selectedFrameColor = new Color32(0xE8, 0xB0, 0x4A, 0xFF);

        public ItemData Data { get; private set; }

        public event Action<ShopCardUI> Clicked;
        public event Action<ShopCardUI> HoverStarted;

        Color normalFrameColor;

        private void Awake()
        {
            if (frame != null) normalFrameColor = frame.color;
        }

        // null hides the card
        public void SetData(ItemData data)
        {
            Data = data;
            gameObject.SetActive(data != null);
            if (data == null) return;

            if (icon != null)
            {
                icon.sprite = data.icon;
                icon.enabled = data.icon != null;
            }

            if (nameText != null) nameText.text = data.itemName;
            if (priceText != null) priceText.text = $"{data.price} G";
        }

        public void SetSelected(bool selected)
        {
            if (frame != null) frame.color = selected ? selectedFrameColor : normalFrameColor;
        }

        public void OnPointerEnter(PointerEventData eventData) => HoverStarted?.Invoke(this);

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left) Clicked?.Invoke(this);
        }
    }
}
