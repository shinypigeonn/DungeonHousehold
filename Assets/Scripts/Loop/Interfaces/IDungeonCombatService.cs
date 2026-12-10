using DungeonHousehold.Loop.Data;

namespace DungeonHousehold.Loop.Interfaces
{
    /// <summary>
    /// Resolves automated 3-room combat.
    /// </summary>
    public interface IDungeonCombatService
    {
        ExpeditionResult ExecuteExpedition(ExpeditionRequest request);
    }
}