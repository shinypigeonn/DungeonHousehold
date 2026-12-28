using System;
using System.Collections.Generic;
using UnityEngine;
using DungeonHousehold.Advisor.Data;
using DungeonHousehold.Advisor.Interfaces;
using DungeonHousehold.Loop;
using DungeonHousehold.Loop.Data;
using DungeonHousehold.Loop.Interfaces;
using DungeonHousehold.Stats;
using DungeonHousehold.UI;

namespace DungeonHousehold.Integration
{
    /// <summary>
    /// The 'buy' side of the home teammate's furniture placement: puts a price (FurnitureData.cost) on the objects the player
    /// (or the advisor) can place with the FurniturePlacementController. Furniture without a prefab or without a price is not for sale
    /// (the bed, food and armor stand that are already in the home).
    ///
    ///  * PLAYER buys:  TryBeginPurchase(data) charges the gold and starts the placement (ghost under the mouse, left-click places it).
    ///                  Cancelling (Esc, or the phase changing) gives the gold back. One purchase = one object.
    ///  * ADVISOR buys: IShopPurchaseService.TryPurchase(id) charges the gold and places the object itself on the free cell nearest the hero.
    ///                  Only furniture that would IMPROVE the home for the advisor's needs (a faster bed, a better repair bench) is offered,
    ///                  compared with the best object already in the home. A TV (Fun need) is for the player only.
    ///  * ONE of each: a piece of furniture that is already in the home (or is being placed) is not for sale again, for the player or the advisor.
    ///  * The stats teammate's merchant (ShopUI, HOME page) lists the furniture through IShopOfferSource; buying closes the menu so the piece can be placed.
    ///  * Home quality needs no extra code: SmartObjectHomeAdapter re-reads the SmartObjects of the home, and a placed object has one.
    /// </summary>
    public class FurnitureHomeShop : MonoBehaviour, IShopDataProvider, IShopPurchaseService, IStateChangeNotifier, IResettable, IShopOfferSource, IPlacementSession
    {
        private IGamePhaseSource coordinator;
        private IResourceLedger resourceManager;
        [SerializeField] private FurniturePlacementController placement;
        [SerializeField] private HeroSim heroSim;
        [Tooltip("All furniture assets (Home/FurnitureData). Only those with a price and a prefab are sold.")]
        [SerializeField] private FurnitureData[] catalogue;

        [Header("What the advisor values (same needs as SmartObjectHomeAdapter)")]
        [SerializeField] private NeedType restNeed;
        [SerializeField] private NeedType maintenanceNeed;
        [Tooltip("An object advertising this many need-points per minute counts as 100% (same value as the home adapter).")]
        [SerializeField, Min(0.01f)] private float referenceGainPerMinute = 3f;
        [Tooltip("How far (in grid cells) from the hero the advisor looks for a free spot.")]
        [SerializeField, Range(2, 30)] private int searchRadius = 12;

        public event Action OnStateChanged;
        public event Action OffersChanged;

        public FurnitureData Pending { get; private set; }
        public bool Placing => Pending != null;
        public string PendingName => Pending != null ? Pending.displayName : "";

        private readonly List<ShopItemInfo> buffer = new List<ShopItemInfo>();
        private readonly List<FurnitureData> forSale = new List<FurnitureData>();
        private readonly List<PlacedFurnitureRecord> placedAtRuntime = new List<PlacedFurnitureRecord>();
        private Grid grid;

        private void Awake()
        {
            if (placement == null) placement = FindAnyObjectByType<FurniturePlacementController>(FindObjectsInactive.Include);
            if (resourceManager == null) resourceManager = DungeonHousehold.Loop.SceneServices.Find<IResourceLedger>();
            if (coordinator == null) coordinator = DungeonHousehold.Loop.SceneServices.Find<IGamePhaseSource>();
            if (heroSim == null) heroSim = FindAnyObjectByType<HeroSim>(FindObjectsInactive.Include);
            grid = FindAnyObjectByType<Grid>(FindObjectsInactive.Include);
        }

        private void OnEnable()
        {
            if (placement != null)
            {
                placement.OnFurniturePlaced += HandlePlaced;
                placement.OnFurnitureRemoved += HandleRemoved;
            }
            if (coordinator != null) coordinator.OnPhaseChanged += HandlePhaseChanged;
        }

        private void OnDisable()
        {
            if (placement != null)
            {
                placement.OnFurniturePlaced -= HandlePlaced;
                placement.OnFurnitureRemoved -= HandleRemoved;
            }
            if (coordinator != null) coordinator.OnPhaseChanged -= HandlePhaseChanged;
        }

