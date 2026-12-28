using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonHousehold.Stats
{
    public enum ItemType
    {
        EQUIPMENT,   // goes in an equipment slot, gives lasting stat bonuses
        CONSUMABLE   // used once (potion), then removed
    }

    // One stat bonus as written in the Inspector
    [Serializable]
    public struct ItemModifierData
    {
        public StatType stat;
        public float flat;      // e.g. 5   = +5
        public float percent;   // e.g. 20  = +20%
    }

    // Item TEMPLATE, made in the Project window: right-click > Create > Dungeon Household > Item.
    // The game creates Item instances from it with CreateItem().
    [CreateAssetMenu(fileName = "NewItem", menuName = "Dungeon Household/Item")]
    public class ItemData : ScriptableObject
    {
        [Header("Info")]
        public string itemName = "New Item";
        public Sprite icon;
        [TextArea] public string description;
        public ItemType type = ItemType.EQUIPMENT;
        public int price = 10;

        [Header("Equipment")]
        public EquipmentSlots slot = EquipmentSlots.HEAD;
        public List<ItemModifierData> modifiers = new List<ItemModifierData>();

        [Header("Consumable")]
        public float healAmount;
        public float manaAmount;

        public Item CreateItem() => new Item(this);
    }
}
