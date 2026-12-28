using System;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop.Data;

namespace DungeonHousehold.Loop.Interfaces
{
    // COMMAND-side contracts: things the game loop asks the rest of the game to DO.
    // (The read-only side lives in Advisor.Interfaces.)

    /// <summary>
    /// The home / smart-object system fast-forwards one night.
    /// recoveryMultiplier is 1 when upkeep was paid and lower when the adventurer went hungry.
    /// </summary>
    public interface IHomeSimulation
    {
        void SleepUntilMorning(float recoveryMultiplier);
    }

    /// <summary>The hero's system applies the consequences of a dungeon run (HP/energy/durability loss, XP, potions).</summary>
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

    /// <summary>
    /// The hero's potions are the one preparation for a dungeon run (there are no rations any more): the advisor and the player
    /// buy potions from the merchant, the run drinks them and they are used up. The read side (HasPrepSupplies / SupplyCost / PrepQuality)
    /// is IPrepSupplyProvider: "stocked" means the hero carries as many potions as a run needs.
    /// </summary>
    public interface IPotionSupply : IPrepSupplyProvider
    {
        /// <summary>Health potions in the hero's bag.</summary>
        int HealthPotions { get; }
        /// <summary>How many potions one run is prepared with (PrepQuality 1).</summary>
        int TargetPotions { get; }
        /// <summary>Buys ONE potion (gold + a bag slot).</summary>
        bool TryBuyPotion(out string failReason);
        /// <summary>Removes potions that were drunk during a run.</summary>
        void ConsumePotions(int count);
    }

    /// <summary>
    /// Gear that was bought but still sits in the bag gives no stats until it is worn. The advisor lists such gear as ShopCategories.GearInBag
    /// (through the shop provider) and wearing it goes through this interface (the same result as EQUIP in the inventory screen).
    /// </summary>
    public interface IGearEquipService
    {
        bool TryEquip(string itemId, out string failReason);
    }

    /// <summary>Which phase of the loop the game is in. The systems that show or hide things per phase listen to this, not to the coordinator.</summary>
    public interface IGamePhaseSource
    {
        GamePhase CurrentPhase { get; }
        /// <summary>True while the hero is home and the player may act (planning phase, nothing running).</summary>
        bool CanAct { get; }
        event Action<GamePhase> OnPhaseChanged;
    }

    /// <summary>How much an expedition's raw rewards are worth in the economy (balance).</summary>
    public interface IRewardScaler
    {
        int ScaleGold(int raw);
        double ScaleXp(double raw);
    }

    /// <summary>Write access to the economy (the read side is IResourceEconomyProvider).</summary>
    public interface IResourceLedger : IResourceEconomyProvider
    {
        event Action<int> OnGoldChanged;
        event Action<int> OnDayAdvanced;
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

    /// <summary>
    /// Runs an expedition asynchronously WITH presentation (e.g. the BattleManager's animated playback).
    /// The loop stays in the DungeonRun phase until onFinished is called.
    /// </summary>
    public interface IExpeditionRunner
    {
        bool IsRunning { get; }
        bool TryBegin(ExpeditionRequest request, Action<ExpeditionResult> onFinished, out string failReason);
        /// <summary>Stops waiting for the presentation and completes the expedition immediately.</summary>
        void Abort();
        /// <summary>Skips the playback ahead to the final battle (a 'skip' button).</summary>
        void FastForward();
    }

    /// <summary>Something is being placed in the home (e.g. bought furniture follows the mouse): the loop's HUD waits for it.</summary>
    public interface IPlacementSession
    {
        bool Placing { get; }
        /// <summary>Name of what is being placed (empty when nothing is).</summary>
        string PendingName { get; }
        /// <summary>Puts it back and gives the gold back.</summary>
        void CancelPlacement();
    }

    /// <summary>How many stages one adventure has (used to size the dungeon tiers).</summary>
    public interface IAdventureLengthProvider
    {
        int StagesPerAdventure { get; }
    }

    /// <summary>lets the loop size them to the adventure length.</summary>
    public interface IStageBandConfigurable
    {
        void ConfigureStageBands(int maxStages);
    }
}