        private void HandlePhaseChanged(GamePhase phase)
        {
            if (phase != GamePhase.ExpeditionPlanning) CancelPlacement();
        }

        /// <summary>Furniture that is for sale (has a price and a prefab).</summary>
        public IReadOnlyList<FurnitureData> ForSale
        {
            get
            {
                forSale.Clear();
                if (catalogue == null) return forSale;
                for (int i = 0; i < catalogue.Length; i++)
                    if (catalogue[i] != null && catalogue[i].cost > 0 && catalogue[i].prefab != null && !forSale.Contains(catalogue[i])) forSale.Add(catalogue[i]);
                return forSale;
            }
        }

        public int CountPlaced(FurnitureData data)
        {
            int count = 0;
            foreach (FurnitureFootprint f in FindObjectsByType<FurnitureFootprint>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (f != null && f.Data == data) count++;
            return count;
        }

        /// <summary>One of each: true when this piece is in the home already or is the one being placed right now.</summary>
        public bool IsOwned(FurnitureData data) => data != null && (Pending == data || CountPlaced(data) > 0);

        private void RaiseChanged()
        {
            OnStateChanged?.Invoke();
            OffersChanged?.Invoke();
        }

        public bool TryBeginPurchase(FurnitureData data, out string failReason)
        {
            failReason = null;
            if (data == null || data.prefab == null || data.cost <= 0) failReason = "That is not for sale.";
            else if (IsOwned(data)) failReason = $"You already have the {data.displayName}.";
            else if (placement == null) failReason = "The home has no furniture placement.";
            else if (resourceManager == null) failReason = "No economy found.";
            else if (coordinator != null && !coordinator.CanAct) failReason = "You can only buy furniture while planning at home.";
            else if (Placing) failReason = $"Place or cancel the {Pending.displayName} first.";
            else if (!resourceManager.CanAfford(data.cost)) failReason = $"Not enough gold ({data.cost}g).";
            if (failReason != null) return false;

            if (!resourceManager.TrySpendGold(data.cost)) { failReason = "Not enough gold."; return false; }

            Pending = data;
            placement.SelectFurniture(data);
            RaiseChanged();
            return true;
        }

        /// <summary>Gives the gold back for an object that was bought but not placed.</summary>
        public void CancelPlacement()
        {
            if (Pending == null) return;

            FurnitureData data = Pending;
            Pending = null;
            if (placement != null) placement.ClearSelection();
            if (resourceManager != null) resourceManager.AddGold(data.cost);
            RaiseChanged();
        }

        private void HandlePlaced(PlacedFurnitureRecord record)
        {
            placedAtRuntime.Add(record);

            if (Pending != null && record.Data == Pending)
            {
                Pending = null;
                placement.ClearSelection();   // one purchase = one object (the controller would keep placing copies for free)
            }
            RaiseChanged();
        }

        private void HandleRemoved(PlacedFurnitureRecord record)
        {
            placedAtRuntime.Remove(record);
            RaiseChanged();
        }

        public IReadOnlyList<ShopItemInfo> GetAvailablePurchases()
        {
            buffer.Clear();
            if (placement == null) return buffer;

            SmartObject[] inHome = FindObjectsByType<SmartObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            float bestRest = BestRate(inHome, restNeed);
            float bestMaintenance = BestRate(inHome, maintenanceNeed);

            IReadOnlyList<FurnitureData> list = ForSale;
            for (int i = 0; i < list.Count; i++)
            {
                FurnitureData data = list[i];
                if (IsOwned(data)) continue;
                SmartObject prefabObject = data.prefab.GetComponentInChildren<SmartObject>(true);
                if (prefabObject == null) continue;

                float restGain = (RateOf(prefabObject, restNeed) - bestRest) / referenceGainPerMinute;
                float maintenanceGain = (RateOf(prefabObject, maintenanceNeed) - bestMaintenance) / referenceGainPerMinute;
                if (restGain <= 0.01f && maintenanceGain <= 0.01f) continue;

                bool rest = restGain >= maintenanceGain;
                buffer.Add(new ShopItemInfo
                {
                    itemId = data.name,
                    displayName = data.displayName,
                    goldCost = data.cost,
                    category = ShopCategories.HomeObject,
                    estimatedNeedFulfillment = Mathf.Clamp01(rest ? restGain : maintenanceGain),
                    homeNeedTarget = rest ? HomeNeedType.Rest : HomeNeedType.Maintenance
                });
            }
            return buffer;
        }

        private static float BestRate(SmartObject[] objects, NeedType need)
        {
            float best = 0f;
            for (int i = 0; i < objects.Length; i++) best = Mathf.Max(best, RateOf(objects[i], need));
            return best;
        }

        private static float RateOf(SmartObject smartObject, NeedType need)
        {
            if (smartObject == null || need == null || smartObject.actions == null) return 0f;

            float best = 0f;
            foreach (ActionData action in smartObject.actions)
            {
                if (action == null || action.Ads == null || action.durationMinutes <= 0f) continue;
                foreach (Advertisement ad in action.Ads)
                    if (ad.need == need && ad.gain > 0f) best = Mathf.Max(best, ad.gain / action.durationMinutes);
            }
            return best;
        }

        public bool TryPurchase(string itemId)
        {
            if (placement == null || resourceManager == null || string.IsNullOrEmpty(itemId) || Placing) return false;

            FurnitureData data = null;
            IReadOnlyList<FurnitureData> list = ForSale;
            for (int i = 0; i < list.Count; i++) if (list[i].name == itemId) { data = list[i]; break; }
            if (data == null || IsOwned(data)) return false;

            if (!TryFindFreeCell(data, out Vector3Int cell))
            {
                Debug.LogWarning($"[Furniture Shop] No free spot for {data.displayName} near the hero.", this);
                return false;
            }
            if (!resourceManager.TrySpendGold(data.cost)) return false;

            if (!placement.PlaceFurniture(data, cell))
            {
                resourceManager.AddGold(data.cost);
                return false;
            }

            Debug.Log($"<color=green>[Furniture Shop] Bought and placed {data.displayName} at {cell} for {data.cost}g.</color>");
            return true;
        }

        /// <summary>Free cell nearest the hero (rings of growing radius), using the placement system's own rules (walls, other furniture).</summary>
        private bool TryFindFreeCell(FurnitureData data, out Vector3Int found)
        {
            found = default;
            if (grid == null) grid = FindAnyObjectByType<Grid>(FindObjectsInactive.Include);
            if (grid == null) return false;

            Vector3 center = heroSim != null ? heroSim.transform.position : grid.transform.position;
            Vector3Int origin = grid.WorldToCell(center);
            Vector2Int size = data.SafeSize;

            for (int r = 0; r <= searchRadius; r++)
            {
                float bestDistance = float.MaxValue;
                bool any = false;

                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;

                        var cell = new Vector3Int(origin.x + dx, origin.y + dy, 0);
                        if (!placement.CanPlaceFurniture(cell, size)) continue;

                        float distance = dx * dx + dy * dy;
                        if (distance < bestDistance) { bestDistance = distance; found = cell; any = true; }
                    }
                }
                if (any) return true;
            }
            return false;
        }

