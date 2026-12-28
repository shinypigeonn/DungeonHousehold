using System;
using DungeonHousehold.Stats;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DungeonHousehold.UI
{
    // One square that can hold an item: used for the inventory grid AND the equipment slots.
    // Needs an Image with Raycast Target ticked on this object (e.g. the slot background) to receive clicks.
    public class ItemSlotUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        [SerializeField] private Image icon;
        [Tooltip("Optional: shows the item's name while it has no icon sprite yet")]
        [SerializeField] private TMP_Text nameText;
        [Tooltip("Optional: the slot's border, highlighted on hover")]
        [SerializeField] private Image frame;
        [SerializeField] private Color hoverFrameColor = new Color32(0xF2, 0xE6, 0xC9, 0xFF);

        public Item Item { get; private set; }

        public event Action<ItemSlotUI> Clicked;
        public event Action<ItemSlotUI> HoverStarted;
        public event Action<ItemSlotUI> HoverEnded;

        Color normalFrameColor;
        bool hasNormalColor;

        private void Awake()
        {
            if (frame != null)
            {
                normalFrameColor = frame.color;
                hasNormalColor = true;
            }

            SetItem(null);
        }

        public void SetItem(Item item)
        {
            Item = item;

            bool hasItem = item != null;
            bool hasIcon = hasItem && item.Icon != null;

            if (icon != null)
            {
                icon.sprite = hasIcon ? item.Icon : null;
                icon.enabled = hasIcon;
            }

            if (nameText != null)
                nameText.text = hasItem && !hasIcon ? item.Name : "";
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (frame != null) frame.color = hoverFrameColor;
            HoverStarted?.Invoke(this);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (frame != null && hasNormalColor) frame.color = normalFrameColor;
            HoverEnded?.Invoke(this);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            Clicked?.Invoke(this);
        }
    }
}
