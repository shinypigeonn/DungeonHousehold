using UnityEngine;
using DungeonHousehold.Loop.Interfaces;
using DungeonHousehold.Stats;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// Keeps the loop's gold (ResourceManager, the single source of truth for the economy) and the stats teammate's Wallet
    /// (what the HUD, the shop tab and selling in the inventory use) at the SAME amount, in both directions:
    ///
    ///   upkeep, potions, loot, the advisor's purchases  -> ResourceManager -> the Wallet is topped up / charged by the difference
    ///   buying / selling in the shop and inventory UI   -> Wallet          -> the same difference is booked on the ResourceManager
    ///
    /// Only DIFFERENCES are forwarded, so neither side needs to know about the other and neither teammate's script is touched.
    /// When the gold owner's final wallet exists, make the Wallet delegate to ResourceManager and delete this component.
    /// </summary>
    public class GoldWalletBridge : MonoBehaviour
    {
        private IResourceLedger resources;
        [SerializeField] private PlayerInventoryComponent inventory;

        private Wallet wallet;
        private bool forwarding;   // re-entrancy guard: our own corrections must not echo back
        private bool bound;

        private void Awake()
        {
            if (resources == null) resources = DungeonHousehold.Loop.SceneServices.Find<IResourceLedger>();
            if (inventory == null) inventory = FindAnyObjectByType<PlayerInventoryComponent>();
        }

        private void OnEnable() => TryBind();
        private void Start() => TryBind();

        private void OnDisable()
        {
            if (!bound) return;
            if (resources != null) resources.OnGoldChanged -= HandleResourceGold;
            if (wallet != null) wallet.Changed -= HandleWalletGold;
            bound = false;
        }

        private void TryBind()
        {
            if (bound) return;
            if (resources == null || inventory == null || inventory.Wallet == null) return; // the Wallet is created in Awake of the inventory

            wallet = inventory.Wallet;
            resources.OnGoldChanged += HandleResourceGold;
            wallet.Changed += HandleWalletGold;
            bound = true;

            MatchWalletTo(resources.CurrentGold);
        }

        private void HandleResourceGold(int gold)
        {
            if (forwarding) return;
            MatchWalletTo(gold);
        }

        private void MatchWalletTo(int gold)
        {
            if (wallet == null) return;

            forwarding = true;
            try
            {
                int diff = gold - wallet.Gold;
                if (diff > 0) wallet.Add(diff);
                else if (diff < 0) wallet.TrySpend(-diff);
            }
            finally
            {
                forwarding = false;
            }
        }

        private void HandleWalletGold(int walletGold)
        {
            if (forwarding || resources == null) return;

            forwarding = true;
            try
            {
                int diff = walletGold - resources.CurrentGold;
                if (diff > 0)
                {
                    resources.AddGold(diff);
                }
                else if (diff < 0 && !resources.TrySpendGold(-diff))
                {
                    forwarding = false;
                    MatchWalletTo(resources.CurrentGold);
                }
            }
            finally
            {
                forwarding = false;
            }
        }
    }
}
