using System;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Data;

namespace DungeonHousehold.Loop.Interfaces
{
    //  COMMAND-side contracts: things the game loop asks the rest of the
    //  game to DO. (The read-only side lives in Advisor.Interfaces.)

    /// <summary>
    /// The home / smart-object system fast-forwards one night.
    /// recoveryMultiplier is 1 when upkeep was paid and lower when the adventurer went hungry.
    /// </summary>
    public interface IHomeSimulation
    {
        void SleepUntilMorning(float recoveryMultiplier);
    }

    /// <summary>The stats system applies the consequences of a dungeon run (HP/energy/durability loss, loot).</summary>
    public interface IAdventurerStateWriter
    {
        void ApplyExpeditionResult(in ExpeditionResult result);
    }

    public interface IDungeonProgression
    {
        void UnlockTier(int tierIndex);
    }

    /// <summary>Buys an item: spends the gold and applies the effect (equip / place object).</summary>
    public interface IShopPurchaseService
    {
        bool TryPurchase(string itemId);
    }

    /// <summary>Write access to the economy (the read side is IResourceEconomyProvider).</summary>
    public interface IResourceLedger : IResourceEconomyProvider
    {
        bool TrySpendGold(int cost);
        void AddGold(int amount);
    }

    /// <summary>
    /// Raise OnStateChanged whenever anything the advisor reads changes
    /// (stats, equipment, home objects, shop stock, tier unlocks). The loop re-evaluates the advisor automatically.
    /// </summary>
    public interface IStateChangeNotifier
    {
        event Action OnStateChanged;
    }

    /// <summary>Lets "New Game / Reset" restore a system to its starting state.</summary>
    public interface IResettable
    {
        void ResetState();
    }
}
