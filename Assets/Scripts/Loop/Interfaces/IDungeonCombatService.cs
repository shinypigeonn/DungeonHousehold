using DungeonHousehold.Loop.Data;

namespace DungeonHousehold.Loop.Interfaces
{
    /// <summary>
    /// Resolves automated 3-room combat from the adventurer's stats.
    /// Optionally can also implement Advisor.Interfaces.ICombatOddsEstimator on the same component
    /// so the advisor's win-probability matches the real resolver. 
    /// </summary>
    public interface IDungeonCombatService
    {
        ExpeditionResult ExecuteExpedition(ExpeditionRequest request);
    }
}