        private readonly Dictionary<FurnitureData, ShopOffer> offerCache = new Dictionary<FurnitureData, ShopOffer>();

        public void CollectOffers(List<ShopOffer> into)
        {
            IReadOnlyList<FurnitureData> list = ForSale;
            for (int i = 0; i < list.Count; i++)
            {
                FurnitureData data = list[i];
                if (IsOwned(data)) continue;

                if (!offerCache.TryGetValue(data, out ShopOffer offer))
                {
                    ItemData card = ScriptableObject.CreateInstance<ItemData>();
                    card.hideFlags = HideFlags.HideAndDontSave;
                    card.type = ItemType.CONSUMABLE;
                    card.itemName = data.displayName;
                    card.icon = data.sprite;
                    card.price = data.cost;
                    card.description = "Furniture - place it in the home";

                    FurnitureData captured = data;
                    offer = new ShopOffer
                    {
                        Card = card,
                        Unavailable = () => UnavailableReason(captured),
                        Buy = () => TryBeginPurchase(captured, out _),
                        CloseMenuAfterBuy = true
                    };
                    offerCache[data] = offer;
                }
                into.Add(offer);
            }
        }

        private string UnavailableReason(FurnitureData data)
        {
            if (Placing) return "PLACING";
            if (coordinator != null && !coordinator.CanAct) return "NOT NOW";
            if (resourceManager != null && !resourceManager.CanAfford(data.cost)) return "NO GOLD";
            return null;
        }

        /// <summary>New game: the furniture bought in the last run goes away again.</summary>
        public void ResetState()
        {
            CancelPlacement();
            for (int i = placedAtRuntime.Count - 1; i >= 0; i--)
            {
                PlacedFurnitureRecord record = placedAtRuntime[i];
                if (placement != null && record != null) placement.TryRemoveAtCell(record.OriginCell);
            }
            placedAtRuntime.Clear();
            RaiseChanged();
        }
    }
}
