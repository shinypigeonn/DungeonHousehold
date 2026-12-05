namespace DungeonHousehold
{
    // SHARED by the whole team. Only ONE copy of these enums may exist in the project.
    // Code in other namespaces reaches them with: using DungeonHousehold;

    public enum DamageType
    {
        PHYSICAL,
        MAGICAL,
        HEAL
    }

    public enum EquipmentSlots
    {
        HEAD,
        CHEST,
        HAND_LEFT,
        HAND_RIGHT,
        LEGS,
        FEET
    }
}
